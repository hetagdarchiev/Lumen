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
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithLumenFonts();
}
