using System.Globalization;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Lumen;

// Explicit --store-screens run only. Capture real desktop views with a new,
// fictional journal per locale, without opening the installed app's profile.
internal static class StoreScreens
{
    internal static void Run(string path,string outdir)
    {
        var previous=StoreEdition.LocalState;
        var desktop=NativeFeatures.Desktop;
        var previousLanguage=L10n.Code;
        var culture=CultureInfo.CurrentCulture;
        var uiCulture=CultureInfo.CurrentUICulture;
        var defaultCulture=CultureInfo.DefaultThreadCurrentCulture;
        var defaultUi=CultureInfo.DefaultThreadCurrentUICulture;
        var scratch=Directory.CreateDirectory(Path.Combine(path,"store-"+Guid.NewGuid().ToString("N"))).FullName;
        var today=DateTime.Today;
        try
        {
            NativeFeatures.Desktop=true;
            foreach(string locale in new[]{"en-US","ru-RU","es-ES","ja-JP","zh-CN"})
            {
                if(today!=DateTime.Today)throw new InvalidOperationException("The business date changed. Repeat the capture.");
                StoreEdition.LocalState=Path.Combine(scratch,locale);
                var dir=ProfileDirectory.Open();
                L10n.Set(dir,locale[..2]);
                Seed(dir,today);
                Capture(dir,Path.Combine(outdir,"store",locale),locale);
            }
        }
        finally
        {
            StoreEdition.LocalState=previous;
            NativeFeatures.Desktop=desktop;
            L10n.Set(scratch,previousLanguage);
            CultureInfo.DefaultThreadCurrentCulture=defaultCulture;
            CultureInfo.DefaultThreadCurrentUICulture=defaultUi;
            CultureInfo.CurrentCulture=culture;
            CultureInfo.CurrentUICulture=uiCulture;
        }
    }

    static void Seed(string dir,DateTime today)
    {
        string Label(string en,string ru,string es,string ja,string zh)=>L10n.Code switch
            {"en"=>en,"ru"=>ru,"es"=>es,"ja"=>ja,"zh"=>zh,_=>throw new NotSupportedException()};
        // Local sample amounts, not exchange rates. Whole yen for the Japanese UI.
        var (unit,factor)=L10n.Code switch
        {
            "ru"=>("RUB",40m),"es"=>("EUR",0.75m),"zh"=>("CNY",4m),
            "ja"=>("JPY",100m),_=>("USD",1m)
        };
        decimal Value(decimal amount)=>decimal.Round(amount*factor,unit=="JPY"?0:2);
        static string Iso(DateTime day)=>day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        string Date(int days)=>Iso(today.AddDays(days));
        var db=new Ledger(dir,LocalVault.Open(dir));
        var profile=db.Profile;
        profile.Currency=unit;
        profile.Name=Label("Alex","Саша","Álex","アキ","小林");
        profile.Payday=today.AddDays(14).Day;
        db.Save(profile);
        int sequence=0;
        void Add(Entry entry)
        {
            entry.Id="store-"+(++sequence).ToString("D3",CultureInfo.InvariantCulture);
            db.Save(entry);
        }

        // Real monthly totals in the chart, with no future-dated transactions.
        int[] income=[2850,3510,3130,3840,3460,3980,3660,4210,3840,4350,4050,4540];
        int[] expenses=[1950,2470,2090,2860,2250,2820,2380,3170,2570,3380,3020,2740];
        for(int i=0;i<income.Length;i++)
        {
            var month=new DateTime(today.Year,today.Month,1).AddMonths(i-11);
            int last=i==11?today.Day:DateTime.DaysInMonth(month.Year,month.Month);
            void Transaction(int day,string category,int amount,bool incoming=false,string? name=null)
            {
                Add(new Entry{Date=Iso(month.AddDays(Math.Min(last,day)-1)),Name=name??category,
                    Type=incoming?"in":"out",Category=category,Amount=Value(amount)});
            }
            int salary=2500+i*85;
            int rent=960+i*12;
            int food=305+i*9;
            int fares=85+i*4;
            int cafes=72+i*6;
            int books=44+i*4;
            Transaction(1,"Зарплата",salary,true);
            Transaction(2,"Жильё",rent,false,Label("Rent","Аренда","Alquiler","家賃","房租"));
            Transaction(5,"Транспорт",fares);
            Transaction(8,"Продукты",food-65);
            Transaction(12,"Покупки",expenses[i]-rent-food-fares-cafes-books);
            Transaction(15,"Фриланс",income[i]-salary,true);
            Transaction(19,"Образование",books,false,Label("Books","Книги","Libros","書籍","图书"));
            Transaction(Math.Max(1,last-1),"Кафе и рестораны",cafes);
            Transaction(last,"Продукты",65,false,Label("Farmers market","Рынок","Mercado local","朝市","菜市场"));
        }
        void Sub(string title,decimal fee,int days,string action,string period="month",bool active=true)=>
            Add(new Entry{Kind="subs",Name=title,Amount=Value(fee),Date=Date(days),Period=period,Action=action,Active=active});
        Sub(Label("Music library","Музыка","Música","音楽配信","音乐会员"),10,1,"renew");
        Sub(Label("Cloud storage","Облачный диск","Almacenamiento en la nube","クラウドストレージ","云存储"),4,3,"decide");
        Sub(Label("Film club","Киноклуб","Cineclub","映画クラブ","电影俱乐部"),12,6,"cancel");
        Sub(Label("Language lessons","Языковые курсы","Clases de idiomas","語学講座","语言课程"),96,10,"renew","quarter");
        Sub(Label("Travel magazine","Журнал о путешествиях","Revista de viajes","旅行雑誌","旅行杂志"),72,16,"renew","year");
        Sub(Label("Gym","Спортзал","Gimnasio","スポーツジム","健身房"),30,20,"decide","month",false);

        void TaskRow(string title,int days,string time,string priority="normal",bool done=false)=>
            Add(new Entry{Kind="tasks",Name=title,Date=Date(days),Time=time,Priority=priority,Done=done});
        TaskRow(Label("Review the monthly budget","Сверить бюджет на месяц","Revisar el presupuesto mensual","今月の予算を確認","核对本月预算"),0,"10:30","high");
        TaskRow(Label("Collect the bike","Забрать велосипед","Recoger la bicicleta","自転車を受け取る","取自行车"),0,"17:00");
        TaskRow(Label("Book train tickets","Купить билеты на поезд","Comprar billetes de tren","列車の切符を予約","预订火车票"),1,"09:00","high");
        TaskRow(Label("Plan the weekly menu","Составить меню на неделю","Planificar el menú semanal","一週間の献立を決める","安排一周食谱"),2,"12:00","low");
        TaskRow(Label("Review subscriptions","Проверить подписки","Revisar las suscripciones","サブスクを見直す","检查订阅"),3,"18:30");
        TaskRow(Label("Return library books","Вернуть книги","Devolver los libros","本を返す","还书"),-1,"15:00",done:true);
        TaskRow(Label("Pay the phone bill","Оплатить связь","Pagar la factura del móvil","携帯料金を払う","交话费"),-1,"16:00",done:true);

        Add(new Entry{Kind="wallet",Name=Label("Travel card","Карта для поездок","Tarjeta de viaje","旅行用カード","旅行卡"),Amount=Value(1280)});
        Add(new Entry{Kind="wallet",Name=Label("Cash","Наличные","Efectivo","現金","现金"),Amount=Value(175)});
        foreach(var (category,cap) in new[]{("Продукты",480),("Транспорт",240),("Покупки",1180)})
            Add(new Entry{Kind="budget",Name=category,Category=category,Amount=Value(cap)});
        void Goal(string name,int total,int saved,int plan,int days)=>Add(new Entry{Kind="goal",Name=name,
            Amount=Value(total),Progress=Value(saved),Plan=Value(plan),Date=Date(days)});
        Goal(Label("Mountain trip","Поездка в горы","Viaje a la montaña","山への旅行","山地旅行"),3600,2340,210,180);
        Goal(Label("Emergency fund","Резервный фонд","Fondo de emergencia","生活防衛資金","应急储备金"),15000,9850,450,365);
        Add(new Entry{Kind="debt",Name=Label("Bike installments","Рассрочка за велосипед","Bicicleta a plazos","自転車の分割払い","自行车分期"),
            Amount=Value(600),Progress=Value(450),Date=Date(7)});
        Add(new Entry{Kind="repeat",Name=Label("Home internet","Домашний интернет","Internet en casa","自宅のネット回線","家庭宽带"),
            Category="Связь",Amount=Value(32),Date=Date(5)});
    }

    static void Capture(string dir,string output,string locale)
    {
        Directory.CreateDirectory(output);
        var root=new SecureRoot(dir);
        var win=new Window{Content=root,Width=1600,Height=900};
        try
        {
            win.Show();
            var view=root.View??throw new InvalidOperationException("No journal");
            var go=typeof(LumenView).GetMethod("Go",BindingFlags.NonPublic|BindingFlags.Instance)
                ??throw new MissingMethodException("LumenView.Go");
            void Layout(){Dispatcher.UIThread.RunJobs();win.UpdateLayout();}
            Layout();
            foreach(var (page,name) in new[]{(0,"overview"),(2,"subscriptions"),(5,"analytics"),(3,"tasks"),(8,"plan")})
            {
                go.Invoke(view,[page]);
                Layout();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
                Layout();
                using var frame=win.CaptureRenderedFrame()??throw new InvalidOperationException("No frame");
                if(frame.PixelSize.Width!=1600||frame.PixelSize.Height!=900)
                    throw new InvalidOperationException($"Unexpected frame size {frame.PixelSize}");
                frame.Save(Path.Combine(output,name+".png"));
                Console.WriteLine($"OK {locale} {name} {frame.PixelSize}");
            }
        }
        finally {root.CloseApp();win.Close();}
    }
}
