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
        // A corrupt store must reach the application's existing recovery
        // message, not crash the launcher before Avalonia can show it.
        try
        {
            family = AndroidFamily.Get();
            family.Attach(this);
            Alerts.Schedule = family.ScheduleAsync;
        }
        catch (System.Exception) { family = null; }
        base.OnCreate(savedInstanceState);
    }

    protected override void OnStart()
    {
        base.OnStart();
        family?.Foreground(this);
    }

    protected override void OnStop()
    {
        family?.Hidden(this);
        base.OnStop();
    }

    protected override void OnDestroy()
    {
        pending?.TrySetResult(false);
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
