using System;
using System.IO;
using System.Linq;
using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Content.PM;
using Android.Graphics.Drawables;
using Android.Widget;
using static Lumen.L10n;

namespace Lumen.Droid;

[BroadcastReceiver(Name="app.lumen.personal.QuickWidget",Enabled=true,Exported=false,Label="@string/lumen_name")]
[IntentFilter(new[]{"android.appwidget.action.APPWIDGET_UPDATE"})]
[MetaData("android.appwidget.provider",Resource="@xml/lumen_widget_info")]
public sealed class QuickWidget : AppWidgetProvider
{
    const string Prefix="app.lumen.personal.quick.";
    static (string Command,string Label,int Id)[] Actions()=>
    [
        ("expense",Tr("Расход"),Resource.Id.widgetSpend),
        ("receipt",Tr("Чек"),Resource.Id.widgetReceipt),
        ("task",Tr("Задача"),Resource.Id.widgetTodo),
        ("subs",Tr("Подписки"),Resource.Id.widgetSubs)
    ];

    static Intent Launch(Context context,string action)=>new Intent(context,typeof(MainActivity))
        .SetAction(Prefix+action).AddFlags(ActivityFlags.SingleTop|ActivityFlags.ClearTop);

    internal static void Open(Intent? request)
    {
        if(request?.Action is not {} action||!action.StartsWith(Prefix,StringComparison.Ordinal))return;
        var command=action[Prefix.Length..];
        if(command is "expense" or "receipt" or "task" or "subs" or "home")NativeFeatures.QuickAction(command);
        request.SetAction(Intent.ActionMain);
    }

    static RemoteViews Layout(Context context)
    {
        var views=new RemoteViews(context.PackageName!,Resource.Layout.lumen_widget);
        void Set(string command,string label,int id)
        {
            var flags=PendingIntentFlags.Immutable|PendingIntentFlags.UpdateCurrent;
            views.SetTextViewText(id,label);
            views.SetOnClickPendingIntent(id,PendingIntent.GetActivity(context,id,Launch(context,command),flags));
        }
        // Never place private amounts, pending tasks or subscription names in launcher caches.
        Set("home",Tr("Люмен"),Resource.Id.widgetTitle);
        foreach(var entry in Actions())Set(entry.Command,(entry.Command is "task" or "expense"?"+  ":"")+entry.Label,entry.Id);
        return views;
    }

    internal static void Refresh(Context context)
    {
        try
        {
            var manager=AppWidgetManager.GetInstance(context)!;
            var ids=manager.GetAppWidgetIds(new ComponentName(context.PackageName!,"app.lumen.personal.QuickWidget"));
            if(ids?.Length>0)manager.UpdateAppWidget(ids,Layout(context));
            if(OperatingSystem.IsAndroidVersionAtLeast(25)&&context.GetSystemService(Context.ShortcutService) is ShortcutManager shortcuts)
            {
                if(shortcuts.IsRateLimitingActive)return;
                var items=new System.Collections.Generic.List<ShortcutInfo>();
                foreach(var entry in Actions().Take(shortcuts.MaxShortcutCountPerActivity))
                {
                    using var builder=new ShortcutInfo.Builder(context,entry.Command);
                    builder.SetShortLabel(entry.Label);
                    builder.SetIntent(Launch(context,entry.Command));
                    builder.SetIcon(Icon.CreateWithResource(context,Resource.Mipmap.lumen));
                    items.Add(builder.Build()!);
                }
                shortcuts.SetDynamicShortcuts(items);
            }
        }
        catch(Exception){ /* Launchers may not implement shortcuts or may be temporarily locked. */ }
    }

    public override void OnUpdate(Context? context,AppWidgetManager? manager,int[]? ids)
    {
        if(context==null||manager==null||ids==null)return;
        try
        {
            L10n.Initialize(Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),"Lumen"));
            manager.UpdateAppWidget(ids,Layout(context));
        }
        catch{ }
    }
}
