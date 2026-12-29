using Avalonia.Styling;
namespace Lumen;
public sealed partial class LumenView
{
    ScrollViewer? scroll;
    void Go(int index){
        HideModal();page=index;filter=0;limit=60;query="";category="";showAll=false;
        Refresh(true);
    }
    void Change(Action<Profile> mutate){
        var updated=ledger.Profile;mutate(updated);ledger.Save(updated);Refresh();
    }
    void Refresh(bool jump=false){
        if(layout<0)return;
        prefs=ledger.Profile;all=ledger.Entries;
        tx=all.Where(e=>e.Kind=="tx").OrderByDescending(e=>e.Date).ToList();
        monthTx=tx.Where(e=>e.Date.StartsWith(Iso(month)[..7],StringComparison.Ordinal)).ToList();
        subs=all.Where(e=>e.Kind=="subs").OrderByDescending(e=>e.Active).ThenBy(e=>e.Date).ToList();
        due=subs.Where(e=>e.Active&&Until(e)<=e.Lead).ToList();
        ScheduleIfNeeded();
        tasks=all.Where(e=>e.Kind=="tasks").OrderBy(e=>e.Date).ThenBy(e=>e.Time==""?"99":e.Time).ToList();
        if(Application.Current!=null)Application.Current.RequestedThemeVariant=dark?ThemeVariant.Dark:ThemeVariant.Light;
        Background=B(back);
        var old=!jump?scroll?.Offset:null;
        var body=page switch {0=>Home(),1=>Records(),2=>Subscriptions(),3=>ToDo(),4=>CalendarPage(),5=>Analytics(),_=>SettingsPage()};
        body.Margin=new(mobile?14:slim?19:31,0,mobile?14:slim?19:31,26);
        scroll=Scroll(body);
        var section=Down("Auto,*",Header(),scroll);
        if(mobile)frame.Content=Down("*,Auto",section,Bottom());
        else frame.Content=Across((slim?"76":"216")+",*",Side(),section);
        if(old is Vector offs && offs.Y>0){var sc=scroll; Dispatcher.UIThread.Post(()=>sc.Offset=offs,DispatcherPriority.Loaded);}
    }
    Control Header(){
        var title=T(Titles[page],mobile?26:31,ink,740);
        Control label=title;
        if(page is 0 or 1 or 5){
            var select=Tap(Row(6,T(MonthText(month),mobile?13:15,muted,530),Glyph("ChevronDown",muted,15)),
                ()=>ChooseMonth(false),null,mobile?26:40,0);
            label=mobile?Col(0,title,select):Row(21,title,select);
        }
        var buttons=Row(mobile?8:13);
        var bell=IconBtn("Bell",Reminders,"Напоминания",field,ink,43);
        var grid=new Grid{Children={bell}};
        if(due.Count>0)grid.Children.Add(new Border{Width=9,Height=9,CornerRadius=new(5),Background=B(coral),VerticalAlignment=V.Top,HorizontalAlignment=H.Right,Margin=new(0,8,9,0),IsHitTestVisible=false});
        buttons.Children.Add(grid);
        if(page!=6)buttons.Children.Add(mobile?IconBtn("Plus",AddMenu,"Добавить",accent,contrast,43):Primary("Добавить",AddMenu));
        var h=Across("*,Auto",label,buttons);label.VerticalAlignment=V.Center;
        h.Height=mobile?84:94;h.Margin=new(mobile?15:slim?19:31,0);return h;
    }
    Control Side(){
        var brand=new Image{Source=Mark,Height=37,Width=37};
        var top=Col(5);
        var logo=slim?Row(0,brand):Row(10,brand,T("Люмен",25,ink,740));
        logo.Height=94;logo.Margin=new(slim?8:9,0,0,9);top.Children.Add(logo);
        Control Nav(int i){
            string c=page==i?accent:muted;
            return Tap(slim?Center(Glyph(NavIcons[i],c,21)):Row(13,Glyph(NavIcons[i],c,21),T(Titles[i],15,c,page==i?650:510)),()=>Go(i),page==i?smallBg:null,47,slim?0:15,14,slim?Titles[i]:"");
        }
        for(int i=0;i<6;i++)top.Children.Add(Nav(i));
        var bottom=Col(7);
        if(prefs.Demo)bottom.Children.Add(Tap(slim?Center(Glyph("Sparkles",muted)):Row(10,Glyph("Sparkles",muted,17),T("Убрать примеры",13,muted)),Clean,null,37,slim?0:12,12,"Убрать примеры"));
        bottom.Children.Add(Nav(6));bottom.Children.Add(Rule());
        var avatar=Box(Center(Glyph("UserRound","#143C50")), "#8FDAE4",22);avatar.Height=39;avatar.Width=39;
        var name=Col(2,T(string.IsNullOrWhiteSpace(prefs.Name)?"Мой профиль":prefs.Name,14,ink,570),T(prefs.Demo?"Демо-данные":sync.Mode=="off"?"На устройстве":"Синхронизация",12,muted));name.VerticalAlignment=V.Center;
        bottom.Children.Add(Tap(slim?Center(avatar):Across("Auto,10,*",avatar,Gap(),name),ProfileEditor,null,62,slim?0:7,12,"Мой профиль"));
        var pane=Down("Auto,*,Auto",top,Gap(),bottom);
        var edge=Box(pane,dark?"#0F1825":"#F9FCFF",0);
        edge.Padding=new(slim?10:16,0,slim?10:16,12);edge.BorderBrush=B(line);edge.BorderThickness=new(0,0,1,0);return edge;
    }
    Control Bottom(){
        var items=new List<Control>();
        for(int i=0;i<6;i++){
            int n=i;string c=(i==5?page>=5:i==page)?accent:muted;
            var text=i==5?"Ещё":Titles[i];
            var content=Col(5,Center(Glyph(i==5?"Menu":NavIcons[i],c,21)),Center(T(text,Bounds.Width<366?9:10.4,c,540)));
            items.Add(Tap(content,()=>{if(n==5)More();else Go(n);},null,63,0,12));
        }
        return Box(Equal(0,items.ToArray()),card,0,3);
    }
    void More(){
        var items=Col(7,MenuItem("ChartSpline","Аналитика","Графики и категории",()=>Go(5)),MenuItem("Settings","Настройки","Оформление и данные",()=>Go(6)),MenuItem("Wifi","Синхронизация",sync.Status,Pairing),MenuItem("UserRound","Мой профиль",prefs.Currency,ProfileEditor));
        if(prefs.Demo)items.Children.Add(MenuItem("Sparkles","Убрать примеры","Сохранить свои записи",Clean));
        Modal("Ещё",items);
    }
    void Clean()=>Ask("Убрать примеры?","Демонстрационные записи будут удалены на связанных устройствах. Ваши записи сохранятся.","Убрать",()=>{ledger.ClearExamples();Alert("Примеры удалены");});
    Control MenuItem(string icon,string title,string hint,Action f){
        var content=Col(3,T(title,15,ink,570),T(hint,13,muted,450,true));content.VerticalAlignment=V.Center;
        return Tap(Across("32,*,24",Glyph(icon,accent),content,Glyph("ChevronRight",muted,16)),f,null,67,4);
    }
    void ChooseMonth(bool cal){
        var chosen=cal?date:month;
        void Set(DateTime d){
            if(cal)date=d;else{month=new DateTime(d.Year,d.Month,1);showAll=false;}
            HideModal();Refresh(true);
        }
        void Year(int y){
            if(y<1900||y>9998)return;
            var entries=Col(10,Across("Auto,*,Auto",IconBtn("ChevronLeft",()=>Year(y-1),"Предыдущий год"),Center(T(y.ToString(),20,ink,650)),IconBtn("ChevronRight",()=>Year(y+1),"Следующий год")));
            for(int i=0;i<12;i+=3){
                Control Cell(int m){
                    var k=new DateTime(y,m+1,1);
                    return Tap(Center(T(Ru.TextInfo.ToTitleCase(k.ToString("MMMM",Ru)),14,k.Year==chosen.Year&&k.Month==chosen.Month?accent:ink,520)),()=>Set(k),k.Month==chosen.Month&&y==chosen.Year?smallBg:field,43,3);
                }
                entries.Children.Add(Equal(7,Cell(i),Cell(i+1),Cell(i+2)));
            }
            entries.Children.Add(Soft("Текущий месяц",()=>Set(Today)));Modal("Выберите месяц",entries);
        }
        Year(chosen.Year);
    }
    void Reminders(){
        var items=Col(8);
        if(due.Count==0)items.Children.Add(Empty("Bell","Сейчас нет напоминаний"));
        foreach(var s in due)items.Children.Add(SubRow(s,false));
        items.Children.Add(Soft("Все подписки",()=>Go(2)));
        if(subs.Any(x=>x.Active))items.Children.Add(Link("Сохранить в календарь",Ics));
        Modal("Напоминания",items);
    }
    static decimal Sign(Entry t)=>t.Type=="in"?t.Amount:-t.Amount;
    static decimal Total(IEnumerable<Entry> items,string type)=>items.Where(e=>e.Type==type).Sum(t=>t.Amount);
    Control Empty(string glyph,string desc,Action? add=null){
        var b=Col(10,Center(Glyph(glyph,muted,26)),Center(T(desc,14,muted,460,true)));b.Margin=new(0,21);
        if(add!=null)b.Children.Add(Center(Link("+ Добавить",add)));
        return Center(b);
    }
    Control Home(){
        var recent=Card(Col(9,Heading("Последние операции",Link("Все",()=>Go(1))),ListRows(monthTx.Take(5).Select(x=>Operation(x)),()=>Edit("tx"))));
        if(mobile)return Col(14,Hero(),Chart(),Upcoming(),DayPanel(),recent);
        var top=Across(slim?"1.47*,16,*":"1.76*,18,*",Hero(),Gap(),Upcoming());top.Height=258;
        var middle=Across(slim?"1.47*,16,*":"1.76*,18,*",Chart(),Gap(),DayPanel());middle.Height=330;
        return Col(18,top,middle,recent);
    }
    Control Hero(){
        decimal total=tx.Where(t=>string.CompareOrdinal(t.Date[..7],Iso(month)[..7])<=0).Sum(Sign);
        var balance=Money(total);
        Control Flow(string type,string title){
            bool incoming=type=="in";
            var cash=Money(Total(monthTx,type));
            var ar=Box(Center(Glyph(incoming?"ArrowDownLeft":"ArrowUpRight",incoming?"#61F0C3":"#FFA395",19)),incoming?"#3852D8B6":"#30FF9C88",22);
            ar.Width=ar.Height=mobile?30:37;
            var detail=Col(3,T(title,mobile?12:13,"#CFDCEA",500),T(cash,cash.Length>13?12:cash.Length>9?14:mobile?15:18,"#FFFFFF",660,true));
            detail.VerticalAlignment=V.Center;
            var b=Tap(cash.Length>11||(mobile&&Bounds.Width<355)||(!mobile&&Bounds.Width<1140)?detail:Across("Auto,10,*",ar,Gap(),detail),()=>{Go(1);filter=incoming?2:1;Refresh();},"#AC122F40",mobile?62:72,mobile?10:14,16);
            b.BorderThickness=new(1);b.BorderBrush=B("#506FD0D9");return b;
        }
        var flows=Equal(10,Flow("in","Доходы"),Flow("out","Расходы"));flows.MaxWidth=390;flows.HorizontalAlignment=H.Stretch;
        var a=Row(6,T("Общий баланс",15,"#E1ECFA",520),IconBtn(prefs.Privacy?"EyeOff":"Eye",()=>Change(p=>p.Privacy=!p.Privacy),"Скрыть или показать суммы",null,"#D6E6F9",31));
        var grid=Down("Auto,Auto,*,Auto",a,T(balance,balance.Length>12?25:mobile?34:43,"#FFFFFF",710),Gap(),mobile?flows:Across("*,0.39*",flows,Gap()));
        var panel=new Border{Child=grid,Background=B("#5E061A2C"),Padding=new(mobile?18:25),CornerRadius=new(21)};
        return new Border{Child=panel,Height=mobile?219:258,CornerRadius=new(22),ClipToBounds=true,BorderThickness=new(1),BorderBrush=B("#45637C"),
            Background=prefs.Wallpaper?new ImageBrush(Photo){Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Right}:B("#0D525D")};
    }
    Control Upcoming(){
        var list=subs.Where(x=>x.Active).Take(3).ToArray();
        return Card(Col(9,Heading("Подписки",Link("Все",()=>Go(2))),ListRows(list.Select(x=>SubRow(x,true)),()=>Edit("subs"))),mobile?17:19);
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
        return Card(Col(9,Heading("Задачи",Link("Все",()=>Go(3))),Equal(3,buttons),sc),mobile?17:19);
    }
    Control ListRows(IEnumerable<Control> rows,Action? add=null){
        var list=Col(0);
        foreach(var r in rows){if(list.Children.Count!=0)list.Children.Add(Rule());list.Children.Add(r);}
        if(list.Children.Count==0)return Empty("FolderOpen","Пока нет записей",add);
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
        var name=InfoText(t.Name,t.Category+"  ·  "+DateText(Date(t)));
        return Tap(Across("Auto,12,*,6,Auto",Badge(icon,t.Type=="in"?green:"#70B9EF"),Gap(),name,Gap(),T((t.Type=="in"?"+":"−")+Money(t.Amount),14.5,t.Type=="in"?green:ink,610)),()=>Edit("tx",t),null,prefs.Compact?52:65,0);
    }
    Button SubRow(Entry s,bool brief){
        string color=s.Name switch{"Spotify Premium"=>"#14B966","YouTube Premium"=>"#F33140","iCloud+"=>"#288AF4","Кинопоиск"=>"#FC7228",_=>"#7766CB"};
        var info=s.Active?(brief?DateText(Date(s)):(s.Action=="decide"?"Решить":ActionText(s))+" · "+DateText(Date(s))):"Неактивна";
        if(Until(s)<0&&s.Active)info="Срок истёк · "+ActionText(s);
        var txt=InfoText(s.Name,info,s.Active&&Until(s)<=1?coral:null);
        var money=Col(2,T(Money(s.Amount),14.5,ink,630));money.VerticalAlignment=V.Center;
        if(!brief){var period=T("за "+Unit(s),12,muted);period.TextAlignment=TextAlignment.Right;money.Children.Add(period);}
        return Tap(Across("Auto,11,*,6,Auto",Badge("Layers",color,s.Name.Trim()[..1].ToUpper(Ru)),Gap(),txt,Gap(),money),()=>Edit("subs",s),null,prefs.Compact?52:brief?58:66,0);
    }
    Control TaskRow(Entry t,bool brief){
        var check=new CheckBox{IsChecked=t.Done,VerticalAlignment=V.Center,MinWidth=25,Width=29};
        check.IsCheckedChanged+=(_,_)=>{try{var copy=t.Copy();copy.Done=check.IsChecked==true;ledger.Save(copy);Refresh();}catch(Exception e){Alert(e.Message);}};
        var name=T(t.Name,14.5,t.Done?muted:ink,500);if(t.Done)name.TextDecorations=TextDecorations.Strikethrough;
        var texts=Col(3,name);texts.VerticalAlignment=V.Center;
        if(!brief)texts.Children.Add(T(DateText(Date(t))+(t.Note==""?"":" · "+t.Note),12.5,!t.Done&&Until(t)<0?coral:muted));
        var info=Across("*,Auto",texts,T((!t.Done&&t.Priority=="high"?"●  ":"")+t.Time,13,t.Priority=="high"&&!t.Done?coral:muted));
        return Across("Auto,*",check,Tap(info,()=>Edit("tasks",t),null,brief?45:prefs.Compact?51:65,1));
    }
}
