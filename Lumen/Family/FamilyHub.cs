using System.Text.Json;

namespace Lumen;

/// <summary>One opt-in family per device. The organiser uses a different secure channel per seat.
/// Neither the previous family's approvals nor the private sync file are reused after leaving.</summary>
public sealed class FamilyHub : IDisposable
{
    readonly Ledger ledger;
    readonly string root,manifest;
    readonly bool test;
    readonly List<Member> members = [];
    string id="";
    bool stopped, paused;
    public string GroupId => id;
    public event Action? Left;
    public const string Organiser = "host";

    public sealed class Member(string id, string name, LanSync link, bool edit)
    {
        public string Id {get;}=id;
        public string Name {get;}=name;
        public LanSync Link {get;}=link;
        internal bool InitialEdit {get;}=edit;
        internal readonly object Gate=new();
        internal bool Revoked;
    }
    public IReadOnlyList<Member> Members => members;
    public FamilyBoard? Board {get;private set;}
    public bool Active => Board!=null;
    public bool Host {get;private set;}
    public bool Busy {get;private set;}
    public event Action? Changed;
    public event Action<string>? Error;
    public FamilyHub(string folder,Ledger ledger,bool loopbackOnly=false)
    {
        root=Path.Combine(folder,"family");
        manifest=Path.Combine(root,"membership.json");
        this.ledger=ledger;
        test=loopbackOnly;
    }

    void Open(string group,bool host)
    {
        if(Active||stopped)throw new InvalidOperationException();
        id=group;Host=host;
        string folder=Path.Combine(root,id);
        Directory.CreateDirectory(folder);
        var board=new FamilyBoard(ledger,folder,host);
        Board=board;
        board.Changed+=()=>{if(Board==board&&!stopped)Changed?.Invoke();};
        board.Error+=message=>{if(Board==board&&!stopped)Error?.Invoke(message);};
    }
    Member Attach(string peer,string name,bool edit=true)
    {
        var board=Board??throw new InvalidOperationException();
        string dir=Path.Combine(root,id,peer);
        Directory.CreateDirectory(dir);
        board.Peer(peer,name,false);
        Member member=null!;
        var link=new LanSync(dir,()=>{
            lock(member.Gate){
                if(member.Revoked||stopped||board!=Board)throw new OperationCanceledException();
                return board.Send(peer);
            }
        },json=>{
            lock(member.Gate){
                if(member.Revoked||stopped||board!=Board)throw new OperationCanceledException();
                board.Receive(peer,json);
                return Task.CompletedTask;
            }
        },familyChannel:true,loopbackOnly:test){ Vault=ledger.Vault };
        member=new Member(peer,name,link,edit);
        bool connected=false;
        link.Changed+=()=>{
            lock(member.Gate){
                if(member.Revoked||stopped||board!=Board)return;
                if(link.Connected!=connected){
                    connected=link.Connected;
                    board.Peer(peer,name,connected,member.InitialEdit);
                }
            }
            Changed?.Invoke();
        };
        members.Add(member);
        return member;
    }

    public async Task ResumeAsync()
    {
        if(!File.Exists(manifest)||Active||stopped)return;
        try{
            using var doc=JsonDocument.Parse(ledger.Vault?.Read(manifest) ?? File.ReadAllBytes(manifest));
            var m=doc.RootElement;
            string group=m.GetProperty("group").GetString()??"";
            if(!Guid.TryParseExact(group,"N",out _))throw new InvalidDataException();
            Open(group,m.GetProperty("host").GetBoolean());
            if(Host && Board?.Home is {} state)
            {
                // Removing a seat commits the manifest before disconnecting. A
                // crash between those steps must not leave a phantom participant.
                var ids=m.GetProperty("links").EnumerateArray().Select(e=>e.GetProperty("key").GetString()).ToHashSet();
                foreach(var person in state.People.Where(p=>p.Id!=Organiser&&!ids.Contains(p.Id)))
                    Board.RemovePerson(person.Id);
            }
            foreach(var item in m.GetProperty("links").EnumerateArray()){
                string key=item.GetProperty("key").GetString()??"";
                if((Host?!Guid.TryParseExact(key,"N",out _):key!=Organiser)||members.Any(x=>x.Id==key))
                    throw new InvalidDataException();
                var entry=Attach(key,item.GetProperty("label").GetString()??"",
                    !item.TryGetProperty("edit",out var permission)||permission.GetBoolean());
                await entry.Link.ResumeAsync();
                if(entry.Link.Mode!=(Host?"host":"client"))throw new InvalidDataException();
            }
            if(!Host&&members.Count!=1)throw new InvalidDataException();
            Changed?.Invoke();
        }catch{
            Reset(false);
            Error?.Invoke("Не удалось прочитать настройки. Повторите сопряжение.");
        }
    }

    void Persist(Member? skip=null)
    {
        using var stream=new MemoryStream();
        using(var w=new Utf8JsonWriter(stream)){
            w.WriteStartObject();w.WriteString("group",id);w.WriteBoolean("host",Host);
            w.WriteStartArray("links");
            foreach(var m in members){
                if(m==skip)continue;
                w.WriteStartObject();w.WriteString("key",m.Id);w.WriteString("label",m.Name);
                w.WriteBoolean("edit",m.InitialEdit);w.WriteEndObject();
            }
            w.WriteEndArray();w.WriteEndObject();
        }
        if(ledger.Vault==null)LocalVault.WriteAtomic(manifest,stream.ToArray());
        else ledger.Vault.Write(manifest,stream.ToArray());
    }
    public void Create()
    {
        if(Busy||Active||stopped)return;
        Open(Guid.NewGuid().ToString("N"),true);
        try{Persist();}catch{Reset(false);throw;}
        Changed?.Invoke();
    }

    public Task<Member> InviteAsync(string name,bool canEdit=true)=>InviteCore(name,null,null,canEdit);
    public Task<Member> InviteOnlineAsync(string name,string server,string token,bool canEdit=true)=>InviteCore(name,server,token,canEdit);

    async Task<Member> InviteCore(string name,string? server,string? token,bool canEdit)
    {
        name=name.Trim();
        if(Busy||!Host||!Active||stopped)throw new InvalidOperationException();
        if(members.Count>=63)throw new InvalidDataException("Слишком много участников.");
        if(name.Length is 0 or >40||name.Any(char.IsControl))throw new InvalidDataException("Укажите имя участника");
        if(members.Any(m=>string.Equals(m.Name,name,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Участник с таким именем уже есть");
        Busy=true;
        Member? member=null;
        try{
            member=Attach(Guid.NewGuid().ToString("N"),name,canEdit);
            if(server==null)await member.Link.StartHostAsync();
            else await member.Link.StartRelayAsync(server,token??"");
            if(member.Revoked||stopped)throw new OperationCanceledException();
            Persist();
            return member;
        }catch{
            if(member!=null&&!member.Revoked)Drop(member,true);
            throw;
        }finally{Busy=false;if(paused)Pause();Changed?.Invoke();}
    }

    public async Task JoinAsync(string code)
    {
        if(Busy||Host||stopped)throw new InvalidOperationException();
        bool first=!Active;
        Busy=true;
        try{
            if(first){Open(Guid.NewGuid().ToString("N"),false); Attach(Organiser,"");}
            var member=members.Single();
            await member.Link.ConnectAsync(code.Trim());
            if(member.Revoked||stopped)throw new OperationCanceledException();
            Persist();
        }catch{if(first&&!stopped)Reset(true);throw;}
        finally{Busy=false;if(paused)Pause();Changed?.Invoke();}
    }

    public void Revoke(Member member)
    {
        if(!Host||Busy||!members.Contains(member))return;
        Persist(member);
        Drop(member,true);
        Changed?.Invoke();
    }
    void Drop(Member member,bool forget)
    {
        lock(member.Gate)member.Revoked=true;
        members.Remove(member);
        try{if(forget)member.Link.Stop();}
        finally{
            member.Link.Dispose();
            Board?.Peer(member.Id,member.Name,false);
            if(forget&&Host)Board?.RemovePerson(member.Id);
        }
    }
    public void Leave()
    {
        if(Busy)return;
        if(File.Exists(manifest))File.Delete(manifest);
        Reset(true);
        Left?.Invoke();
        Changed?.Invoke();
    }
    void Reset(bool forget)
    {
        foreach(var member in members.ToArray())Drop(member,forget);
        Board=null;Host=false;id="";
    }
    // Closing a background session must not forget a device's F1 binding.
    public void Pause()
    {
        paused=true;
        if(!Busy)foreach(var m in members.ToArray())m.Link.Pause();
    }
    public void Wake()
    {
        bool resume=paused;
        paused=false;
        foreach(var m in members.ToArray()){
            if(resume)_=m.Link.ResumeAsync();
            m.Link.Wake();
        }
    }
    public void Dispose(){stopped=true;Reset(false);}
}
