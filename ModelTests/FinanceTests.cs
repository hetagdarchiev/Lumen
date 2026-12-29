using Lumen;
using System.Text.Json.Nodes;

internal static class FinanceTests
{
    internal static void Run(Func<string> folder, Action<bool,string> check, Action<Action,string> reject)
    {
        var path = folder();
        var a = new Ledger(path);
        a.ClearExamples();
        var b = new Ledger(folder());
        var legacy = a.Snapshot();
        var card = new Entry { Kind="wallet", Date="2024-01-01", Name="Card", Amount=1000 };
        a.Save(card);
        var move = new Entry { Kind="move", Date="2024-02-01", Name="ATM", Wallet=card.Id, Destination="", Amount=100 };
        a.Save(move);
        var expense = new Entry { Date="2024-02-29", Name="Fruit", Wallet=card.Id, Amount=200.25m, Category="Food" };
        a.Save(expense);
        var limit = new Entry { Kind="budget", Date="2024-02-01", Name="Food", Category="Food", Amount=500 };
        a.Save(limit);
        var later = limit.Copy(); later.Id="budget-future";later.Amount=300; later.Date="2024-04-01";a.Save(later);
        var year = new DateTime(2024,2,29);
        var wallets = Finance.Wallets(a.Entries,year);
        check(wallets.Single(w=>w.Id==card.Id).Amount==699.75m && wallets.Single(w=>w.Id=="").Amount==100 &&
            wallets.Sum(w=>w.Amount)==Finance.Balance(a.Entries,year), "transfer affects wallets but not total");
        check(Finance.Balance(a.Entries,year.AddDays(-1))==1000 &&
            Finance.Balance(a.Entries,new(2023,12,1))==0,"future rows and opening balances use their value date");
        check(Finance.Budgets(a.Entries,year).Single().Left==299.75m &&
            Finance.Budgets(a.Entries,year.AddMonths(1)).Single().Left==500 &&
            Finance.Budgets(a.Entries,year.AddMonths(2)).Single().Left==300, "category limit takes effect from chosen month");
        reject(()=>a.Save(new Entry{Kind="move",Name="Bad",Amount=1}),"cannot transfer within a wallet");
        reject(()=>a.Delete(card.Id),"preserve accounts with movements");
        reject(()=>a.Save(new Entry{Kind="budget",Name="Food", Category="food",Amount=1,Date=limit.Date}),"reject duplicate category limits");
        reject(()=>a.Save(new Entry{Kind="goal", Name="Bad",Amount=10,Progress=5,Plan=6}),"goal cannot reserve more than target");
        reject(()=>a.Save(new Entry{Kind="debt", Name="Bad",Amount=10,Progress=-1}),"debt paid amount is bounded");

        var p=a.Profile; p.Payday=31;p.Theme="auto";p.Accent="#11ab98";a.Save(p);
        var goal=new Entry { Kind="goal", Date="2027-01-01",Name="Trip",Amount=125,Progress=40,Plan=50 };
        a.Save(goal);
        a.Save(new Entry { Kind="debt", Date="2024-03-20",Name="I owe",Amount=40,Progress=20 });
        a.Save(new Entry { Kind="debt", Type="in", Date="2024-03-20",Name="Owed",Amount=300 });
        a.Save(new Entry { Kind="subs", Name="Annual",Date="2024-03-01", Amount=25, Period="year",Wallet=card.Id });
        a.Save(new Entry { Kind="subs", Name="Trial",Date="2024-03-30",Amount=3,Action="cancel" });
        a.Save(new Entry { Kind="subs", Name="Weekly", Date="2024-03-02",Amount=10,Period="week" });
        a.Save(new Entry { Type="in", Name="Payday", Date="2024-03-31",Amount=999 });
        a.Save(new Entry { Kind="tx", Name="Future", Date="2024-03-04", Amount=10 });
        var outlook=Finance.Forecast(a.Entries,year,31);
        check(outlook.Through==new DateTime(2024,3,30) && outlook.Days==31 && outlook.FutureIncome==0 &&
            outlook.Subscriptions==75 && outlook.Bills==10 && outlook.DebtDue==20 &&
            outlook.Saved==40 && outlook.SavingsPlan==50 && outlook.Free==604.75m &&
            outlook.Daily==19.50m, "forecast accounts for five weekly charges, goals, debts, bills and excludes payday");
        check(Finance.NextPayday(new(2024,2,1),31)==year && Finance.NextPayday(new(2023,2,5),31)==new DateTime(2023,2,28),
            "payday clamps in February without drifting");
        check(Finance.Forecast([goal],year,31).Daily==0,"a deficit has no spendable daily balance");
        var compare=Finance.Compare([new(){Name="A",Amount=10,Date="2024-01-10"},
            new(){Name="B",Amount=15,Date="2024-02-10"},new(){Name="Later",Amount=1,Date="2024-01-31"}],new DateTime(2024,2,10));
        check(compare.Single().Percentage==50,"analytics compare equivalent date ranges");
        b.Merge(a.Snapshot());
        check(b.Snapshot()==a.Snapshot() && new Ledger(path).Snapshot()==b.Snapshot() &&
            b.Profile.Payday==31 && b.Entries.Single(e=>e.Kind=="goal").Plan==50, "v2 finance snapshot converges and reopens");
        var tampered=JsonNode.Parse(b.Snapshot())!;
        tampered["goal"]![0]!["progress"]=130;
        reject(()=>b.Import(tampered.ToJsonString()),"reject invalid goal in import");
        b.Import(legacy);
        check(b.Snapshot()==a.Snapshot(),"legacy import preserves new financial fields");

        // Two separate IDs can describe the same monthly limit after an offline edit.
        var leftPath=folder();
        var left=new Ledger(leftPath);left.ClearExamples();
        var right=new Ledger(folder());right.Merge(left.Snapshot());
        var february=new Entry { Kind="budget", Date="2024-02-01", Name="Travel", Category="Travel", Amount=440 };
        var march=new Entry { Kind="budget", Date="2024-03-01", Name="Travel", Category="Travel", Amount=715 };
        var parallel=new Entry { Kind="budget", Date="2024-03-01", Name="TRAVEL", Category="TRAVEL", Amount=550 };
        left.Save(february);left.Save(march);
        right.Save(parallel);
        var leftOffline=left.Snapshot();var rightOffline=right.Snapshot();
        left.Merge(rightOffline);right.Merge(leftOffline);
        var start=new DateTime(2024,3,1);
        Entry VisibleLimit(Ledger db) => Finance.Budgets(db.Entries,start).Single().Budget;
        var active=VisibleLimit(left);
        var other=active.Id==march.Id?parallel:march;
        check(active.Id==VisibleLimit(right).Id && left.Snapshot()==right.Snapshot(),"offline limits for the same month converge");
        reject(()=>left.SaveEdit(other.Copy(),other),"unchanged stale limit form detects an offline winner");
        var revised=active.Copy();revised.Amount=620;
        left.SaveEdit(revised,active);
        right.Merge(left.Snapshot());
        check(VisibleLimit(right).Amount==620 && left.Snapshot()==right.Snapshot(),"can revise a merged category limit");
        check(left.Entries.Count(e=>e.Kind=="budget")==2 && Finance.Budgets(left.Entries,start.AddMonths(-1)).Single().Budget.Amount==440,
            "editing a merged limit keeps the previous month");
        reject(()=>right.SaveEdit(other.Copy(),other),"losing offline limit cannot be saved from a stale form");
        right.DeleteEdit(VisibleLimit(right));
        left.Merge(right.Snapshot());left.Merge(leftOffline);left.Merge(rightOffline);
        check(VisibleLimit(left).Amount==440 && new Ledger(leftPath).Snapshot()==left.Snapshot(),
            "old offline limits cannot reappear after edit and deletion");
        var fromBackup=new Ledger(folder());
        fromBackup.Import(rightOffline);fromBackup.Import(leftOffline);
        check(fromBackup.Entries.Count(e=>e.Kind=="budget")==2 && VisibleLimit(fromBackup).Id==active.Id,
            "backup imports expose just the selected limit");
        reject(()=>fromBackup.DeleteEdit(other),"stale delete cannot remove the latest limit");
        fromBackup.DeleteEdit(VisibleLimit(fromBackup));
        fromBackup.Merge(leftOffline);fromBackup.Merge(rightOffline);
        check(VisibleLimit(fromBackup).Id==february.Id,"deleting a merged limit directly also clears competing offline records");

        var first=new DateTime(DateTime.Today.Year+1,1,31);
        var rule=new Entry{Kind="repeat",Name="Payroll",Type="in",Wallet=card.Id,Date=Entry.Iso(first),Amount=400};
        a.Save(rule);b.Merge(a.Snapshot());
        var when=first.AddMonths(2);
        check(a.PostDue(when) && b.PostDue(when) && !a.PostDue(when),"recurring payments catch up once");
        a.Merge(b.Snapshot());b.Merge(a.Snapshot());
        var payroll=a.Entries.Where(x=>x.Kind=="tx"&&x.Name==rule.Name).OrderBy(x=>x.Date).ToArray();
        check(payroll.Length==3 && payroll.All(e=>e.Type=="in"&&e.Wallet==card.Id) &&
            payroll[1].Date==Entry.Iso(first.AddMonths(1)) && payroll[2].Date==Entry.Iso(when) &&
            a.Snapshot()==b.Snapshot(),"offline recurring operations deduplicate and restore month-end anchor");
        a.Delete(payroll[0].Id);
        a.Save(rule);
        check(a.PostDue(when) && a.Entries.All(e=>e.Id!=payroll[0].Id),"deleted recurring charge stays deleted on replay");
        var dueNow=new Entry{Kind="repeat",Name="Internet",Date=Entry.Iso(DateTime.Today),Amount=50};
        a.Save(dueNow);
        check(a.Entries.Count(e=>e.Kind=="tx"&&e.Name==dueNow.Name)==1,"due rule inserted atomically");
    }
}
