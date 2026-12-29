using static Lumen.L10n;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.OS;

namespace Lumen.Droid;

// The service and the activity run in the same process, on the Android main
// looper. No Activity reference is needed to persist incoming family edits.
internal sealed class AndroidFamily : FamilyBackground
{
    internal const string Failed = "Не удалось запустить фоновый обмен. Откройте Люмен и попробуйте ещё раз.";
    const string PermissionRequired = "Разрешите уведомления для фонового обмена.";
    const string Group = "opted_in_family";
    static Context AppContext => global::Android.App.Application.Context;
    static ISharedPreferences Preferences => AppContext.GetSharedPreferences("background", FileCreationMode.Private)!;
    readonly Handler main = new(Looper.MainLooper!);
    readonly string alertsFile;
    MainActivity? activity;
    TaskCompletionSource<bool>? starting;
    FamilyService? service;
    string? lastSnapshot;
    string lastEvent="";

    internal static AndroidFamily Get(LocalVault? vault=null)
    {
        if(Current is AndroidFamily existing)return existing;
        var folder=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),"Lumen");
        Directory.CreateDirectory(folder);
        L10n.Initialize(folder);
        LanSync.AndroidWifiAddress=MainActivity.WifiAddress;
        var session = new AndroidFamily(folder,vault??LocalVault.Open(folder,PhoneKeys.Instance));
        Current=session;
        return session;
    }

    AndroidFamily(string folder,LocalVault vault) : base(folder,vault)
    {
        alertsFile=Path.Combine(folder,"alerts.enabled");
        Hub.Changed+=()=>main.Post(BackgroundUpdate);
    }

    internal void Attach(MainActivity owner) => activity=owner;
    internal void Detach(MainActivity owner)
    {
        if(activity==owner)activity=null;
    }

    internal async void Foreground(MainActivity owner)
    {
        try
        {
            activity=owner;
            lastSnapshot=null;
            SetVisible(true);
            await Hub.ResumeAsync();
            if(!OptedIn())return;
            if(!FamilyService.CanNotify(AppContext)){Stop();return;}
            if(!Enabled && !Pending)await SetEnabledAsync(true);
        }
        catch { Stop(); }
    }

    internal void Hidden(MainActivity owner)
    {
        if(activity!=owner)return;
        SetVisible(false);
        BackgroundUpdate();
    }

    // The preference belongs to this exact family. Leaving and creating a
    // different family never opts another set of devices into background work.
    bool OptedIn() => Hub.Active && !string.IsNullOrEmpty(Hub.GroupId) &&
        Preferences.GetString(Group,null)==Hub.GroupId;

    protected override async Task StartAsync(string group)
    {
        try
        {
            var owner=activity;
            if(owner==null || !await owner.AskForNotifications() || !FamilyService.CanNotify(AppContext))
                throw new InvalidOperationException(PermissionRequired);
            if(!Visible || owner!=activity || !Hub.Active || Hub.GroupId!=group)throw new InvalidOperationException(Failed);
            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            starting=ready;
            Preferences.Edit()!.PutString(Group,group)!.Apply();
            var intent = new Intent(AppContext,typeof(FamilyService));
            if(OperatingSystem.IsAndroidVersionAtLeast(26))AppContext.StartForegroundService(intent);
            else AppContext.StartService(intent);
            if(!await ready.Task.WaitAsync(TimeSpan.FromSeconds(10)))throw new InvalidOperationException(Failed);
        }
        catch(Exception ex)
        {
            Stop();
            throw new InvalidOperationException(ex.Message==PermissionRequired ? PermissionRequired : Failed,ex);
        }
        finally { starting=null; }
    }

    protected override void RequestStop()
    {
        Preferences.Edit()!.Remove(Group)!.Apply();
        starting?.TrySetResult(false);
        service?.StopSelf();
    }

    internal void Disable() => Stop();

    // Android may recreate a sticky service with no activity and a null intent.
    internal bool Started(FamilyService instance)
    {
        if(string.IsNullOrEmpty(Preferences.GetString(Group,null)))return false;
        if(!Hub.Active)
        {
            // ResumeAsync reopens local configuration and schedules the actual
            // socket work on the thread pool. No network I/O on the main looper.
            var task=Hub.ResumeAsync();
            if(!task.IsCompletedSuccessfully)return false;
        }
        if(!OptedIn())
        {
            if(!Visible)Hub.Pause();
            return false;
        }
        service=instance;
        SetRunning(true);
        starting?.TrySetResult(true);
        BackgroundUpdate();
        return true;
    }

    internal void Stopped(FamilyService instance)
    {
        if(service!=instance)return;
        service=null;
        lastSnapshot=null;
        SetRunning(false);
    }

    public override void LanguageChanged()
    {
        service?.RefreshNotification();
        QuickWidget.Refresh(AppContext);
    }

    internal async Task<ScheduleResult> ScheduleAsync(List<Entry> items,bool ask)
    {
        try
        {
            if(ask && (activity==null || !await activity.AskForNotifications()))
                return Tr("Разрешите уведомления для Люмена в настройках Android.");
            return AlertReceiver.Update(AppContext,items,ask);
        }
        catch { return Tr("Не удалось запланировать напоминания. Проверьте настройки Android."); }
    }

    void BackgroundUpdate()
    {
        if(!Enabled || service==null)return;
        try
        {
            service.RefreshNotification();
            if(Hub.Board is {} board&&board.Home?.History.FirstOrDefault() is {} activity&&lastEvent!=activity.Id)
            {
                if(!Visible&&activity.Author!=board.Seat&&DateTimeOffset.UtcNow.ToUnixTimeSeconds()-activity.Time is >=0 and <30)
                    service.NotifyFamilyChange();
                lastEvent=activity.Id;
            }
            if(Visible || !File.Exists(alertsFile))return;
            // Reconnection alone does not require rebuilding all alarms. The
            // ledger keeps its snapshot string until the next persisted edit.
            string snapshot=Ledger.Snapshot();
            if(ReferenceEquals(snapshot,lastSnapshot))return;
            var items=Ledger.Entries.Where(x=>x.Kind=="subs" && x.Active && !x.Id.StartsWith("demo-")).ToList();
            Alerts.Private=Ledger.PrivateNotifications;
            if(AlertReceiver.Update(AppContext,items,false).Success)lastSnapshot=snapshot;
        }
        catch { /* Notification errors do not invalidate a paired device. */ }
    }
}
