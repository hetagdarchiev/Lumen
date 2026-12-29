using static Lumen.L10n;
namespace Lumen;

public sealed partial class LumenView
{
    Control? Insights()
    {
        var changes=Finance.Compare(tx,MonthEnd).Where(c=>c.ThisMonth!=c.PreviousMonth).Take(4).ToList();
        string through=Iso(MonthEnd);
        var warning=Finance.Budgets(all.Where(e=>e.Kind!="tx"||string.CompareOrdinal(e.Date,through)<=0),month)
            .FirstOrDefault(b=>b.Percent>=80);
        if(changes.Count==0&&warning==null)return null;
        var list=Col(8,Heading(Tr("Что изменилось"),Link(Tr("План"),()=>Go(8))));
        if(warning!=null)
        {
            var word=warning.Left<0?Tr("Лимит превышен"):Tr("Близко к лимиту");
            list.Children.Add(Tap(Across("*,Auto",T(word+" · "+CategoryText(warning.Budget.Category),14,ink,550),
                T(prefs.Privacy?"•••":warning.Percent.ToString("0.#",Locale)+"%",14,coral,620)),
                ()=>PlanEdit("budget",warning.Budget),smallBg,43,9));
        }
        if(changes.Count>0)list.Children.Add(T(CurrentMonth?Tr("Расходы за те же дни прошлого месяца и сейчас"):
            Tr("Расходы в прошлом и выбранном месяце"),13,muted,450,true));
        foreach(var change in changes)
        {
            decimal delta=change.ThisMonth-change.PreviousMonth;
            string detail=Money(change.PreviousMonth)+" → "+Money(change.ThisMonth);
            string label=prefs.Privacy?"•••":change.Percentage is {} percent?(percent>0?"+":"")+percent.ToString("0.#",Locale)+"%":Tr("Новая");
            var row=Across("*,6,Auto",InfoText(CategoryText(change.Category),detail),Gap(),T(label,14,delta>0?coral:green,610));
            list.Children.Add(Tap(row,()=>
            {
                if(change.ThisMonth==0)month=month.AddMonths(-1);
                category=change.Category;page=1;filter=1;query="";showAll=false;limit=60;Refresh(true);
            },null,55,0));
        }
        return Card(list);
    }
}
