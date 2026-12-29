using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Lumen;
using System.Diagnostics;
using System.Text;

internal class NativeTests : Application
{
    static int exit=1;
    public static void Run()
    {
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        var directory=Directory.CreateTempSubdirectory("Lumen-Windows-");
        try
        {
            Folder=directory.FullName;
            NativeFeatures.Desktop=true;
            NativeFeatures.DeviceKeys=new WindowsKeys();
            var vault=LocalVault.Open(Folder,NativeFeatures.DeviceKeys);
            var ledger=new Ledger(Folder,vault);
            ledger.ClearExamples();
            ledger.Save(new Entry{Kind="tx",Name="Private record",Amount=12.50m});
            var reopened=LocalVault.Open(Folder,new WindowsKeys());
            Check(reopened.DeviceBound&&!File.ReadAllText(Path.Combine(Folder,"ledger.json")).Contains("Private record")&&
                new Ledger(Folder,reopened).Entries.Any(x=>x.Name=="Private record"),"DPAPI and encrypted journal reopen");
            Check(DesktopShell.Shortcut(Key.N,KeyModifiers.Control,false)=="expense"&&
                DesktopShell.Shortcut(Key.L,KeyModifiers.Meta,true)=="lock"&&DesktopShell.Shortcut(Key.R,KeyModifiers.Control,false)=="receipt"&&
                DesktopShell.Shortcut(Key.N,KeyModifiers.None,false)==null,"shortcut modifier and commands");
            using var writer=DesktopShell.Acquire(Folder)??throw new InvalidOperationException();
            AppBuilder.Configure<NativeTests>().UsePlatformDetect().WithLumenFonts().StartWithClassicDesktopLifetime([]);
            if(exit!=0)throw new InvalidOperationException("Native shell smoke test failed");
        }
        finally{directory.Delete(true);}
    }
    static string Folder="";
    static void Check(bool success,string label)
    {
        if(!success)throw new InvalidOperationException(label);
        Console.WriteLine("OK "+label);
    }

    public override void Initialize()=>Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        var life=(IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        var root=new SecureRoot(Folder);
        var window=new Window{Content=root,Width=850,Height=675,Opacity=0,ShowInTaskbar=false,ShowActivated=false,
            Icon=new WindowIcon(AssetLoader.Open(new Uri("avares://Lumen/Assets/icon.png")))};
        life.MainWindow=window;
        DesktopShell.SetupIn(life,window,root,Folder);
        window.Opened+=async (_,_)=>{
            if(started)return;
            started=true;
            async Task Wait(Func<bool> ready)
            {
                var timer=Stopwatch.StartNew();
                while(!ready()&&timer.ElapsedMilliseconds<6500)await Task.Delay(60);
                if(!ready())throw new TimeoutException();
            }
            try
            {
                await Wait(()=>root.IsLoaded);
                Check(!NativeFeatures.GetTray!()&&!File.Exists(Path.Combine(Folder,"updates.enabled")),"new desktop profile has no tray or update requests enabled");
                NativeFeatures.SetTray!(true);
                window.WindowState=WindowState.Minimized;
                await Wait(()=>!window.IsVisible);
                Check(NativeFeatures.GetTray!(),"minimize hides native window in the tray");
                using var another=DesktopShell.Acquire(Folder);
                Check(another==null,"second process cannot open the writer lock");
                await Wait(()=>window.IsVisible&&window.WindowState==WindowState.Normal);
                Check(true,"second launch restores the tray window");
                L10n.Set(Folder,"es");
                NativeFeatures.LanguageChanged!();
                NativeFeatures.SetTray!(false);
                Check(!NativeFeatures.GetTray!()&&!File.Exists(Path.Combine(Folder,"tray.enabled")),"tray disabled and localized");
                exit=0;
            }
            catch(Exception e){Console.Error.WriteLine(e);}
            finally{root.CloseApp();life.Shutdown(exit);}
        };
        base.OnFrameworkInitializationCompleted();
    }
    bool started;
}
