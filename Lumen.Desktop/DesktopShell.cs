using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Lumen;
using Microsoft.Win32;
using System.Runtime.Versioning;
using static Lumen.L10n;

internal static class DesktopShell
{
    static string Folder=>ProfileDirectory.Open();

    // Different installations can share one local vault. Keep a single writer
    // and let a second launch bring the first window (including its PIN) back.
    internal static FileStream? Acquire(string? path=null)
    {
        path??=Folder;
        Directory.CreateDirectory(path);
        string file=Path.Combine(path,"desktop.lock");
        try { return new FileStream(file,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None); }
        catch(IOException) when(File.Exists(file))
        {
            File.WriteAllText(Path.Combine(path,"desktop.show"),"1");
            return null;
        }
    }

    internal static string? Shortcut(Key key,KeyModifiers modifiers,bool mac)
    {
        if(modifiers!=(mac?KeyModifiers.Meta:KeyModifiers.Control))return null;
        return key switch{Key.N=>"expense",Key.T=>"task",Key.B=>"subs",Key.R=>"receipt",Key.L=>"lock",_=>null};
    }

    public static void Setup(IClassicDesktopStyleApplicationLifetime app,Window window,SecureRoot root)
        =>SetupIn(app,window,root,Folder);

    internal static void SetupIn(IClassicDesktopStyleApplicationLifetime app,Window window,SecureRoot root,string path)
    {
        string trayFlag=Path.Combine(path,"tray.enabled");
        TrayIcon? tray=null;
        bool closing=false;
        void Show(string? command=null)
        {
            if(closing)return;
            if(!window.IsVisible)window.Show();
            if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
            window.Activate();
            if(command=="lock"){root.Lock();return;}
            if(command!=null && (!root.HasEditor || root.Locked))NativeFeatures.QuickAction(command);
        }

        window.AddHandler(InputElement.KeyDownEvent,(_,e)=>
        {
            var command=Shortcut(e.Key,e.KeyModifiers,OperatingSystem.IsMacOS());
            if(root.Locked || command==null || command!="lock" && root.HasEditor)return;
            if(command=="lock" && !root.CanLock)return;
            e.Handled=true;
            Show(command);
        },RoutingStrategies.Tunnel);
        FileSystemWatcher? listener=null;
        try
        {
            listener=new FileSystemWatcher(path,"desktop.show"){NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite};
            FileSystemEventHandler activate=(_,_)=>Dispatcher.UIThread.Post(()=>Show());
            listener.Created+=activate;
            listener.Changed+=activate;
            listener.EnableRaisingEvents=true;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {listener?.Dispose();listener=null;}

        void Translate()
        {
            if(tray==null)return;
            var menu=new NativeMenu();
            void Item(string label,Action action)
            {
                var item=new NativeMenuItem(label);
                item.Click+=(_,_)=>action();
                menu.Items.Add(item);
            }
            Item(Tr("Открыть Люмен"),()=>Show());
            Item(Tr("Расход"),()=>Show("expense"));
            Item(Tr("Задача"),()=>Show("task"));
            Item(Tr("Подписки"),()=>Show("subs"));
            Item(Tr("Заблокировать сейчас"),root.Lock);
            Item(Tr("Выйти из Люмена"),()=>app.Shutdown());
            tray.ToolTipText=Tr("Люмен");
            tray.Menu=menu;
        }
        if(OperatingSystem.IsWindows())
        {
            if(!StoreEdition.Enabled)
            {
                NativeFeatures.GetAutoStart=Startup.Enabled;
                NativeFeatures.SetAutoStart=Startup.Set;
            }
            tray=new TrayIcon{Icon=window.Icon,IsVisible=listener!=null && File.Exists(trayFlag)};
            Translate();
            tray.Clicked+=(_,_)=>Show();
            TrayIcon.SetIcons(Application.Current!,new TrayIcons{tray});
            NativeFeatures.LanguageChanged=Translate;
            if(listener!=null)
            {
                NativeFeatures.GetTray=()=>tray.IsVisible;
                NativeFeatures.SetTray=enabled=>
                {
                    if(enabled)File.WriteAllText(trayFlag,"1");
                    else File.Delete(trayFlag);
                    tray.IsVisible=enabled;
                };
                window.PropertyChanged+=(_,e)=>
                {
                    if(e.Property!=Window.WindowStateProperty || !tray.IsVisible || window.WindowState!=WindowState.Minimized)return;
                    Dispatcher.UIThread.Post(()=>
                    {
                        if(closing||!tray.IsVisible||window.WindowState!=WindowState.Minimized)return;
                        root.Lock();
                        window.Hide();
                    });
                };
            }
        }
        app.Exit+=(_,_)=>
        {
            closing=true;
            listener?.Dispose();
            if(tray!=null){tray.IsVisible=false;tray.Dispose();}
        };
    }

    [SupportedOSPlatform("windows")]
    static class Startup
    {
        const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name="Lumen.Personal";
        static string Command
        {
            get
            {
                string exe=Environment.ProcessPath??throw new InvalidOperationException();
                if(Path.GetFileName(exe).Equals("dotnet.exe",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException();
                return "\""+exe+"\"";
            }
        }
        public static bool Enabled()
        {
            try
            {
                using var key=Registry.CurrentUser.OpenSubKey(Run,false);
                return key?.GetValue(Name) is string command && StringComparer.OrdinalIgnoreCase.Equals(command,Command);
            }
            catch(Exception){return false;}
        }
        public static void Set(bool enabled)
        {
            using var key=Registry.CurrentUser.CreateSubKey(Run,true);
            if(enabled)key.SetValue(Name,Command,RegistryValueKind.String);
            else if(Enabled())key.DeleteValue(Name,false);
        }
    }
}
