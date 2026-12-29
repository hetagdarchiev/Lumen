using static Lumen.L10n;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace Lumen.Droid;

public sealed partial class MainActivity
{
    TaskCompletionSource<bool>? pending;

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == 601)
        {
            pending?.TrySetResult(grantResults.Length != 0 && grantResults[0] == Permission.Granted);
            pending = null;
        }
    }

    async Task<ScheduleResult> ScheduleAsync(List<Entry> items, bool ask)
    {
        try
        {
            if (ask && OperatingSystem.IsAndroidVersionAtLeast(33) &&
                CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted)
            {
                if (pending == null)
                {
                    pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    RequestPermissions(new[] { Manifest.Permission.PostNotifications }, 601);
                }
                await pending.Task;
            }
            return AlertReceiver.Update(this, items, ask);
        }
        catch { return Tr("Не удалось запланировать напоминания. Проверьте настройки Android."); }
    }
}

[BroadcastReceiver(Enabled=true, Exported=false)]
[IntentFilter(new[] { Intent.ActionBootCompleted, Intent.ActionTimezoneChanged, Intent.ActionTimeChanged })]
public sealed class AlertReceiver : BroadcastReceiver
{
    const string Channel = "lumen-subscriptions";
    const string Alarm = "app.lumen.personal.SUBSCRIPTION_DUE";
    const PendingIntentFlags Flags = PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent;

    static ISharedPreferences Store(Context ctx) => ctx.GetSharedPreferences("alerts", FileCreationMode.Private)!;
    static NotificationManager Notifications(Context ctx) => (NotificationManager)ctx.GetSystemService(Context.NotificationService)!;
    static AlarmManager Alarms(Context ctx) => (AlarmManager)ctx.GetSystemService(Context.AlarmService)!;

    static PendingIntent AlarmIntent(Context ctx, int i) =>
        PendingIntent.GetBroadcast(ctx, i, new Intent(ctx, typeof(AlertReceiver)).SetAction(Alarm).PutExtra("n",i), Flags)!;

    static void Set(Context ctx, int i, DateTime time)
    {
        if (time > DateTime.Now)
            Alarms(ctx).SetAndAllowWhileIdle(AlarmType.RtcWakeup, new DateTimeOffset(time).ToUnixTimeMilliseconds(), AlarmIntent(ctx, i));
    }

    internal static ScheduleResult Update(Context ctx, List<Entry> items, bool ask)
    {
        var store = Store(ctx);
        var nm = Notifications(ctx);
        var count = store.GetInt("count", 0);
        for (int i=0; i<count; i++) Alarms(ctx).Cancel(AlarmIntent(ctx, i));
        var edit = store.Edit()!;
        edit.Clear();
        if (items.Count == 0 && !ask)
        {
            edit.Apply();
            nm.CancelAll();
            return new ScheduleResult(true,Tr("Напоминания отключены."));
        }
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            nm.CreateNotificationChannel(new NotificationChannel(Channel,Tr("Подписки"), NotificationImportance.Default));
        if ((OperatingSystem.IsAndroidVersionAtLeast(24) && !nm.AreNotificationsEnabled()) ||
            (OperatingSystem.IsAndroidVersionAtLeast(26) && nm.GetNotificationChannel(Channel)?.Importance == NotificationImportance.None))
        {
            edit.Apply();
            return Tr("Разрешите уведомления для Люмена в настройках Android.");
        }
        var plan = Alerts.Plan(items);
        edit.PutInt("count",plan.Length);
        for (int i=0; i<plan.Length; i++)
        {
            var (time,title,body) = plan[i];
            edit.PutLong("at"+i,time.Ticks);
            edit.PutString("title"+i,title);
            edit.PutString("body"+i,body);
        }
        edit.Apply();
        for (int i=0; i<plan.Length; i++) Set(ctx, i, plan[i].At);
        return Alerts.Status(plan.Length);
    }

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null || intent == null) return;
        var store = Store(context);
        var count = store.GetInt("count",0);
        if (intent.Action != Alarm)
        {
            for (int j=0; j<count; j++) Set(context,j,new DateTime(store.GetLong("at"+j,0)));
            return;
        }
        int i = intent.GetIntExtra("n",-1);
        if (i < 0 || i >= count || store.GetLong("at"+i,0) > DateTime.Now.Ticks) return;
        if (OperatingSystem.IsAndroidVersionAtLeast(33) &&
            context.CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted) return;
        var open = new Intent(context,typeof(MainActivity)).AddFlags(ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        var tap = PendingIntent.GetActivity(context, 0, open, Flags);
        using var builder = OperatingSystem.IsAndroidVersionAtLeast(26)
            ? new Notification.Builder(context,Channel) : new Notification.Builder(context);
        builder.SetSmallIcon(Resource.Drawable.remind)
            .SetContentTitle(store.GetString("title"+i, Tr("Подписки")))
            .SetContentText(store.GetString("body"+i, Tr("Проверьте подписки")))
            .SetVisibility(NotificationVisibility.Private)
            .SetAutoCancel(true)
            .SetContentIntent(tap);
        Notifications(context).Notify(2800+i,builder.Build());
    }
}
