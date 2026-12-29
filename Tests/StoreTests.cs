using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lumen;
using System.Reflection;

internal static class StoreTests
{
    internal static void Run(string path,string outdir)
    {
        static void Check(bool success,string label)
        {
            if(!success)throw new Exception(label);
            Console.WriteLine("OK Store "+label);
        }
        var previous=StoreEdition.LocalState;
        var desktop=NativeFeatures.Desktop;
        var language=L10n.Code;
        try
        {
            NativeFeatures.Desktop=true;
            foreach(string code in L10n.Codes)
            {
                StoreEdition.LocalState=Path.Combine(path,"StoreTest",code);
                string dir=ProfileDirectory.Open();
                L10n.Set(dir,code);
                Check(dir==Path.Combine(StoreEdition.LocalState,"Lumen") && !StoreEdition.Accepted(),"isolated LocalState "+code);
                string journal=Path.Combine(dir,"ledger.json");
                bool accepted=false,declined=false;
                var win=new Window{Width=840,Height=760};
                SecureRoot? root=null;
                void Layout(){Dispatcher.UIThread.RunJobs();win.UpdateLayout();}
                void Click(string name)
                {
                    var button=win.GetVisualDescendants().OfType<Button>().Single(b=>b.Name==name);
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Layout();
                }
                try
                {
                    win.Content=StoreEdition.Consent(()=>accepted=true,()=>declined=true);
                    win.Show();Layout();
                    Check(!File.Exists(journal)&&!File.Exists(Path.Combine(dir,"vault.key"))&&
                        StoreEdition.Policy.AbsoluteUri.EndsWith(code=="ru"?"PRIVACY.ru.md":"PRIVACY.md"),
                        "privacy available before creating a journal "+code);
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                    using(var frame=win.CaptureRenderedFrame()??throw new InvalidOperationException())
                        frame.Save(Path.Combine(outdir,"consent-"+code+".png"));
                    Click("DeclineFinance");
                    Check(declined&&!accepted&&!StoreEdition.Accepted()&&!File.Exists(journal),"decline "+code);
                    win.Content=StoreEdition.Consent(()=>accepted=true,()=>throw new Exception("Unexpected decline"));Layout();
                    Click("AcceptFinance");
                    Check(accepted&&StoreEdition.Accepted(),"explicit opt-in "+code);
                    root=new SecureRoot(dir);
                    win.Content=root;Layout();
                    var view=root.View!;
                    typeof(LumenView).GetMethod("VersionsPanel",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(view,null);
                    Layout();
                    var labels=view.GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text).ToArray();
                    Check(labels.Any(s=>s?.Contains("Microsoft Store")==true)&&
                        !labels.Contains(L10n.Tr("Проверить обновления"))&&!labels.Contains(L10n.Tr("Проверять раз в сутки"))&&
                        !labels.Contains(L10n.Tr("Запускать при входе в Windows"))&&labels.Contains(L10n.Tr("Отозвать согласие и выйти")),
                        "Store controls and updates "+code);
                    StoreEdition.Withdraw();
                    Check(!StoreEdition.Accepted()&&File.Exists(journal),"withdrawal keeps saved journal "+code);
                    File.WriteAllText(Path.Combine(dir,"finance-consent.txt"),"unrecognized");
                    Check(!StoreEdition.Accepted(),"invalid consent cannot unlock journal "+code);
                }
                finally{root?.CloseApp();win.Close();}
            }
        }
        finally
        {
            StoreEdition.LocalState=previous;
            NativeFeatures.Desktop=desktop;
            L10n.Set(Directory.CreateDirectory(Path.Combine(path,"store-restore")).FullName,language);
        }
    }
}
