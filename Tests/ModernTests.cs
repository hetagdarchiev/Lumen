using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lumen;
using System.Reflection;
using System.Diagnostics;
using System.Globalization;
using static Lumen.L10n;

internal static class ModernTests
{
    internal static void Run(string path,string outdir)
    {
        void Check(bool success,string label)
        {
            if(!success)throw new Exception(label);
            Console.WriteLine("OK "+label);
        }
        var dir=Path.Combine(path,"Modern");
        Directory.CreateDirectory(dir);
        Set(dir,"ru");
        var vault=LocalVault.Open(dir);
        var original=new Ledger(dir,vault);
        original.ClearExamples();
        var profile=original.Profile;
        profile.Payday=12;
        original.Save(profile);
        var root=new SecureRoot(dir);
        var win=new Window{Width=390,Height=844,Content=root};win.Show();
        var view=root.View!;
        void Layout(){Dispatcher.UIThread.RunJobs();win.UpdateLayout();}
        void Call(string method,params object?[] args)
        {
            typeof(LumenView).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(view,args);
            Layout();
        }
        IEnumerable<T> Visible<T>()where T:Control=>root.GetVisualDescendants().OfType<T>().Where(t=>t.IsEffectivelyVisible);
        TextBox Input(string name)=>Visible<TextBox>().Single(b=>b.Name==name);
        void Click(string text)
        {
            var button=Visible<Button>().Last(x=>x.GetVisualDescendants().OfType<TextBlock>().Any(b=>b.Text==Tr(text)));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout();
        }
        void WaitFor(Func<bool> ready)
        {
            var watch=Stopwatch.StartNew();
            while(!ready()&&watch.Elapsed<TimeSpan.FromSeconds(15)){Thread.Sleep(10);Layout();}
            if(!ready())throw new TimeoutException("Timed out during a protected UI operation.");
        }
        void Capture(string name)
        {
            Layout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            Layout();using var bitmap=win.CaptureRenderedFrame()??throw new InvalidOperationException();
            bitmap.Save(Path.Combine(outdir,name+".png"));
        }
        try
        {
            Layout();
            Call("Go",8);
            foreach(var (kind,name,amount) in new[]{("wallet","My card","48600"),("move","","600"),("budget","","15000"),("goal","Hokkaido","120000"),("debt","Sam","5000")})
            {
                Call("PlanEdit",kind,null);
                if(name!="")Input("PlanName").Text=name;
                Input("PlanAmount").Text=amount;
                if(kind is "goal" or "debt")Input("PlanProgress").Text=kind=="goal"?"13200":"2000";
                if(kind=="goal")Input("PlanContribution").Text="600";
                Click("Добавить");
                var db=new Ledger(dir,vault);
                Check(db.Entries.Count(t=>t.Kind==kind)==1,"save "+kind+" through phone UI");
            }
            Call("Edit","repeat",null,null);
            Visible<TextBox>().First().Text="845,20";
            Click("Добавить");
            var log=new Ledger(dir,vault);
            Check(log.Entries.Single(t=>t.Kind=="tx").Amount==845.2m&&log.Entries.Count(e=>e.Kind=="repeat")==1,"regular transaction posted once");
            var mixedCase=new Entry { Kind="budget", Category="тРансПорт", Name="Travel", Amount=123 };
            Call("PlanEdit","budget",mixedCase);
            Check(Visible<ComboBox>().Any(b=>b.SelectedItem?.ToString()=="Транспорт"),"budget editor preserves category regardless of case");
            Call("HideModal");
            mixedCase.Kind="tx";
            Call("Edit","tx",mixedCase,null);
            Check(Visible<ComboBox>().Any(b=>b.SelectedItem?.ToString()=="Транспорт"),"transaction editor preserves category regardless of case");
            Call("HideModal");
            Capture("plan-phone");
            Call("ExplainForecast");Capture("forecast");Call("HideModal");
            Call("SetLayout","502413","3",true);
            Call("Go",0);
            Check(Visible<TextBlock>().Any(t=>t.Text=="До зарплаты")&&!Visible<TextBlock>().Any(t=>t.Text=="Sam"),"dashboard options applied");
            Call("DashboardEditor");Capture("reorder");Call("HideModal");
            Call("Change",(Action<Profile>)(p=>{p.Theme="oled";p.Accent="#090000";}));
            Call("Go",6);Capture("oled-settings");
            Call("Change",(Action<Profile>)(p=>{p.Theme="light";p.Accent="rose";}));
            Call("SetLayout","","5",false);
            Call("Go",8);Capture("plan-light");
            win.Width=1250;Layout();
            Call("Change",(Action<Profile>)(p=>{p.Theme="dark";p.Accent="mint";}));
            foreach(string language in Codes)
            {
                Set(dir,language);Call("Go",8);Capture("plan-"+language);
                Call("Go",6);Call("Security");Capture("security-"+language);Call("HideModal");
            }
            Set(dir,"ru");
            Call("ChangePin",false);
            Input("NewPin").Text=Input("ConfirmPin").Text="525256";
            Click("Сохранить");
            WaitFor(()=>LocalVault.NeedsPin(dir)&&Visible<TextBlock>().Any(t=>t.Text==Tr("Заблокировать сейчас")));
            NativeFeatures.Background();NativeFeatures.QuickAction("expense");Layout();
            Check(root.Locked&&root.View?.IsVisible==false&&Visible<TextBox>().Single().Name=="UnlockCode","locked device hides journal and queues shortcuts");
            Capture("locked");
            NativeFeatures.Foreground();
            Input("UnlockCode").Text="666666";
            Click("Разблокировать");
            WaitFor(()=>Visible<TextBlock>().Any(t=>t.Text==Tr("Неверный код или данные повреждены.")));
            Check(root.Locked,"failed PIN keeps the app locked");
            Input("UnlockCode").Text="525256";
            Click("Разблокировать");
            WaitFor(()=>!root.Locked&&Visible<TextBox>().Any(b=>b.Watermark==Tr("Можно оставить пустым")));
            Check(true,"valid PIN unlocks pending quick expense");
            Call("HideModal");
            using var stream=AssetLoader.Open(new Uri("avares://Lumen/Assets/aurora.webp"));
            var raw=Task.Run(()=>DevicePhotos.ReadAsync(stream)).GetAwaiter().GetResult();
            var smaller=DevicePhotos.Optimize(raw,800,true);
            using var image=new Bitmap(new MemoryStream(smaller));
            Check(Math.Max(image.PixelSize.Width,image.PixelSize.Height)<=800,"wallpaper resized with bounded memory");
            bool rejected=false;
            try{DevicePhotos.Optimize([0,2,9,17],800);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"invalid images rejected");
            string payload="F1 192.168.10.11:51260 TEST-TEST-TEST-TEST-TEST-TEST-TEST";
            var scan=NativeFeatures.ReadCode(DevicePhotos.Optimize(App.QrCode(payload),1600));
            Check(scan==payload,"QR image round-trip without connecting automatically");
            Call("Review",new ReceiptDraft("Store",127.50m,DateTime.Today));
            Check(Visible<TextBox>().Any(b=>b.Text=="Store")&&Visible<TextBox>().Any(b=>b.Text=="127,5")&&
                new Ledger(dir,LocalVault.Open(dir,pin:"525256")).Entries.All(x=>x.Name!="Store"),"review receipt before committing");
            Click("Добавить");
            Check(new Ledger(dir,LocalVault.Open(dir,pin:"525256")).Entries.Single(x=>x.Name=="Store").Amount==127.50m,"edited receipt posts only on confirmation");
            Check(ReleaseCheck.Current==new Version(2,0,1)&&
                ReleaseCheck.Parse("""{"tag_name":"v2.1.0","body":"https://invalid.example"}"""u8.ToArray())>ReleaseCheck.Current,
                "update check only accepts a release version");
            foreach(string tag in new[]{"v1","v5.0.0-beta","https://invalid.example","1.2.3.4","2.1.0 "})
            {
                bool bad=false;
                try{ReleaseCheck.Parse(System.Text.Encoding.UTF8.GetBytes("{\"tag_name\":\""+tag+"\"}"));}
                catch(InvalidDataException){bad=true;}
                Check(bad,"reject malformed release label");
            }

            const string releaseTags="https://github.com/hetagdarchiev/Lumen/releases/tag/";
            Check(ReleaseCheck.ParseLocation(releaseTags+"v2.0.1")==ReleaseCheck.Current,"public latest release header");
            foreach(string? location in new[]{null,"/releases/tag/v2.0.1","http://github.com/hetagdarchiev/Lumen/releases/tag/v2.0.1",
                "https://github.com/other/Lumen/releases/tag/v2.0.1",releaseTags+"v2.0.1#url",releaseTags+"v2.1.0-beta",releaseTags+"v2.0.1/next"})
            {
                bool bad=false;
                try{ReleaseCheck.ParseLocation(location);}
                catch(InvalidDataException){bad=true;}
                Check(bad,"reject unexpected release header");
            }
            var options=typeof(LumenView).GetMethod("ExportOptions",BindingFlags.NonPublic|BindingFlags.Static)!;
            foreach(string ext in new[]{"lumen","json","ics","txt"})
            foreach(bool android in new[]{false,true})
            {
                var file=(Avalonia.Platform.Storage.FilePickerSaveOptions)options.Invoke(null,[ext,new DateTime(2026,1,7),android])!;
                string expected=ext=="txt"?"Lumen-Licenses.txt":"Lumen-2026-01-07."+ext;
                Check(file.SuggestedFileName==expected&&file.DefaultExtension==(android?null:ext)&&
                    file.FileTypeChoices!.Single().Patterns!.Single()=="*."+ext,
                    $"one extension for {ext} on {(android?"Android":"desktop/iOS")}");
            }

            var hub=(FamilyHub)typeof(LumenView).GetField("family",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(view)!;
            var client=(Ledger)typeof(LumenView).GetField("ledger",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(view)!;
            client.Save(new Entry{Kind="tx",Name="First taxi",Category="Transport",Amount=10});
            client.Save(new Entry{Kind="tx",Name="Second taxi",Category="TRANSPORT",Amount=20});
            Call("Go",1);
            var catFilter=Visible<ComboBox>().Single(b=>b.Items.Cast<string>().Any(t=>t.Equals("transport",StringComparison.OrdinalIgnoreCase)));
            var both=catFilter.Items.Cast<string>().Where(t=>t.Equals("transport",StringComparison.OrdinalIgnoreCase)).ToArray();
            Check(both.Length==1,"category picker merges mixed-case options");
            catFilter.SelectedItem=both.Single();
            Layout();
            Check(Visible<TextBlock>().Any(b=>b.Text=="First taxi")&&Visible<TextBlock>().Any(b=>b.Text=="Second taxi"),
                "category filter includes all matching entries");
            Call("Go",5);
            var breakdown=Visible<TextBlock>().Where(b=>string.Equals(b.Text,"Transport",StringComparison.OrdinalIgnoreCase))
                .Select(b=>b.Parent).OfType<Grid>()
                .SelectMany(row=>row.Children.OfType<TextBlock>()).Where(b=>b.Text?.Contains('%')==true).ToArray();
            Check(breakdown.Length==1 && breakdown[0].Text!.StartsWith(Price(30,"₽"),StringComparison.Ordinal),
                "monthly chart groups mixed-case categories together");
            var service=new Entry{Kind="subs",Name="Family Music",Amount=12.99m,Date=DateTime.Today.AddDays(8).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)};
            client.Save(service);
            Call("Go",7);
            Click("Создать семью");
            var board=hub.Board!;
            var guestId=Guid.NewGuid().ToString("N");
            board.Peer(guestId,"Robin",true,false);
            board.Share(service.Id,true);
            var sharedKey=board.PublicKey(service.Id)!;
            board.SetBudget(25000,"RUB");
            Layout();
            Call("Invite");
            Check(Visible<ComboBox>().Single(x=>x.Name=="InviteRights").SelectedIndex==0,"invite starts as view only");
            Call("HideModal");
            Call("SharedInput",board,false);
            Input("SharedLine").Text="Coffee";
            Click("Добавить");
            Check(board.Home!.Lines.Any(x=>x.Name=="Coffee"&&!x.Done),"shopping via family form");
            Call("SharedInput",board,true);
            Input("SharedLine").Text="Groceries";
            Input("SharedAmount").Text="1550,75";
            Click("Добавить");
            Check(board.Home!.Spent(DateTime.Today)==1550.75m&&!client.Export().Contains("Groceries"),"household entry stays out of wallet");
            void ShowBill()=>Call("ShareDetails",board,service,FamilyHub.Organiser,sharedKey,"RUB",(Action)(()=>{}));
            ShowBill();
            board.CheckShopping(board.Home!.Lines.Single(x=>x.Amount==0).Id,true);
            Layout();
            Check(root.HasEditor,"shopping changes keep an unrelated payment sheet open");
            var pick=Visible<ComboBox>().Last();
            pick.SelectedIndex=2;
            Click("Отметить оплату");
            Check(board.Home!.Payments.Single().PaidBy==guestId,"record who paid via the split sheet");
            ShowBill();board.Permission(guestId,true);Layout();
            Check(!root.HasEditor,"permission changes invalidate a stale payment sheet");
            foreach(var language in Codes)
            {
                Set(dir,language);
                win.Width=390;
                Layout();
                Call("Go",7);
                Layout();
                Click("Покупки");
                Check(Visible<TextBlock>().Any(x=>x.Text==Tr("Список покупок")),"localized shopping "+language);
                Click("Бюджет");
                Check(Visible<TextBlock>().Any(x=>x.Text==Tr("Семейный бюджет")),"localized family budget "+language);
                Capture("household-"+language);
                Click("История");
                Check(Visible<TextBlock>().Any(x=>x.Text==Tr("История семьи")),"localized activity "+language);
                Click("Подписки");
                ShowBill();Capture("payment-"+language);Call("HideModal");
                Call("Go",6);
                Call("OnlinePanel");
                Check(Input("RelaySetup").PasswordChar!='\0'&&Input("CloudCode").Text=="","empty masked online setup "+language);
                Capture("internet-"+language);Call("HideModal");
                Call("StartReceipt");Capture("scan-"+language);Call("HideModal");
                Call("VersionsPanel");Capture("version-"+language);Call("HideModal");
            }
            Check(!File.Exists(Path.Combine(dir,"updates.enabled"))&&!File.Exists(Path.Combine(dir,"online.bin")),
                "viewing online settings has no network opt-in side effects");
        }
        finally{root.CloseApp();win.Close();}
        var cold=new SecureRoot(dir);
        Check(cold.Locked&&cold.View==null,"cold launch does not initialize records before unlocking");
        cold.CloseApp();
    }
}
