using Lumen;
using System.Text.Json.Nodes;

internal static class FamilyBoardTests
{
    const string Host = "host";
    const string Alice = "c097b33ea18747699320b0bef6927086";
    const string Bob = "fd43aeeef8b540e0a1c8745a1b6020f3";
    const string AliceName = "Алиса";
    const string BobName = "Борис";

    public static void Run(Func<string> folder, Action<bool, string> check, Action<Action, string> reject)
    {
        var approvals = new List<string>();
        string Scope()
        {
            string path = folder();
            approvals.Add(Path.Combine(path, "family-shares.json"));
            return path;
        }

        Ledger NewLedger()
        {
            var book = new Ledger(folder());
            book.ClearExamples();
            return book;
        }
        try
        {
            var organizer = NewLedger();
            var a = NewLedger();
            var b = NewLedger();
            var family = new FamilyBoard(organizer, Scope(), true);
            string aScope = Scope();
            var alice = new FamilyBoard(a, aScope, false);
            var bob = new FamilyBoard(b, Scope(), false);
            var aliceErrors = new List<string>();
            var bobErrors = new List<string>();
            var hostErrors = new List<string>();
            int changes = 0;
            family.Changed += () => changes++;
            alice.Changed += () => changes++;
            bob.Changed += () => changes++;
            alice.Error += aliceErrors.Add;
            bob.Error += bobErrors.Add;
            family.Error += hostErrors.Add;

            var shared = new Entry { Kind = "subs", Name = "Music", Amount = 155.50m, Active = true,
                Period = "month", Date = "2030-01-31", Action = "cancel", Lead = 27, Note = "SECRET NOTE" };
            var hidden = new Entry { Kind = "subs", Name = "PRIVATE SUB", Amount = 246m };
            var home = new Entry { Kind = "subs", Name = "Storage", Amount = 450m };
            var cash = new Entry { Name = "PRIVATE CASH", Amount = 718.90m, Category = "PRIVATE CAT" };
            var task = new Entry { Name = "PRIVATE TASK", Kind = "tasks" };
            a.Save(shared);
            a.Save(hidden);
            a.Save(cash);
            a.Save(task);
            a.Save(new Profile { Name = "PRIVATE PROFILE", Currency = "EUR" });
            organizer.Save(home);
            var oldSnapshot = a.Snapshot();
            reject(() => alice.Share(cash.Id, true), "cannot share transactions");
            reject(() => alice.Share(task.Id, true), "cannot share tasks");
            reject(() => alice.Share("unknown", true), "cannot share unknown records");
            alice.Share(shared.Id, true);
            family.Share(home.Id, true);
            check(oldSnapshot == a.Snapshot() && alice.IsShared(shared.Id) && !alice.IsShared(hidden.Id),
                "approval does not change the ledger or backup");
            var otherFamily = new FamilyBoard(a, Scope(), false);
            var restarted = new FamilyBoard(a, aScope, false);
            check(restarted.IsShared(shared.Id) && !otherFamily.IsShared(shared.Id),
                "only explicit approvals survive in the same family");
            string file = File.ReadAllText(Path.Combine(aScope, "family-shares.json"));
            check(file.Contains(shared.Id) && !file.Contains(shared.Name) && !file.Contains(hidden.Id) &&
                !file.Contains("PRIVATE"), "approval file has local grant identifiers only");

            family.Peer(Alice, AliceName, false);
            family.Peer(Bob, BobName, false);
            alice.Peer(Host, "", false);
            bob.Peer(Host, "", false);
            void Round(FamilyBoard member, string id)
            {
                family.Receive(id, member.Send(Host));
                member.Receive(Host, family.Send(id));
            }
            void Sync()
            {
                for (int i = 0; i < 4; ++i)
                {
                    Round(alice, Alice);
                    Round(bob, Bob);
                }
            }
            reject(() => family.Send(Guid.NewGuid().ToString("N")), "unknown seat cannot access the board");
            var publication = alice.Send(Host);
            check(new[] { "PRIVATE", "SECRET", "action", "cancel", "lead", "anchor", "priority",
                    "note", "profile", shared.Id, cash.Id, task.Id, hidden.Id, "label", "owner" }
                .All(key => !publication.Contains(key, StringComparison.OrdinalIgnoreCase)),
                "member sends only approved fields and opaque IDs");
            Round(alice, Alice);
            check(family.Others.Count == 0 && alice.Others.Count == 0,
                "handshake does not expose a seat before it is online");
            family.Peer(Alice, AliceName, true);
            alice.Peer(Host, "", true);
            check(family.Others.Single().Value.Name == shared.Name && alice.Others.Single().Value.Name == home.Name,
                "both sides retain the first authenticated frame");
            Round(bob, Bob);
            family.Peer(Bob, BobName, true);
            bob.Peer(Host, "", true);
            Sync();
            var aliceItem = bob.Others.Single(e => e.Owner == Alice);
            check(aliceItem.OwnerName == AliceName && aliceItem.Currency == "EUR" && aliceItem.Value.Id != shared.Id &&
                aliceItem.Value.Name == shared.Name && aliceItem.Value.Amount == shared.Amount &&
                aliceItem.Value.Note == "" && aliceItem.Value.Lead != shared.Lead && aliceItem.Value.Action != shared.Action &&
                bob.Others.Single(e => e.Owner == Host).OwnerName == "Организатор",
                "three participants see only the shared data and organizer-assigned names");
            check(!b.Entries.Any() && organizer.Entries.Single().Id == home.Id &&
                !organizer.Export().Contains(shared.Name) && !b.Export().Contains(shared.Name) &&
                !File.Exists(approvals[2]), "foreign subscriptions never enter a personal ledger or backup");
            aliceItem.Value.Name = "changed outside";
            check(bob.Others.Single(e => e.Owner == Alice).Value.Name == "Music", "public records are detached");
            aliceItem = bob.Others.Single(e => e.Owner == Alice);
            string stable = family.Send(Bob);
            int before = changes;
            Sync();
            alice.Share(shared.Id, true);
            check(stable == family.Send(Bob) && before == changes, "identical frames and approvals do not emit events");

            var edited = aliceItem.Value.Copy();
            edited.Name = "Music Plus";
            edited.Amount = 321.09m;
            edited.Date = "2031-04-04";
            edited.Period = "year";
            edited.Active = false;
            edited.Note = "PRIVATE";
            edited.Action = "renew";
            edited.Lead = 1;
            bob.Edit(aliceItem, edited);
            check(!bob.Send(Host).Contains("PRIVATE"), "private edit fields never leave the device");
            Round(bob, Bob);
            var relay = family.Send(Alice);
            alice.Receive(Host, relay);
            int applied = changes;
            alice.Receive(Host, relay);
            check(applied == changes, "delivery retry does not repeat the write");
            Sync();
            var updated = a.Entries.Single(e => e.Id == shared.Id);
            check(updated.Name == edited.Name && updated.Amount == edited.Amount &&
                updated.Period == edited.Period && updated.Active == edited.Active &&
                updated.Date == edited.Date && updated.Anchor == 4 && updated.Action == shared.Action &&
                updated.Lead == shared.Lead && updated.Note == "SECRET NOTE" && !bobErrors.Any(),
                "member-to-member edits preserve owner-only settings");
            check(bob.Others.Single(e => e.Owner == Alice).Value.Name == edited.Name &&
                family.Others.Single().Value.Name == edited.Name && a.Entries.Count == 4,
                "owner commit reaches the other two participants without creating expenses");
            reject(() => bob.Edit(aliceItem, edited), "stale family form cannot overwrite a newer revision");

            var hostItem = alice.Others.Single(e => e.Owner == Host);
            var changedPrice = hostItem.Value.Copy();
            changedPrice.Amount = 199;
            alice.Edit(hostItem, changedPrice);
            Sync();
            check(organizer.Entries.Single().Amount == 199 && bob.Others.Single(e => e.Owner == Host).Value.Amount == 199,
                "a member can edit a shared organizer subscription");
            var memberItem = family.Others.Single();
            var direct = memberItem.Value.Copy();
            direct.Active = true;
            family.Edit(memberItem, direct);
            Sync();
            check(a.Entries.Single(e => e.Id == shared.Id).Active && !hostErrors.Any(),
                "organizer can edit a member subscription");

            // A malformed frame must not partially apply an earlier request.
            var bad = JsonNode.Parse(alice.Send(Host))!;
            bad["items"]![0]!["owner"] = Host;
            reject(() => family.Receive(Alice, bad.ToJsonString()), "member cannot claim another owner's identity");
            reject(() => family.Receive(Alice, a.Export()), "private ledger is not a family frame");
            reject(() => family.Receive(Alice, family.Send(Bob)), "reject reflected organizer frame");
            reject(() => family.Receive(Alice, "{"), "malformed family data rejected");
            var privateBefore = a.Snapshot();
            memberItem = family.Others.Single();
            direct = memberItem.Value.Copy();
            direct.Amount = 100;
            family.Edit(memberItem, direct);
            var activeRequest = JsonNode.Parse(family.Send(Alice))!;
            var extra = activeRequest["edits"]![0]!.DeepClone();
            extra["note"] = "injected";
            extra["id"] = Guid.NewGuid().ToString("N");
            activeRequest["edits"]!.AsArray().Add(extra);
            reject(() => alice.Receive(Host, activeRequest.ToJsonString()), "unknown edit fields rejected before any write");
            activeRequest["edits"]!.AsArray().RemoveAt(1);
            activeRequest["edits"]![0]!["key"] = hidden.Id;
            alice.Receive(Host, activeRequest.ToJsonString());
            check(a.Snapshot() == privateBefore, "substituting a private ID cannot change a hidden subscription");
            family.Receive(Alice, alice.Send(Host));
            Sync();
            check(hostErrors.Count == 1, "failed owner validation is reported to the initiator");

            aliceItem = bob.Others.Single(e => e.Owner == Alice);
            edited = aliceItem.Value.Copy();
            edited.Name = "Stale";
            bob.Edit(aliceItem, edited);
            Round(bob, Bob);
            var changedAtOwner = a.Entries.Single(e => e.Id == shared.Id);
            changedAtOwner.Amount = 23;
            a.Save(changedAtOwner);
            Sync();
            check(a.Entries.Single(e => e.Id == shared.Id).Name != "Stale" && bobErrors.Count == 1 &&
                bob.Others.Single(e => e.Owner == Alice).Value.Amount == 23,
                "owner-side revision check wins over an in-flight edit");

            aliceItem = bob.Others.Single(e => e.Owner == Alice);
            bob.Edit(aliceItem, edited);
            Round(bob, Bob);
            privateBefore = a.Snapshot();
            alice.Share(shared.Id, false);
            Sync();
            check(a.Snapshot() == privateBefore && !family.Others.Any() && bob.Others.All(e => e.Owner != Alice)
                && bobErrors.Count == 2, "withdrawing consent cancels in-flight edits without deleting the subscription");
            alice.Share(shared.Id, true);
            Sync();
            check(bob.Others.Single(e => e.Owner == Alice).Value.Id != aliceItem.Value.Id,
                "a fresh approval rotates the public identifier");
            reject(() => bob.Edit(aliceItem, edited), "previous grant cannot be reused");

            aliceItem = bob.Others.Single(e => e.Owner == Alice);
            bob.Edit(aliceItem, edited);
            var fromBob = bob.Send(Host);
            family.Receive(Bob, fromBob);
            family.Peer(Bob, BobName, false);
            bob.Peer(Host, "", false);
            Round(alice, Alice);
            check(!bob.Others.Any() && a.Snapshot() == privateBefore,
                "disconnecting editor releases all foreign rows and cancels unsent relays");
            reject(() => family.Receive(Bob, fromBob), "a previous connection's edit cannot be replayed");
            Round(bob, Bob);
            family.Peer(Bob, BobName, true);
            bob.Peer(Host, "", true);
            Sync();
            check(bob.Others.Count == 2 && a.Snapshot() == privateBefore,
                "reconnecting restores current offers but no old edits");
            var pending = bob.Others.Single(e => e.Owner == Alice);
            bob.Edit(pending, edited);
            Round(bob, Bob);
            family.Peer(Alice, AliceName, false);
            alice.Peer(Host, "", false);
            Round(bob, Bob);
            check(!family.Others.Any() && !alice.Others.Any() && bob.Others.Single().Owner == Host &&
                bobErrors.Count == 4 && a.Snapshot() == privateBefore,
                "owner disconnect withdraws foreign data and rejects queued requests");
            reject(() => bob.Edit(pending, edited), "editing an offline owner's subscription is blocked");
            Round(alice, Alice);
            family.Peer(Alice, AliceName, true);
            alice.Peer(Host, "", true);
            Sync();

            // Both the host and a member submit changes to the same owner's original
            // revision. Neither sees the other's edit until the owner has committed.
            var firstWriter = family.Others.Single();
            var secondWriter = bob.Others.Single(e => e.Owner == Alice);
            var firstEdit = firstWriter.Value.Copy();
            var secondEdit = secondWriter.Value.Copy();
            firstEdit.Amount = 66;
            secondEdit.Amount = 77;
            family.Edit(firstWriter, firstEdit);
            bob.Edit(secondWriter, secondEdit);
            Round(bob, Bob);
            Sync();
            check(a.Entries.Single(e => e.Id == shared.Id).Amount == 66 && hostErrors.Count == 1 &&
                bobErrors.Count == 5 && bob.Others.Single(e => e.Owner == Alice).Value.Amount == 66,
                "two editors cannot silently overwrite the same shared revision");
            var publicFrame = alice.Send(Host);
            var privateChange = a.Entries.Single(e => e.Id == shared.Id);
            privateChange.Action = "renew";
            privateChange.Lead = 3;
            a.Save(privateChange);
            check(alice.Send(Host) == publicFrame, "changing a private reminder does not even rotate the public revision");
            a.Delete(shared.Id);
            Sync();
            check(!alice.IsShared(shared.Id) && family.Others.Count == 0 && bob.Others.Count == 1,
                "deleting an approved subscription removes it from all boards");
        }
        finally
        {
            foreach (var path in approvals) File.Delete(path);
        }
    }
}
