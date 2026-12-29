using static Lumen.L10n;
using Avalonia.Input;
using Avalonia.Automation;
namespace Lumen;
public sealed partial class LumenView
{
    Control Metric(string label,string value,string color){
        Control Fit(TextBlock text)=>new Viewbox{Child=text,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=H.Left};
        var box=Card(Col(6,Fit(T(label,mobile?12.5:14,muted,510)),Fit(T(value,mobile?15:value.Length>12?19:24,color,680))),mobile?10:20);
        box.CornerRadius=new(mobile?15:19);return box;
    }
    Control Metrics(IEnumerable<Entry> entries){
        var a=Total(entries,"in");var b=Total(entries,"out");
        return Equal(mobile?7:16,Metric(Tr("Доходы"),Money(a),green),Metric(Tr("Расходы"),Money(b),coral),Metric(Tr("Разница"),Money(a-b),ink));
    }
    Control Tabs(params string[] labels)=>Equal(5,labels.Select((s,i)=>(Control)Tap(Center(T(s,mobile?12:14,i==filter?accent:muted,570)),()=>{filter=i;limit=60;Refresh();},i==filter?smallBg:field,39,2)).ToArray());
    Control Records(){
        var values=showAll?tx:monthTx;
        var toolbar=Col(13,Tabs(Tr("Все"),Tr("Расходы"),Tr("Доходы")));
        toolbar.Children.Add(Tap(Center(Row(9,Glyph("Receipt",accent,18),T(Tr("Распознать чек"),14,accent,570))),StartReceipt,smallBg,42,5));
        var check=new CheckBox{Content=Tr("Все даты"),IsChecked=showAll,FontSize=14,Foreground=B(ink)};
        check.IsCheckedChanged+=(_,_)=>{showAll=check.IsChecked==true;Refresh();};
        var possible=new[]{Tr("Все категории")}.Concat(tx.Select(t=>t.Category).Distinct(StringComparer.OrdinalIgnoreCase).Order()).ToArray();
        int selected=CategoryIndex(possible,category,1);
        category=selected==0?"":possible[selected];
        var cats=Select(possible.Select(CategoryText).ToArray(),selected);
        cats.SelectionChanged+=(_,_)=>{category=cats.SelectedIndex>0?possible[cats.SelectedIndex]:"";Refresh();};
        toolbar.Children.Add(mobile&&Bounds.Width<440?Col(5,cats,check):Across("*,14,Auto",cats,Gap(),check));
        return Col(15,Metrics(values),Card(Col(15,toolbar,FindList(()=>values.Where(t=>
            (filter==0||t.Type==(filter==1?"out":"in"))&&(category==""||string.Equals(category,t.Category,StringComparison.OrdinalIgnoreCase))),Operation,"tx"))));
    }
    Control ToDo(){
        var done=tasks.Count(t=>t.Done);
        return Card(Col(15,Heading(Tr("Мои задачи"),T(Fmt("{0} из {1} готово",done,tasks.Count),13,muted)),Progress(done/(double)Math.Max(1,tasks.Count),accent),
            Tabs(Tr("Все"),Tr("Сегодня"),Tr("В работе"),Tr("Готово")),FindList(()=>tasks.Where(t=>filter switch{1=>Date(t)==Today,2=>!t.Done,3=>t.Done,_=>true}).OrderBy(t=>t.Done),x=>TaskRow(x,false),"tasks")));
    }
    Control FindList(Func<IEnumerable<Entry>> source,Func<Entry,Control> row,string kind){
        var search=Input(query,kind=="tx"?Tr("Найти операцию"):Tr("Найти задачу"),200);
        var output=new ContentControl{HorizontalContentAlignment=H.Stretch};
        void Draw(){
            var items=source().Where(t=>query==""||(EntryName(t)+" "+(kind=="tx"?CategoryText(t.Category):"")+" "+t.Note).Contains(query,StringComparison.CurrentCultureIgnoreCase)).Take(limit+1).ToList();
            var list=Col(9,ListRows(items.Take(limit).Select(row),()=>Edit(kind)));
            if(items.Count>limit)list.Children.Add(Soft(Tr("Показать ещё"),()=>{limit+=60;Draw();}));
            output.Content=list;
        }
        search.TextChanged+=(_,_)=>{if(query!=(search.Text??"")){query=search.Text??"";limit=60;Draw();}};
        Draw();return Col(8,search,output);
    }
    Control Subscriptions(){
        var current=subs.Where(t=>t.Active).ToList();
        var cost=current.Sum(s=>s.Monthly);
        var list=Col(15,Equal(mobile?7:16,Metric(Tr("В месяц"),Money(cost),ink),Metric(Tr("В год"),Money(cost*12),ink),Metric(Tr("Активные"),current.Count.ToString(),accent)));
        list.Children.Add(Card(FamilyPanel(),mobile?11:15));
        if(due.Count>0)list.Children.Add(Tap(Row(10,Glyph("BellRing",accent),T(Fmt("Требуют внимания · {0}",due.Count),15,accent,550)),Reminders,smallBg,52,15));
        var active=subs.Where(s=>filter==0||s.Active==(filter==1)).ToList();
        var rows=Col(10,Tabs(Tr("Все"),Tr("Активные"),Tr("Неактивные")),ListRows(active.Take(limit).Select(s=>SubRow(s,false)),()=>Edit("subs")));
        if(active.Count>limit)rows.Children.Add(Soft(Tr("Показать ещё"),()=>{limit+=60;Refresh();}));
        if(PersonalSubs().Count>0)rows.Children.Add(Soft(Tr("Напоминания в календарь"),Ics));
        list.Children.Add(Card(rows));list.Children.Add(T(Tr("Для недельных подписок учитываются 52 платежа в год. Отмену и оплату выполняйте в самом сервисе."),13,muted,440,true));return list;
    }
    Control CalendarPage(){
        var start=new DateTime(date.Year,date.Month,1);
        var first=start.AddDays(-((int)start.DayOfWeek+6)%7);
        void Move(int num){
            if(num<0&&date.Year<=1900&&date.Month==1||num>0&&date.Year>=9998&&date.Month==12)return;
            date=date.AddMonths(num);Refresh();
        }
        var top=Across("*,Auto",Tap(Row(6,T(MonthText(date),mobile?Bounds.Width<390?13:15:19,ink,630),Glyph("ChevronDown",muted,16)),()=>ChooseMonth(true),null,42,0),
          Row(1,IconBtn("ChevronLeft",()=>Move(-1),Tr("Назад"),size:30),Tap(Center(T(Tr("Сегодня"),13,accent,550)),()=>{date=Today;Refresh();},smallBg,34,8),IconBtn("ChevronRight",()=>Move(1),Tr("Вперёд"),size:30)));
        var grid=Col(6,top,Equal(2,Week.Select(t=>(Control)Center(T(t,13,muted))).ToArray()));
        var map=all.Where(e=>e.Kind switch
        {
            "subs" or "repeat"=>e.Active, "goal" or "debt"=>e.Amount>e.Progress,
            "move" or "tx" or "tasks"=>true, _=>false
        }).ToLookup(t=>t.Date);
        for(int w=0;w<6;w++){
            var row=first.AddDays(w*7);if(w>3&&row.Month!=start.Month)break;
            var cells=new List<Control>();
            for(int j=0;j<7;j++){
                var d=row.AddDays(j);var cur=d==date;
                var days=map[Iso(d)].Select(e=>e.Kind is "subs" or "tasks"?e.Kind:"tx").Distinct();
                var dots=Row(3);dots.Height=5;
                foreach(var kind in days)dots.Children.Add(new Border{Width=5,Height=5,CornerRadius=new(3),Background=B(cur?contrast:kind=="tx"?green:kind=="subs"?"#6EBAF6":"#C1A1FC")});
                var cell=Tap(Center(Col(5,Center(T(d.Day.ToString(),14,cur?contrast:d.Month!=date.Month?muted:d==Today?accent:ink,cur||d==Today?710:500)),Center(dots))),()=>{date=d;Refresh();},cur?accent:d.Month!=date.Month?null:field,mobile?44:57,0);
                cell.IsEnabled=d.Year is >=1900 and <=9998;cells.Add(cell);
            }
            grid.Children.Add(Equal(4,cells.ToArray()));
        }
        double fs=mobile&&Bounds.Width<385?10.5:12;
        grid.Children.Add(Center(Row(9,T(Tr("● Задачи"),fs,"#AC93E7"),T(Tr("● Подписки"),fs,"#579FD6"),T(Tr("● Операции"),fs,green))));
        var items=map[Iso(date)].OrderBy(e=>e.Time);
        var schedule=Card(Col(10,Heading(DateText(date),IconBtn("Plus",AddMenu,Tr("Добавить"),field)),ListRows(items.Select(e=>e.Kind switch{"tx"=>(Control)Operation(e),"subs"=>SubRow(e,true),"tasks"=>TaskRow(e,true),_=>PlanRow(e)}),()=>Edit("tasks",when:date))));
        var calendar=Card(grid,mobile?12:20);
        if(mobile)return Col(15,calendar,schedule);
        calendar.VerticalAlignment=schedule.VerticalAlignment=V.Top;
        return Across("1.45*,17,*",calendar,Gap(),schedule);
    }
    Border Progress(double value,string color){
        var meter=new Border{Background=B(field),Height=6,CornerRadius=new(4),ClipToBounds=true};
        var bar=new Border{Background=B(color),Height=6,CornerRadius=new(4),HorizontalAlignment=H.Left};
        meter.SizeChanged+=(_,e)=>bar.Width=Math.Max(0,value*e.NewSize.Width);
        meter.Child=bar;return meter;
    }
    Control Analytics(){
        var realized=Realized;
        var breakdown=Col(12,Heading(Tr("За месяц")),Tabs(Tr("Расходы"),Tr("Доходы")));
        string type=filter==0?"out":"in";var total=Total(realized,type);
        foreach(var group in realized.Where(t=>t.Type==type).GroupBy(t=>t.Category,StringComparer.OrdinalIgnoreCase).OrderByDescending(g=>g.Sum(e=>e.Amount))){
            var part=group.Sum(t=>t.Amount);
            var pct=(double)(part/total);
            var desc=Across("*,Auto",T(CategoryText(group.Key),14),T(Money(part)+"  ·  "+pct.ToString("P0",Locale),13,muted,530));
            breakdown.Children.Add(Tap(Col(9,desc,Progress(pct,filter==0?"#B197EB":green)),()=>{category=group.Key;page=1;filter=type=="in"?2:1;query="";showAll=false;Refresh(true);},null,48,0));
        }
        if(total==0)breakdown.Children.Add(Empty("ChartSpline",Tr("Пока нет операций за месяц")));
        var commentary=Insights();
        var body=Col(16,Metrics(realized),Chart());
        if(commentary!=null)body.Children.Add(commentary);
        body.Children.Add(Card(breakdown));
        return body;
    }
    Control Chart(){
        var selector=Select(mobile?[Tr("12 мес."),Tr("6 мес."),Tr("30 дней"),Tr("7 дней")]:[Tr("12 месяцев"),Tr("6 месяцев"),Tr("30 дней"),Tr("7 дней")],range);
        selector.Width=mobile?112:140;selector.FontSize=13;selector.MinHeight=35;selector.Height=35;selector.Padding=new(10,5);
        selector.SelectionChanged+=(_,_)=>{if(selector.SelectedIndex>=0&&range!=selector.SelectedIndex){range=selector.SelectedIndex;Refresh();}};
        bool calendar=range<2;int n=new[]{12,6,30,7}[range];
        var end=month.Year==Today.Year&&month.Month==Today.Month?Today:month.AddMonths(1).AddDays(-1);
        string boundary=Iso(end);
        string first=Iso(calendar?month.AddMonths(1-n):end.AddDays(1-n));
        var grouped=tx.Where(t=>string.CompareOrdinal(t.Date,boundary)<=0&&string.CompareOrdinal(t.Date,first)>=0)
            .ToLookup(t=>calendar?t.Date[..7]:t.Date);
        var points=new List<DateTime>();var labels=new List<string>();var income=new List<decimal>();var expenses=new List<decimal>();
        for(int i=1-n;i<=0;i++){
            var d=calendar?month.AddMonths(i):end.AddDays(i);
            points.Add(d);
            labels.Add(calendar?Months[d.Month-1]:ChartDay(d,Months[d.Month-1]));
            var values=grouped[calendar?Iso(d)[..7]:Iso(d)];
            income.Add(Total(values,"in"));expenses.Add(Total(values,"out"));
        }
        var label=T(Tr("●  Доходы"),13,green,520);var exp=T(Tr("●  Расходы"),13,coral,520);
        var stamp=T("",12,muted,530);
        var legend=Across("*,*,Auto",label,exp,stamp);
        void Inspect(int index)
        {
            var when=points[index];
            var entries=grouped[calendar?Iso(when)[..7]:Iso(when)].ToList();
            var items=Col(12,Metrics(entries),ListRows(entries.Take(40).Select(t=>(Control)Operation(t)),()=>Edit("tx",null,when)));
            items.Children.Add(Soft(calendar?Tr("Открыть операции"):Tr("Календарь"),()=>
            {
                if(calendar){month=when;Go(1);}else{date=when;Go(4);}
            }));
            Modal(calendar?MonthText(when):DisplayDate(when,true),items);
        }
        var head=Heading(mobile&&Bounds.Width<405?Tr("Динамика"):Tr("Динамика финансов"),selector);
        Control display=income.Max()+expenses.Max()==0?Empty("ChartSpline",Tr("За этот период операций нет"),()=>Edit("tx")):
          new Trend(income,expenses,labels,ShortMoney,green,coral,muted,line,(i)=>{
            stamp.Text=i<0?"":labels[i];
            label.Text=i<0?Tr("●  Доходы"):"●  "+Money(income[i]);
            exp.Text=i<0?Tr("●  Расходы"):"●  "+Money(expenses[i]);
          },Inspect);
        var result=Card(Down("Auto,9,Auto,18,*",head,Gap(),legend,Gap(),display));
        result.Height=mobile?275:page==5?375:330;return result;
    }
}

internal sealed class Trend:Control
{
    readonly List<decimal> a,b;
    readonly List<string> labels;
    readonly Func<decimal,string> fmt;
    readonly string green,red,muted,line;
    readonly double step;
    const double Axis=55, RightPadding=23;
    double PlotWidth=>Bounds.Width-Axis-RightPadding;
    int selected=-1;
    public Trend(List<decimal> a,List<decimal> b,List<string> labels,Func<decimal,string> fmt,string green,string red,string muted,string line,Action<int> hover,Action<int> inspect){
        this.a=a;this.b=b;this.fmt=fmt;this.labels=labels;this.green=green;this.red=red;this.muted=muted;this.line=line;
        var raw=(double)Math.Max(a.Max(),b.Max())/4;
        var unit=Math.Pow(10,Math.Floor(Math.Log10(raw)));
        step=new[]{1,1.25,1.5,2,2.5,3,4,5,6,7.5,8,9,10}.FirstOrDefault(n=>n*unit>=raw,10)*unit;
        Focusable=true;
        var hint=Tr("Выберите точку графика, чтобы открыть операции.");
        AutomationProperties.SetName(this,hint);
        Cursor=new Cursor(StandardCursorType.Hand);
        void Select(int index)
        {
            if(selected==index)return;
            selected=index;
            AutomationProperties.SetName(this,index<0?hint:labels[index]+" · "+Tr("Доходы")+" "+fmt(a[index])+" · "+Tr("Расходы")+" "+fmt(b[index]));
            hover(index);InvalidateVisual();
        }
        int AtX(double x)=>Math.Clamp((int)Math.Round((x-Axis)/Math.Max(1,PlotWidth)*(a.Count-1)),0,a.Count-1);
        PointerMoved+=(_,e)=>Select(AtX(e.GetPosition(this).X));
        PointerPressed+=(_,e)=>Select(AtX(e.GetPosition(this).X));
        PointerExited+=(_,_)=>{if(!IsKeyboardFocusWithin)Select(-1);};
        Tapped+=(_,e)=>{inspect(AtX(e.GetPosition(this).X));e.Handled=true;};
        GotFocus+=(_,_)=>{if(selected<0)Select(a.Count-1);};
        LostFocus+=(_,_)=>Select(-1);
        KeyDown+=(_,e)=>
        {
            switch(e.Key)
            {
                case Key.Left: Select(Math.Max(0,selected-1));break;
                case Key.Right: Select(Math.Min(a.Count-1,selected+1));break;
                case Key.Enter:case Key.Space:inspect(Math.Max(0,selected));break;
                default:return;
            }
            e.Handled=true;
        };
    }
    public override void Render(DrawingContext dc){
        base.Render(dc);
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(Bounds.Size));
        double w=PlotWidth,h=Bounds.Height-37;
        if(w<30||h<24)return;
        var gridPen=new Pen(Brush.Parse(line),1,new DashStyle([4,3],0));
        void Text(string s,double x,double y,bool center=false){
            var t=new FormattedText(s,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,Typeface.Default,Bounds.Width>440?12:10.5,Brush.Parse(muted));
            dc.DrawText(t,new Point(center?x-t.Width/2:x,y-t.Height/2));
        }
        for(int n=0;n<5;n++){var y=10+h*n/4;
            dc.DrawLine(gridPen,new Point(55,y),new Point(w+55,y));Text(fmt((decimal)(step*(4-n))),0,y);}
        double dx=w/(a.Count-1);
        int tick=(int)Math.Ceiling((labels[0].Length>3?47:33)/dx);
        for(int i=0;i<a.Count;i++){
            if(i==a.Count-1||i%tick==0&&a.Count-1-i>=tick)Text(labels[i],55+i*dx,h+29,true);
        }
        if(selected>=0)dc.DrawLine(gridPen,new Point(55+dx*selected,10),new Point(55+dx*selected,h+10));
        void Trace(List<decimal> v,string color){
            var brush=Brush.Parse(color);
            Point At(int i)=>new Point(55+dx*i,10+h*(1-(double)v[i]/(4*step)));
            StreamGeometry Curve(bool fill){
                var path=new StreamGeometry();using var c=path.Open();c.BeginFigure(At(0),fill);
                for(int i=1;i<v.Count;i++){
                    var prev=At(i-1);var pt=At(i);
                    c.CubicBezierTo(new Point(prev.X+dx*.42,prev.Y),new Point(pt.X-dx*.42,pt.Y),pt);
                }
                if(fill){c.LineTo(new Point(55+w,10+h));c.LineTo(new Point(55,10+h));}
                c.EndFigure(fill);return path;
            }
            var gradient=new LinearGradientBrush{StartPoint=new RelativePoint(0,0,RelativeUnit.Relative),EndPoint=new RelativePoint(0,1,RelativeUnit.Relative),
                GradientStops={new GradientStop(Color.Parse("#39"+color[1..]),0),new GradientStop(Color.Parse("#00"+color[1..]),1)}};
            dc.DrawGeometry(gradient,null,Curve(true));dc.DrawGeometry(null,new Pen(brush,2.5),Curve(false));
            dc.DrawEllipse(brush,null,At(selected<0?v.Count-1:selected),3.3,3.3);
        }
        Trace(a,green);Trace(b,red);
    }
}
