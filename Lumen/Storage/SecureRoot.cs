using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using static Lumen.L10n;

namespace Lumen;

/// <summary>Implemented by platform key stores. The data key may only be released
/// by an OS-protected operation that verifies the enrolled biometric.</summary>
public interface IBiometricKey
{
    bool Available { get; }
    bool Enrolled { get; }
    Task EnrollAsync(byte[] key);
    Task<byte[]> UnlockAsync();
    void Forget();
}

public static partial class NativeFeatures
{
    public static IDeviceKeys? DeviceKeys { get; set; }
    public static IBiometricKey? Biometrics { get; set; }
    public static Action<LocalVault>? PrepareMobile { get; set; }
    public static Action<IClassicDesktopStyleApplicationLifetime,Window,SecureRoot>? SetupDesktop { get; set; }
    public static SecureRoot? Root { get; internal set; }
    public static void Background() => Root?.Backgrounded();
    public static void Foreground() => Root?.Foregrounded();
    internal static string? QueuedAction;
    public static void QuickAction(string command)
    {
        QueuedAction=command;
        Root?.Drain();
    }
}

public sealed class SecureRoot : Grid
{
    static IBrush BrushFor(string hex) => Brush.Parse(hex);
    readonly string folder;
    readonly Stopwatch idle = Stopwatch.StartNew();
    readonly DispatcherTimer timer = new(){Interval=TimeSpan.FromSeconds(2)};
    readonly Border cover = new(){ Background=BrushFor("#0A121F") };
    bool hidden, busy, closed;
    long retryAfter;
    int failures;
    LocalVault? vault;
    IActivatableLifetime? links;
    public LumenView? View {get;private set;}
    public bool Locked {get;private set;}
    public bool CanLock=>vault?.RequiresPin==true;
    public bool HasEditor=>View?.HasEditor==true;
    public int Timeout {get;private set;}=120;

    public SecureRoot(string folder)
    {
        this.folder=folder;
        Directory.CreateDirectory(folder);
        L10n.Initialize(folder);
        NativeFeatures.Root=this;
        Children.Add(cover);
        if(LocalVault.NeedsPin(folder)) Lock();
        else Open(FamilyBackground.Current?.Ledger.Vault ?? LocalVault.Open(folder, NativeFeatures.DeviceKeys));
        AddHandler(PointerPressedEvent,(_,_)=>Touch(),RoutingStrategies.Tunnel,true);
        AddHandler(PointerWheelChangedEvent,(_,_)=>Touch(),RoutingStrategies.Tunnel,true);
        AddHandler(KeyDownEvent,(_,_)=>Touch(),RoutingStrategies.Tunnel,true);
        timer.Tick+=(_,_)=>CheckIdle();
        AttachedToVisualTree+=(_,_)=>
        {
            timer.Start();
            links=Application.Current?.TryGetFeature<IActivatableLifetime>();
            if(links!=null)links.Activated+=OnLink;
            Dispatcher.UIThread.Post(Drain);
        };
        DetachedFromVisualTree+=(_,_)=>
        {
            timer.Stop();
            if(links!=null)links.Activated-=OnLink;
            links=null;
        };
    }

    void OnLink(object? sender,ActivatedEventArgs args)
    {
        if(args is not ProtocolActivatedEventArgs {Uri:{Scheme:"lumen-personal",Host:"quick"} uri})return;
        string command=uri.AbsolutePath.Trim('/');
        if(command is "home" or "expense" or "receipt" or "task" or "subs")NativeFeatures.QuickAction(command);
    }

    void Touch()
    {
        if(!Locked)
        {
            CheckIdle();
            idle.Restart();
        }
    }

    void CheckIdle()
    {
        if(!Locked && vault?.RequiresPin==true && idle.Elapsed.TotalSeconds>=Timeout)Lock();
    }

    string SettingsFile=>Path.Combine(folder,"auto-lock.bin");
    internal void SetTimeout(int seconds)
    {
        if(vault==null||seconds is <10 or >3600)throw new ArgumentOutOfRangeException(nameof(seconds));
        vault.Write(SettingsFile,BitConverter.GetBytes(seconds));
        Timeout=seconds;
    }

    // A cold shortcut can arrive before the child view has a usable size.
    // Wait for both loading and layout, or for the next unlock/foreground.
    internal void Drain()
    {
        if(NativeFeatures.QueuedAction is not {} command || closed || hidden || Locked ||
            !ReferenceEquals(NativeFeatures.Root,this) || !IsLoaded ||
            View is not { ReadyForShortcut:true } view)return;
        NativeFeatures.QueuedAction=null;
        view.QuickAction(command);
    }

    public void Backgrounded()
    {
        hidden=true;
        View?.SuspendOnline();
        if(vault?.RequiresPin==true)Lock();
    }

    public void Foregrounded()
    {
        hidden=false;
        View?.ResumeOnline();
        CheckIdle();
        Drain();
    }

    void Open(LocalVault unlocked)
    {
        if(closed)return;
        vault=unlocked;
        if(View==null)
        {
            if(File.Exists(SettingsFile))
            {
                try
                {
                    int seconds=BitConverter.ToInt32(unlocked.Read(SettingsFile));
                    if(seconds is >=10 and <=3600)Timeout=seconds;
                }
                catch(Exception e) when(e is IOException or CryptographicException or ArgumentException)
                { Timeout=120; }
            }
            NativeFeatures.PrepareMobile?.Invoke(unlocked);
            View=new LumenView(folder,unlocked,this);
            Children.Insert(0,View);
        }
        failures=0;
        retryAfter=0;
        Locked=false;
        cover.IsVisible=false;
        cover.Child=null;
        View.IsEnabled=true;View.IsVisible=true;
        View.ResumeReview();
        idle.Restart();
        Dispatcher.UIThread.Post(Drain);
    }

    public void Lock()
    {
        if(closed || Locked || vault is {RequiresPin:false})return;
        Locked=true;
        if(View!=null)
        {
            View.Shield();
            View.IsVisible=false;
            View.IsEnabled=false;
        }
        cover.Child=UnlockForm();
        cover.IsVisible=true;
        Dispatcher.UIThread.Post(()=>TopLevel.GetTopLevel(this)?.FocusManager?.ClearFocus());
    }

    Control UnlockForm()
    {
        var stack=new StackPanel{Spacing=15,VerticalAlignment=V.Center,MaxWidth=360,Margin=new(22,28)};
        TextBlock Text(string text,int size,string color="#F1F6FF")=>new()
        {
            Text=text,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,
            FontSize=size,Foreground=BrushFor(color),FontWeight=size>20?FontWeight.Bold:FontWeight.Normal
        };
        var input=new TextBox { Name="UnlockCode",PasswordChar='●',MaxLength=128,Watermark=Tr("PIN или пароль"),
            Height=48,VerticalContentAlignment=V.Center,CornerRadius=new(13),TextAlignment=TextAlignment.Center };
        var status=Text("",14,"#FF9B8C");
        Button Choice(string label,bool primary)=>new()
        {
            Height=48,Content=label,FontWeight=FontWeight.SemiBold,CornerRadius=new(14),
            HorizontalAlignment=H.Stretch,HorizontalContentAlignment=H.Center,VerticalContentAlignment=V.Center,
            BorderThickness=new(0),Background=BrushFor(primary?"#61E5CB":"#1A293D"),
            Foreground=BrushFor(primary?"#0B2630":"#E3EFFC")
        };
        var unlock=Choice(Tr("Разблокировать"),true);
        async Task Unlock(bool biometric)
        {
            if(busy||closed||!Locked)return;
            long seconds=(long)Math.Ceiling((retryAfter-Environment.TickCount64)/1000d);
            if(seconds>0){status.Text=Fmt("Повторите через {0} с",seconds);return;}
            string pin=input.Text??"";
            if(!biometric&&!LocalVault.ValidPin(pin)){status.Text=Tr("Введите PIN или пароль.");return;}
            input.Text="";
            busy=true;
            stack.IsEnabled=false;
            status.Text="";
            try
            {
                LocalVault? current=vault??FamilyBackground.Current?.Ledger.Vault;
                if(biometric && NativeFeatures.Biometrics is {} auth)
                {
                    byte[] data=await auth.UnlockAsync();
                    try
                    {
                        if(current!=null&&!current.Matches(data))throw new CryptographicException();
                        current??=LocalVault.OpenBiometric(folder,NativeFeatures.DeviceKeys,data);
                    }
                    finally { CryptographicOperations.ZeroMemory(data); }
                }
                else
                {
                    var existing=current;
                    current=await Task.Run(()=>
                    {
                        if(existing==null)return LocalVault.Open(folder,NativeFeatures.DeviceKeys,pin);
                        if(!existing.CheckPin(pin))throw new CryptographicException();
                        return existing;
                    });
                }
                if(!hidden && !closed)Open(current);
            }
            catch(OperationCanceledException){status.Text=Tr("Вход отменён");}
            catch(Exception e)
            {
                if(!biometric && e is CryptographicException)
                {
                    failures++;
                    if(failures>=5)retryAfter=Environment.TickCount64+Math.Min(120,5<<Math.Min(failures-5,5))*1000;
                }
                status.Text=biometric?Tr("Биометрия недоступна. Введите PIN или пароль."):
                    e is CryptographicException ? Tr("Неверный код или данные повреждены.") :
                    Tr("Не удалось открыть хранилище Люмена. Данные не перезаписаны.");
            }
            finally {busy=false;stack.IsEnabled=true;}
        }
        unlock.Click+=async (_,_)=>await Unlock(false);
        input.KeyDown+=async (_,e)=>{if(e.Key==Key.Enter){e.Handled=true;await Unlock(false);}};
        stack.Children.Add(new Image{HorizontalAlignment=H.Center,Width=59,Height=59,
            Source=new Bitmap(AssetLoader.Open(new Uri("avares://Lumen/Assets/mark.png")))});
        stack.Children.Add(Text(Tr("Люмен"),30));
        stack.Children.Add(Text(Tr("Введите PIN или пароль."),15,"#AEBDCF"));
        stack.Children.Add(input);stack.Children.Add(unlock);
        try
        {
            if(NativeFeatures.Biometrics is {Available:true,Enrolled:true})
            {
                var bio=Choice(Tr("Войти по биометрии"),false);
                bio.Click+=async (_,_)=>await Unlock(true);
                stack.Children.Add(bio);
            }
        }
        catch { /* PIN remains available if the system store is busy. */ }
        stack.Children.Add(status);
        return new ScrollViewer{Content=stack,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            HorizontalContentAlignment=H.Stretch,VerticalContentAlignment=V.Center};
    }

    public void CloseApp()
    {
        if(closed)return;
        closed=true;
        if(ReferenceEquals(NativeFeatures.Root,this))
        {
            NativeFeatures.Root=null;
            NativeFeatures.QueuedAction=null;
        }
        timer.Stop();
        View?.CloseApp();
    }
}

public sealed partial class LumenView
{
    internal bool ReadyForShortcut=>!closed && IsLoaded && IsEffectivelyVisible &&
        layout>=0 && frame.Content!=null && Bounds.Width>0 && Bounds.Height>0;
    internal bool HasEditor=>shade.IsVisible;
    internal void Shield()
    {
        HideModal();
        toast.IsVisible=false;
    }

    internal void QuickAction(string command)
    {
        if(closed || hostRoot?.Locked==true)return;
        HideModal();
        switch(command)
        {
            case "expense": Edit("tx");break;
            case "task": Edit("tasks");break;
            case "subscription": Edit("subs");break;
            case "lock": if(ledger.Vault?.RequiresPin==true)hostRoot?.Lock();break;
            case "subs": Go(2);break;
            case "receipt": StartReceipt();break;
            case "home": Go(0);break;
        }
    }
}
