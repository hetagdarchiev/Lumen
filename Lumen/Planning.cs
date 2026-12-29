using static Lumen.L10n;

namespace Lumen;

public sealed partial class LumenView
{
    bool CurrentMonth=>month.Year==Today.Year&&month.Month==Today.Month;
    DateTime MonthEnd=>CurrentMonth?Today:month.AddMonths(1).AddDays(-1);
    List<Entry> Realized=[];
    string WalletName(string id)=>walletLabels.TryGetValue(id,out var name)?name:Tr("Основной");
    string[] Categories(string type)=>(type=="in"?InCats:OutCats)
        .Concat(all.Where(e=>(e.Kind is "tx" or "repeat" && e.Type==type)||
            (e.Kind=="budget"&&type=="out")).Select(e=>e.Category))
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    ComboBox WalletPicker(string current,out Func<string> value)
    {
        string[] ids=["",..all.Where(e=>e.Kind=="wallet").OrderBy(e=>e.Name).Select(e=>e.Id)];
        var picker=Select(ids.Select(WalletName).ToArray(),Array.IndexOf(ids,current));
        value=()=>ids[Math.Max(0,picker.SelectedIndex)];
        return picker;
    }

    ComboBox PaydayPicker()=>Select(Enumerable.Range(1,31).Select(n=>n.ToString(Locale)).ToArray(),prefs.Payday-1);

    void PlanMenu()
    {
        Modal(Tr("План"),Col(3,
            MenuItem("Wallet",Tr("Кошелёк"),Tr("Счёт, карта или наличные"),()=>PlanEdit("wallet")),
            MenuItem("ArrowRightLeft",Tr("Перевод"),Tr("Между своими кошельками"),()=>PlanEdit("move")),
            MenuItem("ChartSpline",Tr("Лимит"),Tr("Бюджет на месяц по категории"),()=>PlanEdit("budget")),
            MenuItem("Target",Tr("Цель"),Tr("Накопления и план взносов"),()=>PlanEdit("goal")),
            MenuItem("CreditCard",Tr("Долг"),Tr("Кому и сколько вернуть"),()=>PlanEdit("debt")),
            MenuItem("RefreshCw",Tr("Регулярная операция"),Tr("Повторять доход или расход"),()=>Edit("repeat"))));
    }

    Control PlanPage()
    {
        var wallets=Finance.Wallets(all,MonthEnd);
        var accounts=Col(8,Heading(Tr("Кошельки"),Add("wallet")));
        foreach(var w in wallets)
        {
            var row=Across("Auto,10,*,8,Auto",Badge("Wallet",accent),Gap(),
                T(WalletName(w.Id),15,ink,570),Gap(),T(Money(w.Amount),15,w.Amount<0?coral:ink,620));
            accounts.Children.Add(Tap(row,()=>WalletDetails(w),null,52,1));
        }
        accounts.Children.Add(Soft(Tr("Перевод"),()=>PlanEdit("move")));
        var movements=all.Where(e=>e.Kind=="move"&&e.Date[..7]==Iso(month)[..7]).OrderByDescending(e=>e.Date).ToList();
        if(movements.Count>0)
        {
            accounts.Children.Add(Rule());
            foreach(var move in movements.Take(limit))accounts.Children.Add(PlanRow(move));
            if(movements.Count>limit)accounts.Children.Add(Link(Tr("Показать ещё"),()=>{limit+=60;Refresh();}));
        }

        Button Add(string kind)=>IconBtn("Plus",()=>PlanEdit(kind),Tr("Добавить"),smallBg,accent,34);
        Control Section(string kind,string title,string hint)
        {
            var rows=Col(6,Heading(title,Add(kind)));
            var set=all.Where(e=>e.Kind==kind).OrderBy(e=>e.Kind=="repeat"?!e.Active:e.Amount==e.Progress)
                .ThenBy(e=>e.Date).ToList();
            if(set.Count==0)rows.Children.Add(Empty(kind=="debt"?"CreditCard":kind=="goal"?"Target":"RefreshCw",hint,()=>PlanEdit(kind)));
            foreach(var item in set.Take(limit))rows.Children.Add(PlanRow(item));
            if(set.Count>limit)rows.Children.Add(Link(Tr("Показать ещё"),()=>{limit+=60;Refresh();}));
            return Card(rows);
        }

        var budget=Col(10,Heading(Tr("Лимиты"),Add("budget")));
        string cutoff=Iso(MonthEnd);
        var limits=Finance.Budgets(all.Where(e=>e.Kind!="tx"||string.CompareOrdinal(e.Date,cutoff)<=0),month);
        if(limits.Count==0)budget.Children.Add(Empty("ChartSpline",Tr("Бюджет на месяц по категории"),()=>PlanEdit("budget")));
        foreach(var used in limits.Take(limit))
        {
            string color=used.Left<0?coral:used.Percent>=80?"#E8A03D":accent;
            var caption=Across("*,Auto",T(CategoryText(used.Budget.Category),15,ink,560),T(Money(used.Spent)+" / "+Money(used.Budget.Amount),13,muted));
            var bar=Progress((double)Math.Min(used.Spent/used.Budget.Amount,1),color);
            var info=T(used.Left<0?Fmt("Сверх лимита · {0}",Money(-used.Left)):Fmt("Осталось · {0}",Money(used.Left)),13,color,540);
            budget.Children.Add(Tap(Col(7,caption,bar,info),()=>PlanEdit("budget",used.Budget),null,79,0));
        }
        if(limits.Count>limit)budget.Children.Add(Link(Tr("Показать ещё"),()=>{limit+=60;Refresh();}));

        var goals=Section("goal",Tr("Цели"),Tr("На что вы копите?"));
        var debts=Section("debt",Tr("Долги"),Tr("Кому и сколько вернуть"));
        var scheduled=Section("repeat",Tr("По расписанию"),Tr("Повторять доход или расход"));
        Control forecast=ForecastCard();
        if(mobile)return Col(14,forecast,Card(accounts),Card(budget),goals,debts,scheduled);
        return Equal(16,Col(16,forecast,Card(budget),goals),Col(16,Card(accounts),debts,scheduled));
    }

    void WalletDetails(WalletBalance w)
    {
        var info=Col(8,T(Money(w.Amount),26,ink,670),T(DisplayDate(MonthEnd,true),13,muted));
        if(all.FirstOrDefault(x=>x.Kind=="wallet"&&x.Id==w.Id) is {} wallet)
            info.Children.Add(Soft(Tr("Изменить"),()=>PlanEdit("wallet",wallet)));
        else info.Children.Add(T(Tr("Здесь хранятся операции без выбранного кошелька."),13,muted,450,true));
        string prefix=Iso(month)[..7];
        var entries=all.Where(e=>e.Date.StartsWith(prefix,StringComparison.Ordinal)&&
             (e.Kind=="tx"&&e.Wallet==w.Id||e.Kind=="move"&&(e.Wallet==w.Id||e.Destination==w.Id)))
             .OrderByDescending(t=>t.Date);
        info.Children.Add(ListRows(entries.Take(60).Select(t=>t.Kind=="tx"?(Control)Operation(t):PlanRow(t)),()=>Edit("tx")));
        Modal(WalletName(w.Id),info);
    }

    Control PlanRow(Entry entry)
    {
        bool goal=entry.Kind=="goal",isMove=entry.Kind=="move",repeat=entry.Kind=="repeat";
        string text=isMove?WalletName(entry.Wallet)+" → "+WalletName(entry.Destination):EntryName(entry);
        string info=entry.Kind switch
        {
            "debt"=>entry.Type=="in"?Tr("Мне должны"):Tr("Я должен"),
            "goal"=>Fmt("Осталось · {0}",Money(entry.Amount-entry.Progress)),
            "repeat"=>entry.Active?Unit(entry):Tr("Пауза"),
            _=>Tr("Перевод")
        };
        bool owing=entry.Kind=="debt"&&entry.Progress<entry.Amount&&Until(entry)<0;
        var line=Across("*,6,Auto",InfoText(text,info+" · "+DateText(Date(entry)),owing?coral:null),Gap(),
            T(Money(entry.Kind=="debt"?entry.Amount-entry.Progress:goal?entry.Progress:entry.Amount),14.5,
                entry.Kind is "repeat" or "debt"?entry.Type=="in"?green:coral:ink,610));
        var row=Col(7,line);
        if(goal||entry.Kind=="debt")row.Children.Add(Progress((double)(entry.Progress/entry.Amount),goal?accent:green));
        return Tap(row,()=>PlanEdit(entry.Kind,entry),null,isMove||repeat?55:74,0);
    }

    Control ForecastCard()
    {
        var forecast=Finance.Forecast(all,Today,prefs.Payday);
        var color=forecast.Free<0?coral:accent;
        var daily=Col(4,T(Tr("В день"),13,muted,510),T(Money(forecast.Daily),mobile?21:24,color,680,true));
        var free=Col(4,T(Tr("Свободно"),13,muted,510),T(Money(forecast.Free),mobile?21:24,ink,680,true));
        return Card(Col(12,Heading(Tr("До зарплаты"),IconBtn("Info",ExplainForecast,Tr("Как считаем"),smallBg,accent,34)),
            T(Fmt("Сегодня — {0} включительно",DisplayDate(forecast.Through,true)),13,muted,490,true),
            Equal(10,free,daily),Rule(),
            Tap(Across("*,Auto",T(Fmt("День зарплаты · {0}",prefs.Payday),14,accent,570),Glyph("Pencil",accent,17)),
                ExplainForecast,null,33,0)));
    }

    void ExplainForecast()
    {
        var due=PaydayPicker();
        var rows=Col(10);
        void Draw()
        {
            rows.Children.Clear();
            if(due.SelectedIndex<0)return;
            var plan=Finance.Forecast(all,Today,due.SelectedIndex+1);
            rows.Children.Add(T(Fmt("Сегодня — {0} включительно",DisplayDate(plan.Through,true)),14,muted,450,true));
            void Detail(string key,decimal amount,bool highlight=false)=>rows.Children.Add(Across("*,10,Auto",
                T(key,14,highlight?ink:muted,highlight?620:480,true),Gap(),T(Money(amount),15,highlight?accent:ink,600)));
            Detail(Tr("Общий баланс"),plan.Cash);
            Detail(Tr("Будущие доходы"),plan.FutureIncome);
            Detail(Tr("Будущие расходы"),-plan.Bills);
            Detail(Tr("Подписки"),-plan.Subscriptions);
            Detail(Tr("Долги к возврату"),-plan.DebtDue);
            Detail(Tr("Уже отложено"),-plan.Saved);
            Detail(Tr("План взносов"),-plan.SavingsPlan);
            rows.Children.Add(Rule());
            Detail(Tr("Свободно"),plan.Free,true);Detail(Tr("В день"),plan.Daily,true);
        }
        due.SelectionChanged+=(_,_)=>Draw();
        Draw();
        Modal(Tr("До зарплаты"),Col(14,Field(Tr("День зарплаты"),due),rows,
            T(Tr("Учитываем операции, взносы, долги и продления до следующей зарплаты. Подписки с пометкой «Отменить» исключены. Если в месяце нет выбранного дня, берём последний."),13,muted,450,true),
            Primary(Tr("Сохранить"),()=>{Change(p=>p.Payday=due.SelectedIndex+1);HideModal();},"Check")));
    }
}
