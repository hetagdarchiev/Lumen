using Lumen;
using System.Text.Json.Nodes;

internal static class HouseholdTests
{
    internal static void Run(Func<string> folder, Action<bool,string> check, Action<Action,string> reject)
    {
        const string host="host";
        string a=Guid.NewGuid().ToString("N"),b=Guid.NewGuid().ToString("N");
        string dir=folder(),guest=folder(),other=folder();
        var vault=LocalVault.Open(dir);
        var parent=new Ledger(dir,vault);
        var child=new Ledger(guest);
        parent.ClearExamples();child.ClearExamples();
        var shared=new Entry{Name="Streaming",Kind="subs",Amount=199.99m};
        var hidden=new Entry{Name="TOP-SECRET",Kind="subs",Amount=17.33m};
        parent.Save(shared);parent.Save(hidden);
        var home=new FamilyBoard(parent,dir,true);
        var alice=new FamilyBoard(child,guest,false);
        var bob=new FamilyBoard(new Ledger(other),other,false);
        var errors=new List<string>();
        alice.Error+=errors.Add;
        home.Share(shared.Id,true);
        check(!home.Home!.ToString().Contains("SECRET"),"no private items in household state");
        void Round(string id,FamilyBoard peer)
        {
            home.Receive(id,peer.Send(host));
            peer.Receive(host,home.Send(id));
        }
        void Join(string id,string name,FamilyBoard member)
        {
            home.Peer(id,name,false);member.Peer(host,"",false);
            Round(id,member);
            home.Peer(id,name,true);member.Peer(host,"",true);
            // The first (v1-compatible) catalogue can arrive before the first
            // v2 permission frame. It must not enable an editor for a new seat.
            if(id==a)
            {
                check(member.Home==null && member.Others.Count==1 && !member.CanEdit,
                    "subscription editor waits for the household role");
                var offer=member.Others.Single();
                var change=offer.Value.Copy();change.Amount=99;
                reject(()=>member.Edit(offer,change),"no edit queued while the first permission is still pending");
            }
            Round(id,member);
        }
        void Flush()
        {
            for(int i=0;i<3;i++){Round(a,alice);Round(b,bob);}
        }
        var legacyFolder=folder();
        var legacyGuest=new FamilyBoard(new Ledger(legacyFolder),legacyFolder,false);
        var oldSeat=Guid.NewGuid().ToString("N");
        home.Peer(oldSeat,"Legacy",false);
        legacyGuest.Peer(host,"",false);
        var legacyCatalog=JsonNode.Parse(home.Send(oldSeat))!;
        legacyCatalog["session"]=Guid.NewGuid().ToString("N");
        legacyGuest.Receive(host,legacyCatalog.ToJsonString());
        check(!legacyGuest.CanEdit,"a pending legacy connection has no edit access");
        legacyGuest.Peer(host,"",true);
        check(legacyGuest.CanEdit&&legacyGuest.Home==null,"confirmed 1.x organizers still support shared subscription edits");
        legacyGuest.Peer(host,"",false);
        check(!legacyGuest.CanEdit,"ending a legacy session drops its edit grant");
        Join(a,"Amy",alice);Join(b,"Ben",bob);Flush();
        check(home.Home!.People.Length==3&&alice.Seat==a&&bob.Seat==b,"confirmed seats, not pending invitations, share a household");
        var shares=Household.Split(shared.Amount,[a,b,host]);
        check(shares.Values.Sum()==199.99m&&shares.Values.Max()-shares.Values.Min()==.01m&&
            Household.Split(shared.Amount,[b,host,a]).SequenceEqual(shares),"family shares preserve every cent regardless of arrival order");
        check(Household.Split(.01m,[host,a,b]).Values.Sum()==.01m,"one-cent charge splits without overpayment");
        home.SetBudget(1500,"USD");Flush();
        var oldCurrency=bob.Home!;
        home.SetBudget(2100,"EUR");Flush();
        var oldLimit=alice.Home!;
        home.SetBudget(2700,"EUR");Flush();
        reject(()=>bob.AddSpending("Stale",20,DateTime.Today,oldCurrency),"open editor cannot post spending in a different currency");
        reject(()=>alice.SetBudget(600,"EUR",oldLimit),"open editor cannot silently replace a newer family limit");
        alice.AddShopping("Dark coffee");
        check(alice.AwaitingConfirmation&&alice.HasPendingTransfers,"family request remains pending until organizer acknowledges it");
        var request=alice.Send(host);
        home.Receive(a,request);home.Receive(a,request);
        check(home.Home!.Lines.Length==1,"repeated requests apply once");
        Flush();
        check(!alice.AwaitingConfirmation&&bob.Home!.Lines.Single().Name=="Dark coffee","shopping list reaches other members");
        var coffee=bob.Home!.Lines.Single();
        bob.CheckShopping(coffee.Id,true);Flush();
        check(alice.Home!.Lines.Single().Done&&home.Home!.History[0].Author==b,"checkmarks and authenticated activity reach everyone");
        bob.AddSpending("Utilities",129.71m,DateTime.Today,oldLimit);Flush();
        check(alice.Home!.Spent(DateTime.Today)==129.71m&&alice.Home.Limit==2700&&
            !parent.Export().Contains("Utilities")&&!child.Export().Contains("Utilities"),"shared monthly expenses stay outside private backups");
        reject(()=>home.SetBudget(30,"CNY"),"changing currency cannot relabel existing family spending");
        var offer=alice.Others.Single();
        alice.MarkPaid(host,offer.Value.Id,offer.Value.Date,a);Flush();
        bob.Reimburse(host,offer.Value.Id,offer.Value.Date,b,true);Flush();
        check(home.Home!.Payments.Single().PaidBy==a&&alice.Home!.Payments.Single().Repaid.SequenceEqual([b]),"payer and reimbursement are scoped to one renewal");
        reject(()=>home.MarkPaid(host,hidden.Id,hidden.Date,b),"payment cannot reference an unshared subscription");
        var forged=JsonNode.Parse(alice.Send(host))!;
        forged["home"]=JsonNode.Parse("{}");
        reject(()=>home.Receive(a,forged.ToJsonString()),"malformed family requests rejected");
        alice.AddShopping("Stale");home.AddShopping("Orange");Flush();
        check(errors.Count==1&&!home.Home!.Lines.Any(x=>x.Name=="Stale")&&!alice.AwaitingConfirmation,"concurrent updates signal a conflict, never overwrite");
        home.Permission(a,false);Flush();
        check(!alice.CanEdit&&bob.CanEdit,"separate edit permissions");
        reject(()=>alice.AddShopping("Disallowed"),"read-only shopping is enforced locally");
        reject(()=>alice.Edit(alice.Others.Single(),shared),"read-only subscription editor is disabled");
        alice.Avatar(6);Flush();
        check(bob.Home!.People.Single(p=>p.Id==a).Avatar==6,"viewer can choose own avatar");
        alice.Avatar(3);
        var attack=JsonNode.Parse(alice.Send(host))!;
        attack["home"]!["op"]="budget";
        attack["home"]!["text"]="USD";
        attack["home"]!["amount"]=130;
        home.Receive(a,attack.ToJsonString());
        alice.Receive(host,home.Send(a));Flush();
        check(home.Home!.Limit==2700&&errors.Count==2,"host rejects unauthorized writes from modified clients");
        home.Permission(a,true);Flush();
        var before=alice.Others.Single();var update=before.Value.Copy();update.Amount=1;
        alice.Edit(before,update);
        home.Permission(a,false);Flush();
        check(parent.Entries.Single(e=>e.Id==shared.Id).Amount==199.99m&&errors.Count==3,"downgrade blocks an already open subscription editor at delivery");
        var detached=alice.Home!;
        detached.People[0]=new FamilyPerson("spoof","Bad",0,false);
        check(alice.Home!.People[0].Id==host,"family views cannot mutate organizer state");
        var file=Path.Combine(dir,"household.json");
        var restored=new FamilyBoard(parent,dir,true);
        check(!File.ReadAllText(file).Contains("Utilities")&&restored.Home!.Spent(DateTime.Today)==129.71m&&
            !restored.Home.People.Single(x=>x.Id==a).Edit,"encrypted home and permissions survive restart");
        check(!home.Send(a).Contains(hidden.Name)&&!home.Send(b).Contains(shared.Id)&&
            !File.Exists(Path.Combine(guest,"household.json")),"private records and internal IDs stay private, guest board is transient");
        var third=Guid.NewGuid().ToString("N");
        home.Peer(third,"Chen",true,false);
        Flush();
        check(home.Home!.Payments.Single().Participants.Length==3&&
            !home.Home.Payments[0].Participants.Contains(third),"joining does not change completed payment shares");
        home.RemovePerson(third);
        var changed=parent.Entries.Single(x=>x.Id==shared.Id);
        changed.Name="New service name";
        parent.Save(changed);Flush();
        check(home.Home!.Payments.Length==1&&bob.Home!.History[0].Operation=="edit"&&
            bob.Home.History[0].Author==host,"host's own edits reach the history without resetting unchanged terms");
        changed.Amount=211.33m;
        parent.Save(changed);Flush();
        check(home.Home!.Payments.Length==0&&bob.Home!.Payments.Length==0,
            "price changes clear payment and reimbursement markers");
        home.MarkPaid(host,offer.Value.Id,shared.Date,a);Flush();
        changed.Date=DateTime.Today.AddMonths(1).ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        parent.Save(changed);Flush();
        check(home.Home!.Payments.Length==0&&alice.Home!.Payments.Length==0,"renewal clears payment markers");
        home.MarkPaid(host,offer.Value.Id,changed.Date,a);Flush();
        home.Share(shared.Id,false);Flush();
        check(alice.Others.Count==0&&bob.Home!.Payments.Length==0,"revoking a subscription removes its payment details");
        home.Peer(a,"Amy",false);alice.Peer(host,"",false);
        check(alice.Home==null&&alice.Seat=="","guest discards household after disconnect");
        check(!alice.CanEdit,"disconnect revokes cached edit permission");
        home.RemovePerson(a);
        check(home.Home!.People.Length==2,"revoked seats no longer count toward split pricing");
        reject(()=>home.Receive(a,request),"revoked seat cannot replay a command");
    }
}
