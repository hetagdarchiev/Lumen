using System.Text.Json;

namespace Lumen;

public sealed partial class FamilyBoard
{
    void ReadHousehold(JsonElement part,Frame frame)
    {
        frame.Modern=true;
        if(host)
        {
            if(part.ValueKind==JsonValueKind.Null)return;
            var command=part.Deserialize(HomeJson.Default.HomeChange)??throw Bad();
            ValidateCommand(command);
            frame.Command=command;
            return;
        }
        var reply=part.Deserialize(HomeJson.Default.HomeReply)??throw Bad();
        CheckHome(reply.State);
        if(!IsToken(reply.Seat)||!reply.State.People.Any(p=>p.Id==reply.Seat)||
           reply.Ack!=""&&!IsToken(reply.Ack))throw Bad();
        frame.Reply=reply;
    }

    bool ProcessHousehold(string peer,Link link,Frame frame,ref bool failed)
    {
        if(!host)
        {
            var reply=frame.Reply??throw Bad();
            bool changed=home?.Revision!=reply.State.Revision||seat!=reply.Seat;
            if(outgoing!=null&&reply.Ack==outgoing.Id)
            {
                failed=!reply.Accepted;
                outgoing=null;
                changed=true;
            }
            seat=reply.Seat;home=reply.State;
            return changed;
        }
        if(frame.Command is not {} action){link.LastChange=null;link.Accepted=false;return false;}
        if(link.LastChange==action)return false;
        link.LastChange=action;
        try
        {
            ApplyChange(peer,action);
            link.Accepted=true;
            return true;
        }
        catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            link.Accepted=false;
            return false;
        }
    }

    // The host never sends stale payment metadata for removed/inactive offers.
    // The key below is the random public handle, never the owner's record ID.
    Household ForFamily(string peer)
    {
        var current=home??throw Bad();
        if(!current.People.Any(p=>p.Id==peer))throw Bad();
        if(current.Payments.Length==0)return current;
        var offers=local.Values.Select(x=>x.Offer).Concat(Visible()).ToDictionary(x=>(x.Owner,x.Key));
        return current with { Payments=current.Payments.Where(p=>
            offers.TryGetValue((p.Owner,p.Key),out var row)&&Matches(p,row)).ToArray() };
    }

    static bool Matches(FamilyPayment payment,Row row)=>row.Data.Active&&payment.Amount==row.Data.Amount&&
        payment.Term==row.Data.Date&&payment.Currency==row.Currency&&payment.Period==row.Data.Period;

    void ReconcilePayments(string owner,IEnumerable<Row> rows)
    {
        if(!host||home==null||home.Payments.Length==0)return;
        var items=rows.ToDictionary(x=>x.Key);
        var remaining=home.Payments.Where(p=>p.Owner!=owner||
            items.TryGetValue(p.Key,out var row)&&Matches(p,row)).ToArray();
        if(remaining.Length==home.Payments.Length)return;
        home=home with {Payments=remaining,Revision=Token()};
        try{SaveHome(home);}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException)
        {Error?.Invoke("Не удалось сохранить историю семьи.");}
    }

    void RecordSubscription(string actor,string op,string key)
    {
        if(!host||home==null)return;
        // A failed history write cannot roll back a separately committed owner's
        // change or turn an acknowledged edit into a request to repeat that edit.
        try
        {
            var value=op=="hide"&&key!=""?
                home with {Payments=home.Payments.Where(x=>x.Owner!=actor||x.Key!=key).ToArray()}:home;
            Publish(value,actor,op,key);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException)
        {Error?.Invoke("Не удалось сохранить историю семьи.");}
    }

    void TrackPublications(string peer,Link link,Frame incoming)
    {
        var old=link.Rows.ToDictionary(row=>row.Key);
        var visible=incoming.Rows.Select(r=>r.Key).ToHashSet();
        var edits=link.Pending.Values.Select(p=>p.Edit.Key).ToHashSet();
        // Keep one event per type for a bulk refresh. This bounds writes when many
        // records change in one snapshot, including on an intermittent connection.
        foreach(var item in incoming.Rows)
            if(!old.ContainsKey(item.Key)){RecordSubscription(peer,"share",item.Key);break;}
        foreach(var item in incoming.Rows)
            if(old.TryGetValue(item.Key,out var row)&&item.Data!=row.Data&&!edits.Contains(item.Key))
            {RecordSubscription(peer,"edit",item.Key);break;}
        foreach(var item in link.Rows)
            if(!visible.Contains(item.Key)){RecordSubscription(peer,"hide",item.Key);break;}
    }
}
