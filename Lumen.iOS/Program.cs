using Avalonia;
using Avalonia.iOS;
using CoreFoundation;
using Foundation;
using Network;
using System.Threading;
using UIKit;

namespace Lumen.iOS;

public static class Program
{
    // BSD names (such as en0) are not stable identifiers for Wi-Fi on iOS.
    // Keep the path monitor alive and expose only the current interface name.
    static readonly NWPathMonitor Wifi = new(NWInterfaceType.Wifi);
    static string? wifiName;

    public static void Main(string[] args)
    {
        Alerts.Schedule = PhoneAlerts.ScheduleAsync;
        var keys=new AppleKeys();
        NativeFeatures.DeviceKeys=keys;
        NativeFeatures.Biometrics=keys;
        NativeFeatures.Camera=ApplePhotos.Capture;
        NativeFeatures.ScanQr=AppleQrScanner.Scan;
        NativeFeatures.ReadReceipt=ApplePhotos.Read;
        LanSync.AppleWifiInterface = () => Volatile.Read(ref wifiName);
        Wifi.SetQueue(DispatchQueue.MainQueue);
        Wifi.SnapshotHandler = path =>
        {
            string? name = null;
            path.EnumerateInterfaces(adapter =>
            {
                if (adapter.InterfaceType != NWInterfaceType.Wifi) return true;
                name = adapter.Name;
                return false;
            });
            Volatile.Write(ref wifiName, name);
        };
        Wifi.Start();
        using var familyTransfer = new FamilyBackgroundTransfer();
        UIApplication.Main(args, null, typeof(AppDelegate));
    }
}

[Register(nameof(AppDelegate))]
public sealed class AppDelegate : AvaloniaAppDelegate<global::Lumen.App>
{
    static bool Launch(string? command)
    {
        if(command is not ("expense" or "receipt" or "task" or "subs" or "home"))return false;
        NativeFeatures.QuickAction(command);
        return true;
    }

    [Export("application:performActionForShortcutItem:completionHandler:")]
    public void PerformActionForShortcutItem(UIApplication application,UIApplicationShortcutItem shortcutItem,UIOperationHandler completionHandler)
        =>completionHandler(Launch(shortcutItem.Type));

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithLumenFonts();
}
