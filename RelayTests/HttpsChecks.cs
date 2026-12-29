using Lumen;

// Run only against the temporary local Compose stack. This path intentionally
// uses the normal client constructors, including full TLS chain validation.
internal static class HttpsChecks
{
    const string Address = "https://localhost:38443";

    public static async Task Run(Action<bool,string> check, Func<Func<bool>,string,Task> wait)
    {
        string setupFile = Environment.GetEnvironmentVariable("LUMEN_CI_SETUP_FILE")
            ?? throw new InvalidOperationException("The disposable local test stack must be running.");
        string setup = File.ReadAllText(setupFile).Trim();
        string root = Directory.CreateTempSubdirectory("lumen-https-").FullName;
        string PathFor(string role) => Path.Combine(root,role);
        Ledger Journal(string role)
        {
            string folder = PathFor(role);
            var ledger = new Ledger(folder,LocalVault.Open(folder));
            ledger.ClearExamples();
            return ledger;
        }

        try
        {
            var a = Journal("desktop");
            var b = Journal("phone");
            using var desktop = new CloudSync(PathFor("desktop"),a);
            using var phone = new CloudSync(PathFor("phone"),b);
            a.Save(new Entry { Kind = "tx", Name = "Example food", Amount = 9.91m });
            await desktop.CreateAsync(Address,setup);
            string personal = desktop.Code;
            check(personal.StartsWith("L2 " + Address + " ",StringComparison.Ordinal) &&
                !personal.Contains(setup) && desktop.Owner,"HTTPS relay created a separate personal invitation");
            desktop.Pause();
            await phone.JoinAsync(personal);
            check(b.Entries.Single().Amount==9.91m,"encrypted journal received with the creating client paused");
            b.Save(new Entry { Kind = "tasks", Name = "Example appointment" });
            desktop.Resume();
            await wait(()=>a.Entries.Count==2 && a.Snapshot()==b.Snapshot(),
                "personal writes merge over HTTPS through Caddy");
            phone.Disconnect();
            await desktop.DeleteAsync();
            check(!desktop.Enabled && a.Entries.Count==2 && b.Entries.Count==2,
                "removing the server copy retains both journals");

            var owner = Journal("organizer");
            var member = Journal("member");
            using var organizer = new FamilyHub(PathFor("organizer"),owner);
            using var guest = new FamilyHub(PathFor("member"),member);
            organizer.Create();
            var shared = new Entry { Kind = "subs", Name = "Shared streaming", Amount = 24.50m };
            owner.Save(shared);
            owner.Save(new Entry { Kind = "subs", Name = "Individual music", Amount = 10.00m });
            owner.Save(new Entry { Kind = "tasks", Name = "Personal task" });
            organizer.Board!.Share(shared.Id,true);
            var invitation = await organizer.InviteOnlineAsync("Member",Address,setup,canEdit:true);
            string code=invitation.Link.Code;
            check(code.StartsWith("F2 " + Address + " ",StringComparison.Ordinal) &&
                !code.Contains(setup),"F2 invitation through the HTTPS reverse proxy");
            await guest.JoinAsync(code);
            await wait(()=>invitation.Link.Bound && invitation.Link.Connected &&
                guest.Board?.Others.SingleOrDefault()?.Value.Name==shared.Name,
                "WSS carries just the shared subscription over the inner TLS session");
            // The first catalogue is compatible with older clients. The organizer sends
            // the member's role and household in the next authenticated exchange.
            await wait(()=>guest.Board!.Home?.People.Length==2 && guest.Board.CanEdit,
                "household and granted role delivered before the first shared shopping command");
            guest.Board!.AddShopping("Oranges");
            await wait(()=>organizer.Board!.Home?.Lines.Any(x=>x.Name=="Oranges")==true &&
                !guest.Board!.AwaitingConfirmation,"a shopping edit is acknowledged over WSS");
            var row=guest.Board.Others.Single();
            var edited=row.Value.Copy();
            edited.Amount=32.49m;
            guest.Board.Edit(row,edited);
            await wait(()=>owner.Entries.Single(x=>x.Id==shared.Id).Amount==32.49m &&
                guest.Board.Others.SingleOrDefault()?.Value.Amount==32.49m,
                "the subscription owner confirms a remote price change over WSS");
            check(!member.Entries.Any() && owner.Entries.Count==3,"personal journals remain separate");
            organizer.Revoke(invitation);
            await wait(()=>guest.Board!.Others.Count==0 && guest.Board.Home==null,
                "revocation closes the remote view through the reverse proxy");
        }
        finally
        {
            Directory.Delete(root,true);
        }
    }
}
