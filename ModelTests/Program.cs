using System.Text.Json.Nodes;
using Lumen;

if (args.Contains("--print-examples"))
{
    Console.WriteLine(LedgerJson.Write(Examples.Build(new DateTime(2026, 12, 29))));
    return;
}

void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    Console.WriteLine("OK " + description);
}
void Reject(Action act, string description)
{
    try { act(); }
    catch (InvalidDataException) { Check(true, description); return; }
    throw new Exception("Expected InvalidDataException: " + description);
}
void Same(Ledger left, Ledger right, string label)
{
    for (int n = 0; n < 2; ++n)
    {
        left.Merge(right.Snapshot());
        right.Merge(left.Snapshot());
    }
    Check(left.Snapshot() == right.Snapshot() && !left.Merge(right.Snapshot()) &&
          !right.Merge(left.Snapshot()), label);
}

// Tests only create and clean files under this executable's output folder.
var root = Path.Combine(AppContext.BaseDirectory, "model-test-" + Guid.NewGuid().ToString("N"));
var folders = new List<string>();
string Folder()
{
    string path = Path.Combine(root, Guid.NewGuid().ToString("N"));
    folders.Add(path);
    return path;
}
try
{
    var location = Folder();
    var a = new Ledger(location);
    var b = new Ledger(Folder());
    Check(a.Entries.Count == 121 && a.Entries.Count(x => x.Kind == "tx") == 108 &&
          a.Entries.Count(x => x.Kind == "tasks") == 8 && a.Profile.Demo, "demo defaults");
    Check(!a.Merge(b.Snapshot()) && !b.Merge(a.Snapshot()), "fresh devices agree on examples");
    Check(a.Entries.Select(e=>e.Id).SequenceEqual(Enumerable.Range(1,121).Reverse().Select(i=>"demo-"+i)),
        "demo ordering uses numeric suffixes");
    string month = Entry.Iso(DateTime.Today)[..7];
    var recent = a.Entries.Where(x => x.Kind == "tx" && x.Date.StartsWith(month)).ToList();
    Check(recent.Where(x => x.Type == "out").Sum(x => x.Amount) == 69320m &&
        recent.Where(x => x.Type == "in").Sum(x => x.Amount) == 162500m, "demo totals");
    Check(Examples.Build(new DateTime(2024, 3, 1)).Rows.Count == 121, "first day of month");

    var sub = new Entry { Kind = "subs", Name = "Облако", Amount = 123.45m, Date = "2024-01-31" };
    a.Save(sub);
    sub.Name = "changed after save";
    sub = a.Entries.Single(x => x.Id == sub.Id);
    Check(sub.Name == "Облако" && sub.Anchor == 31 && sub.NextDate == "2024-02-29", "immutable save and leap month");
    sub.Date = sub.NextDate;
    Check(sub.NextDate == "2024-03-31", "anchor restored after short month");
    sub.Period = "year"; sub.Amount = 1200;
    Check(sub.NextDate == "2025-02-28" && sub.Monthly == 100m, "annual subscription");
    sub.Period = "quarter";
    Check(sub.Monthly == 400 && sub.NextDate == "2024-05-31", "quarterly subscription");
    sub.Period = "week";
    Check(sub.Monthly == 5200 && sub.NextDate == "2024-03-07", "weekly subscription");

    var p = a.Profile;
    p.Currency = "EUR";
    p.Name = "Даша";
    a.Save(p);
    p.Name = "mutated";
    a.Entries[0].Name = "mutated";
    Check(a.Profile.Name == "Даша" && a.Entries.All(x => x.Name != "mutated"), "getters are detached");
    a.ClearExamples();
    var state = a.Snapshot();
    a.ClearExamples();
    a.Save(a.Profile);
    a.Save(a.Entries.Single());
    Check(a.Snapshot() == state && !a.Profile.Demo && a.Entries.Count == 1, "idempotent saves");
    Check(new Ledger(location).Snapshot() == state, "atomic reload");
    Check(b.Merge(state) && !b.Profile.Demo && b.Profile.Currency == "EUR" && b.Entries.Count == 1, "demo cleanup synchronizes");
    Same(a, b, "profile convergence");

    a.Save(new Entry {Id="task-a", Kind="tasks", Name="С телефона", Time="00:00"});
    b.Save(new Entry {Id="task-b", Kind="tasks", Name="С компьютера", Time="23:59"});
    Same(a, b, "offline inserts converge");
    Check(a.Entries.Count == 3, "all independent inserts preserved");
    var changed = a.Entries.Last();
    changed.Name += "!";
    a.Save(changed);
    Check(a.Entries.First().Id == changed.Id && new Ledger(location).Entries.First().Id == changed.Id,
        "latest edit is first, including after reload");

    var candidate = a.Entries.Single(e => e.Id == "task-a");
    candidate.Name = "local";
    a.Save(candidate);
    Thread.Sleep(10);
    candidate.Name = "newer";
    b.Save(candidate);
    Same(a,b,"last writer wins");
    Check(a.Entries.Any(e=>e.Name == "newer"), "newest edit retained");

    var tie = JsonNode.Parse(a.Snapshot())!;
    tie["tasks"]![0]!["name"] = "zzz";
    var c = new Ledger(Folder());
    c.Import(tie.ToJsonString());
    Same(a,c,"deterministic equal-time tie");

    var old = a.Snapshot();
    a.Delete("task-a");
    b.Save(new Entry {Id="task-a",Kind="tasks",Name="offline edit after deletion"});
    Same(a,b,"deletion wins over delayed editing");
    Check(!a.Merge(old) && a.Entries.All(x=>x.Id!="task-a"), "old snapshot cannot revive a deleted row");
    a.Import(old);
    Check(a.Entries.All(x=>x.Id!="task-a"), "import respects tombstones");
    Reject(()=>a.Save(candidate), "stale local edit cannot revive deleted row");
    a.Delete("task-a");
    Check(new Ledger(location).Snapshot()==a.Snapshot(), "deletions persist");

    const string legacy = """
        {"version":1,"demo":false,
          "settings":{"name":"Саша","currency":"KZT","theme":"system","accent":"lilac",
           "compact":true,"privacy":true,"wallpaper":false,"notifications":true},
          "tx":[{"id":"web-1","name":"Работа","date":"2024-01-31","amount":4500.25,"type":"in","category":"Фриланс","note":"№2"}],
          "subs":[{"id":"web-2","name":"Подписка","amount":299,"period":"month","action":"cancel",
            "lead":0,"active":true,"date":"2024-01-31"}],
          "tasks":[{"id":"web-3","name":"Встреча","date":"2024-01-31","time":"21:00","note":"","priority":"low","done":true}]}
        """;
    var imported = new Ledger(Folder());
    imported.Import("\uFEFF" + legacy);
    Check(imported.Entries.Count == 3 && !imported.Profile.Demo &&
          imported.Profile.Currency=="KZT" && imported.Profile.Theme=="dark" &&
          imported.Entries.Single(e=>e.Id=="web-2").Anchor==31, "legacy JSON with optional fields and BOM");
    var firstImport = imported.Export();
    imported.Import(legacy);
    Check(imported.Export()==firstImport,"legacy import is idempotent");
    var restored = new Ledger(Folder());
    restored.Import(firstImport);
    Check(restored.Snapshot()==firstImport, "native backup round-trip");
    restored.Delete("web-1");
    restored.Import(legacy);
    Check(restored.Entries.Count==2,"legacy import preserves native deletion");
    Reject(()=>restored.Merge(legacy),"sync cannot omit revision metadata");
    var before = imported.Snapshot();
    foreach (var bad in new [] { "{}", "[", "null", legacy.Replace("2024-01-31","2023-02-29"),
        legacy.Replace("web-3","web-1"), legacy.Replace("4500.25","0.001"), legacy.Replace("21:00","24:00"),
        legacy.Replace("month","unknown"), legacy.Replace("KZT","XXX"), legacy.Replace("web-1","bad id!") })
        Reject(()=>imported.Import(bad),"invalid backup rejected");
    Check(imported.Snapshot()==before, "invalid imports leave state unchanged");

    var parallel = new Ledger(Folder());
    parallel.ClearExamples();
    Parallel.For(0, 30, i => {
        var item = new Entry {Id="parallel-"+i, Kind="tasks",Name="Задача " + i};
        parallel.Save(item);
        if (i % 3 == 0) parallel.Delete(item.Id);
        parallel.Merge(parallel.Snapshot());
        _ = parallel.Profile;
        _ = parallel.Entries;
    });
    Check(parallel.Entries.Count==20 && parallel.Entries.Select(e=>e.Id).Distinct().Count()==20, "concurrent reader and writer safety");

    string failureDir = Folder();
    var failing = new Ledger(failureDir);
    var saved = failing.Snapshot();
    string file = Path.Combine(failureDir, "ledger.json");
    string prior = Path.Combine(failureDir, "prev.json");
    File.Move(file,prior);
    Directory.CreateDirectory(file);
    try
    {
        bool failed = false;
        try { failing.ClearExamples(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed = true; }
        Check(failed && failing.Snapshot()==saved && File.ReadAllText(prior)==saved &&
              !Directory.EnumerateFiles(failureDir,"*.tmp").Any(),"failed commit leaves previous state intact");
    }
    finally
    {
        Directory.Delete(file);
        File.Move(prior,file);
    }
}
finally
{
    foreach (string folder in folders)
    {
        if (!Directory.Exists(folder)) continue;
        File.Delete(Path.Combine(folder, "ledger.json"));
        Directory.Delete(folder);
    }
    if (Directory.Exists(root)) Directory.Delete(root);
}
