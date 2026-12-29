using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lumen;

// Reproducible, native screenshots. Only a new temporary test profile and a
// loopback peer are used. No system profiles, files, invitations or camera.
internal static class Showcase
{
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    internal static void Run(string path,string output)
    {
        foreach(string language in new[]{"en","ru"})
            Draw(Path.Combine(path,language),Path.Combine(output,"showcase",language),language);
    }

    static void Draw(string dir,string output,string language)
    {
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(output);
        L10n.Set(dir,language);
        bool english=language=="en";
        string Word(string en,string ru)=>english?en:ru;
        decimal Cost(decimal en,decimal ru)=>english?en:ru;
        var today=DateTime.Today;
        string Date(int offset)=>today.AddDays(offset).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        var vault=LocalVault.Open(dir);
        var seeded=new Ledger(dir,vault);
        var profile=seeded.Profile;
        profile.Currency=Word("USD","RUB");
        profile.Name=Word("Alex","Алексей");
        profile.Payday=today.AddDays(14).Day;
        seeded.Save(profile);
        // Use the historical fixture only for the explicit --showcase run.
        foreach(var item in LegacyExamples.Rows(today))
        {
            if(english)
            {
                if(item.Kind=="tx")item.Amount=decimal.Round(item.Amount/40,2);
                else if(item.Kind=="subs")item.Amount=item.Name switch{
                    "Spotify Premium"=>10.99m,"YouTube Premium"=>13.99m,"iCloud+"=>2.99m,
                    "Figma"=>144m,_=>7.99m
                };
            }
            seeded.Save(item);
        }
        seeded.Save(new Entry(){Kind="wallet",Name=Word("Travel card","Карта для поездок"),Amount=Cost(1280,38000)});
        seeded.Save(new Entry(){Kind="wallet",Name=Word("Cash","Наличные"),Amount=Cost(135,4200)});
        foreach(var (category,amount) in new[]{("Продукты",Cost(320,13500)),("Транспорт",Cost(135,5500)),("Покупки",Cost(750,32000))})
            seeded.Save(new Entry(){Kind="budget",Name=category,Category=category,Amount=amount});
        seeded.Save(new Entry(){Kind="goal",Name=Word("Summer trip","Летнее путешествие"),Amount=Cost(4200,165000),
            Progress=Cost(2890,105000),Plan=Cost(270,9700),Date=Date(152)});
        seeded.Save(new Entry(){Kind="goal",Name=Word("Emergency fund","Подушка безопасности"),Amount=Cost(16000,630000),
            Progress=Cost(10320,389000),Plan=Cost(500,12000),Date=Date(210)});
        seeded.Save(new Entry(){Kind="debt",Name=Word("Bike instalments","Рассрочка за велосипед"),Amount=Cost(450,24000),
            Progress=Cost(300,16000),Date=Date(7)});
        seeded.Save(new Entry(){Kind="repeat",Name=Word("Internet","Интернет"),Category="Жильё",Amount=Cost(39,650),
            Type="out",Date=Date(5)});
        var root=new SecureRoot(dir);
        var win=new Window{Content=root,Width=1250,Height=820};
        var ui=root.View??throw new InvalidOperationException();
        var hub=(FamilyHub)typeof(LumenView).GetField("family",Flags)!.GetValue(ui)!;
        var db=(Ledger)typeof(LumenView).GetField("ledger",Flags)!.GetValue(ui)!;
        void Layout(){Dispatcher.UIThread.RunJobs();win.UpdateLayout();}
        void Call(string method,params object?[] args)
        {
            typeof(LumenView).GetMethod(method,Flags)!.Invoke(ui,args);Layout();
        }
        void Wait(Func<bool> ready)
        {
            var timer=Stopwatch.StartNew();
            while(!ready()&&timer.Elapsed<TimeSpan.FromSeconds(25)){Thread.Sleep(16);Layout();}
            if(!ready())throw new TimeoutException("Loopback family test did not finish in time.");
        }
        void Click(string label)
        {
            var button=ui.GetVisualDescendants().OfType<Button>().Last(x=>x.IsEffectivelyVisible &&
                x.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==L10n.Tr(label)));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout();
        }
        void Snap(string name)
        {
            Layout();AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);Layout();
            foreach(var box in ui.GetVisualDescendants().OfType<TextBox>().Where(x=>x.IsEffectivelyVisible))
                if(!string.IsNullOrEmpty(box.Text)&&box.Text.Length>=64)throw new InvalidOperationException("Unexpected long text");
            using var frame=win.CaptureRenderedFrame()??throw new InvalidOperationException();
            frame.Save(Path.Combine(output,name+".png"));
            Console.WriteLine("OK "+language+" "+name);
        }
        try
        {
            win.Show();Layout();
            foreach(var (index,label) in new[]{(0,"overview"),(8,"plan"),(5,"insights"),(2,"subscriptions"),(4,"calendar")})
            {
                Call("Go",index);Snap(label);
            }
            win.Width=390;win.Height=844;Layout();
            foreach(var (index,label) in new[]{(0,"home"),(2,"bills"),(8,"wallets"),(3,"tasks")})
            {
                Call("Go",index);Snap(label);
            }
            Call("Go",0);Call("ExplainForecast");Snap("payday");Call("HideModal");
            var guestPath=Path.Combine(dir,"guest");
            using var guest=new FamilyHub(guestPath,new Ledger(guestPath,LocalVault.Open(guestPath)),true);
            typeof(FamilyHub).GetField("test",Flags)!.SetValue(hub,true);
            hub.Create();
            var invite=hub.InviteAsync(Word("Jamie","Ника"),true);
            Wait(()=>invite.IsCompleted);
            var member=invite.GetAwaiter().GetResult();
            var join=guest.JoinAsync(member.Link.Code);
            Wait(()=>join.IsCompleted);
            join.GetAwaiter().GetResult();
            var board=hub.Board!;
            Wait(()=>member.Link.Connected&&guest.Board?.Home?.People.Length==2);
            var sub=new Entry{Kind="subs",Name="Spotify Family",Amount=Cost(19.99m,999.99m),Date=Date(9)};
            db.Save(sub);board.Share(sub.Id,true);
            var key=board.PublicKey(sub.Id)!;
            board.MarkPaid(board.Seat,key,sub.Date,member.Id);
            board.SetBudget(Cost(900,48000),profile.Currency);
            board.AddSpending(Word("Farmers market","Рынок"),Cost(68.32m,3520),today);
            board.AddSpending(Word("Electricity","Электричество"),Cost(126,4810),today);
            board.AddSpending(Word("Groceries","Продукты"),Cost(218.95m,9840),today);
            foreach(string item in new[]{Word("Almond milk","Миндальное молоко"),Word("Sourdough bread","Хлеб на закваске"),
                Word("Blueberries","Голубика"),Word("Coffee beans","Кофе в зёрнах")})board.AddShopping(item);
            board.CheckShopping(board.Home!.Lines.Last(x=>x.Amount==0).Id,true);
            Wait(()=>guest.Board?.Home?.Lines.Length==7 && guest.Board.Others.Count==1);
            Layout();Call("Go",7);
            Call("ShareDetails",board,sub,board.Seat,key,profile.Currency,(Action)(()=>{}));Snap("split");Call("HideModal");
            Click("Покупки");Snap("shopping");Click("Бюджет");Snap("budget");
            win.Width=1250;win.Height=820;Layout();
            Call("Go",7);Click("Бюджет");Snap("family");
            if(guest.Board!.Others.Single().Value.Name!=sub.Name)throw new Exception("Unexpected shared subscription.");
        }
        finally{root.CloseApp();win.Close();}
    }
}
