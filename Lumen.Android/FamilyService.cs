using static Lumen.L10n;
using System;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace Lumen.Droid;

[Service(Name="app.lumen.personal.FamilyService", Enabled=true, Exported=false,
    ForegroundServiceType=ForegroundService.TypeConnectedDevice)]
public sealed class FamilyService : Service
{
    const string Channel="lumen-family";
    const string StopAction="app.lumen.personal.STOP_FAMILY";
    const int Id=1742;
    const PendingIntentFlags Flags=PendingIntentFlags.Immutable|PendingIntentFlags.UpdateCurrent;
    AndroidFamily? session;
    string last="";

    static NotificationManager Manager(Context context) =>
        (NotificationManager)context.GetSystemService(NotificationService)!;

    internal static bool CanNotify(Context context)
    {
        if(OperatingSystem.IsAndroidVersionAtLeast(33) &&
            context.CheckSelfPermission(global::Android.Manifest.Permission.PostNotifications)!=Permission.Granted)return false;
        var manager=Manager(context);
        if(OperatingSystem.IsAndroidVersionAtLeast(24) && !manager.AreNotificationsEnabled())return false;
        if(OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            manager.CreateNotificationChannel(new NotificationChannel(Channel,Tr("Семейный обмен"),NotificationImportance.Low));
            if(manager.GetNotificationChannel(Channel)?.Importance==NotificationImportance.None)return false;
        }
        return true;
    }

    // No subscription names, amounts, pairing secrets or member names on the lock screen.
    Notification Notice(string message)
    {
        var open=new Intent(this,typeof(MainActivity)).AddFlags(ActivityFlags.SingleTop|ActivityFlags.ClearTop);
        var stop=new Intent(this,typeof(FamilyService)).SetAction(StopAction);
        using var builder=OperatingSystem.IsAndroidVersionAtLeast(26)?
            new Notification.Builder(this,Channel):new Notification.Builder(this);
        using var action=new Notification.Action.Builder((global::Android.Graphics.Drawables.Icon?)null,
            Tr("Остановить"),PendingIntent.GetService(this,Id,stop,Flags));
        builder.SetSmallIcon(Resource.Drawable.remind)
            .SetVisibility(NotificationVisibility.Private)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true)
            .SetContentTitle(Tr("Обмен подписками по Wi-Fi"))
            .SetContentText(message)
            .SetContentIntent(PendingIntent.GetActivity(this,Id,open,Flags))
            .AddAction(action.Build());
        last=Code+message;
        return builder.Build();
    }

    internal void RefreshNotification()
    {
        string message=Tr(MainActivity.WifiAddress()==null?"Ожидание сети Wi-Fi":"Фоновый обмен включён");
        if(last!=Code+message)Manager(this).Notify(Id,Notice(message));
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        try
        {
            session=AndroidFamily.Get();
            if(intent?.Action==StopAction || !CanNotify(this))return Finish();
            var notification=Notice(Tr("Фоновый обмен включён"));
            if(OperatingSystem.IsAndroidVersionAtLeast(29))
                StartForeground(Id,notification,ForegroundService.TypeConnectedDevice);
            else StartForeground(Id,notification);
            if(!session.Started(this))return Finish();
            return StartCommandResult.Sticky;
        }
        catch {return Finish();}
    }

    StartCommandResult Finish()
    {
        session?.Disable();
        StopSelf();
        return StartCommandResult.NotSticky;
    }

    public override void OnDestroy()
    {
        session?.Stopped(this);
        base.OnDestroy();
    }
}
