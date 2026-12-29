using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lumen;
using static Lumen.L10n;

// Desktop headless tests normally lack a camera. Enable the phone layout
// without asking for permission or opening the camera on the test machine.
internal static class MobileLayoutTests
{
    internal static void Run(string path)
    {
        var camera=NativeFeatures.Camera;
        NativeFeatures.Camera=()=>throw new InvalidOperationException("Unexpected camera request");
        try
        {
            foreach(var language in Codes)
            foreach(int width in new[]{320,340,390,430,540})
            {
                string folder=Path.Combine(path,"mobile-layout",language,width.ToString());
                Directory.CreateDirectory(folder);
                Set(folder,language);
                var view=new LumenView(folder);
                var window=new Window{Width=width,Height=820,Content=view};
                window.Show();
                void Call(string method,params object?[] values)
                    =>typeof(LumenView).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(view,values);
                void Layout()
                {
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    window.UpdateLayout();
                }
                void Label(string key)
                {
                    var text=Tr(key);
                    var labels=view.GetVisualDescendants().OfType<TextBlock>()
                        .Where(t=>t.IsEffectivelyVisible && t.Text==text).ToArray();
                    if(labels.Length==0 || labels.Any(t=>t.Bounds.Width<=0 || t.Bounds.Height<=0 ||
                        t.TextLayout.TextLines.Any(line=>line.HasCollapsed||line.HasOverflowed) ||
                        t.TextLayout.Height>t.Bounds.Height+1))
                        throw new Exception($"Missing or clipped '{text}' at {width} ({language})");
                }
                void CheckQr()
                {
                    Layout();
                    Label("Сканировать QR");
                    Label("QR из файла");
                }
                try
                {
                    Layout();
                    foreach(int page in new[]{1,2,3})
                    {
                        Call("Go",page);
                        Layout();
                        Label("Пока нет записей");
                        Label("+ Добавить");
                    }
                    Call("Go",7);
                    CheckQr();
                    Call("Go",6);
                    foreach(var method in new[]{"Pairing","OnlinePanel"})
                    {
                        Call(method);
                        CheckQr();
                        Call("HideModal");
                    }
                    Call("ReceiptText");
                    Layout();
                    Label("Ввести текст чека");
                    Call("HideModal");
                    Call("VersionsPanel");
                    Layout();
                    Label("Сохранить лицензии компонентов");
                    Call("HideModal");
                    Call("Edit","subs",null,null);
                    Layout();
                    Label("Решить позже");
                    Console.WriteLine($"OK phone controls {language} at {width}");
                }
                finally
                {
                    view.CloseApp();
                    window.Close();
                }
            }
        }
        finally {NativeFeatures.Camera=camera;}
    }
}
