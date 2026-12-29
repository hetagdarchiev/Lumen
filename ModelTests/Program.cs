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

    // A form can stay open while a remote device changes or removes its source.
    var editDir = Folder();
    var editor = new Ledger(editDir);
    editor.ClearExamples();
    var peer = new Ledger(Folder());
    var task = new Entry { Kind = "tasks", Name = "Встреча", Time = "10:00" };
    editor.SaveEdit(task, null);
    peer.Merge(editor.Snapshot());
    var rescheduled = task.Copy();
    rescheduled.Time = "11:00";
    peer.SaveEdit(rescheduled, task);
    editor.Merge(peer.Snapshot());
    string afterSync = editor.Snapshot();
    var checkedTask = task.Copy();
    checkedTask.Done = true;
    Reject(() => editor.SaveEdit(checkedTask, task), "stale checkbox preserves remote task changes");
    Reject(() => editor.DeleteEdit(task), "stale deletion preserves remote changes");
    Reject(() => editor.SaveEdit(task, null), "insert cannot replace an existing ID");
    var wrongId = rescheduled.Copy();
    wrongId.Id = "different-id";
    Reject(() => editor.SaveEdit(wrongId, rescheduled), "editing cannot change the record ID");
    Check(editor.Snapshot() == afterSync && new Ledger(editDir).Snapshot() == afterSync,
        "conflicts leave memory and disk unchanged");
    peer.DeleteEdit(rescheduled);
    editor.Merge(peer.Snapshot());
    Reject(() => editor.SaveEdit(checkedTask, rescheduled), "stale form cannot revive deleted task");
    Reject(() => editor.DeleteEdit(rescheduled), "stale deletion detects removed task");

    var service = new Entry { Kind = "subs", Name = "Музыка", Amount = 499.99m, Date = "2024-01-31" };
    editor.SaveEdit(service, null);
    peer.Merge(editor.Snapshot());
    var newPrice = service.Copy();
    newPrice.Amount = 250m;
    peer.SaveEdit(newPrice, service);
    editor.Merge(peer.Snapshot());
    afterSync = editor.Snapshot();
    Reject(() => editor.Renew(service, true), "old price cannot create a stale payment");
    var invalid = newPrice.Copy();
    invalid.Amount = 0;
    Reject(() => editor.SaveEdit(invalid, newPrice), "invalid change rejected");
    Reject(() => editor.Renew(invalid, true), "invalid subscription cannot create a payment");
    Check(editor.Snapshot() == afterSync && new Ledger(editDir).Snapshot() == afterSync,
        "failed renewal preserves both subscription and expenses");
    var firstDay = Entry.Iso(DateTime.Today);
    int collisions = 0;
    Parallel.For(0, 2, _ =>
    {
        try { editor.Renew(newPrice, true); }
        catch (InvalidDataException) { Interlocked.Increment(ref collisions); }
    });
    var advanced = editor.Entries.Single(e => e.Kind == "subs");
    var charge = editor.Entries.Single(e => e.Kind == "tx");
    Check(collisions == 1 && advanced.Id == service.Id && advanced.Date == "2024-02-29" &&
        advanced.Action == "renew" && advanced.Anchor == 31 && charge.Type == "out" &&
        charge.Category == "Подписки" && charge.Amount == 250m && charge.Name == service.Name &&
        !Book.IsExample(charge.Id) && (charge.Date == firstDay || charge.Date == Entry.Iso(DateTime.Today)),
        "two simultaneous confirmations advance once and create exactly one expense");
    Check(editor.Snapshot() == new Ledger(editDir).Snapshot(), "payment and renewal persist together");
    Same(editor, peer, "peer receives renewal and payment together");
    editor.Renew(advanced, false);
    Check(editor.Entries.Count == 2 && editor.Entries.Single(e => e.Kind == "subs").Date == "2024-03-31",
        "renew without recording an additional expense");
    Reject(() => editor.Renew(charge, true), "transaction cannot be renewed");

    // Both clients confirm the same payment before they can exchange snapshots.
    var phoneDir = Folder();
    var phone = new Ledger(phoneDir);
    var desktop = new Ledger(Folder());
    phone.ClearExamples();
    var plan = new Entry { Id = new string('s', 128), Kind = "subs", Name = "Видео", Amount = 300m, Date = "2024-01-31" };
    phone.SaveEdit(plan, null);
    desktop.Merge(phone.Snapshot());
    var initialPlan = phone.Snapshot();
    string firstExpense = "";
    foreach (var nextDate in new[] { "2024-02-29", "2024-03-31" })
    {
        phone.Renew(phone.Entries.Single(e => e.Kind == "subs"), true);
        desktop.Renew(desktop.Entries.Single(e => e.Kind == "subs"), true);
        var paymentId = phone.Entries.Single(e => e.Kind == "tx" && e.Id != firstExpense).Id;
        Check(Entry.ValidId(paymentId) && !Book.IsExample(paymentId) && desktop.Entries.Any(e => e.Id == paymentId),
            "independent offline payments share a valid ID for term ending " + nextDate);
        Same(phone, desktop, "offline renewals converge");
        int expectedCount = firstExpense == "" ? 1 : 2;
        var payments = phone.Entries.Where(e => e.Kind == "tx").ToList();
        Check(payments.Count == expectedCount && payments.Sum(e => e.Amount) == plan.Amount * expectedCount &&
              phone.Entries.Single(e => e.Id == plan.Id).Date == nextDate,
            "one expense per term after offline merge, through " + nextDate);
        firstExpense = firstExpense == "" ? paymentId : firstExpense;
        phone = new Ledger(phoneDir);
    }
    var otherPlan = plan.Copy();
    otherPlan.Id = "another-plan";
    phone.SaveEdit(otherPlan, null);
    phone.Renew(otherPlan, true);
    Check(phone.Entries.Count(e => e.Kind == "tx") == 3, "different subscriptions can share a due date");

    var collision = new Ledger(Folder());
    collision.Merge(initialPlan);
    collision.SaveEdit(new Entry { Id = firstExpense, Name = "Независимая запись", Amount = 200m }, null);
    var collisionSnapshot = collision.Snapshot();
    Reject(() => collision.Renew(plan, true), "existing unrelated payment ID is protected");
    Check(collision.Snapshot() == collisionSnapshot, "ID collision preserves original transaction and subscription");
    collision.Delete(firstExpense);
    collisionSnapshot = collision.Snapshot();
    Reject(() => collision.Renew(plan, true), "deleted renewal expense cannot be revived");
    Check(collision.Snapshot() == collisionSnapshot, "deleted expense collision leaves subscription unchanged");

    foreach (string period in new[] { "week", "month", "quarter", "year" })
    {
        var terminal = new Entry { Kind = "subs", Name = "Срок", Amount = 1, Date = "9999-12-31", Period = period };
        editor.SaveEdit(terminal, null);
        afterSync = editor.Snapshot();
        Reject(() => editor.Renew(terminal, true), "controlled renewal date overflow: " + period);
        Check(editor.Snapshot() == afterSync && new Ledger(editDir).Snapshot() == afterSync,
            "date overflow does not alter saved data");
    }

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
    var demoService = failing.Entries.First(e => e.Kind == "subs" && e.Active);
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
        failed = false;
        try { failing.Renew(demoService, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed = true; }
        Check(failed && failing.Snapshot() == saved && failing.Entries.Single(e => e.Id == demoService.Id).Date == demoService.Date &&
            File.ReadAllText(prior) == saved && !Directory.EnumerateFiles(failureDir, "*.tmp").Any(),
            "failed renewal commit leaves no new date or partial expense");
    }
    finally
    {
        Directory.Delete(file);
        File.Move(prior,file);
    }
    failing.Renew(demoService, true);
    Check(failing.Entries.Count(e => e.Kind == "tx" && e.Name == demoService.Name) == 1,
        "renewal can be retried after a failed write");
    failing.ClearExamples();
    Check(failing.Entries.Count == 0, "sample subscription creates only a sample expense");
    FamilyBoardTests.Run(Folder, Check, Reject);
    HouseholdTests.Run(Folder, Check, Reject);
    FinanceTests.Run(Folder, Check, Reject);
    foreach(var (locale,text,total) in new[]{
        ("ru","Магазин\n22.06.2026\nИТОГО 1 235,90 ₽\nСДАЧА 764,10",1235.90m),
        ("en","Store\n06/22/2026\nSubtotal 1,000.00\nTax 70.90\nTotal due $1,070.90\nCash 2000.00",1070.90m),
        ("es","Tienda\n22-06-2026\nTOTAL A PAGAR 1.209,30 €",1209.30m),
        ("zh","商店\n2026年6月22日\n合计 8.00\n实付 ￥7.50",7.5m),
        ("ja","お店\n2026/6/22\n小計 800\n合計 ￥1,320\nお釣 680",1320m)})
    {
        var parsed=Receipt.ReadText(text,locale);
        Check(parsed.Amount==total&&parsed.Date==new DateTime(2026,6,22)&&parsed.Store.Length>0,"receipt total and date "+locale);
    }
    Check(Receipt.ReadText("Shop ABC\nCash 100.00\nVAT 21","en").Amount==null,"no amount guessed from change without a total");
    Check(Receipt.FromQr("t=20260908T1015&s=399.98&fn=9991111111112222&i=6&fp=45687&n=1") is
        {Amount:399.98m,Date:DateTime qrDay}&&qrDay.Day==8,"fiscal QR total extracted without network");
    Check(Receipt.FromQr("https://example.com/?s=3&t=20260908T1015&fn=111111111")==null&&
        Receipt.FromQr("s=1&s=2&t=20260908T1015&fn=111111111")==null,"QR rejects URLs and ambiguous totals");
    VaultTests.Run(root, Check, Reject);
    ProfileDirectoryTests.Run(root, Check, Reject);
}
finally
{
    foreach (string folder in folders)
    {
        if (!Directory.Exists(folder)) continue;
        foreach(var name in new[]{"ledger.json","family-shares.json","household.json","vault.key"})
            File.Delete(Path.Combine(folder,name));
        Directory.Delete(folder);
    }
    if (Directory.Exists(root)) Directory.Delete(root);
}
