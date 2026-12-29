using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Lumen;

internal sealed record Change(long Modified, Entry? Value);

internal sealed class Book
{
    internal Profile Settings = new();
    internal long ProfileTime;
    internal SortedDictionary<string, Change> Rows = new(StringComparer.Ordinal);

    internal Book Copy() => new()
    {
        Settings = Settings.Copy(),
        ProfileTime = ProfileTime,
        Rows = new(Rows, StringComparer.Ordinal)
    };

    internal static bool IsExample(string id) => id.StartsWith("demo-", StringComparison.Ordinal);

    internal bool RemoveExamples(long time)
    {
        bool changed = false;
        foreach (var id in Rows.Keys.Where(IsExample).ToArray())
        {
            if (Rows[id].Value == null) continue;
            Rows[id] = new Change(time, null);
            changed = true;
        }
        return changed;
    }

    internal void UpdateDemo() =>
        Settings.Demo = Rows.Any(item => IsExample(item.Key) && item.Value.Value != null);
}

/// <summary>One instance per app. The UI and sync transport can use it concurrently.</summary>
public sealed class Ledger
{
    private readonly object gate = new();
    private readonly string file;
    private Book current = new();
    private Entry[] ordered = [];
    private string snapshot = "";
    private long clock;

    internal LocalVault? Vault { get; }
    internal event Action? Committed;
    public bool PrivateNotifications => Vault?.RequiresPin==true || Profile.Privacy;
    public bool AutoPostDeferred {get;private set;}
    public Ledger(string folder, LocalVault? vault=null)
    {
        Vault = vault;
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Directory.CreateDirectory(folder);
        file = Path.Combine(Path.GetFullPath(folder), "ledger.json");
        if (File.Exists(file))
        {
            var raw = vault == null ? File.ReadAllText(file, Encoding.UTF8) : Encoding.UTF8.GetString(vault.Read(file));
            var book = LedgerJson.Parse(raw, allowLegacy: true);
            book.UpdateDemo();
            Publish(book, LedgerJson.Write(book));
            // A full journal or read-only disk must not make previously
            // verified records inaccessible. Leave the schedule untouched.
            try { PostDue(DateTime.Today); }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException)
            { AutoPostDeferred=true; }
        }
        else Commit(Examples.Build(DateTime.Today));
    }

    public List<Entry> Entries
    {
        get
        {
            lock (gate) return ordered.Select(row => row.Copy()).ToList();
        }
    }

    public Profile Profile { get { lock (gate) return current.Settings.Copy(); } }

    // Copy a consistent pair of profile and rows only when a commit changed the
    // immutable snapshot. Navigating inside the same book needs no deep copy.
    internal bool ReadChanges(ref string? version,ref Profile profile,ref List<Entry> entries)
    {
        lock(gate)
        {
            if(ReferenceEquals(version,snapshot))return false;
            profile=current.Settings.Copy();
            entries=ordered.Select(item=>item.Copy()).ToList();
            version=snapshot;
            return true;
        }
    }

    // Keep clocks monotonic even if two writes occur in one tick or another device runs ahead.
    private long Now() => Math.Max(DateTime.UtcNow.Ticks, checked(clock + 1));

    private static InvalidDataException Conflict() =>
        new("Запись изменена на другом устройстве. Откройте её заново.");

    // Called with gate held. Compare only the persisted fields of this kind.
    private Entry RequireCurrent(Entry original)
    {
        ArgumentNullException.ThrowIfNull(original);
        var expected = original.Copy();
        expected.Validate();
        if (!current.Rows.TryGetValue(expected.Id, out var row) || row.Value == null)
            throw new InvalidDataException("Запись уже удалена на другом устройстве.");
        if (row.Value.Kind == "budget" && !ordered.Any(e => e.Id == expected.Id)) throw Conflict();
        if (row.Value.Kind != expected.Kind || LedgerJson.Text(row.Value) != LedgerJson.Text(expected))
            throw Conflict();
        return row.Value;
    }

    // A category has one effective limit for each start month. Two devices
    // can independently create that limit with different IDs while offline.
    // Keep both source rows for sync until the user edits or deletes the limit.
    private static string BudgetKey(Entry budget) => budget.Date[..7] + budget.Category;

    private void ResolveBudget(Book next, Entry previous, long stamp)
    {
        if (!ordered.Any(e => e.Id == previous.Id)) throw Conflict();
        var key = BudgetKey(previous);
        foreach (var (id, row) in current.Rows)
            if (id != previous.Id && row.Value is { Kind: "budget" } other &&
                string.Equals(key, BudgetKey(other), StringComparison.OrdinalIgnoreCase))
                next.Rows[id] = new Change(stamp, null);
    }

    public void Save(Entry e) => SaveEntry(e, null, checkOriginal: false);

    /// <summary>Save a form only if its source is unchanged. A null original means insert.</summary>
    public void SaveEdit(Entry value, Entry? original) => SaveEntry(value, original, checkOriginal: true);

    private void SaveEntry(Entry e, Entry? original, bool checkOriginal)
    {
        ArgumentNullException.ThrowIfNull(e);
        var value = e.Copy();
        value.Validate();
        lock (gate)
        {
            if (original != null && RequireCurrent(original).Id != value.Id) throw Conflict();
            if (current.Rows.TryGetValue(value.Id, out var old))
            {
                if (old.Value == null) throw new InvalidDataException("Запись уже удалена на другом устройстве.");
                if (checkOriginal && original == null) throw Conflict();
                if (old.Value.Kind != value.Kind) throw new InvalidDataException("Тип записи изменить нельзя.");
                if (LedgerJson.Text(old.Value) == LedgerJson.Text(value)) return;
            }
            var next = current.Copy();
            if (value.Kind == "budget" && ordered.Any(b => b.Kind == "budget" &&
                b.Id != value.Id && string.Equals(BudgetKey(b), BudgetKey(value), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Для этой категории уже есть лимит на выбранный месяц.");
            if (value.Kind is "move" or "tx" or "repeat" or "subs")
            {
                EnsureWallet(value.Wallet);
                if(value.Kind == "move") EnsureWallet(value.Destination);
            }
            var stamp = Now();
            if (old?.Value is { Kind: "budget" } prior) ResolveBudget(next, prior, stamp);
            next.Rows[value.Id] = new Change(stamp, value);
            if (value.Kind == "repeat") Finance.Post(next,DateTime.Today,Now());
            Commit(next);
        }
    }

    void EnsureWallet(string id)
    {
        if (id.Length > 0 && (!current.Rows.TryGetValue(id,out var c) || c.Value?.Kind != "wallet"))
            throw new InvalidDataException("Кошелёк больше не доступен.");
    }

    public bool PostDue(DateTime today)
    {
        string cutoff=Entry.Iso(today);
        lock (gate)
        {
            if (!ordered.Any(r => r.Kind == "repeat" && r.Active && string.CompareOrdinal(r.Date,cutoff) <= 0))
            { AutoPostDeferred=false;return false; }
            var next=current.Copy();
            if (!Finance.Post(next,today,Now())) return false;
            Commit(next);
            AutoPostDeferred=false;
            return true;
        }
    }

    // Both devices may renew the same term while offline. Use the original due
    // date, not the local payment date, so the two expenses merge as one row.
    private static string RenewalExpenseId(string subscriptionId, string dueDate)
    {
        var key = Encoding.UTF8.GetBytes($"Lumen/renewal/v1\n{subscriptionId}\n{dueDate}");
        var prefix = Book.IsExample(subscriptionId) ? "demo-renew-" : "renew-";
        return prefix + Convert.ToHexStringLower(SHA256.HashData(key));
    }

    /// <summary>Advance one subscription and, optionally, record its payment in the same commit.</summary>
    public void Renew(Entry original, bool recordExpense)
    {
        lock (gate)
        {
            var subscription = RequireCurrent(original).Copy();
            if (subscription.Kind != "subs" || !subscription.Active)
                throw new InvalidDataException("Добавьте активную подписку");
            string dueDate = subscription.Date;
            subscription.Date = subscription.NextDate;
            subscription.Action = "renew";
            subscription.Validate();

            var next = current.Copy();
            var stamp = Now();
            next.Rows[subscription.Id] = new Change(stamp, subscription);
            if (recordExpense)
            {
                var expense = new Entry
                {
                    Id = RenewalExpenseId(subscription.Id, dueDate),
                    Name = subscription.Name,
                    Wallet = subscription.Wallet,
                    Category = "Подписки",
                    Amount = subscription.Amount
                };
                // Never overwrite an imported row or resurrect an explicitly deleted payment.
                if (next.Rows.ContainsKey(expense.Id)) throw Conflict();
                expense.Validate();
                next.Rows.Add(expense.Id, new Change(stamp, expense));
            }
            Commit(next);
        }
    }

    public void Save(Profile p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var value = p.Copy();
        value.Validate();
        lock (gate)
        {
            // Demo is derived from live records, not an independently editable setting.
            if (LedgerJson.Text(value) == LedgerJson.Text(current.Settings)) return;
            var next = current.Copy();
            next.Settings = value;
            next.ProfileTime = Now();
            Commit(next);
        }
    }

    public void Delete(string id)
    {
        if (!Entry.ValidId(id)) throw new InvalidDataException("Неверный идентификатор записи.");
        lock (gate)
        {
            if (current.Rows.TryGetValue(id, out var old) && old.Value == null) return;
            DeleteCurrent(id);
        }
    }

    public void DeleteEdit(Entry original)
    {
        lock (gate) DeleteCurrent(RequireCurrent(original).Id);
    }

    private void DeleteCurrent(string id)
    {
        if (current.Rows.TryGetValue(id,out var entry) && entry.Value?.Kind == "wallet" &&
            ordered.Any(e => e.Kind is "tx" or "subs" or "repeat" or "move" && e.Wallet == id ||
                e.Kind == "move" && e.Destination == id))
            throw new InvalidDataException("Сначала перенесите записи из этого кошелька.");
        var next = current.Copy();
        var stamp = Now();
        if (entry?.Value is { Kind: "budget" } budget) ResolveBudget(next, budget, stamp);
        next.Rows[id] = new Change(stamp, null);
        Commit(next);
    }

    public void ClearExamples()
    {
        lock (gate)
        {
            var next = current.Copy();
            if (next.RemoveExamples(Now())) Commit(next);
        }
    }

    public string Snapshot() { lock (gate) return snapshot; }
    public string Export() => Snapshot();
    public bool Merge(string json) => Apply(json, false);
    public void Import(string json) => Apply(json, true);

    private bool Apply(string json, bool allowLegacy)
    {
        if (json == Snapshot()) return false;
        var incoming = LedgerJson.Parse(json, allowLegacy);
        lock (gate)
        {
            var next = current.Copy();
            bool changed = false;
            if (incoming.ProfileTime > next.ProfileTime ||
                (incoming.ProfileTime == next.ProfileTime &&
                 string.CompareOrdinal(LedgerJson.Text(incoming.Settings), LedgerJson.Text(next.Settings)) > 0))
            {
                next.Settings = incoming.Settings;
                next.ProfileTime = incoming.ProfileTime;
                changed = true;
            }
            foreach (var (id, row) in incoming.Rows)
            {
                if (next.Rows.TryGetValue(id, out var local) && !Wins(row, local)) continue;
                next.Rows[id] = row;
                changed = true;
            }
            // A legacy backup with demo=false has no explicit deletion markers.
            if (!incoming.Settings.Demo) changed |= next.RemoveExamples(1);
            if (changed)
            {
                long latest = Math.Max(next.ProfileTime,next.Rows.Values.Select(c=>c.Modified).DefaultIfEmpty().Max());
                Finance.Post(next,DateTime.Today,Math.Max(Now(), latest+1));
            }
            if (changed) Commit(next);
            return changed;
        }
    }

    private static bool Wins(Change remote, Change local)
    {
        // IDs are never reused. Even a clock-skewed stale editor cannot resurrect a deletion.
        if (remote.Value == null || local.Value == null)
            return remote.Value == null && (local.Value != null || remote.Modified > local.Modified);
        if (remote.Modified != local.Modified) return remote.Modified > local.Modified;
        // A tie must resolve identically in both directions without generating another edit.
        return string.CompareOrdinal(LedgerJson.Text(remote.Value), LedgerJson.Text(local.Value)) > 0;
    }

    private void Publish(Book book, string text)
    {
        static int DemoNumber(string id) =>
            Book.IsExample(id) && int.TryParse(id.AsSpan(5), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int index) ? index : 0;
        // The views sort by date with a stable sort. Use the newest edit for equal dates.
        // Rows is sorted by ID, so a timestamp tie resolves the same way on
        // every device even when the offline journals arrive in reverse order.
        var limits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ordered = book.Rows.Values.Where(row => row.Value != null)
            .OrderByDescending(row => row.Modified)
            .ThenByDescending(row => DemoNumber(row.Value!.Id))
            .Select(row => row.Value!)
            .Where(item => item.Kind != "budget" || limits.Add(BudgetKey(item))).ToArray();
        current = book;
        snapshot = text;
        clock = Math.Max(book.ProfileTime, book.Rows.Values.Select(x => x.Modified).DefaultIfEmpty().Max());
    }

    private void Commit(Book next)
    {
        next.UpdateDemo();
        var text = LedgerJson.Write(next);
        var data=Encoding.UTF8.GetBytes(text);
        if(Vault==null)LocalVault.WriteAtomic(file,data);
        else Vault.Write(file,data);
        Publish(next, text);
        Committed?.Invoke();
    }
}
