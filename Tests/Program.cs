using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Avalonia.Threading;
using Lumen;
using System.Reflection;
using System.Globalization;
using Avalonia.Themes.Fluent;
using Avalonia.Interactivity;
AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).WithLumenFonts().SetupWithoutStarting();
CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("ru-RU");
// Both mobile and desktop builds use the PNG renderer from the shared project.
using(var png = new MemoryStream(App.QrCode("F1 192.168.1.11:40001 "+string.Join("-",Enumerable.Repeat("TEST",7)))))
using(var bitmap = new Avalonia.Media.Imaging.Bitmap(png)){
   if(bitmap.PixelSize.Width!=bitmap.PixelSize.Height || bitmap.PixelSize.Width<200)
      throw new Exception("Invalid family invitation QR");
}
var path=Path.Combine(Path.GetTempPath(),"native-test-"+Guid.NewGuid().ToString("N"));
var outdir=Environment.GetEnvironmentVariable("LUMEN_PREVIEWS")??Path.Combine(path,"screens");Directory.CreateDirectory(outdir);
if(args.Contains("--stress")){StressTests.Run(Path.Combine(path,"stress"));return;}
if(args.Contains("--showcase")){Showcase.Run(path,outdir);return;}
if(args.Contains("--store-screens")){StoreScreens.Run(path,outdir);return;}
if(args.Contains("--phone")){MobileLayoutTests.Run(path);return;}
if(args.Contains("--shortcuts")){ShortcutTests.Run(path);return;}
if(args.Contains("--modern")){ModernTests.Run(path,outdir);return;}
if(args.Contains("--qr")){QrJoinTests.Run(path,outdir);return;}
if(args.Contains("--store")){StoreTests.Run(path,outdir);return;}
foreach(var w in new[]{1250,390,840,340}){
 var folder=Path.Combine(path,w.ToString());
 Directory.CreateDirectory(folder);
 L10n.Set(folder,"ru");
 var ui=new LumenView(folder);
 var win=new Window{Width=w,Height=w<600?844:815,Content=ui};win.Show();
 void Draw(string label){
    Dispatcher.UIThread.RunJobs();win.UpdateLayout();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
    using var bitmap=win.CaptureRenderedFrame();
    if(bitmap==null)throw new Exception("No image");
    bitmap.Save(Path.Combine(outdir,label+"-"+w+".png"));
 }
 void Run(string method,params object?[] args)=>typeof(LumenView).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(ui,args);
 Draw("home");
 var fresh = new Ledger(folder);
 if(fresh.Profile.Demo || fresh.Entries.Count != 0 ||
    ui.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text is "Демо-данные" or "Убрать примеры"))
    throw new Exception("New profile contains sample data or controls");
 for(int n=1;n<9;n++){Run("Go",n); Draw("screen"+n);}
 Run("Pairing"); Draw("pair");
 Run("Go",0);
 foreach(string k in new[]{"subs","tx","tasks"}){
   Run("Edit",k,null,null); Draw(k);
   var overlay=ui.GetVisualDescendants().OfType<TextBox>().Where(i=>i.IsEffectivelyVisible).ToArray();
   if(k=="subs"){overlay[0].Text="Подписка для теста";overlay[1].Text="149,99";}
   else if(k=="tx"){overlay[0].Text="123,45";overlay.Single(i=>i.Watermark=="Можно оставить пустым").Text="Тестовая покупка";}
   else overlay[0].Text="Перезвонить";
   var button=ui.GetVisualDescendants().OfType<Button>().Last(x=>x.GetVisualDescendants().OfType<TextBlock>().Any(b=>b.Text=="Добавить"));
   button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Draw("saved-"+k);
 }
 var db=new Ledger(Path.Combine(path,w.ToString()));
 if(db.Entries.Count != 3)throw new Exception("Expected exactly three user-created rows");
 foreach(var name in new[]{"Тестовая покупка","Перезвонить","Подписка для теста"})if(!db.Entries.Any(e=>e.Name==name))throw new Exception("Missing "+name);
 string before=db.Snapshot();
 if(w==390){
    Alerts.Schedule=(_,_)=>Task.FromResult(Alerts.Status(1));
    Run("ChangeAlerts");
    if(!File.Exists(Path.Combine(folder,"alerts.enabled")))throw new Exception("Notification enable failed");
    Alerts.Schedule=(_,_)=>Task.FromResult(new ScheduleResult(false,"Denied"));
    Run("ChangeAlerts");
    if(!File.Exists(Path.Combine(folder,"alerts.enabled")))throw new Exception("Failed cancellation hid active reminders");
    Run("OnActivated",null,null);
    if(File.Exists(Path.Combine(folder,"alerts.enabled")))throw new Exception("Revoked permission was ignored");
    Alerts.Schedule=null;
    Dispatcher.UIThread.RunJobs();
 }
 if(w is 390 or 340 or 1250){
   int index=0;
   foreach(string lang in L10n.Codes){
     Run("Go",6);
     Dispatcher.UIThread.RunJobs();win.UpdateLayout();
     var picker=ui.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="AppLanguage");
     picker.SelectedIndex=index++;
     Draw(lang+"-settings");
     if(L10n.Code!=lang||File.ReadAllText(Path.Combine(folder,"language.txt"))!=lang)
        throw new Exception("Language selection "+lang);
     var amountParser=typeof(LumenView).GetMethod("TryAmount",BindingFlags.Static|BindingFlags.NonPublic)!;
     var localizedValue=lang switch{"ru"=>"1\u202F234,56","es"=>"1.234,56",_=>"1,234.56"};
     object?[] values=[localizedValue,null];
     if(!(bool)amountParser.Invoke(null,values)!||(decimal)values[1]!!=1234.56m)throw new Exception("Amount parsing "+lang);
     string money=lang switch{"ru"=>"-7,50 ₽","es"=>"-7,50 €","ja"=>"-¥7.50","zh"=>"-CN¥7.50",_=>"-$7.50"};
     string symbol=lang switch{"ru"=>"₽","es"=>"€","ja"=>"¥","zh"=>"CN¥",_=>"$"};
     if(L10n.Price(-7.5m,symbol)!=money||!L10n.Price(49m,"USD",true).EndsWith("49 USD"))
        throw new Exception("Locale currency layout "+lang);
     var localized=Alerts.Plan([new Entry{Kind="subs",Name="Personal",Active=true,Action="renew",Date=DateTime.Today.AddDays(10).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)}]);
     if(localized.Length!=2||localized[0].Title!=L10n.Tr("Продлить подписку")||!localized[0].Body.Contains("Personal"))throw new Exception("Notification locale "+lang);
     if(L10n.LocalStatus("Подключено устройств: 2")!=L10n.Fmt("Подключено устройств: {0}",2))throw new Exception("Pairing status");
     for(int n=0;n<9;n++){
         Run("Go",n); Draw(lang+"-"+n);
         var texts=ui.GetVisualDescendants().OfType<TextBlock>().Where(t=>t.IsEffectivelyVisible).Select(t=>t.Text??"").ToList();
         if(lang!="ru"){
           var leftovers=texts.Where(v=>v.Any(c=>c>='А'&&c<='я')&&v is not ("П" or "Перезвонить" or "Тестовая покупка" or "Подписка для теста" or "Русский")).Distinct().ToList();
           if(leftovers.Count>0)throw new Exception("Untranslated UI "+lang+" "+n+": "+string.Join(" | ",leftovers.Take(8)));
         }
     }
     Run("Pairing"); Draw(lang+"-pairing");
     Run("Go",0);
     foreach(var kind in new[]{"subs","tx","tasks","repeat"}){
         Run("Edit",kind,null,null); Draw(lang+"-"+kind); Run("HideModal");
     }
     Run("Go",7);
     var hub=(FamilyHub)typeof(LumenView).GetField("family",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(ui)!;
     Dispatcher.UIThread.RunJobs();win.UpdateLayout();
     var create=ui.GetVisualDescendants().OfType<Button>().Single(b=>b.IsEffectivelyVisible &&
         b.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==L10n.Tr("Создать семью")));
     create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     Draw(lang+"-organiser");
     if(!hub.Host || !hub.Active || hub.Members.Count!=0 || !ui.GetVisualDescendants().OfType<Button>().Any(
         b=>b.IsEffectivelyVisible && b.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==L10n.Tr("Пригласить участника"))))
         throw new Exception("Family setup "+lang+" "+w);
     var subscription=db.Entries.Single(e=>e.Name=="Подписка для теста");
     if(hub.Board!.IsShared(subscription.Id))throw new Exception("Opt in must be explicit");
     Run("SelectShares"); Draw(lang+"-select");
     var consent=ui.GetVisualDescendants().OfType<CheckBox>().Last(c=>c.IsEffectivelyVisible);
     consent.IsChecked=true;Run("HideModal");Draw(lang+"-shared");
     if(!hub.Board.IsShared(subscription.Id))throw new Exception("Share toggle");
     Run("Invite");Draw(lang+"-invite");Run("HideModal");
     hub.Leave();hub.Create();
     if(hub.Board!.IsShared(subscription.Id))throw new Exception("New family inherited sharing");
     hub.Leave();Run("Go",0);
     if(lang!="ru"){
       var renamed=db.Entries.First(e=>e.Name=="Тестовая покупка");
       Run("Edit","tx",renamed,null); Draw(lang+"-preserve");
       if(!ui.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Text=="Тестовая покупка"))
           throw new Exception("Customized name was translated by mistake");
       Run("HideModal");
     }
     if(new Ledger(folder).Snapshot()!=before)throw new Exception("Translations changed the ledger");
     L10n.Initialize(folder);
     if(L10n.Code!=lang)throw new Exception("Restart in "+lang);
     Console.WriteLine("OK lang "+lang+" at "+w);
   }
 }
 Console.WriteLine("OK "+w);
 ui.CloseApp();win.Close();
}

// Keep these isolated from the editor tests and real device state. Creating an
// empty family does not start a listener. No invitation or network link is made.
foreach (string language in L10n.Codes)
foreach (bool supported in new[] { false, true })
{
    var folder = Path.Combine(path, $"background-{language}-{supported}");
    Directory.CreateDirectory(folder);
    L10n.Set(folder, language);
    var service = supported ? new PreviewBackground(folder) : null;
    FamilyBackground.Current = service;
    service?.SetVisible(true);
    var ui = new LumenView(folder);
    var win = new Window { Width = 390, Height = 844, Content = ui };
    void Layout() { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }
    IEnumerable<T> Visible<T>() where T : Control =>
        ui.GetVisualDescendants().OfType<T>().Where(item => item.IsEffectivelyVisible);
    Button? Toggle() => Visible<Button>().SingleOrDefault(b => b.Name == "FamilyBackgroundToggle");
    TextBlock? Status() => Visible<TextBlock>().SingleOrDefault(t => t.Name == "FamilyBackgroundStatus");
    bool HasText(Button button, string key) =>
        button.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == L10n.Tr(key));
    void Click(Button button)
    {
        if (!button.IsEnabled) throw new Exception("Inactive test button");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Layout();
    }
    void Expect(bool enabled)
    {
        string title = enabled ? "Фоновый обмен включён" : "Фоновый обмен выключен";
        string action = enabled ? "Остановить" : "Включить";
        if (FamilyBackground.Pending || FamilyBackground.Enabled != enabled ||
            Status()?.Text != L10n.Tr(title) || Toggle() is not { IsEnabled: true } button ||
            !HasText(button, action) || (language != "ru" && (L10n.Tr(title) == title || L10n.Tr(action) == action)))
            throw new Exception($"Incorrect family background state ({language}, enabled={enabled})");
    }
    try
    {
        win.Show();
        typeof(LumenView).GetMethod("Go", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(ui, [7]);
        Layout();
        if (Toggle() != null || Status() != null) throw new Exception("Background controls before joining a family");
        Click(Visible<Button>().Single(b => HasText(b, "Создать семью")));
        if (service == null)
        {
            if (Toggle() != null || Status() != null || !Visible<Button>().Any(b => HasText(b, "Пригласить участника")))
                throw new Exception("Unsupported platform must hide the family background card");
            continue;
        }
        Expect(false);
        if (service.Starts != 0 || !service.Hub.Active || service.Hub.Members.Count != 0)
            throw new Exception("Family creation must not start a service or create an invitation");
        var permission = new TaskCompletionSource();
        service.Permission = permission.Task;
        Click(Toggle()!);
        if (!FamilyBackground.Pending || FamilyBackground.Enabled || Toggle()?.IsEnabled != false ||
            Status()?.Text != L10n.Tr("Меняем режим обмена…"))
            throw new Exception("Missing in-progress state for notification permission");
        permission.SetResult();
        Layout();
        Expect(true);
        using (var image = win.CaptureRenderedFrame() ?? throw new Exception("No family background image"))
            image.Save(Path.Combine(outdir, $"family-bg-{language}-390.png"));
        Click(Toggle()!);
        Expect(false);
        if (service.Starts != 1 || service.Stops != 1 || !service.Hub.Active)
            throw new Exception("Stopping the service must keep the family connected");
        Click(Toggle()!);
        Expect(true);
        service.Hub.Leave();
        Layout();
        if (FamilyBackground.Enabled || FamilyBackground.Pending || service.Stops != 2 || Toggle() != null)
            throw new Exception("Leaving the family must stop background sync");
        Click(Visible<Button>().Single(b => HasText(b, "Создать семью")));
        Expect(false);
        Console.WriteLine($"OK family background controls {language} at 390");
    }
    finally
    {
        ui.CloseApp();
        win.Close();
        service?.Hub.Dispose();
        FamilyBackground.Current = null;
    }
}

ModernTests.Run(path,outdir);
QrJoinTests.Run(path,outdir);
MobileLayoutTests.Run(path);
ShortcutTests.Run(path);
StoreTests.Run(path,outdir);

sealed class PreviewBackground(string folder) : FamilyBackground(folder)
{
    public Task Permission { get; set; } = Task.CompletedTask;
    public int Starts { get; private set; }
    public int Stops { get; private set; }
    protected override async Task StartAsync(string group)
    {
        if (group.Length == 0 || group != Hub.GroupId) throw new Exception("Wrong family");
        Starts++;
        await Permission;
        SetRunning(true);
    }
    protected override void RequestStop() => Stops++;
    public override void LanguageChanged() { }
}
