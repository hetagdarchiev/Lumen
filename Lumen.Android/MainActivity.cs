using System.Net;
using Android.App;
using Android.Content;
using Android.Net;
using Android.Content.PM;
using Android.Views;
using Avalonia;
using Avalonia.Android;

namespace Lumen.Droid;

[Activity(
    Label = "@string/lumen_name",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    Exported = true,
    Theme = "@style/LumenTheme",
    WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize |
                           ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode |
                           ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
public sealed partial class MainActivity : AvaloniaMainActivity<global::Lumen.App>
{
    AndroidFamily? family;

    protected override void OnCreate(Android.OS.Bundle? savedInstanceState)
    {
        LanSync.AndroidWifiAddress = WifiAddress;
        NativeFeatures.DeviceKeys=PhoneKeys.Instance;
        NativeFeatures.Biometrics=new PhoneBiometrics(this);
        NativeFeatures.Camera=Capture;
        NativeFeatures.ReadReceipt=OfflineOcr.Read;
        NativeFeatures.PrepareMobile=vault=>
        {
            family = AndroidFamily.Get(vault);
            family.Attach(this);
            Alerts.Schedule = family.ScheduleAsync;
            if(started)family.Foreground(this);
        };
        base.OnCreate(savedInstanceState);
        QuickWidget.Refresh(this);
        if(savedInstanceState==null)QuickWidget.Open(Intent);
        if(System.OperatingSystem.IsAndroidVersionAtLeast(33))SetRecentsScreenshotEnabled(false);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        QuickWidget.Open(intent);
    }

    bool started;
    protected override void OnStart()
    {
        base.OnStart();
        started=true;
        NativeFeatures.Foreground();
        family?.Foreground(this);
    }

    protected override void OnPause()
    {
        Window?.AddFlags(WindowManagerFlags.Secure);
        base.OnPause();
    }

    protected override void OnResume()
    {
        base.OnResume();
        Window?.ClearFlags(WindowManagerFlags.Secure);
    }

    protected override void OnStop()
    {
        started=false;
        NativeFeatures.Background();
        family?.Hidden(this);
        base.OnStop();
    }

    protected override void OnDestroy()
    {
        pending?.TrySetResult(false);
        capture?.TrySetResult(null);
        family?.Detach(this);
        base.OnDestroy();
    }

    // Bind family invitations to a Wi-Fi address only. The default route can
    // use mobile data when a home router has no upstream internet service.
    internal static IPAddress? WifiAddress()
    {
        if (global::Android.App.Application.Context.GetSystemService(Context.ConnectivityService)
                is not ConnectivityManager manager) return null;
        IPAddress? ReadWifi(Network? network)
        {
            if (network == null) return null;
            var capabilities = manager.GetNetworkCapabilities(network);
            if (capabilities == null || !capabilities.HasTransport(TransportType.Wifi) ||
                    capabilities.HasTransport(TransportType.Vpn)) return null;
            var addresses = manager.GetLinkProperties(network)?.LinkAddresses;
            if (addresses != null)
                foreach (var address in addresses)
                    if (address.Address is Java.Net.Inet4Address v4 &&
                            IPAddress.TryParse(v4.HostAddress, out var ip) && !IPAddress.IsLoopback(ip))
                        return ip;
            return null;
        }

        if (ReadWifi(manager.ActiveNetwork) is { } primary) return primary;
        // A one-shot fallback on explicit host start/recheck avoids a persistent
        // network callback for every member, including on Android 6.
#pragma warning disable CA1422
        foreach (var network in manager.GetAllNetworks())
            if (ReadWifi(network) is { } wifi) return wifi;
#pragma warning restore CA1422
        return null;
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithLumenFonts(CjkFontCollection.Source)
            .ConfigureFonts(fonts => fonts.AddFontCollection(new CjkFontCollection()));
}
