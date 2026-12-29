using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

    public Ledger(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Directory.CreateDirectory(folder);
        file = Path.Combine(Path.GetFullPath(folder), "ledger.json");
        if (File.Exists(file))
        {
            var book = LedgerJson.Parse(File.ReadAllText(file, Encoding.UTF8), allowLegacy: true);
            book.UpdateDemo();
            Publish(book, LedgerJson.Write(book));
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

    // Keep clocks monotonic even if two writes occur in one tick or another device runs ahead.
    private long Now() => Math.Max(DateTime.UtcNow.Ticks, checked(clock + 1));

    public void Save(Entry e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var value = e.Copy();
        value.Validate();
        lock (gate)
        {
            if (current.Rows.TryGetValue(value.Id, out var old))
            {
                if (old.Value == null) throw new InvalidDataException("Запись уже удалена на другом устройстве.");
                if (old.Value.Kind != value.Kind) throw new InvalidDataException("Тип записи изменить нельзя.");
                if (LedgerJson.Text(old.Value) == LedgerJson.Text(value)) return;
            }
            var next = current.Copy();
            next.Rows[value.Id] = new Change(Now(), value);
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
            var next = current.Copy();
            next.Rows[id] = new Change(Now(), null);
            Commit(next);
        }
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
        ordered = book.Rows.Values.Where(row => row.Value != null)
            .OrderByDescending(row => row.Modified)
            .ThenByDescending(row => DemoNumber(row.Value!.Id))
            .Select(row => row.Value!).ToArray();
        current = book;
        snapshot = text;
        clock = Math.Max(book.ProfileTime, book.Rows.Values.Select(x => x.Modified).DefaultIfEmpty().Max());
    }

    private void Commit(Book next)
    {
        next.UpdateDemo();
        var text = LedgerJson.Write(next);
        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.UTF8.GetBytes(text));
                stream.Flush(flushToDisk: true);
            }
            // Rename on the same volume. A failed write never replaces the last good state.
            File.Move(temporary, file, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        Publish(next, text);
    }
}
