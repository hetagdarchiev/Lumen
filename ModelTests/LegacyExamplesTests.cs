using System.Text.Json.Nodes;
using Lumen;

internal static class LegacyExamplesTests
{
    internal static Book Build(DateTime day)
    {
        var book = new Book();
        foreach (var e in LegacyExamples.Rows(day))
        {
            e.Validate();
            book.Rows.Add(e.Id, new Change(0, e));
        }
        book.UpdateDemo();
        return book;
    }

    internal static void Run(Func<string> folder, Action<bool, string> check, Action<Action, string> reject)
    {
        var day = new DateTime(2024, 3, 1);
        var legacy = Build(day);
        string untouched = LedgerJson.Write(legacy);
        var fresh = new Ledger(folder());
        var remote = new Ledger(folder());
        fresh.Import(untouched);
        check(legacy.Rows.Count == 121 && fresh.Snapshot() == remote.Snapshot() &&
            !remote.Merge(untouched), "old backups and peer snapshots add no untouched factory rows or tombstones");

        legacy.Settings.Name = "Original";
        legacy.ProfileTime = 20;
        var edited = legacy.Rows["demo-109"].Value!;
        edited.Name = "Private music";
        edited.Amount = 12.34m;
        legacy.Rows[edited.Id] = new Change(10, edited);
        legacy.Rows["demo-110"] = legacy.Rows["demo-110"] with { Modified = 11 }; // edited, then reverted
        legacy.Rows["demo-111"] = new Change(12, null);
        legacy.Rows["demo-108"].Value!.Note = "Different at stamp zero";
        var personal = legacy.Rows["demo-112"].Value!.Copy();
        personal.Id = "personal";
        legacy.Rows.Add(personal.Id, new Change(13, personal));
        var unknown = new Entry { Kind = "tasks", Name = "Private task", Id = "demo-custom" };
        legacy.Rows.Add(unknown.Id, new Change(0, unknown));
        string source = LedgerJson.Write(legacy);
        var dir = Directory.CreateDirectory(folder()).FullName;
        string path = Path.Combine(dir, "ledger.json");
        File.WriteAllText(path, source);
        var local = new Ledger(dir);
        check(File.ReadAllText(path) == source && local.Entries.Count == 5 && local.Profile.Name == "Original" &&
            local.Entries.Single(e => e.Id == edited.Id).Amount == 12.34m &&
            local.Entries.Single(e => e.Id == "demo-108").Note == "Different at stamp zero" &&
            local.Entries.Any(e => e.Id == "demo-110") && local.Entries.Any(e => e.Id == unknown.Id) &&
            local.Entries.Any(e => e.Id == personal.Id), "opening old data preserves edits and user rows without rewriting the source");
        reject(() => local.Save(new Entry { Id = "demo-111", Name = "Deleted", Amount = 1 }),
            "explicit deletions survive legacy filtering");
        check(remote.Merge(source) && !remote.Merge(untouched) && remote.Snapshot() == local.Snapshot(),
            "an older clean peer can still receive a later edited sample");
        var oldPeer = new Book();
        oldPeer.Rows[edited.Id] = new Change(1, null);
        string inferred = LedgerJson.Write(oldPeer);
        var receiver = new Ledger(folder());
        check(!remote.Merge(inferred) && !receiver.Merge(inferred) && receiver.Merge(source) &&
            receiver.Snapshot() == local.Snapshot() && remote.Snapshot() == local.Snapshot(),
            "inferred pre-2.1 cleanup cannot erase a local or later-arriving edited record");
        oldPeer.Rows[edited.Id] = new Change(21, null);
        oldPeer.Rows[personal.Id] = new Change(1, null);
        check(receiver.Merge(LedgerJson.Write(oldPeer)) &&
            receiver.Entries.All(e => e.Id != edited.Id && e.Id != personal.Id),
            "explicit sample deletion and unrelated tombstones remain authoritative");
        var board = new FamilyBoard(local, folder(), true);
        reject(() => board.Share(edited.Id, true), "edited historical samples remain private");
        board.Share(personal.Id, true);
        local.Import(fresh.Export());
        local.Import(source);
        check(board.IsShared(personal.Id) && !board.IsShared(edited.Id) && local.Snapshot() == remote.Snapshot(),
            "merging an empty device retains explicit sharing and all edited records");
        local.Save(new Entry { Kind = "tasks", Name = "New" });
        check(new Ledger(dir).Entries.Count == 6 && !File.ReadAllText(path).Contains("demo-107"),
            "the next normal save persists the filtered journal");

        var unversioned = JsonNode.Parse(untouched)!.AsObject();
        unversioned.Remove("_lumen");
        fresh.Import(unversioned.ToJsonString());
        check(fresh.Entries.Count == 121, "backups without native edit history are left intact");
        var ambiguous = Build(day);
        foreach (var id in ambiguous.Rows.Keys.Where(k => int.Parse(k[5..]) > 107).ToArray())
            ambiguous.Rows.Remove(id);
        check(LedgerJson.Parse(LedgerJson.Write(ambiguous), false).Rows.Count == 107,
            "insufficient creation-date evidence preserves ambiguous rows");
    }
}
