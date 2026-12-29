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
AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).WithInterFont().SetupWithoutStarting();
CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("ru-RU");
var path=Path.Combine(Directory.GetCurrentDirectory(),"../native-test-"+Guid.NewGuid().ToString("N"));
var outdir=Path.Combine(Directory.GetCurrentDirectory(),"../native-shots");Directory.CreateDirectory(outdir);
foreach(var w in new[]{1250,390,840,340}){
 var ui=new LumenView(Path.Combine(path,w.ToString()));
 var win=new Window{Width=w,Height=w<600?844:815,Content=ui};win.Show();
 void Draw(string label){
    Dispatcher.UIThread.RunJobs();win.UpdateLayout();
    using var bitmap=win.CaptureRenderedFrame();
    if(bitmap==null)throw new Exception("No image");
    bitmap.Save(Path.Combine(outdir,label+"-"+w+".png"));
 }
 void Run(string method,params object?[] args)=>typeof(LumenView).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(ui,args);
 Draw("home");
 for(int n=1;n<7;n++){Run("Go",n); Draw("screen"+n);}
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
 foreach(var name in new[]{"Тестовая покупка","Перезвонить","Подписка для теста"})if(!db.Entries.Any(e=>e.Name==name))throw new Exception("Missing "+name);
 Console.WriteLine("OK "+w);
 ui.CloseApp();win.Close();
}
