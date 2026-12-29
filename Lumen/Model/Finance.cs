using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Lumen;

public sealed record WalletBalance(string Id, string Name, decimal Amount);
public sealed record BudgetUsage(Entry Budget, decimal Spent)
{
    public decimal Left => Budget.Amount - Spent;
    public decimal Percent => decimal.Round(100m * Spent / Budget.Amount, 1);
}
public sealed record SpendingChange(string Category, decimal ThisMonth, decimal PreviousMonth)
{
    public decimal? Percentage => PreviousMonth == 0 ? null
        : decimal.Round((ThisMonth - PreviousMonth) * 100m / PreviousMonth, 1, MidpointRounding.AwayFromZero);
}

public sealed record Outlook(DateTime Through, int Days, decimal Cash, decimal FutureIncome,
    decimal Bills, decimal Subscriptions, decimal DebtDue, decimal Saved, decimal SavingsPlan)
{
    public decimal Free => Cash + FutureIncome - Bills - Subscriptions - DebtDue - Saved - SavingsPlan;
    public decimal Daily => Math.Max(0, decimal.Floor(Free * 100m / Days) / 100m);
}

/// <summary>Local projections in the profile currency. Dates are local calendar dates.
/// Moves are balance-neutral. Future rows are plans until their value date arrives.</summary>
public static class Finance
{
    static bool By(Entry item, string date) => string.CompareOrdinal(item.Date, date) <= 0;
    public static decimal Balance(IEnumerable<Entry> items, DateTime asOf)
    {
        string date = Entry.Iso(asOf);
        return items.Where(e => e.Kind is "wallet" or "tx" && By(e, date))
            .Sum(e => e.Kind == "wallet" || e.Type == "in" ? e.Amount : -e.Amount);
    }

    public static List<WalletBalance> Wallets(IReadOnlyCollection<Entry> items, DateTime asOf)
    {
        string date = Entry.Iso(asOf);
        var wallets = items.Where(e => e.Kind == "wallet").OrderBy(e => e.Name)
            .ToDictionary(e => e.Id, e => new WalletBalance(e.Id, e.Name, By(e, date) ? e.Amount : 0));
        wallets[""] = new("", "", 0);
        // Keep orphaned remote transactions in the primary wallet if a wallet was
        // deleted on another device. Its ID is retained in the original records.
        void Add(string id, decimal amount)
        {
            if (!wallets.TryGetValue(id, out var wallet)) wallet = wallets[""];
            wallets[wallet.Id] = wallet with { Amount = wallet.Amount + amount };
        }
        foreach (var e in items)
        {
            if (!By(e,date)) continue;
            if (e.Kind == "tx") Add(e.Wallet, e.Type == "in" ? e.Amount : -e.Amount);
            if (e.Kind == "move") { Add(e.Wallet, -e.Amount); Add(e.Destination, e.Amount); }
        }
        return [wallets[""], ..wallets.Values.Where(w => w.Id != "")];
    }

    public static List<BudgetUsage> Budgets(IEnumerable<Entry> items, DateTime month)
    {
        string prefix = Entry.Iso(month)[..7];
        var spent = new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase);
        var limits = new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in items)
        {
            if (e.Kind == "tx" && e.Type == "out" && e.Date.StartsWith(prefix,StringComparison.Ordinal))
                spent[e.Category] = spent.GetValueOrDefault(e.Category) + e.Amount;
            // Each limit takes effect in its start month and carries forward until replaced.
            if (e.Kind == "budget" && string.CompareOrdinal(e.Date[..7],prefix) <= 0 &&
                (!limits.TryGetValue(e.Category, out var prior) || string.CompareOrdinal(prior.Date,e.Date) < 0))
                limits[e.Category] = e;
        }
        return limits.Values.Select(limit => new BudgetUsage(limit, spent.GetValueOrDefault(limit.Category)))
            .OrderByDescending(b => b.Percent).ThenBy(b => b.Budget.Category).ToList();
    }

    public static List<SpendingChange> Compare(IEnumerable<Entry> items, DateTime through)
    {
        DateTime first = new(through.Year, through.Month, 1);
        DateTime previous = first.AddMonths(-1);
        DateTime last = through.Date == first.AddMonths(1).AddDays(-1)
            ? first.AddDays(-1) : through.AddMonths(-1);
        string now = Entry.Iso(through), then = Entry.Iso(last);
        string start = Entry.Iso(first), before = Entry.Iso(previous);
        return items.Where(t => t.Kind == "tx" && t.Type == "out" &&
                string.CompareOrdinal(t.Date,before) >= 0 && By(t,now) &&
                (By(t,then) || string.CompareOrdinal(t.Date,start) >= 0))
            .GroupBy(e => e.Category, StringComparer.OrdinalIgnoreCase)
            .Select(g => new SpendingChange(g.Key, g.Where(t => !By(t,then)).Sum(t=>t.Amount),
                g.Where(t => By(t,then)).Sum(t=>t.Amount)))
            .OrderByDescending(c => Math.Abs(c.ThisMonth - c.PreviousMonth))
            .ThenBy(c => c.Category).ToList();
    }

    public static DateTime NextPayday(DateTime today, int payday)
    {
        if (payday is < 1 or > 31) throw new ArgumentOutOfRangeException(nameof(payday));
        var first = new DateTime(today.Year,today.Month,1);
        DateTime Day(DateTime start) => start.AddDays(Math.Min(payday,DateTime.DaysInMonth(start.Year,start.Month))-1);
        var date = Day(first);
        return date > today.Date ? date : Day(first.AddMonths(1));
    }

    // Forecast from today through the day BEFORE payday. Cover up to one month
    // including multiple weekly renewals. A planned cancellation is not a payment.
    public static Outlook Forecast(IReadOnlyCollection<Entry> entries, DateTime today, int payday)
    {
        today = today.Date;
        var end = NextPayday(today, payday);
        string now = Entry.Iso(today), last = Entry.Iso(end.AddDays(-1));
        decimal income=0, bills=0, subs=0, debt=0, saved=0, plan=0;
        foreach (var e in entries)
        {
            if (e.Kind == "goal") { saved += e.Progress; plan += e.Plan; }
            if (!By(e,last)) continue;
            if (e.Kind == "tx" && !By(e,now))
            {
                if (e.Type == "in") income+=e.Amount;
                else bills+=e.Amount;
            }
            if (e.Kind == "debt" && e.Type == "out") debt += e.Amount - e.Progress;
            if (e.Kind is not ("subs" or "repeat") || !e.Active ||
                e.Kind == "subs" && e.Action == "cancel") continue;
            var charge=e.Copy();
            // Count an overdue subscription once as outstanding. Never infer that
            // months of arrears have actually been charged by the third party.
            for (int i=0; i<6 && By(charge,last); i++)
            {
                if (e.Kind == "subs") subs += e.Amount;
                else if (e.Type == "in") income += e.Amount;
                else bills += e.Amount;
                if (string.CompareOrdinal(charge.Date,now)<0) break;
                charge.Date=charge.NextDate;
            }
        }
        return new(end.AddDays(-1), (end-today).Days, Balance(entries,today), income,
            bills, subs, debt, saved, plan);
    }

    internal static string OccurrenceId(string id,string due)
    {
        var key=Encoding.UTF8.GetBytes("Lumen/repeat/v1\n" + id + "\n" + due);
        return (Book.IsExample(id) ? "demo-repeat-" : "repeat-") + Convert.ToHexStringLower(SHA256.HashData(key));
    }

    internal static bool Post(Book next, DateTime today, long stamp)
    {
        string day=Entry.Iso(today);
        bool applied=false;
        int count=0;
        foreach(var row in next.Rows.Values.Where(r=>r.Value is { Kind:"repeat", Active:true }).ToArray())
        {
            var rule=row.Value!.Copy();
            if (!By(rule,day)) continue;
            while(By(rule,day))
            {
                if (++count>20000) throw new InvalidDataException("Слишком большой объём данных для Люмена.");
                string id=OccurrenceId(rule.Id,rule.Date);
                // Existing or intentionally deleted occurrences must not be overwritten.
                if (!next.Rows.ContainsKey(id))
                {
                    var item=new Entry { Id=id, Name=rule.Name, Date=rule.Date, Amount=rule.Amount,
                        Type=rule.Type, Wallet=rule.Wallet, Category=rule.Category, Note=rule.Note };
                    item.Validate();
                    next.Rows.Add(id,new Change(stamp,item));
                }
                rule.Date=rule.NextDate;
            }
            next.Rows[rule.Id]=new Change(stamp,rule);
            applied=true;
        }
        return applied;
    }
}
