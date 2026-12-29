using static Lumen.L10n;
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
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
        if (requestCode == CameraPermissionRequest)
        {
            cameraPermission?.TrySetResult(grantResults.Length != 0 && grantResults[0] == Permission.Granted);
            cameraPermission = null;
        }
        if (requestCode == 601)
        {
            pending?.TrySetResult(grantResults.Length != 0 && grantResults[0] == Permission.Granted);
            pending = null;
        }
    }

    internal Task<bool> AskForNotifications()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33) ||
            CheckSelfPermission(Manifest.Permission.PostNotifications) == Permission.Granted)
            return Task.FromResult(true);
        if (pending == null)
        {
            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            pending = result;
            try { RequestPermissions(new[] { Manifest.Permission.PostNotifications }, 601); }
            catch { pending = null; throw; }
            return result.Task;
        }
        return pending.Task;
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
        if(Alerts.Private)
            for(int i=0;i<60;i++)nm.Cancel(2800+i);
        var count = store.GetInt("count", 0);
        for (int i=0; i<count; i++) Alarms(ctx).Cancel(AlarmIntent(ctx, i));
        var edit = store.Edit()!;
        edit.Clear();
        if (items.Count == 0 && !ask)
        {
            edit.Apply();
            // The ongoing family service uses a separate notification.
            for (int i=0; i<60; i++) nm.Cancel(2800+i);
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
        // Only alarm timestamps are needed before the user unlocks. Protect
        // optional message previews with a fresh device-wrapped key per batch.
        byte[] key=RandomNumberGenerator.GetBytes(32);
        try
        {
            using var aes=new AesGcm(key,16);
            if(plan.Length>0&&!Alerts.Private)
                edit.PutString("batch",Convert.ToBase64String(PhoneKeys.Instance.Protect(key)));
            for (int i=0; i<plan.Length; i++)
            {
                var (time,title,body) = plan[i];
                edit.PutLong("at"+i,time.Ticks);
                if(Alerts.Private)continue;
                byte[] plain=Encoding.UTF8.GetBytes(title+"\n"+body);
                var box=new byte[28+plain.Length];
                RandomNumberGenerator.Fill(box.AsSpan(0,12));
                aes.Encrypt(box.AsSpan(0,12),plain,box.AsSpan(28),box.AsSpan(12,16),BitConverter.GetBytes(i));
                edit.PutString("preview"+i,Convert.ToBase64String(box));
            }
        }
        finally{CryptographicOperations.ZeroMemory(key);}
        edit.Apply();
        for (int i=0; i<plan.Length; i++) Set(ctx, i, plan[i].At);
        return Alerts.Status(plan.Length);
    }

    static (string Title,string Body) Preview(ISharedPreferences store,int i)
    {
        var fallback=(Tr("Люмен"),Tr("Проверьте подписки"));
        try
        {
            if(store.GetString("batch",null) is not {} batch ||store.GetString("preview"+i,null) is not {} value)
                return fallback;
            var box=Convert.FromBase64String(value);
            if(box.Length is <29 or >8192)return fallback;
            var key=PhoneKeys.Instance.Unprotect(Convert.FromBase64String(batch));
            try
            {
                using var aes=new AesGcm(key,16);
                byte[] result=new byte[box.Length-28];
                aes.Decrypt(box.AsSpan(0,12),box.AsSpan(28),box.AsSpan(12,16),result,BitConverter.GetBytes(i));
                var lines=Encoding.UTF8.GetString(result).Split('\n',2);
                return lines.Length==2?(lines[0],lines[1]):fallback;
            }
            finally{CryptographicOperations.ZeroMemory(key);}
        }
        catch{return fallback;}
    }

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null || intent == null) return;
        try{L10n.Initialize(ProfileDirectory.Open());}
        catch{ }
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
        var (title,body)=Preview(store,i);
        builder.SetSmallIcon(Resource.Drawable.remind)
            .SetContentTitle(title)
            .SetContentText(body)
            .SetVisibility(NotificationVisibility.Private)
            .SetAutoCancel(true)
            .SetContentIntent(tap);
        Notifications(context).Notify(2800+i,builder.Build());
    }
}
