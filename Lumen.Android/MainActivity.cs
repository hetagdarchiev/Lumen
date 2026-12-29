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
    View? privacyCover;

    protected override void OnCreate(Android.OS.Bundle? savedInstanceState)
    {
        LanSync.AndroidWifiAddress = WifiAddress;
        NativeFeatures.DeviceKeys=PhoneKeys.Instance;
        NativeFeatures.Biometrics=new PhoneBiometrics(this);
        NativeFeatures.Camera=Capture;
        NativeFeatures.ScanQr=ScanQr;
        NativeFeatures.ReadReceipt=OfflineOcr.Read;
        NativeFeatures.PrepareMobile=PrepareMobile;
        base.OnCreate(savedInstanceState);
        InstallPrivacyCover();
        // Avalonia can reuse its existing main view after Android removes this
        // task from Recents. The vault was already opened, so PrepareMobile
        // will not run again. Reattach to the session before OnStart.
        if(family==null && NativeFeatures.Root?.View!=null && FamilyBackground.Current is AndroidFamily existing)
            AttachFamily(existing);
        QuickWidget.Refresh(this);
        if(savedInstanceState==null)QuickWidget.Open(Intent);
        if(System.OperatingSystem.IsAndroidVersionAtLeast(33))SetRecentsScreenshotEnabled(false);
    }

    void PrepareMobile(LocalVault vault)=>AttachFamily(AndroidFamily.Get(vault));

    void AttachFamily(AndroidFamily session)
    {
        family=session;
        session.Attach(this);
        Alerts.Schedule=session.ScheduleAsync;
        if(started)session.Foreground(this);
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

    // Android's live Overview can keep an activity resumed while it is no
    // longer on top. Suppressing task screenshots covers stored thumbnails,
    // but that live surface also needs an opaque native view above Avalonia.
    void InstallPrivacyCover()
    {
        var panel=new global::Android.Widget.FrameLayout(this)
        {
            Visibility=ViewStates.Gone, Clickable=true,
            ImportantForAccessibility=ImportantForAccessibility.NoHideDescendants
        };
        panel.SetBackgroundColor(global::Android.Graphics.Color.Rgb(10,17,28));
        var icon=new global::Android.Widget.ImageView(this);
        icon.SetImageResource(Resource.Mipmap.lumen);
        int size=(int)(64*(Resources?.DisplayMetrics?.Density??1f));
        panel.AddView(icon,new global::Android.Widget.FrameLayout.LayoutParams(size,size,GravityFlags.Center));
        AddContentView(panel,new ViewGroup.LayoutParams(
            ViewGroup.LayoutParams.MatchParent,ViewGroup.LayoutParams.MatchParent));
        privacyCover=panel;
    }

    void CoverPreview(bool hide)
    {
        if(privacyCover!=null)privacyCover.Visibility=hide?ViewStates.Visible:ViewStates.Gone;
        if(hide)Window?.AddFlags(WindowManagerFlags.Secure);
        else Window?.ClearFlags(WindowManagerFlags.Secure);
    }

    public override void OnTopResumedActivityChanged(bool isTopResumedActivity)
    {
        if(!System.OperatingSystem.IsAndroidVersionAtLeast(29))return;
        if(!isTopResumedActivity)CoverPreview(true);
        base.OnTopResumedActivityChanged(isTopResumedActivity);
        if(isTopResumedActivity)CoverPreview(false);
    }

    protected override void OnPause()
    {
        qrScanner?.Cancel();
        CoverPreview(true);
        base.OnPause();
    }

    protected override void OnResume()
    {
        base.OnResume();
        if(!System.OperatingSystem.IsAndroidVersionAtLeast(29))CoverPreview(false);
    }

    protected override void OnStop()
    {
        started=false;
        cameraPermission?.TrySetCanceled();
        cameraPermission=null;
        NativeFeatures.Background();
        family?.Hidden(this);
        base.OnStop();
    }

    protected override void OnDestroy()
    {
        qrScanner?.Cancel();
        cameraPermission?.TrySetCanceled();
        pending?.TrySetResult(false);
        capture?.TrySetResult(null);
        ClearCapture();
        family?.Detach(this);
        // The foreground service can outlive an activity. Do not retain it
        // through delegates, or clear hooks already set by a new instance.
        if(ReferenceEquals(NativeFeatures.PrepareMobile?.Target,this))
        {
            NativeFeatures.PrepareMobile=null;
            NativeFeatures.Camera=null;
            NativeFeatures.ScanQr=null;
            NativeFeatures.Biometrics=null;
        }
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
