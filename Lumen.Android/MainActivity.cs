using Android.App;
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
    protected override void OnCreate(Android.OS.Bundle? savedInstanceState)
    {
        Alerts.Schedule = ScheduleAsync;
        base.OnCreate(savedInstanceState);
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithLumenFonts(CjkFontCollection.Source)
            .ConfigureFonts(fonts => fonts.AddFontCollection(new CjkFontCollection()));
}
