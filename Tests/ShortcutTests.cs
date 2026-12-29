using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lumen;

internal static class ShortcutTests
{
    internal static void Run(string path)
    {
        foreach(var (action,expected) in new[]{
            ("task","Что нужно сделать?"),("expense","Можно оставить пустым"),
            ("receipt","Распознать чек"),("subscription","Название сервиса"),
            ("subs","В месяц")})
        {
            var dir=Path.Combine(path,"launch-"+action);
            Directory.CreateDirectory(dir);
            L10n.Set(dir,"ru");
            NativeFeatures.QuickAction(action);
            var root=new SecureRoot(dir);
            var view=root.View!;
            // Android can report a loaded root before its child has a first
            // size. The quick action must wait for an actual layout pass.
            view.IsVisible=false;
            var window=new Window{Width=390,Height=844,Content=root};
            void Layout()
            {
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
            }
            try
            {
                window.Show();
                Layout();
                if(!root.IsLoaded || view.Bounds.Width!=0 || root.HasEditor)
                    throw new Exception("Editor opened before first layout: "+action);
                if(action=="expense")NativeFeatures.Background();
                view.IsVisible=true;
                Layout();
                if(action=="expense")
                {
                    if(root.HasEditor)throw new Exception("Editor opened while in background");
                    NativeFeatures.Foreground();
                    Layout();
                }
                bool Present() => view.GetVisualDescendants().OfType<Control>()
                    .Where(c=>c.IsEffectivelyVisible).Any(c=>c is TextBox box && box.Watermark==expected ||
                        c is TextBlock block && block.Text==expected);
                if(!Present() || root.HasEditor!=(action!="subs"))
                    throw new Exception("Lost cold launch action: "+action);
                var input=view.GetVisualDescendants().OfType<TextBox>()
                    .FirstOrDefault(t=>t.IsEffectivelyVisible && t.Watermark==expected);
                if(input!=null)input.Text="Draft";
                NativeFeatures.Foreground();
                window.Width=420;
                Layout();
                if(input!=null && (!input.IsEffectivelyVisible || input.Text!="Draft" ||
                    !view.GetVisualDescendants().Contains(input)))
                    throw new Exception("Shortcut replay replaced a draft: "+action);
                Console.WriteLine("OK cold shortcut after first layout "+action);
            }
            finally
            {
                root.CloseApp();
                window.Close();
            }
        }
    }
}
