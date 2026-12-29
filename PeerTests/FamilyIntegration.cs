using Lumen;
using System.Diagnostics;
using System.Text.Json;

internal static class FamilyIntegration
{
    // Use real storage, serialization, TLS and LAN callbacks. The three virtual
    // devices share only the OS loopback interface, never model instances.
    sealed class Device : IDisposable
    {
        readonly string folder;
        public Ledger Db { get; private set; }
        public FamilyHub Hub { get; private set; }
        public FamilyBoard Board => Hub.Board ?? throw new Exception("Family not initialized");
        public string ShareId { get; }
        public Entry Subscription => Db.Entries.Single(x => x.Id == ShareId);
        public string Secret { get; }
        public string Original { get; }

        public Device(string root, string name, string currency)
        {
            folder = Path.Combine(root, name);
            Secret = "PRIVATE-" + name;
            Db = new Ledger(folder,LocalVault.Open(folder));
            Db.ClearExamples();
            Db.Save(new Profile { Name = Secret, Currency = currency, Privacy = true });
            Db.Save(new Entry { Kind = "tx", Amount = 123456.78m, Name = Secret + "-PAYMENT", Note = Secret + "-NOTE" });
            Db.Save(new Entry { Kind = "tasks", Name = Secret + "-TASK" });
            Db.Save(new Entry { Kind = "subs", Name = Secret + "-SUB", Amount = 9999m });
            var sub = new Entry { Kind = "subs", Name = name + " plan", Amount = 99m,
                Period = "month", Action = "cancel", Lead = 17, Date = "2030-07-14" };
            Db.Save(sub);
            ShareId = sub.Id;
            Original = Db.Snapshot();
            Hub = new FamilyHub(folder, Db, loopbackOnly: true);
        }

        public async Task Restart()
        {
            Db = new Ledger(folder,LocalVault.Open(folder));
            Hub = new FamilyHub(folder, Db, loopbackOnly: true);
            await Hub.ResumeAsync();
        }

        public void Dispose() => Hub.Dispose();
    }

    static void Check(bool condition, string title)
    {
        if (!condition) throw new Exception("Family: " + title);
        Console.WriteLine("Family OK  " + title);
    }

    static async Task Wait(string title, Func<bool> test)
    {
        var sw = Stopwatch.StartNew();
        while (!test() && sw.Elapsed < TimeSpan.FromSeconds(16)) await Task.Delay(50);
        Check(test(), title);
    }

    static void Rejected(Action operation, string title)
    {
        try { operation(); }
        catch (InvalidDataException) { Check(true, title); return; }
        throw new Exception("Unexpectedly accepted: " + title);
    }

    static bool IsPrivate(string json, Device[] devices)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var allowed = new HashSet<string>
            { "owner", "label", "currency", "key", "revision", "name", "amount", "date", "period", "active" };
        return devices.All(d => !json.Contains(d.Secret) && d.Db.Entries.All(e => !json.Contains(e.Id))) &&
            !json.Contains("123456.78") && root.GetProperty("items").EnumerateArray().All(
                row => row.EnumerateObject().All(p => allowed.Contains(p.Name)));
    }

    public static async Task Run(string root)
    {
        using var owner = new Device(root, "desktop", "RUB");
        using var alice = new Device(root, "alice", "EUR");
        using var bob = new Device(root, "bob", "USD");
        Device[] devices = [owner, alice, bob];
        owner.Hub.Create();
        var left = await owner.Hub.InviteAsync("Алиса");
        var right = await owner.Hub.InviteAsync("Боб",canEdit:false);
        await Task.WhenAll(alice.Hub.JoinAsync(left.Link.Code), bob.Hub.JoinAsync(right.Link.Code));
        await Wait("two different authenticated seats and no implicit sharing", () =>
            left.Link.Connected && right.Link.Connected && left.Link.Bound && right.Link.Bound &&
            left.Link.Code != right.Link.Code && devices.All(d => d.Board.Others.Count == 0));
        alice.Board.Share(alice.ShareId, true);
        await Wait("the only approved subscription reaches the organiser and the other phone", () =>
            owner.Board.Others.Count == 1 && bob.Board.Others.Count == 1 && alice.Board.Others.Count == 0);
        var original = bob.Board.Others.Single();
        await Wait("authenticated household reaches three real loopback clients",()=>
            devices.All(d=>d.Board.Home?.People.Length==3));
        Check(!bob.Board.CanEdit,"view-only permission is enforced on first connection");
        Rejected(()=>bob.Board.AddShopping("Denied"),"initial viewer may not edit the household");
        owner.Board.Permission(right.Id,true);
        await Wait("permission enabled after first connection",()=>bob.Board.CanEdit&&alice.Board.Home!.People.Single(p=>p.Id==right.Id).Edit);
        alice.Board.AddShopping("Bread");
        await Wait("shopping commitment and acknowledgement",()=>!alice.Board.AwaitingConfirmation&&
            bob.Board.Home?.Lines.Any(x=>x.Name=="Bread")==true);
        bob.Board.MarkPaid(original.Owner,original.Value.Id,original.Value.Date,right.Id);
        await Wait("payment visible to the subscription owner",()=>!bob.Board.AwaitingConfirmation&&
            alice.Board.Home?.Payments.SingleOrDefault()?.PaidBy==right.Id);
        owner.Board.Permission(right.Id,false);
        await Wait("read-only role reaches phone B",()=>!bob.Board.CanEdit);
        Rejected(()=>bob.Board.AddShopping("Denied"),"viewer cannot add a purchase");
        owner.Board.Permission(right.Id,true);
        await Wait("organizer restores access",()=>bob.Board.CanEdit);
        Check(original.Owner == left.Id && original.OwnerName == "Алиса" && original.Currency == "EUR" &&
              original.Value.Name == alice.Subscription.Name && original.Value.Id != alice.ShareId &&
              original.Value.Action != "cancel" && original.Value.Lead != 17,
              "pseudonymous public ID, currency and member label only");
        Check(devices.All(d => d.Hub.Members.All(m => IsPrivate(d.Board.Send(m.Id), devices))) &&
              devices.All(d => d.Db.Snapshot() == d.Original),
              "no personal profile, ledger IDs, tasks, private subscriptions, notes or payments in family frames");
        var changed = original.Value.Copy();
        changed.Amount = 125.25m;
        changed.Name = "共有プラン · Música";
        changed.Date = "2030-09-16";
        changed.Period = "quarter";
        changed.Action = "renew";
        changed.Lead = 1;
        bob.Board.Edit(original, changed);
        await Wait("phone B edits phone A through the PC and receives the authoritative revision", () =>
            alice.Subscription.Amount == changed.Amount &&
            new[] { owner, bob }.All(d => d.Board.Others.Any(x => x.Value.Name == changed.Name &&
                x.Value.Amount == changed.Amount && x.Value.Period == changed.Period &&
                x.Value.Date == changed.Date && x.Revision != original.Revision)));
        Check(alice.Subscription.Action == "cancel" && alice.Subscription.Lead == 17 &&
              alice.Subscription.Anchor == 16 && owner.Db.Snapshot() == owner.Original && bob.Db.Snapshot() == bob.Original,
              "the owner keeps reminders and private fields, other personal ledgers are unchanged");
        Rejected(() => bob.Board.Edit(original, original.Value.Copy()), "stale editor cannot overwrite the new revision");

        var oldOffer = bob.Board.Others.Single();
        alice.Board.Share(alice.ShareId, false);
        await Wait("withdrawal removes all remote copies", () => devices.All(d => d.Board.Others.Count == 0));
        Rejected(() => bob.Board.Edit(oldOffer, changed), "no edits after unshare");
        alice.Board.Share(alice.ShareId, true);
        bob.Board.Share(bob.ShareId, true);
        owner.Board.Share(owner.ShareId, true);
        await Wait("new shares propagate in both directions", () => devices.All(d => d.Board.Others.Count == 2));
        var republished = bob.Board.Others.Single(x => x.Owner == left.Id);
        Check(republished.Value.Id != oldOffer.Value.Id, "re-sharing issues a fresh authorization");
        Rejected(() => bob.Board.Edit(oldOffer, changed), "re-sharing never revives old access tokens");

        string leftId = left.Id, rightId = right.Id;
        string leftCode = left.Link.Code, rightCode = right.Link.Code;
        foreach (var device in devices) device.Dispose();
        await owner.Restart();
        left = owner.Hub.Members.Single(m => m.Id == leftId);
        right = owner.Hub.Members.Single(m => m.Id == rightId);
        await Wait("PC preserves both invitations and keys across restart", () =>
            left.Link.Bound && right.Link.Bound && left.Link.Code == leftCode && right.Link.Code == rightCode);
        await Task.WhenAll(alice.Restart(), bob.Restart());
        await Wait("all devices restore persisted approvals and reconnect without re-entry", () =>
            devices.All(d => d.Board.IsShared(d.ShareId) && d.Board.Others.Count == 2 && d.Board.CanEdit) &&
            left.Link.Connected && right.Link.Connected);
        Check(alice.Subscription.Name == changed.Name && alice.Db.Profile.Currency == "EUR" &&
              bob.Db.Snapshot() == bob.Original && owner.Db.Snapshot() == owner.Original,
              "owner changes and private profiles survive restart independently");
        Rejected(() => bob.Board.Edit(republished, original.Value), "stale edit from previous session denied");

        var openOnBob = bob.Board.Others.Single(x => x.Owner == leftId);
        var openOnAlice = alice.Board.Others.Single(x => x.Owner == rightId);
        owner.Hub.Revoke(right);
        await Wait("revoking B preserves the connection to A and removes B's items everywhere", () =>
            !right.Link.Connected && !right.Link.Bound && left.Link.Connected && owner.Hub.Members.Count == 1 &&
            bob.Board.Others.Count == 0 && alice.Board.Others.Count == 1 && owner.Board.Others.Count == 1);
        Rejected(() => bob.Board.Edit(openOnBob, original.Value), "revoked member cannot edit someone else's item");
        Rejected(() => alice.Board.Edit(openOnAlice, changed), "revocation also protects the revoked member's own items");
        bool denied = false;
        try { await bob.Hub.JoinAsync(rightCode); }
        catch (InvalidOperationException) { denied = true; }
        Check(denied && !bob.Hub.Members.Single().Link.Connected, "revoked invitation cannot rejoin");

        var fromPc = alice.Board.Others.Single();
        var next = fromPc.Value.Copy();
        next.Amount = 700m;
        alice.Board.Edit(fromPc, next);
        await Wait("the remaining phone can still edit an approved PC subscription", () =>
            owner.Subscription.Amount == 700m && alice.Board.Others.Any(x => x.Value.Amount == 700m));
        Check(bob.Board.Others.Count == 0 && bob.Db.Snapshot() == bob.Original &&
              alice.Subscription.Name == changed.Name, "revoked device receives no further updates");
        alice.Dispose();
        owner.Dispose();
        await owner.Restart();
        await alice.Restart();
        await Wait("revocation persists across the next restart", () =>
            owner.Hub.Members.Count == 1 && owner.Hub.Members.Single().Id == leftId &&
            alice.Board.Others.Count == 1 && owner.Board.Others.Count == 1 && bob.Board.Others.Count == 0);

        await CheckPauseRecovery(root, owner, alice);
    }

    static async Task CheckPauseRecovery(string root, Device owner, Device guest)
    {
        // The organiser also has a personal sync connection in the same app directory.
        // Pausing the family channel must leave this independent TLS session running.
        static LanSync Personal(string path, Ledger ledger) =>
            new(path, ledger.Snapshot, json => { ledger.Merge(json); return Task.CompletedTask; }, loopbackOnly: true);
        string mirrorPath = Path.Combine(root, "personal-copy");
        var mirror = new Ledger(mirrorPath);
        mirror.ClearExamples();
        using var personalHost = Personal(Path.Combine(root, "desktop"), owner.Db);
        using var personalClient = Personal(mirrorPath, mirror);
        await personalHost.StartHostAsync();
        await personalClient.ConnectAsync(personalHost.Code);
        await Wait("personal sync and F1 run side by side", () =>
            personalClient.Connected && personalHost.Connected && mirror.Snapshot() == owner.Db.Snapshot());

        var seat = owner.Hub.Members.Single();
        var client = guest.Hub.Members.Single();
        var invite = seat.Link.Code;
        var group = owner.Hub.GroupId;
        var before = guest.Board.Others.Single();
        var privateGuestData = guest.Db.Snapshot();
        bool Hidden() => !seat.Link.Connected && !client.Link.Connected &&
            owner.Board.Others.Count == 0 && guest.Board.Others.Count == 0 && !guest.Board.CanEdit;
        bool Restored() => seat.Link.Connected && seat.Link.Bound && client.Link.Connected &&
            guest.Board.Home?.People.Length == 2 && guest.Board.CanEdit &&
            seat.Link.Code == invite && owner.Hub.GroupId == group &&
            owner.Board.Others.Any(x => x.Owner == seat.Id && x.Value.Name == guest.Subscription.Name) &&
            guest.Board.Others.Any(x => x.Owner == FamilyHub.Organiser && x.Value.Id == before.Value.Id);

        // Background service disabled: simulate the organiser going to sleep without
        // revoking membership or disposing either device's in-memory board.
        owner.Hub.Pause();
        await Wait("pausing the organiser closes its F1 listener and clears both remote views",
            () => seat.Link.Mode == "off" && Hidden());
        Rejected(() => guest.Board.Edit(before, before.Value.Copy()), "hidden organiser offer is no longer editable");
        var task = new Entry { Kind = "tasks", Name = "Private update during F1 pause" };
        mirror.Save(task);
        await Wait("personal updates still flow while the organiser's family connection is paused", () =>
            personalHost.Connected && personalClient.Connected && owner.Db.Entries.Any(e => e.Id == task.Id));
        Check(Hidden() && owner.Board.IsShared(owner.ShareId) && guest.Board.IsShared(guest.ShareId),
            "pause preserves both owners' approvals without republishing their subscriptions");

        owner.Hub.Wake();
        await Wait("organiser wakes and restores the bound guest without another invitation", Restored);
        Check(guest.Board.Seat == seat.Id, "reconnected role belongs to the original guest");
        var restored = guest.Board.Others.Single();
        var edit = restored.Value.Copy();
        edit.Amount = 735.70m;
        guest.Board.Edit(restored, edit);
        await Wait("after organiser wake the guest can edit and receive the confirmed amount", () =>
            owner.Subscription.Amount == edit.Amount && guest.Board.Others.Any(x => x.Value.Amount == edit.Amount));

        guest.Hub.Pause();
        await Wait("guest pause clears both views but keeps the organiser listening for the bound device",
            () => Hidden() && client.Link.Mode == "off" && seat.Link.Mode == "host" && seat.Link.Bound);
        var offline = owner.Subscription;
        offline.Amount = 810.25m;
        owner.Db.Save(offline);
        guest.Hub.Wake();
        await Wait("guest wake fetches the latest amount without a code or another approval", () =>
            Restored() && guest.Board.Others.Any(x => x.Value.Amount == offline.Amount));
        Check(guest.Db.Snapshot() == privateGuestData && personalClient.Connected && personalHost.Connected,
            "neither family pause copies shared or personal rows into the guest's private storage");
    }
}
