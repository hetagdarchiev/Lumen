global using Avalonia;
global using Avalonia.Controls;
global using Avalonia.Controls.Primitives;
global using Avalonia.Layout;
global using Avalonia.Media;
global using Avalonia.Media.Imaging;
global using Avalonia.Platform;
global using Avalonia.Threading;
global using System.Globalization;
global using H = Avalonia.Layout.HorizontalAlignment;
global using V = Avalonia.Layout.VerticalAlignment;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Styling;
using Avalonia.Input;
using Avalonia.Automation;
using static Lumen.L10n;

namespace Lumen;

public sealed class App : Application
{
    public static Func<string,byte[]> QrCode {get;} = text =>
        QRCoder.PngByteQRCodeHelper.GetQRCode(text,QRCoder.QRCodeGenerator.ECCLevel.M,7);
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant=ThemeVariant.Dark;
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if(ApplicationLifetime is not (IClassicDesktopStyleApplicationLifetime or ISingleViewApplicationLifetime)){base.OnFrameworkInitializationCompleted();return;}
        Control OpenJournal()
        {
            try { return new SecureRoot(ProfileDirectory.Open()); }
            catch(Exception e)
            {
                return new TextBlock {Text=Tr("Не удалось открыть хранилище Люмена. Данные не перезаписаны.")+"\n"+Tr(e.Message),TextWrapping=TextWrapping.Wrap,Margin=new(28)};
            }
        }
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var win=new Window{
                Title=Tr("Люмен"),Width=1250,Height=820,MinWidth=355,MinHeight=470,
                WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Brush.Parse("#0B111C"),
                Icon=new WindowIcon(AssetLoader.Open(new Uri("avares://Lumen/Assets/icon.png")))
            };
            var screen=win.Screens.Primary;
            if(screen!=null){
                win.Width=Math.Min(win.Width,screen.WorkingArea.Width/screen.Scaling*.95);
                win.Height=Math.Min(win.Height,screen.WorkingArea.Height/screen.Scaling*.94);
            }
            desktop.MainWindow=win;
            void Start()
            {
                win.Content=OpenJournal();
                win.Title=Tr("Люмен");
                if(win.Content is SecureRoot secure)
                {
                    NativeFeatures.SetupDesktop?.Invoke(desktop,win,secure);
                    desktop.Exit+=(_,_)=>secure.CloseApp();
                }
            }
            if(StoreEdition.Enabled && !StoreEdition.Accepted())
                win.Content=StoreEdition.Consent(Start,()=>win.Close());
            else Start();
        }
        else if(ApplicationLifetime is ISingleViewApplicationLifetime single) single.MainView=OpenJournal();
        base.OnFrameworkInitializationCompleted();
    }
}

public sealed partial class LumenView : UserControl
{
    readonly Ledger ledger;
    readonly LanSync sync;
    readonly Grid stage = new();
    readonly ContentControl frame=new(){HorizontalContentAlignment=H.Stretch,VerticalContentAlignment=V.Stretch};
    readonly Border shade=new(){Background=Brush.Parse("#A8030912"),IsVisible=false,Padding=new(12)};
    readonly Border toast=new(){IsVisible=false,HorizontalAlignment=H.Center,VerticalAlignment=V.Bottom,CornerRadius=new(15),Margin=new(14,12,14,92),Padding=new(16,12),IsHitTestVisible=false};
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(45)};
    readonly string dataFolder;
    static string[] Titles=>[Tr("Обзор"),Tr("Операции"),Tr("Подписки"),Tr("Задачи"),Tr("Календарь"),Tr("Аналитика"),Tr("Настройки"),Tr("Семья"),Tr("План")];
    static readonly string[] NavIcons=["LayoutGrid","ArrowRightLeft","Layers","SquareCheckBig","CalendarDays","ChartSpline","Settings","Users","Wallet"];
    static string[] Week=>[Tr("Пн"),Tr("Вт"),Tr("Ср"),Tr("Чт"),Tr("Пт"),Tr("Сб"),Tr("Вс")];
    static string[] Months=>[Tr("Янв"),Tr("Фев"),Tr("Мар"),Tr("Апр"),Tr("Май"),Tr("Июн"),Tr("Июл"),Tr("Авг"),Tr("Сен"),Tr("Окт"),Tr("Ноя"),Tr("Дек")];
    static string[] Marks=>["₽","$","€","₸","Br","₴","₾",Tr("сум"),"£","¥","CN¥","MX$","₹","₺","R$","CA$","A$"];
    static readonly string[] Units=["RUB","USD","EUR","KZT","BYN","UAH","GEL","UZS","GBP","JPY","CNY","MXN","INR","TRY","BRL","CAD","AUD"];
    static readonly Bitmap Mark=new(AssetLoader.Open(new Uri("avares://Lumen/Assets/mark.png")));
    static readonly Bitmap Photo=new(AssetLoader.Open(new Uri("avares://Lumen/Assets/aurora.webp")));
    static readonly Dictionary<string,Geometry> Shapes=new();
    static DateTime Today=>DateTime.Today;
    static string Iso(DateTime day)=>day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    static string DateText(DateTime day)=>day==Today?Tr("Сегодня"):day==Today.AddDays(1)?Tr("Завтра"):day==Today.AddDays(-1)?Tr("Вчера"):DisplayDate(day,day.Year!=Today.Year);
    static string MonthText(DateTime day)=>MonthTitle(day);
    static DateTime Date(Entry item)=>DateTime.ParseExact(item.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture);
    static int Until(Entry item)=>(Date(item)-Today).Days;
    static string ActionText(Entry item)=>item.Action switch {"cancel"=>Tr("Отменить"),"renew"=>Tr("Продлить"),_=>Tr("Решить, продлевать ли")};
    static string Unit(Entry e)=>e.Period switch {"year"=>Tr("за год"),"week"=>Tr("за неделю"),"quarter"=>Tr("за квартал"),_=>Tr("за месяц")};
    Profile prefs=new();
    List<Entry> all=[];
    List<Entry> tx=[];
    List<Entry> monthTx=[];
    List<Entry> subs=[];
    List<Entry> tasks=[];
    List<Entry> due=[];
    DateTime month=new(Today.Year,Today.Month,1), date=Today, day=Today, lastDay=Today;
    int page,layout=-1,filter,range,limit=60;
    bool mobile=>layout==0;
    bool slim=>layout<2;
    bool showAll;
    string query="",category="";
    string ink=>dark?"#F2F6FB":"#192835";
    string muted=>dark?"#A1B0C5":"#586C81";
    string green=>dark?"#60E7BE":"#068165";
    string coral=>dark?"#FF9384":"#C45043";
    string smallBg=>"\u0023"+(dark?"21":"18")+accent[1..];
    string currency=>Marks[Math.Max(0,Array.IndexOf(Units,prefs.Currency))];
    string Money(decimal v)=>prefs.Privacy?"•••••":Price(v,currency);
    string ShortMoney(decimal v)=>prefs.Privacy?"•••••":Code is "zh" or "ja" ?
        v>=100000000?(v/100000000).ToString("0.#",Locale)+(Code=="ja"?"億":"亿"):v>=10000?(v/10000).ToString("0.#",Locale)+"万":v.ToString("0.##",Locale)
        :v>=1000000000?(v/1000000000).ToString("0.#",Locale)+Tr(" млрд"):v>=1000000?(v/1000000).ToString("0.#",Locale)+Tr(" млн"):v>=1000?(v/1000).ToString("0.#",Locale)+Tr(" тыс."):v.ToString("0.##",Locale);
    internal readonly SecureRoot? hostRoot;
    public LumenView(string folder, LocalVault? vault=null, SecureRoot? host=null)
    {
        hostRoot=host;
        Directory.CreateDirectory(folder);
        dataFolder=folder;
        L10n.Initialize(folder);
        alertConfig=Path.Combine(folder,"alerts.enabled");
        alertsEnabled=File.Exists(alertConfig);
        var background=FamilyBackground.Current;
        ledger=background?.Ledger??new Ledger(folder,vault);
        // Activation and reminder callbacks can run before the first layout.
        // Prime the same immutable snapshot the first Refresh will reuse.
        RefreshLists();
        cloud=new CloudSync(folder,ledger);
        cloud.Changed+=changed=>Dispatcher.UIThread.Post(()=>
        {
            if(closed)return;
            if(changed||page==6)Refresh();
            if(changed)NotifyDue();
            if(cloudLabel!=null)cloudLabel.Text=Tr(cloud.Status);
        });
        LoadAppearance();
        family=background?.Hub??new FamilyHub(folder,ledger);
        if(background!=null)background.Changed+=BackgroundChanged;
        family.Changed+=FamilyChanged;
        family.Error+=message=>Dispatcher.UIThread.Post(()=>{if(!closed)Alert(Tr(message),5600);});
        sync=new LanSync(folder,ledger.Snapshot,async json=>{
            if(ledger.Merge(json))await Dispatcher.UIThread.InvokeAsync(()=>{ Refresh(); NotifyDue(); });
        }){Vault=ledger.Vault};
        sync.Changed+=()=>Dispatcher.UIThread.Post(()=>{
            if(closed)return;
            if(pairStatus!=null && shade.IsVisible){
                pairStatus.Text=LocalStatus(sync.Status);
                if(pairCode!=sync.Code || pairMode!=sync.Mode && sync.Mode=="off")Pairing();
            }
            if(page==6)Refresh();
        });
        Content=stage;
        stage.Children.Add(frame);stage.Children.Add(shade);stage.Children.Add(toast);
        void QueueReadyCheck()
        {
            if(hostRoot!=null && NativeFeatures.QueuedAction!=null)
                Dispatcher.UIThread.Post(hostRoot.Drain,DispatcherPriority.Loaded);
        }
        Loaded+=(_,_)=>QueueReadyCheck();
        SizeChanged+=(_,e)=>{
            if(e.NewSize.Width<=0 || e.NewSize.Height<=0)return;
            int n=e.NewSize.Width<760?0:e.NewSize.Width<1050?1:2;
            if(layout!=n){layout=n;Refresh();}
            if(shade.Child is Border box)box.MaxHeight=Math.Max(230,e.NewSize.Height-40);
            QueueReadyCheck();
        };
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape&&shade.IsVisible){HideModal();e.Handled=true;}};
        AttachedToVisualTree+=(_,_)=>{
            if(TopLevel.GetTopLevel(this) is {} top){
                if(platform==null&&top.PlatformSettings is {} settings){
                    platform=settings;
                    platform.ColorValuesChanged+=ThemeChanged;
                    if(prefs?.Theme=="auto")Refresh();
                }
                if(top.InsetsManager is {} im){
                    if(OperatingSystem.IsAndroid()) im.DisplayEdgeToEdgePreference=false;
                    if(OperatingSystem.IsIOS()){
                        Padding=im.SafeAreaPadding;
                        im.SafeAreaChanged+=(_,a)=>Padding=a.SafeAreaPadding;
                    }
                }
                top.BackRequested+=(_,args)=>{
                    if(hostRoot?.Locked==true)return;
                    if(shade.IsVisible){HideModal();args.Handled=true;}
                    else if(page!=0){Go(page==7?2:0);args.Handled=true;}
                };
            }
            if(!started){
                started=true; timer.Start(); Begin();
                CheckIfDue();
                activation = Application.Current?.TryGetFeature<IActivatableLifetime>();
                if(activation!=null)activation.Activated+=OnActivated;
            }
        };
        timer.Tick+=(_,_)=>{
            CheckIfDue();
            if(lastDay!=Today){
                try { ledger.PostDue(Today); } catch(Exception e){ Alert(e.Message); }
                if(day==lastDay)day=Today;
                if(date==lastDay)date=Today;
                if(month==new DateTime(lastDay.Year,lastDay.Month,1))month=new(Today.Year,Today.Month,1);
                lastDay=Today;Refresh();
            }
            NotifyDue();
        };
    }
    IActivatableLifetime? activation;
    bool started,closed;
    void OnActivated(object? sender, ActivatedEventArgs args){
        if(closed)return;
        if(FamilyBackground.Current?.Visible==false)return;
        sync.Wake();family.Wake();cloud.Wake();
        try { if(ledger.PostDue(Today))Refresh(); } catch(Exception e){ Alert(e.Message); }
        if(alertsEnabled && !changingAlerts){
            lastSchedule="";
            ScheduleIfNeeded();
        }
    }
    async void Begin()
    {
        try
        {
            cloud.Resume();
            await Task.WhenAll(sync.ResumeAsync(),family.ResumeAsync());
            NotifyDue();
            if(ledger.AutoPostDeferred)
                Alert(Tr("Регулярные операции отложены. Проверьте размер журнала и свободное место."),7500);
        }
        catch(Exception ex){Alert(ex.Message);}
    }
    internal void SuspendOnline()=>cloud.Pause();
    internal void ResumeOnline(){cloud.Resume();cloud.Wake();}
    void BackgroundChanged()
    {
        // A family service must not keep personal PC sync active in the background.
        if(FamilyBackground.Current?.Visible==false){timer.Stop();sync.Pause();return;}
        if(started)timer.Start();
        _=sync.ResumeAsync();
        FamilyChanged();
    }
    public void CloseApp(){
        closed=true;
        updateLifetime.Cancel();updateLifetime.Dispose();
        if(activation!=null)activation.Activated-=OnActivated;
        if(platform!=null)platform.ColorValuesChanged-=ThemeChanged;
        wallpaper?.Dispose();
        timer.Stop();sync.Dispose();cloud.Dispose();
        family.Changed-=FamilyChanged;
        if(FamilyBackground.Current is {} background)background.Changed-=BackgroundChanged;
        else family.Dispose();
    }
    string lastAlert="";
    void NotifyDue(){
        var real=due.Where(s=>!s.Id.StartsWith("demo-")).ToList();
        var key=Iso(Today)+string.Join(",",real.Select(s=>s.Id+s.Date+s.Action));
        if(real.Count>0&&key!=lastAlert)Alert(real.Count==1?ActionText(real[0])+" · "+real[0].Name:Tr("Подписки требуют внимания · ")+real.Count,6500);
        lastAlert=key;
    }
    static IBrush B(string hex)=>Brush.Parse(hex);
    TextBlock T(string s,double size=15,string? color=null,int weight=450,bool wrap=false)=>new(){
        Text=s,FontSize=size,FontWeight=weight>=700?FontWeight.Bold:weight>=570?FontWeight.SemiBold:weight>=490?FontWeight.Medium:FontWeight.Normal,Foreground=B(color??ink),VerticalAlignment=V.Center,
        TextTrimming=wrap?TextTrimming.None:TextTrimming.CharacterEllipsis,TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap
    };
    static TControl Center<TControl>(TControl el) where TControl:Control {el.HorizontalAlignment=H.Center;el.VerticalAlignment=V.Center;return el;}
    static StackPanel Stack(Orientation o,double gap,params Control[] c){
        var v=new StackPanel{Spacing=gap,Orientation=o,VerticalAlignment=o==Orientation.Horizontal?V.Center:V.Stretch};
        foreach(var x in c)v.Children.Add(x);return v;
    }
    static StackPanel Col(double gap,params Control[] c)=>Stack(Orientation.Vertical,gap,c);
    static StackPanel Row(double gap,params Control[] c)=>Stack(Orientation.Horizontal,gap,c);
    static Grid GridOf(string sizes,bool vertical,params Control[] children){
        var g=new Grid();
        if(vertical)g.RowDefinitions=new RowDefinitions(sizes);else g.ColumnDefinitions=new ColumnDefinitions(sizes);
        for(int i=0;i<children.Length;i++){
            if(vertical)Grid.SetRow(children[i],i);else Grid.SetColumn(children[i],i);
            g.Children.Add(children[i]);
        }
        return g;
    }
    static Grid Across(string columns,params Control[] children)=>GridOf(columns,false,children);
    static Grid Down(string rows,params Control[] children)=>GridOf(rows,true,children);
    static Grid Equal(double gap,params Control[] children){
        var g=Across(string.Join(",",children.Select(_=>"*")),children);
        for(int i=0;i<children.Length;i++)children[i].Margin=new(i>0?gap/2:0,0,i+1<children.Length?gap/2:0,0);
        return g;
    }
    static Border Box(Control c,string bg,double radius=15,double pad=0,string? border=null)=>new(){
        Child=c,Background=B(bg),CornerRadius=new(radius),Padding=new(pad),BorderThickness=new(border==null?0:1),BorderBrush=border==null?null:B(border)
    };
    static Border Gap()=>new(){IsHitTestVisible=false};
    Control Glyph(string name,string? color=null,double size=20)
    {
        if(!Shapes.TryGetValue(name,out var shape)){
            try{shape=StreamGeometry.Parse(Icons.Paths[name]);}
            catch{shape=StreamGeometry.Parse("M5 12L19 12 M12 5L12 19");}
            Shapes[name]=shape;
        }
        var p=new Avalonia.Controls.Shapes.Path{Width=24,Height=24,Data=shape,Stroke=B(color??ink),StrokeThickness=1.85,StrokeLineCap=PenLineCap.Round};
        return new Viewbox{Child=p,Height=size,Width=size,VerticalAlignment=V.Center};
    }
    Button Tap(Control content,Action click,string? bg=null,double height=42,double padding=10,double radius=12,string label="")
    {
        var b=new Button{Content=content,Background=bg==null?Brushes.Transparent:B(bg),Foreground=B(ink),Height=height>0?height:double.NaN,
            HorizontalAlignment=H.Stretch,VerticalContentAlignment=V.Center,HorizontalContentAlignment=H.Stretch,
            CornerRadius=new(radius),BorderThickness=new(0),Padding=new(padding,0),MinWidth=0,MinHeight=0};
        if(label.Length>0){AutomationProperties.SetName(b,label);if(!mobile)ToolTip.SetTip(b,label);}
        b.Click+=(_,_)=>
        {
            try{click();}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {Alert(Tr("Не удалось записать изменения. Проверьте доступ к файлам и свободное место."));}
            catch(Exception ex){Alert(ex.Message);}
        };
        return b;
    }
    Button IconBtn(string name,Action f,string label,string? bg=null,string? color=null,double size=40){
        var b=Tap(Center(Glyph(name,color??muted,Math.Min(21,size*.57))),f,bg,size,0,size/2,label);
        b.Width=size;return b;
    }
    Button Primary(string text,Action f,string icon="Plus")=>Tap(Center(Row(7,Glyph(icon,contrast,19),T(text,15,contrast,650))),f,accent,44,16,14);
    Button Soft(string text,Action f)
    {
        var label=Center(T(text,14,ink,550,true));
        label.TextAlignment=TextAlignment.Center;
        var button=Tap(label,f,field,0,13,12);
        button.MinHeight=40;
        button.Padding=new(13,6);
        return button;
    }
    Button Link(string text,Action f)=>Tap(Center(T(text,14,accent,570)),f,null,32,5);
    Control Heading(string title,Control? right=null)=>Across("*,Auto",T(title,mobile?18:20,ink,670,true),right??Gap());
    Border Rule()=>new(){Height=1,Background=B(line)};
    ScrollViewer Scroll(Control child)=>new(){Content=child,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalContentAlignment=H.Stretch};
    int toastNo;
    async void Alert(string msg,int ms=3200){
        int n=++toastNo;toast.Background=B("#24364D");toast.Child=T(Tr(msg),14,"#FFFFFF",520,true);toast.IsVisible=true;
        await Task.Delay(ms);if(n==toastNo)toast.IsVisible=false;
    }
    void HideModal(){editingShared=null;openPayment=null;openInvitation=null;pairStatus=null;cloudLabel=null;shade.IsVisible=false;shade.Child=null;}
    void Modal(string title,Control body){
        editingShared=null;openPayment=null;openInvitation=null;
        if(title!=Tr("Синхронизация"))pairStatus=null;
        if(title!=Tr("Через интернет"))cloudLabel=null;
        var box=Card(Down("Auto,14,*",Heading(title,IconBtn("X",HideModal,Tr("Закрыть"),field,size:34)),Gap(),Scroll(body)),20);
        box.Background=B(card);
        box.MaxWidth=490;box.MaxHeight=Math.Max(230,Bounds.Height-40);box.VerticalAlignment=mobile?V.Bottom:V.Center;
        box.HorizontalAlignment=H.Stretch;shade.Child=box;shade.IsVisible=true;
    }
    void Ask(string title,string text,string yes,Action f){
        var backButton=Soft(Tr("Назад"),HideModal);
        var confirm=Primary(yes,()=>{f();HideModal();Refresh();},"Check");
        Modal(title,Col(18,T(text,15,muted,450,true),Bounds.Width<420?Col(8,confirm,backButton):Equal(10,backButton,confirm)));
    }
}
