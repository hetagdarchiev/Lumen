using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Lumen;

// Read historical v1 backups. Emit v2 only when a v1 reader could lose fields.
// A manual codec keeps the file small, trim-safe and independent of a platform serializer.
internal static class LedgerJson
{
    private const int MaxLength = 5_000_000;
    private const int MaxRows = 20_000;
    private static readonly string[] LegacyKinds = ["tx", "subs", "tasks"];
    private static readonly string[] Kinds = [..LegacyKinds, "wallet", "move", "repeat", "budget", "goal", "debt"];
    private static readonly JsonWriterOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Encode(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer, Options)) write(json);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    internal static string Text(Profile p) => Encode(w => ProfileFields(w, p));
    internal static string Text(Entry e) => Encode(w => EntryFields(w, e));

    private static void ProfileFields(Utf8JsonWriter w, Profile p)
    {
        w.WriteStartObject();
        w.WriteString("name", p.Name);
        w.WriteString("currency", p.Currency);
        w.WriteString("theme", p.Theme);
        w.WriteString("accent", p.Accent);
        w.WriteBoolean("privacy", p.Privacy);
        w.WriteBoolean("compact", p.Compact);
        w.WriteBoolean("wallpaper", p.Wallpaper);
        w.WriteBoolean("notifications", false);
        if (p.Payday != 1) w.WriteNumber("payday", p.Payday);
        w.WriteEndObject();
    }

    private static void EntryFields(Utf8JsonWriter w, Entry e)
    {
        w.WriteStartObject();
        w.WriteString("id", e.Id);
        w.WriteString("name", e.Name);
        w.WriteString("date", e.Date);
        if (e.Kind != "tasks") w.WriteNumber("amount", decimal.Truncate(100m * e.Amount) / 100m);
        if (e.Kind != "subs") w.WriteString("note", e.Note);
        if (e.Kind is "tx" or "repeat" or "subs" or "move" && e.Wallet != "") w.WriteString("wallet", e.Wallet);
        switch (e.Kind)
        {
            case "move":
                w.WriteString("destination", e.Destination);
                break;
            case "budget":
                w.WriteString("category", e.Category);
                break;
            case "goal":
                w.WriteNumber("progress", e.Progress);
                w.WriteNumber("plan", e.Plan);
                break;
            case "debt":
                w.WriteString("type", e.Type);
                w.WriteNumber("progress", e.Progress);
                break;
            case "repeat":
                w.WriteString("period", e.Period);
                w.WriteNumber("anchor", e.Anchor);
                w.WriteBoolean("active", e.Active);
                goto case "tx";
            case "tx":
                w.WriteString("type", e.Type);
                w.WriteString("category", e.Category);
                break;
            case "subs":
                w.WriteString("period", e.Period);
                w.WriteString("action", e.Action);
                w.WriteBoolean("active", e.Active);
                w.WriteNumber("lead", e.Lead);
                w.WriteNumber("anchor", e.Anchor);
                break;
            case "tasks":
                w.WriteString("time", e.Time);
                w.WriteString("priority", e.Priority);
                w.WriteBoolean("done", e.Done);
                break;
        }
        w.WriteEndObject();
    }

    internal static string Write(Book book)
    {
        if (book.Rows.Values.Count(r => r.Value != null) > MaxRows) throw TooLarge();
        bool modern = book.Settings.Payday != 1 || book.Settings.Theme is "oled" or "auto" ||
            book.Settings.Currency is not ("RUB" or "USD" or "EUR" or "KZT" or "BYN" or "UAH" or "GEL" or "UZS") ||
            book.Settings.Accent is not ("mint" or "blue" or "lilac" or "amber") ||
            book.Rows.Values.Any(r => r.Value is { } e &&
                (!LegacyKinds.Contains(e.Kind) || e.Kind is "tx" or "subs" && e.Wallet != ""));
        var text = Encode(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("version", modern ? 2 : 1);
            w.WriteBoolean("demo", book.Settings.Demo);
            w.WritePropertyName("settings");
            ProfileFields(w, book.Settings);
            foreach (string kind in modern ? Kinds : LegacyKinds)
            {
                w.WriteStartArray(kind);
                foreach (var row in book.Rows.Values)
                    if (row.Value?.Kind == kind) EntryFields(w, row.Value);
                w.WriteEndArray();
            }
            w.WriteStartObject("_lumen");
            w.WriteNumber("version", 1);
            w.WriteNumber("profile", book.ProfileTime);
            foreach (bool deleted in new[] { false, true })
            {
                w.WriteStartObject(deleted ? "deleted" : "modified");
                foreach (var (id, change) in book.Rows)
                    if ((change.Value == null) == deleted) w.WriteNumber(id, change.Modified);
                w.WriteEndObject();
            }
            w.WriteEndObject();
            w.WriteEndObject();
        });
        if (text.Length > MaxLength) throw TooLarge();
        return text;
    }

    private static InvalidDataException TooLarge() => new("Слишком большой объём данных для Люмена.");
    private static InvalidDataException Invalid() => new("Проверьте формат и целостность копии Люмена.");
    private static string Str(JsonElement obj, string key) => obj.GetProperty(key).GetString() ?? throw Invalid();
    private static long Stamp(JsonElement item)
    {
        long time = item.GetInt64();
        return time >= 0 && time < DateTime.MaxValue.Ticks ? time : throw Invalid();
    }

    private static Entry ReadEntry(string kind, JsonElement v)
    {
        var e = new Entry
        {
            Kind = kind, Id = Str(v, "id"), Name = Str(v, "name"), Date = Str(v, "date")
        };
        if (kind != "tasks") e.Amount = v.GetProperty("amount").GetDecimal();
        if (kind != "subs") e.Note = Str(v, "note");
        if (kind is "tx" or "subs" or "move" or "repeat" && v.TryGetProperty("wallet", out _))
            e.Wallet = Str(v, "wallet");
        switch (kind)
        {
            case "move":
                e.Destination = Str(v, "destination");
                break;
            case "budget":
                e.Category = Str(v, "category");
                break;
            case "goal":
                e.Progress = v.GetProperty("progress").GetDecimal();
                e.Plan = v.GetProperty("plan").GetDecimal();
                break;
            case "debt":
                e.Type = Str(v, "type");
                e.Progress = v.GetProperty("progress").GetDecimal();
                break;
            case "repeat":
                e.Period = Str(v, "period");
                e.Active = v.GetProperty("active").GetBoolean();
                e.Anchor = v.GetProperty("anchor").GetInt32();
                if (e.Anchor == 0) throw Invalid();
                goto case "tx";
            case "tx":
                e.Type = Str(v, "type");
                e.Category = Str(v, "category");
                break;
            case "tasks":
                e.Time = Str(v, "time");
                e.Done = v.GetProperty("done").GetBoolean();
                e.Priority = Str(v, "priority");
                break;
            case "subs":
                e.Period = Str(v, "period");
                e.Action = Str(v, "action");
                e.Active = v.GetProperty("active").GetBoolean();
                e.Lead = v.GetProperty("lead").GetInt32();
                if (v.TryGetProperty("anchor", out var anchor))
                {
                    e.Anchor = anchor.GetInt32();
                    if (e.Anchor == 0) throw Invalid();
                }
                break;
        }
        if (string.IsNullOrWhiteSpace(e.Name)) throw Invalid();
        e.Validate();
        return e;
    }

    // Only the native factory records had a zero write timestamp. Require
    // corroborating dates and an exact match of all persisted fields as well.
    // Filter on read (including old peers/imports), without a delete marker
    // that could override edits made on another device.
    private static void FilterLegacyExamples(Book book)
    {
        // Rows 107–121 used the creation day plus a fixed offset.
        ReadOnlySpan<int> offsets = [0, 0, 1, 4, 7, 11, 19, 0, 0, 0, 0, 1, 2, 4, 6];
        var days = new List<DateTime>(offsets.Length);
        for (int i = 0; i < offsets.Length; i++)
        {
            string id = "demo-" + (107 + i).ToString(CultureInfo.InvariantCulture);
            if (book.Rows.TryGetValue(id, out var row) && row is { Modified: 0, Value: { } e })
                days.Add(DateTime.ParseExact(e.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(-offsets[i]));
        }
        var best = days.GroupBy(d => d).MaxBy(g => g.Count());
        if (best == null || best.Count() < 2 || best.Count() * 2 <= days.Count ||
            best.Key.Year is < 1901 or > 9998) return;
        foreach (var expected in LegacyExamples.Rows(best.Key))
        {
            if (book.Rows.TryGetValue(expected.Id, out var row) && row is { Modified: 0, Value: { } e } &&
                e.Kind == expected.Kind && Text(e) == Text(expected))
                book.Rows.Remove(expected.Id);
        }
    }

    internal static Book Parse(string json, bool allowLegacy)
    {
        if (string.IsNullOrWhiteSpace(json)) throw Invalid();
        if (json.Length > MaxLength) throw TooLarge();
        try
        {
            using var doc = JsonDocument.Parse(json.AsMemory(json[0] == '\uFEFF' ? 1 : 0));
            var root = doc.RootElement;
            int version = root.GetProperty("version").GetInt32();
            if (version is not (1 or 2)) throw Invalid();
            var s = root.GetProperty("settings");
            var book = new Book();
            var p = book.Settings;
            p.Demo = root.GetProperty("demo").GetBoolean();
            p.Name = Str(s, "name");
            p.Theme = Str(s, "theme");
            if (p.Theme == "system") p.Theme = "dark";
            p.Currency = Str(s, "currency");
            p.Accent = Str(s, "accent");
            p.Privacy = s.GetProperty("privacy").GetBoolean();
            p.Compact = s.GetProperty("compact").GetBoolean();
            p.Wallpaper = s.GetProperty("wallpaper").GetBoolean();
            if (s.TryGetProperty("payday", out var payday)) p.Payday = payday.GetInt32();
            p.Validate();

            var stamps = new Dictionary<string, long>(StringComparer.Ordinal);
            List<string>? legacyCleanup = null;
            bool native = root.TryGetProperty("_lumen", out var meta);
            if (native)
            {
                if (meta.GetProperty("version").GetInt32() != 1) throw Invalid();
                book.ProfileTime = Stamp(meta.GetProperty("profile"));
                foreach (var field in meta.GetProperty("modified").EnumerateObject())
                    if (!stamps.TryAdd(field.Name, Stamp(field.Value))) throw Invalid();
                foreach (var field in meta.GetProperty("deleted").EnumerateObject())
                {
                    var stamp = Stamp(field.Value);
                    if (!Entry.ValidId(field.Name) || !book.Rows.TryAdd(field.Name, new Change(stamp, null)))
                        throw Invalid();
                    // Pre-2.1 peers inferred a blanket cleanup with stamp 1
                    // on receiving demo=false. Explicit deletes use UTC ticks.
                    if (stamp == 1 && Book.IsExample(field.Name)) (legacyCleanup ??= []).Add(field.Name);
                }
            }
            else
            {
                if (!allowLegacy || version != 1) throw Invalid();
                // Legacy records supersede untouched defaults, never newer local edits.
                book.ProfileTime = 1;
            }

            int count = 0;
            foreach (string kind in version == 2 ? Kinds : LegacyKinds)
            {
                foreach (var item in root.GetProperty(kind).EnumerateArray())
                {
                    if (++count > MaxRows) throw TooLarge();
                    var entry = ReadEntry(kind, item);
                    long time = 1;
                    if (native && !stamps.Remove(entry.Id, out time)) throw Invalid();
                    if (!book.Rows.TryAdd(entry.Id, new Change(time, entry))) throw Invalid();
                }
            }
            if (stamps.Count != 0) throw Invalid();
            // Validate duplicate IDs first, then ignore inferred deletions
            // so that a legacy peer cannot erase an edited copy elsewhere.
            if (legacyCleanup != null)
                foreach (var id in legacyCleanup) book.Rows.Remove(id);
            if (native && p.Demo) FilterLegacyExamples(book);
            book.UpdateDemo();
            return book;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or
                                      InvalidOperationException or OverflowException or ArgumentException)
        {
            throw new InvalidDataException("Проверьте формат и целостность копии Люмена.", ex);
        }
    }
}
