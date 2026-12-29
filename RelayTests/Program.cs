using Lumen;
using Lumen.Relay;
using System.Security.Cryptography;
using System.Text;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;

static void Check(bool success,string label)
{
    if(!success)throw new Exception(label);
    Console.WriteLine("OK "+label);
}
static async Task Await(Func<bool> ready,string label)
{
    var t=Stopwatch.StartNew();
    while(!ready()&&t.Elapsed<TimeSpan.FromSeconds(25))await Task.Delay(150);
    Check(ready(),label);
}
static async Task Reject(Func<Task> action,string label)
{
    try{await action();}
    catch(Exception e) when(e is InvalidOperationException or InvalidDataException or IOException)
    {Check(true,label);return;}
    throw new Exception(label);
}
if(args is ["--https"])
{
    await HttpsChecks.Run(Check,Await);
    return;
}
if(args.Length!=0)throw new ArgumentException("Expected no arguments or --https");
var root=Path.Combine(AppContext.BaseDirectory,"relay-test-"+Guid.NewGuid().ToString("N"));
string Dir(string name)=>Path.Combine(root,name);
var setup=Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
var rooms=Dir("service");
await using var app=RelayHost.Build(["--Logging:LogLevel:Default=Warning"],rooms,setup);
app.Urls.Add("http://127.0.0.1:0");
await app.StartAsync();
var address=app.Urls.Single();
try
{
    Ledger BookAt(string folder)
    {
        var path=Dir(folder);
        var book=new Ledger(path,LocalVault.Open(path));
        book.ClearExamples();
        return book;
    }
    var a=BookAt("desktop");var b=BookAt("phone");var c=BookAt("tablet");
    using var desktop=new CloudSync(Dir("desktop"),a,true);
    using var phone=new CloudSync(Dir("phone"),b,true);
    using var tablet=new CloudSync(Dir("tablet"),c,true);
    using var production=new CloudSync(Dir("desktop"),a);
    Check(!desktop.Enabled&&Directory.GetFiles(rooms).Length==0,"offline by default");
    await Reject(()=>production.CreateAsync(address,setup),"normal clients require HTTPS");
    await Reject(()=>desktop.CreateAsync(address,setup+"X"),"unknown setup token rejected");
    await Reject(()=>phone.JoinAsync("F1 invalid"),"family code cannot grant personal access");
    var original=new Entry{Name="PRIVATE-DESKTOP",Amount=345.67m};
    a.Save(original);
    await desktop.CreateAsync(address,setup);
    string code=desktop.Code;
    Check(code.StartsWith("L2 ")&&desktop.Owner,"owner invitation created after upload");
    string serverFile=Directory.GetFiles(rooms,"*.room").Single();
    var stored=Encoding.UTF8.GetString(File.ReadAllBytes(serverFile));
    Check(!stored.Contains(original.Name)&&!stored.Contains(original.Id)&&!stored.Contains(code.Split(' ')[3])&&
        !stored.Contains(setup)&&!stored.Contains(code.Split(' ')[2]),"service stores only sealed personal payload and opaque metadata");
    string wrong=code[..^1]+(code[^1]=='b'?"a":"b");
    var pristine=c.Snapshot();
    await Reject(()=>tablet.JoinAsync(wrong),"wrong data key rejected");
    Check(c.Snapshot()==pristine&&!tablet.Enabled&&!File.Exists(Path.Combine(Dir("tablet"),"online.bin")),"failed join leaves journal unchanged");
    b.Save(new Entry{Name="PRIVATE-PHONE",Amount=72m});
    c.Save(new Entry{Name="PRIVATE-TABLET",Amount=89m});
    await Task.WhenAll(phone.JoinAsync(code),tablet.JoinAsync(code));
    await Await(()=>a.Entries.Count==3&&a.Snapshot()==b.Snapshot()&&a.Snapshot()==c.Snapshot(),"concurrent joins merge instead of overwriting");
    Check(!phone.Owner&&!tablet.Owner,"joining does not convey remote removal capability");
    await Reject(phone.DeleteAsync,"only the creator can delete the room");
    var source=new[]{a,b,c};
    await Task.WhenAll(source.Select((book,index)=>Task.Run(()=>
    {
        for(int i=0;i<6;i++)book.Save(new Entry{Name="Row "+index+" "+i,Amount=i+1});
    })));
    await Await(()=>a.Entries.Count==21&&a.Snapshot()==b.Snapshot()&&b.Snapshot()==c.Snapshot(),"three concurrent editors converge across relay");
    Check(File.ReadAllBytes(Path.Combine(Dir("phone"),"online.bin")).AsSpan().StartsWith("LUM2"u8),"cloud access details protected at rest");
    phone.Dispose();
    b.Save(new Entry{Name="Offline",Amount=17});
    a.Delete(original.Id);
    using var back=new CloudSync(Dir("phone"),b,true);
    back.Resume();
    await Await(()=>a.Entries.Any(e=>e.Name=="Offline")&&b.Entries.All(x=>x.Id!=original.Id)&&a.Snapshot()==b.Snapshot(),
        "offline edits and tombstones merge on restart");
    tablet.Disconnect();back.Disconnect();
    var valid=File.ReadAllBytes(serverFile);
    try
    {
        var damaged=valid.ToArray();damaged[^1]^=1;File.WriteAllBytes(serverFile,damaged);
        using var visitor=new CloudSync(Dir("tablet"),c,true);
        var before=c.Snapshot();
        await Reject(()=>visitor.JoinAsync(code),"tampered server data rejected");
        Check(c.Snapshot()==before,"tampering never replaces good local records");
    }
    finally{File.WriteAllBytes(serverFile,valid);}
    await desktop.DeleteAsync();
    Check(!File.Exists(serverFile)&&!desktop.Enabled&&a.Entries.Count==21,"remove remote data without deleting the local journal");
    await Reject(()=>tablet.JoinAsync(code),"retired invitations no longer work");
    var familyBook=BookAt("familyOwner");
    var guestBook=BookAt("familyGuest");
    using var family=new FamilyHub(Dir("familyOwner"),familyBook,true);
    using var guest=new FamilyHub(Dir("familyGuest"),guestBook,true);
    family.Create();
    var sub=new Entry{Kind="subs",Name="Private family streaming",Amount=398.42m};
    familyBook.Save(sub);
    family.Board!.Share(sub.Id,true);
    var link=await family.InviteOnlineAsync("Member",address,setup);
    var invite=link.Link.Code;
    Check(invite.StartsWith("F2 ")&&!invite.Contains(setup)&&link.Link.ViaRelay,"internet invitation is distinct and contains no server admin token");
    await Reject(()=>tablet.JoinAsync(invite),"F2 family invitation does not grant cloud ledger access");
    await guest.JoinAsync(invite);
    await Await(()=>link.Link.Connected&&link.Link.Bound&&guest.Board!.Home?.People.Length==2&&
        guest.Board.Others.Any(x=>x.Value.Name==sub.Name),"family over end-to-end TLS through a WebSocket room");
    guest.Board!.AddShopping("On devices only");
    await Await(()=>family.Board!.Home!.Lines.Any(x=>x.Name=="On devices only")&&!guest.Board!.AwaitingConfirmation,"two-way confirmation over tunnel");
    var serviceFile=Directory.GetFiles(rooms,"*.room").Single();
    Check(new FileInfo(serviceFile).Length==41,"family room stores no messages or subscription snapshots");
    var shared=guest.Board.Others.Single();
    var value=shared.Value.Copy();value.Amount=123.45m;
    guest.Board.Edit(shared,value);
    await Await(()=>familyBook.Entries.Single().Amount==123.45m&&guest.Board.Others.SingleOrDefault()?.Value.Amount==123.45m,"family changes reach the original owner through the relay");
    Check(!guestBook.Entries.Any(),"internet family membership does not copy private records");
    guest.Pause();
    await Await(()=>!link.Link.Connected&&guest.Board!.Home==null,"disconnect clears the remote board");
    guest.Wake();
    await Await(()=>link.Link.Connected&&guest.Board!.Home?.Lines.Length==1,"reconnect verifies the bound device and refreshes the board");
    family.Revoke(link);
    await Await(()=>!File.Exists(serviceFile)&&guest.Board!.Others.Count==0,"revocation closes the tunnel and invalidates the relay ticket");
}
finally
{
    await app.StopAsync();
    if(Directory.Exists(root))Directory.Delete(root,true);
}
