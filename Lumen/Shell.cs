using static Lumen.L10n;
using Avalonia.Styling;
namespace Lumen;
public sealed partial class LumenView
{
    ScrollViewer? scroll;
    string? shownBook;
    DateTime shownDay,shownMonth;
    readonly Dictionary<string,string> walletLabels=new();
    void RefreshLists()
    {
        var today=Today;
        bool changed=ledger.ReadChanges(ref shownBook,ref prefs,ref all);
        if(changed)
        {
            walletLabels.Clear();
            foreach(var wallet in all.Where(x=>x.Kind=="wallet"))walletLabels.Add(wallet.Id,wallet.Name);
            tx=all.Where(e=>e.Kind=="tx").OrderByDescending(e=>e.Date,StringComparer.Ordinal).ToList();
            subs=all.Where(e=>e.Kind=="subs").OrderByDescending(e=>e.Active)
                .ThenBy(e=>e.Date,StringComparer.Ordinal).ToList();
            tasks=all.Where(e=>e.Kind=="tasks").OrderBy(e=>e.Date,StringComparer.Ordinal)
                .ThenBy(e=>e.Time==""?"99":e.Time,StringComparer.Ordinal).ToList();
        }
        if(changed||today!=shownDay)
            due=subs.Where(e=>e.Active&&(Date(e)-today).Days<=e.Lead).ToList();
        if(changed||today!=shownDay||month!=shownMonth)
        {
            string prefix=Iso(month)[..7],cutoff=Iso(today);
            monthTx=tx.Where(e=>e.Date.StartsWith(prefix,StringComparison.Ordinal)).ToList();
            Realized=CurrentMonth?monthTx.Where(x=>string.CompareOrdinal(x.Date,cutoff)<=0).ToList():monthTx;
        }
        shownMonth=month;
        shownDay=today;
    }
    void Go(int index){
        toast.IsVisible=false;HideModal();page=index;filter=0;limit=60;query="";category="";showAll=false;
        Refresh(true);
    }
    void Change(Action<Profile> mutate){
        var updated=ledger.Profile;mutate(updated);ledger.Save(updated);Refresh();
    }
    void Refresh(bool jump=false){
        if(closed||layout<0)return;
        RefreshLists();
        ScheduleIfNeeded();
        if(Application.Current!=null)Application.Current.RequestedThemeVariant=dark?ThemeVariant.Dark:ThemeVariant.Light;
        Background=CanvasBrush();
        var old=!jump?scroll?.Offset:null;
        var body=page switch {0=>Home(),1=>Records(),2=>Subscriptions(),3=>ToDo(),4=>CalendarPage(),5=>Analytics(),7=>FamilyPage(),8=>PlanPage(),_=>SettingsPage()};
        body.Margin=new(mobile?14:slim?19:31,0,mobile?14:slim?19:31,26);
        scroll=Scroll(body);
        var section=Down("Auto,*",Header(),scroll);
        if(mobile)frame.Content=Down("*,Auto",section,Bottom());
        else frame.Content=Across((slim?"76":"216")+",*",Side(),section);
        if(jump)Reveal(section);
        if(old is Vector offs && offs.Y>0){var sc=scroll; Dispatcher.UIThread.Post(()=>sc.Offset=offs,DispatcherPriority.Loaded);}
    }
    Control Header(){
        var title=T(Titles[page],mobile?Bounds.Width<370 && Titles[page].Length>10?21:26:31,ink,740);
        Control label=title;
        if(page is 0 or 1 or 5 or 8){
            var select=Tap(Row(6,T(MonthText(month),mobile?13:15,muted,530),Glyph("ChevronDown",muted,15)),
                ()=>ChooseMonth(false),null,mobile?26:40,0);
            label=mobile?Col(0,title,select):Row(21,title,select);
        }
        var buttons=Row(mobile?8:13);
        var bell=IconBtn("Bell",Reminders,Tr("Напоминания"),field,ink,43);
        var grid=new Grid{Children={bell}};
        if(due.Count>0)grid.Children.Add(new Border{Width=9,Height=9,CornerRadius=new(5),Background=B(coral),VerticalAlignment=V.Top,HorizontalAlignment=H.Right,Margin=new(0,8,9,0),IsHitTestVisible=false});
        buttons.Children.Add(grid);
        if(page<6||page==8)buttons.Children.Add(mobile?IconBtn("Plus",AddMenu,Tr("Добавить"),accent,contrast,43):Primary(Tr("Добавить"),AddMenu));
        var h=Across("*,Auto",label,buttons);label.VerticalAlignment=V.Center;
        h.Height=mobile?84:94;h.Margin=new(mobile?15:slim?19:31,0);return h;
    }
    Control Side(){
        var brand=new Image{Source=Mark,Height=37,Width=37};
        var top=Col(5);
        var logo=slim?Row(0,brand):Row(10,brand,T(Tr("Люмен"),25,ink,740));
        logo.Height=94;logo.Margin=new(slim?8:9,0,0,9);top.Children.Add(logo);
        Control Nav(int i){
            string c=page==i?accent:muted;
            return Tap(slim?Center(Glyph(NavIcons[i],c,21)):Row(13,Glyph(NavIcons[i],c,21),T(Titles[i],15,c,page==i?650:510)),()=>Go(i),page==i?smallBg:null,47,slim?0:15,14,slim?Titles[i]:"");
        }
        foreach(int i in new[]{0,1,8,2,7,3,4,5})top.Children.Add(Nav(i));
        var bottom=Col(7);
        if(prefs.Demo)bottom.Children.Add(Tap(slim?Center(Glyph("Sparkles",muted)):Row(10,Glyph("Sparkles",muted,17),T(Tr("Убрать примеры"),13,muted)),Clean,null,37,slim?0:12,12,Tr("Убрать примеры")));
        bottom.Children.Add(Nav(6));bottom.Children.Add(Rule());
        var avatar=Box(Center(Glyph("UserRound","#143C50")), "#8FDAE4",22);avatar.Height=39;avatar.Width=39;
        var name=Col(2,T(string.IsNullOrWhiteSpace(prefs.Name)?Tr("Мой профиль"):prefs.Name,14,ink,570),T(prefs.Demo?Tr("Демо-данные"):sync.Mode=="off"?Tr("На устройстве"):Tr("Синхронизация"),12,muted));name.VerticalAlignment=V.Center;
        bottom.Children.Add(Tap(slim?Center(avatar):Across("Auto,10,*",avatar,Gap(),name),ProfileEditor,null,62,slim?0:7,12,Tr("Мой профиль")));
        var pane=Down("*,Auto",Scroll(top),bottom);
        var edge=Box(pane,oled?"#000000":dark?"#DD0D1723":"#E9F9FCFF",0);
        edge.Padding=new(slim?10:16,0,slim?10:16,12);edge.BorderBrush=B(line);edge.BorderThickness=new(0,0,1,0);return edge;
    }
    Control Bottom(){
        var items=new List<Control>();
        for(int i=0;i<6;i++){
            int n=i;string c=(page==7?i==2:i==5?page>=5:i==page)?accent:muted;
            var text=(Code,i) switch{
                ("en",0)=>"Home",("en",1)=>"Activity",("en",2)=>"Subs",
                ("es",1)=>"Movim.",("es",2)=>"Suscr.",("es",4)=>"Agenda",
                ("ja",4)=>"カレンダー",(_,5)=>Tr("Ещё"),_=>Titles[i]};
            var content=Col(5,Center(Glyph(i==5?"Menu":NavIcons[i],c,21)),Center(T(text,Bounds.Width<366?9:10.4,c,540)));
            items.Add(Tap(content,()=>{if(n==5)More();else Go(n);},null,63,0,12));
        }
        return Box(Equal(0,items.ToArray()),card,0,3);
    }
    void More(){
        var items=Col(7,
            MenuItem("Wallet",Tr("План"),Tr("Кошельки, бюджет и цели"),()=>Go(8)),
            MenuItem("Users",Tr("Семья"),Tr("Общие подписки и покупки"),()=>Go(7)),
            MenuItem("ChartSpline",Tr("Аналитика"),Tr("Графики и категории"),()=>Go(5)),MenuItem("Settings",Tr("Настройки"),Tr("Оформление и данные"),()=>Go(6)),MenuItem("Wifi",Tr("Синхронизация"),LocalStatus(sync.Status),Pairing),MenuItem("UserRound",Tr("Мой профиль"),prefs.Currency,ProfileEditor));
        if(prefs.Demo)items.Children.Add(MenuItem("Sparkles",Tr("Убрать примеры"),Tr("Сохранить свои записи"),Clean));
        Modal(Tr("Ещё"),items);
    }
    void Clean()=>Ask(Tr("Убрать примеры?"),Tr("Демонстрационные записи будут удалены на связанных устройствах. Ваши записи сохранятся."),Tr("Убрать"),()=>{ledger.ClearExamples();Alert(Tr("Примеры удалены"));});
    Control MenuItem(string icon,string title,string hint,Action f){
        var content=Col(3,T(title,15,ink,570,true),T(hint,13,muted,450,true));content.VerticalAlignment=V.Center;
        var button=Tap(Across("32,*,24",Glyph(icon,accent),content,Glyph("ChevronRight",muted,16)),f,null,0,4);
        button.MinHeight=67;button.Padding=new(4,8);return button;
    }
    void ChooseMonth(bool cal){
        var chosen=cal?date:month;
        void Set(DateTime d){
            if(cal)date=d;else{month=new DateTime(d.Year,d.Month,1);showAll=false;}
            HideModal();Refresh(true);
        }
        void Year(int y){
            if(y<1900||y>9998)return;
            var entries=Col(10,Across("Auto,*,Auto",IconBtn("ChevronLeft",()=>Year(y-1),Tr("Предыдущий год")),Center(T(y.ToString(),20,ink,650)),IconBtn("ChevronRight",()=>Year(y+1),Tr("Следующий год"))));
            for(int i=0;i<12;i+=3){
                Control Cell(int m){
                    var k=new DateTime(y,m+1,1);
                    return Tap(Center(T(Locale.TextInfo.ToTitleCase(k.ToString("MMMM",Locale)),14,k.Year==chosen.Year&&k.Month==chosen.Month?accent:ink,520)),()=>Set(k),k.Month==chosen.Month&&y==chosen.Year?smallBg:field,43,3);
                }
                entries.Children.Add(Equal(7,Cell(i),Cell(i+1),Cell(i+2)));
            }
            entries.Children.Add(Soft(Tr("Текущий месяц"),()=>Set(Today)));Modal(Tr("Выберите месяц"),entries);
        }
        Year(chosen.Year);
    }
    void Reminders(){
        var items=Col(8);
        if(due.Count==0)items.Children.Add(Empty("Bell",Tr("Сейчас нет напоминаний")));
        foreach(var s in due)items.Children.Add(SubRow(s,false));
        items.Children.Add(Soft(Tr("Все подписки"),()=>Go(2)));
        if(PersonalSubs().Count>0)items.Children.Add(Link(Tr("Сохранить в календарь"),Ics));
        Modal(Tr("Напоминания"),items);
    }
    static decimal Sign(Entry t)=>t.Type=="in"?t.Amount:-t.Amount;
    static decimal Total(IEnumerable<Entry> items,string type)=>items.Where(e=>e.Type==type).Sum(t=>t.Amount);
    Control Empty(string glyph,string desc,Action? add=null){
        var b=Col(10,Center(Glyph(glyph,muted,26)),Center(T(desc,14,muted,460,true)));b.Margin=new(0,21);
        if(add!=null)b.Children.Add(Center(Link(Tr("+ Добавить"),add)));
        return Center(b);
    }
    Control Home(){
        Control Widget(char id)=>id switch
        {
            '0'=>Hero(),'1'=>Chart(),'2'=>Upcoming(),'3'=>DayPanel(),'5'=>ForecastCard(),
            _=>Card(Col(9,Heading(Tr("Последние операции"),Link(Tr("Все"),()=>Go(1))),
                ListRows(monthTx.Take(5).Select(x=>Operation(x)),()=>Edit("tx"))))
        };
        var body=Col(mobile?14:18);
        var visible=LayoutOrder.Where(id=>!hiddenWidgets.Contains(id)).ToArray();
        for(int i=0;i<visible.Length;i++)
        {
            var key=visible[i];
            var left=Widget(key);
            if(mobile||key=='4'||i==visible.Length-1||visible[i+1]=='4')
            {body.Children.Add(left);continue;}
            char next=visible[++i];
            var right=Widget(next);
            var pair=Across(key is '0' or '1'?slim?"1.47*,16,*":"1.76*,18,*":
                next is '0' or '1'?slim?"*,16,1.47*":"*,18,1.76*":"*,18,*",left,Gap(),right);
            var wide=key=='1'||next=='1'||key=='3'||next=='3';
            pair.MinHeight=wide?330:258;
            foreach(var child in new[]{left,right})if(!double.IsNaN(child.Height))child.Height=double.NaN;
            body.Children.Add(pair);
        }
        var customize=Link(Tr("Настроить обзор"),DashboardEditor);
        customize.HorizontalAlignment=H.Center;
        body.Children.Add(customize);
        return body;
    }
    Control Hero(){
        decimal total=Finance.Balance(all,MonthEnd);
        var balance=Money(total);
        Control Flow(string type,string title){
            bool incoming=type=="in";
            var cash=Money(Total(Realized,type));
            var ar=Box(Center(Glyph(incoming?"ArrowDownLeft":"ArrowUpRight",incoming?"#61F0C3":"#FFA395",19)),incoming?"#3852D8B6":"#30FF9C88",22);
            ar.Width=ar.Height=mobile?30:37;
            var detail=Col(3,T(title,mobile?12:13,"#CFDCEA",500),T(cash,cash.Length>13?12:cash.Length>9?14:mobile?15:18,"#FFFFFF",660,true));
            detail.VerticalAlignment=V.Center;
            var b=Tap(cash.Length>11||(mobile&&Bounds.Width<355)||(!mobile&&Bounds.Width<1140)?detail:Across("Auto,10,*",ar,Gap(),detail),()=>{Go(1);filter=incoming?2:1;Refresh();},"#AC122F40",mobile?62:72,mobile?10:14,16);
            b.BorderThickness=new(1);b.BorderBrush=B("#506FD0D9");return b;
        }
        var flows=Equal(10,Flow("in",Tr("Доходы")),Flow("out",Tr("Расходы")));flows.MaxWidth=390;flows.HorizontalAlignment=H.Stretch;
        var a=Row(6,T(Tr("Общий баланс"),15,"#E1ECFA",520),IconBtn(prefs.Privacy?"EyeOff":"Eye",()=>Change(p=>p.Privacy=!p.Privacy),Tr("Скрыть или показать суммы"),null,"#D6E6F9",31));
        var forecast=Finance.Forecast(all,Today,prefs.Payday);
        var hint=CurrentMonth?Fmt("До зарплаты · {0} в день",Money(forecast.Daily)):Tr("Кошельки, бюджет и цели");
        var plan=Tap(Across("*,8,Auto",T(hint,mobile&&Bounds.Width<380?11.8:13,"#CAFAEF",540),Gap(),Glyph("ChevronRight","#AEEBDF",15)),()=>Go(8),"#70102C3B",32,9,10,Tr("План"));
        plan.MaxWidth=330;plan.HorizontalAlignment=H.Left;plan.Margin=new(0,0,0,4);
        var grid=Down("Auto,Auto,*,Auto",a,T(balance,balance.Length>12?25:mobile?32:40,"#FFFFFF",710),plan,mobile?flows:Across("*,0.39*",flows,Gap()));
        var panel=new Border{Child=grid,Background=Sheen("#B3091B31","#59061A2C","#32071929"),Padding=new(mobile?18:25),CornerRadius=new(21)};
        return new Border{Child=panel,Height=mobile?219:258,CornerRadius=new(22),ClipToBounds=true,BorderThickness=new(1),BorderBrush=B("#45637C"),
            Background=prefs.Wallpaper?new ImageBrush(wallpaper??Photo){Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Right}:B("#0D525D")};
    }
    Control Upcoming(){
        var list=subs.Where(x=>x.Active).Take(3).ToArray();
        return Card(Col(9,Heading(Tr("Подписки"),Link(Tr("Все"),()=>Go(2))),ListRows(list.Select(x=>SubRow(x,true)),()=>Edit("subs"))),mobile?17:19);
    }
    Control DayPanel(){
        int offset=((int)day.DayOfWeek+6)%7;
        var buttons=Enumerable.Range(0,7).Select(i=>{
            var d=day.AddDays(i-offset);
            string c=d==day?contrast:d==Today?accent:ink;
            return (Control)Tap(Center(Col(4,Center(T(Week[i],12,d==day?contrast:muted)),Center(T(d.Day.ToString(),14,c,600)))),()=>{day=d;Refresh();},d==day?accent:null,54,0);
        }).ToArray();
        var rows=ListRows(tasks.Where(t=>t.Date==Iso(day)).Select(t=>TaskRow(t,true)),()=>Edit("tasks",when:day));
        var sc=Scroll(rows);sc.MaxHeight=mobile?300:195;
        return Card(Col(9,Heading(Tr("Задачи"),Link(Tr("Все"),()=>Go(3))),Equal(3,buttons),sc),mobile?17:19);
    }
    Control ListRows(IEnumerable<Control> rows,Action? add=null){
        var list=Col(0);
        foreach(var r in rows){if(list.Children.Count!=0)list.Children.Add(Rule());list.Children.Add(r);}
        if(list.Children.Count==0)return Empty("FolderOpen",Tr("Пока нет записей"),add);
        return list;
    }
    Control Badge(string icon,string color,string? letter=null){
        var badge=Box(Center<Control>(letter==null?Glyph(icon,color,19):T(letter,16,"#FFFFFF",700)),letter==null?"#20"+color[1..]:color,23);
        badge.Width=badge.Height=prefs.Compact?32:39;return badge;
    }
    Control InfoText(string title,string subtitle,string? color=null){
        var v=Col(3,T(title,14.5,ink,550),T(subtitle,12.5,color??muted));v.VerticalAlignment=V.Center;return v;
    }
    Button Operation(Entry t){
        string icon=t.Category switch{"Зарплата"=>"BriefcaseBusiness","Продукты"=>"ShoppingCart","Покупки"=>"ShoppingBag","Жильё"=>"House","Транспорт"=>"CarFront","Кафе и рестораны"=>"Coffee","Подписки"=>"Layers","Фриланс"=>"Laptop",_=>"Wallet"};
        var name=InfoText(EntryName(t),(Date(t)>Today?Tr("План")+" · ":"")+CategoryText(t.Category)+"  ·  "+DateText(Date(t))+(t.Wallet.Length==0?"":" · "+WalletName(t.Wallet)));
        return Tap(Across("Auto,12,*,6,Auto",Badge(icon,t.Type=="in"?green:"#70B9EF"),Gap(),name,Gap(),T((t.Type=="in"?"+":"−")+Money(t.Amount),14.5,t.Type=="in"?green:ink,610)),()=>Edit("tx",t),null,prefs.Compact?52:65,0);
    }
    Button SubRow(Entry s,bool brief){
        string color=s.Name switch{"Spotify Premium"=>"#14B966","YouTube Premium"=>"#F33140","iCloud+"=>"#288AF4","Кинопоиск"=>"#FC7228",_=>"#7766CB"};
        var when=mobile&&Date(s).Year!=Today.Year?Date(s).ToString("d",Locale):DateText(Date(s));
        var info=s.Active?(brief?when:(s.Action=="decide"?Tr("Решить"):ActionText(s))+" · "+when):Tr("Неактивна");
        if(Until(s)<0&&s.Active)info=Tr("Срок истёк · ")+ActionText(s);
        if(family.Board?.IsShared(s.Id)==true&&!brief)info=Tr("Семья")+" · "+info;
        var txt=InfoText(EntryName(s),info,s.Active&&Until(s)<=1?coral:null);
        var money=Col(2,T(Money(s.Amount),14.5,ink,630));money.VerticalAlignment=V.Center;
        if(!brief){var period=T(Unit(s),12,muted);period.TextAlignment=TextAlignment.Right;money.Children.Add(period);}
        return Tap(Across("Auto,11,*,6,Auto",Badge("Layers",color,StringInfo.GetNextTextElement(EntryName(s).Trim()).ToUpper(Locale)),Gap(),txt,Gap(),money),()=>Edit("subs",s),null,prefs.Compact?52:brief?58:66,0);
    }
    Control TaskRow(Entry t,bool brief){
        var check=new CheckBox{IsChecked=t.Done,VerticalAlignment=V.Center,MinWidth=25,Width=29};
        check.IsCheckedChanged+=(_,_)=>{try{var copy=t.Copy();copy.Done=check.IsChecked==true;ledger.SaveEdit(copy,t);Refresh();}catch(Exception e){Refresh();Alert(e.Message);}};
        var name=T(EntryName(t),14.5,t.Done?muted:ink,500);if(t.Done)name.TextDecorations=TextDecorations.Strikethrough;
        var texts=Col(3,name);texts.VerticalAlignment=V.Center;
        if(!brief)texts.Children.Add(T(DateText(Date(t))+(t.Note==""?"":" · "+t.Note),12.5,!t.Done&&Until(t)<0?coral:muted));
        var info=Across("*,Auto",texts,T((!t.Done&&t.Priority=="high"?"●  ":"")+t.Time,13,t.Priority=="high"&&!t.Done?coral:muted));
        return Across("Auto,*",check,Tap(info,()=>Edit("tasks",t),null,brief?45:prefs.Compact?51:65,1));
    }
}
