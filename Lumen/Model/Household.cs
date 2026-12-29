using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumen;

public sealed record FamilyPerson(string Id,string Name,int Avatar,bool Edit);
public sealed record FamilyLine(string Id,string Name,decimal Amount,string Day,bool Done,string Author);
public sealed record FamilyPayment(string Owner,string Key,string Term,string PaidBy,string[] Repaid,
    decimal Amount,string Currency,string Period,string[] Participants);
public sealed record FamilyEvent(string Id,string Author,string Operation,long Time,string Subject);
public sealed record Household(string Revision,string Currency,decimal Limit,FamilyPerson[] People,
    FamilyLine[] Lines,FamilyPayment[] Payments,FamilyEvent[] History)
{
    public decimal Spent(DateTime month)
    {
        string prefix=Entry.Iso(month)[..7];
        return Lines.Where(x=>x.Amount>0&&x.Day.StartsWith(prefix,StringComparison.Ordinal)).Sum(x=>x.Amount);
    }

    // Distribute indivisible cents in a stable order. No participant pays a fraction of a cent.
    public static Dictionary<string,decimal> Split(decimal amount,IEnumerable<string> participants)
    {
        var ids=participants.Distinct().Order(StringComparer.Ordinal).ToArray();
        if(ids.Length==0||amount is <.01m or >999999999.99m||decimal.Round(amount,2)!=amount)
            throw new InvalidDataException("Проверьте сумму и остаток.");
        long cents=decimal.ToInt64(amount*100);
        var result=new Dictionary<string,decimal>();
        for(int i=0;i<ids.Length;i++)result.Add(ids[i],(cents/ids.Length+(i<cents%ids.Length?1:0))/100m);
        return result;
    }

    internal Household Detached()=>this with
    {
        People=[..People],Lines=[..Lines],History=[..History],
        Payments=Payments.Select(p=>p with {Repaid=[..p.Repaid],Participants=[..p.Participants]}).ToArray()
    };
}

// No ledger, profile or local subscription ID is accepted by the family command codec.
// The actor is always derived from the authenticated link on the organiser's device.
internal sealed record HomeChange(string Id,string Revision,string Op,string Key,string Text,decimal Amount,
    string Date,string Person,string Owner,bool Flag);
internal sealed record HomeReply(string Seat,Household State,string Ack,bool Accepted);

[JsonSourceGenerationOptions(PropertyNamingPolicy=JsonKnownNamingPolicy.CamelCase,
    GenerationMode=JsonSourceGenerationMode.Metadata,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,AllowDuplicateProperties=false)]
[JsonSerializable(typeof(HomeReply))]
[JsonSerializable(typeof(HomeChange))]
[JsonSerializable(typeof(Household))]
internal partial class HomeJson : JsonSerializerContext { }

public sealed partial class FamilyBoard
{
    const string AccessDenied="У вас доступ только для просмотра.";
    const string RefreshRequired="Общие данные изменились. Проверьте их и повторите действие.";
    const string PendingAction="Дождитесь подтверждения предыдущего изменения.";
    const int MaxPeople=64,MaxLines=600,MaxLog=80,MaxPayments=500;
    readonly string houseFile;
    Household? home;
    string seat="";
    HomeChange? outgoing;

    // Version 1 accepts any GUID in a session. Version 2 uses the custom UUID
    // version nibble only as a capability hint, never as an authorization check.
    static string SessionToken()
    {
        string id=Token();
        return id[..12]+"8"+id[13..];
    }
    static bool SupportsHome(string session)=>session.Length==32&&session[12]=='8';

    public Household? Home { get { lock(gate)return home?.Detached(); } }
    public string Seat { get { lock(gate)return seat; } }
    public bool CanEdit
    {
        get
        {
            lock(gate)
            {
                if(host)return true;
                if(!links.TryGetValue(Host,out var organizer)||!organizer.Connected)return false;
                if(home!=null)return Allowed(seat);
                // A 2.x catalogue can precede the authenticated role by one
                // exchange. Only a connected 1.x organiser has no role frame.
                return organizer.Remote.Length!=0 && !SupportsHome(organizer.Remote);
            }
        }
    }
    public bool AwaitingConfirmation { get {lock(gate)return outgoing!=null;} }
    bool Allowed(string actor)=>actor==Host||home?.People.Any(p=>p.Id==actor&&p.Edit)==true;
    static bool PersonId(string id)=>id==Host||IsToken(id);
    static bool ValidMoney(decimal value)=>value>=0&&value<=999999999.99m&&decimal.Round(value,2)==value;
    static bool ValidDay(string date)=>DateTime.TryParseExact(date,"yyyy-MM-dd",CultureInfo.InvariantCulture,
        DateTimeStyles.None,out var d)&&d.Year>=1900;

    static void CheckHome(Household value)
    {
        if(value==null||!IsToken(value.Revision)||!ValidMoney(value.Limit)||
            value.People is not {Length:>0 and <=MaxPeople}||value.Lines is not {Length:<=MaxLines}||
            value.Payments is not {Length:<=MaxPayments}||value.History is not {Length:<=MaxLog})throw Bad();
        new Profile{Currency=value.Currency}.Validate();
        var people=new HashSet<string>();
        foreach(var p in value.People)
            if(p==null||!PersonId(p.Id)||p.Avatar is <0 or >7||!ValidLabel(p.Name)||!people.Add(p.Id)||
                p.Id==Host&&!p.Edit)throw Bad();
        if(!people.Contains(Host))throw Bad();
        var lines=new HashSet<string>();
        foreach(var item in value.Lines)
            if(item==null||!IsToken(item.Id)||!lines.Add(item.Id)||!ValidMoney(item.Amount)||
               string.IsNullOrWhiteSpace(item.Name)||item.Name.Length>140||item.Name.Any(char.IsControl)||
               !ValidDay(item.Day)||!PersonId(item.Author)||item.Done&&item.Amount!=0)throw Bad();
        var keys=new HashSet<(string,string)>();
        foreach(var p in value.Payments)
        {
            if(p==null||!people.Contains(p.Owner)||!IsToken(p.Key)||!ValidDay(p.Term)||
               !keys.Add((p.Owner,p.Key))||!people.Contains(p.PaidBy)||p.Repaid is not {Length:<=MaxPeople}||
               p.Amount<=0||!ValidMoney(p.Amount)||p.Period is not ("week" or "month" or "quarter" or "year")||
               p.Participants is not {Length:>0 and <=MaxPeople}||!p.Participants.Contains(p.PaidBy)||
               !p.Participants.All(people.Contains)||p.Participants.Distinct().Count()!=p.Participants.Length||
               p.Repaid.Any(id=>id==p.PaidBy||!p.Participants.Contains(id))||p.Repaid.Distinct().Count()!=p.Repaid.Length)throw Bad();
            new Profile{Currency=p.Currency}.Validate();
        }
        var events=new HashSet<string>();
        foreach(var e in value.History)
            if(e==null||!IsToken(e.Id)||!events.Add(e.Id)||!PersonId(e.Author)||
               e.Time is <0 or >253402300799||e.Subject!=""&&!PersonId(e.Subject)||
               e.Operation is not ("add" or "check" or "delete" or "budget" or "spend" or "avatar" or
               "role" or "pay" or "repay" or "edit" or "join" or "leave" or "share" or "hide"))throw Bad();
    }

    Household LoadHome()
    {
        if(!File.Exists(houseFile))
            return new Household(Token(),ledger.Profile.Currency,0,[new FamilyPerson(Host,Organiser,0,true)],[],[],[]);
        if(new FileInfo(houseFile).Length>MaxFrame)throw Bad();
        var bytes=ledger.Vault?.Read(houseFile)??File.ReadAllBytes(houseFile);
        var value=JsonSerializer.Deserialize(bytes,HomeJson.Default.Household)??throw Bad();
        CheckHome(value);
        return value;
    }

    void Publish(Household value,string actor,string op,string subject="")
    {
        if(!host)throw Bad();
        var item=new FamilyEvent(Token(),actor,op,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),subject);
        var next=value with {Revision=Token(),History=[item,..value.History.Take(MaxLog-1)]};
        SaveHome(next);
        home=next;
    }

    void SaveHome(Household next)
    {
        CheckHome(next);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(next,HomeJson.Default.Household);
        if(bytes.Length>MaxFrame/2)throw new InvalidDataException("Слишком много общих записей.");
        if(ledger.Vault==null)LocalVault.WriteAtomic(houseFile,bytes);else ledger.Vault.Write(houseFile,bytes);
    }

    void AdmitPerson(string id,string label,bool editable)
    {
        if(!host||home==null||home.People.Any(p=>p.Id==id))return;
        if(home.People.Length>=MaxPeople)throw new InvalidDataException("Слишком много участников.");
        var person=new FamilyPerson(id,label,home.People.Length%8,editable);
        Publish(home with {People=[..home.People,person]},id,"join");
    }

    public void RemovePerson(string id)
    {
        lock(gate)
        {
            if(!host||id==Host||home==null||!home.People.Any(p=>p.Id==id))return;
            Publish(home with
            {
                People=home.People.Where(p=>p.Id!=id).ToArray(),
                Payments=home.Payments.Where(p=>p.Owner!=id&&!p.Participants.Contains(id)).ToArray()
            },Host,"leave",id);
            links.Remove(id);
        }
        Changed?.Invoke();
    }

    void DisconnectHome()
    {
        if(host)return;
        home=null;seat="";outgoing=null;
    }

    // Commands are single-flight. The guest observes only confirmed state,
    // with an explicit negative acknowledgement on a stale revision.
    void Submit(string op,string key="",string text="",decimal amount=0,string date="",
        string person="",string owner="",bool flag=false,Household? displayed=null)
    {
        lock(gate)
        {
            if(home==null||!host&&!Registered(Host).Connected)throw new InvalidDataException(Disconnected);
            if(!host&&!Allowed(seat)&&op!="avatar")throw new InvalidDataException(AccessDenied);
            if(outgoing!=null)throw new InvalidDataException(PendingAction);
            // The editor can stay open while a peer changes the currency or
            // budget. Never reinterpret an amount or overwrite a newer limit.
            if(displayed!=null && (displayed.Currency!=home.Currency ||
               op=="budget" && displayed.Limit!=home.Limit))throw new InvalidDataException(RefreshRequired);
            var change=new HomeChange(Token(),home.Revision,op,key,text,amount,date,person,owner,flag);
            ValidateCommand(change);
            if(host)ApplyChange(Host,change);else outgoing=change;
        }
        Changed?.Invoke();
    }

    public void SetBudget(decimal amount,string currency,Household? displayed=null)=>
        Submit("budget",text:currency,amount:amount,displayed:displayed);
    public void AddShopping(string name)=>Submit("add",text:name.Trim(),date:Entry.Iso(DateTime.Today));
    public void AddSpending(string name,decimal amount,DateTime date,Household? displayed=null)=>
        Submit("spend",text:name.Trim(),amount:amount,date:Entry.Iso(date),displayed:displayed);
    public void CheckShopping(string id,bool done)=>Submit("check",key:id,flag:done);
    public void DeleteLine(string id)=>Submit("delete",key:id);
    public void Avatar(int value)=>Submit("avatar",amount:value);
    public void Permission(string member,bool canEdit)
    {
        if(!host)throw new InvalidDataException(AccessDenied);
        Submit("role",person:member,flag:canEdit);
    }
    public void MarkPaid(string owner,string key,string due,string payer)=>Submit("pay",key:key,date:due,owner:owner,person:payer);
    public void Reimburse(string owner,string key,string due,string who,bool paid)=>Submit("repay",key:key,date:due,owner:owner,person:who,flag:paid);

    public string? PublicKey(string localId)
    {
        lock(gate)
        {
            RefreshLocal();
            return approvals.TryGetValue(localId,out var key)&&local.ContainsKey(key)?key:null;
        }
    }

    static void ValidateCommand(HomeChange c)
    {
        if(!IsToken(c.Id)||!IsToken(c.Revision)||!ValidMoney(c.Amount)||
           c.Op is not ("add" or "check" or "delete" or "budget" or "spend" or "role" or "avatar" or "pay" or "repay")||
           c.Key!=""&&!IsToken(c.Key)||c.Person!=""&&!PersonId(c.Person)||c.Owner!=""&&!PersonId(c.Owner)||
           c.Text.Length>140||c.Text.Any(char.IsControl)||c.Date!=""&&!ValidDay(c.Date))throw Bad();
        if(c.Op is "spend" or "add"&&(string.IsNullOrWhiteSpace(c.Text)||!ValidDay(c.Date))||
           c.Op=="spend"&&c.Amount==0||c.Op=="add"&&c.Amount!=0)
            throw new InvalidDataException("Проверьте название, сумму и дату.");
    }

    void ApplyChange(string actor,HomeChange c)
    {
        var state=home??throw Bad();
        var who=state.People.FirstOrDefault(p=>p.Id==actor)??throw Bad();
        if(c.Revision!=state.Revision)throw new InvalidDataException(RefreshRequired);
        if(!who.Edit&&c.Op!="avatar")throw new InvalidDataException(AccessDenied);
        string subject=c.Key;
        switch(c.Op)
        {
            case "role":
                if(actor!=Host||c.Person==Host||!state.People.Any(p=>p.Id==c.Person))throw Bad();
                state=state with {People=state.People.Select(p=>p.Id==c.Person?p with {Edit=c.Flag}:p).ToArray()};
                subject=c.Person;
                break;
            case "avatar":
                if((int)c.Amount!=c.Amount||c.Amount>7)throw Bad();
                state=state with {People=state.People.Select(p=>p.Id==actor?p with {Avatar=(int)c.Amount}:p).ToArray()};
                subject=actor;
                break;
            case "budget":
                new Profile{Currency=c.Text}.Validate();
                if(state.Currency!=c.Text&&state.Lines.Any(x=>x.Amount>0))
                    throw new InvalidDataException("Сначала удалите общие расходы в прежней валюте.");
                state=state with {Limit=c.Amount,Currency=c.Text};
                break;
            case "add":
            case "spend":
                if(state.Lines.Length>=MaxLines)throw new InvalidDataException("Слишком много общих записей.");
                subject=Token();
                var line=new FamilyLine(subject,c.Text,c.Amount,c.Date,false,actor);
                state=state with {Lines=[line,..state.Lines]};
                break;
            case "check":
            case "delete":
                var original=state.Lines.FirstOrDefault(x=>x.Id==c.Key)??throw Bad();
                if(c.Op=="check"&&original.Amount!=0)throw Bad();
                state=state with {Lines=c.Op=="check"?
                    state.Lines.Select(x=>x.Id==c.Key?x with{Done=c.Flag}:x).ToArray():
                    state.Lines.Where(x=>x.Id!=c.Key).ToArray()};
                break;
            case "pay":
            case "repay":
                if(c.Person!=""&&!state.People.Any(p=>p.Id==c.Person))throw Bad();
                RefreshLocal();
                var row=c.Owner==Host?local.GetValueOrDefault(c.Key)?.Offer:
                    Visible().FirstOrDefault(r=>r.Owner==c.Owner&&r.Key==c.Key);
                if(row==null||row.Data.Date!=c.Date||!row.Data.Active)throw new InvalidDataException(Unavailable);
                var other=state.Payments.Where(p=>p.Owner!=c.Owner||p.Key!=c.Key).ToList();
                if(c.Op=="pay")
                {
                    if(c.Person!="")other.Add(new FamilyPayment(c.Owner,c.Key,c.Date,c.Person,[],
                        row.Data.Amount,row.Currency,row.Data.Period,state.People.Select(p=>p.Id).ToArray()));
                }
                else
                {
                    var payment=state.Payments.FirstOrDefault(p=>p.Owner==c.Owner&&p.Key==c.Key&&p.Term==c.Date);
                    if(payment==null||!Matches(payment,row)||c.Person==""||payment.PaidBy==c.Person||
                        !payment.Participants.Contains(c.Person)||
                        actor!=Host&&actor!=payment.PaidBy&&actor!=c.Person)throw Bad();
                    string[] paid=c.Flag?payment.Repaid.Append(c.Person).Distinct().ToArray():
                        payment.Repaid.Where(id=>id!=c.Person).ToArray();
                    other.Add(payment with{Repaid=paid});
                }
                state=state with {Payments=other.ToArray()};
                break;
            default:throw Bad();
        }
        Publish(state,actor,c.Op,subject);
        if(c.Op=="role"&&!c.Flag)
            foreach(var destination in links.Values)
                foreach(var pending in destination.Pending.Values.Where(p=>p.Origin==c.Person).ToArray())
                {
                    Finish(pending,false);
                    destination.Pending.Remove(pending.Edit.Id);
                }
    }
}
