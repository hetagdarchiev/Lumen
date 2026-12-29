using Avalonia;
using Avalonia.iOS;
using Foundation;
using UIKit;

namespace Lumen.iOS;

public static class Program
{
    public static void Main(string[] args)
    {
        Alerts.Schedule = PhoneAlerts.ScheduleAsync;
        UIApplication.Main(args, null, typeof(AppDelegate));
    }
}

[Register(nameof(AppDelegate))]
public sealed class AppDelegate : AvaloniaAppDelegate<global::Lumen.App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithLumenFonts();
}
