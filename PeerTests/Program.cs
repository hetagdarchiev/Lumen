using Lumen;
using System.Diagnostics;
var root=Path.Combine(AppContext.BaseDirectory,Guid.NewGuid().ToString("N"));
string pc=Path.Combine(root,"desktop"), phone=Path.Combine(root,"phone");
Ledger Open(string dir)=>new Ledger(dir,LocalVault.Open(dir));
var a=Open(pc);var b=Open(phone);
LanSync Link(Ledger db,string name)=>new(name,db.Snapshot,s=>{db.Merge(s);return Task.CompletedTask;},true){Vault=db.Vault};
async Task Check(string title,Func<bool> ok){
    var sw=Stopwatch.StartNew();
    while(!ok()&&sw.ElapsedMilliseconds<8000)await Task.Delay(50);
    if(!ok())throw new Exception(title);
    Console.WriteLine(title+"  "+sw.ElapsedMilliseconds+" ms");
}
a.ClearExamples();
var t=new Entry{Kind="tx",Name="Тест",Amount=290.50M};
var sub=new Entry{Kind="subs",Name="Облако",Amount=1200M,Period="year",Date=DateTime.Today.AddDays(10).ToString("yyyy-MM-dd"),Lead=3};
var task=new Entry{Kind="tasks",Name="Уведомление"};
b.Save(task);a.Save(t);
using var host=Link(a,pc);
using var client=Link(b,phone);
await host.StartHostAsync();
await client.ConnectAsync(host.Code);
await Check("Two existing records, demo removed",()=>a.Entries.Count==2&&a.Snapshot()==b.Snapshot());
b.Save(sub);
await Check("Subscription sync phone to desktop",()=>a.Entries.SingleOrDefault(x=>x.Id==sub.Id)?.Monthly==100M);
if(Alerts.Plan(a.Entries).Length!=2)throw new Exception("Notification schedule");
a.Delete(t.Id);
await Check("Deletion desktop to phone",()=>b.Entries.All(x=>x.Id!=t.Id));
client.Dispose();
var p=b.Profile;p.Theme="light";b.Save(p);
task.Done=true;a.Save(task);
using var afterReboot=Link(b,phone);
await afterReboot.ResumeAsync();
await Check("Offline changes, paired reconnect, complete equality",()=>a.Profile.Theme=="light"&&b.Entries.First(x=>x.Id==task.Id).Done&&a.Snapshot()==b.Snapshot());
// The PC is the relay for more than one device. Use separate on-disk ledgers
// and concurrent writes so no shared object can make the check pass accidentally.
var slate=Path.Combine(root,"tablet");
var c=Open(slate);
using var tablet=Link(c,slate);
await tablet.ConnectAsync(host.Code);
await Check("Three peers converge with samples cleared",()=>a.Snapshot()==b.Snapshot()&&a.Snapshot()==c.Snapshot());
var peers=new[]{a,b,c};
int baseline=a.Entries.Count;
await Task.WhenAll(peers.Select((db,index)=>Task.Run(()=>{
    for(int i=1;i<=5;i++)
        db.Save(new Entry{Kind="tx",Name=$"多言語 · español · {index}/{i}",Amount=i+.75M});
})));
await Check("Concurrent writes on three peers converge without data loss",
    ()=>a.Entries.Count==baseline+15&&a.Snapshot()==b.Snapshot()&&a.Snapshot()==c.Snapshot());
afterReboot.Dispose();
var stale=b.Entries.Single(x=>x.Id==sub.Id);
c.Delete(sub.Id);
await Check("Tablet deletion relayed to PC",()=>a.Entries.All(x=>x.Id!=sub.Id));
stale.Amount=1400M;
b.Save(stale);
using var returned=Link(b,phone);
await returned.ResumeAsync();
await Check("Later offline edit cannot resurrect a deleted subscription",
    ()=>b.Entries.All(x=>x.Id!=sub.Id)&&a.Snapshot()==b.Snapshot()&&b.Snapshot()==c.Snapshot());
var wallet=new Entry{Kind="wallet",Name="Secure cash",Amount=1650};
var budget=new Entry{Kind="budget",Name="Groceries",Category="Groceries",Amount=95};
a.Save(wallet);c.Save(budget);
await Check("v2 budget and opening balance across encrypted stores",()=>peers.All(z=>z.Entries.Any(e=>e.Id==wallet.Id)&&z.Entries.Any(e=>e.Id==budget.Id)));
await Check("v2 mobile edit and three identical snapshots",()=>a.Snapshot()==b.Snapshot()&&a.Snapshot()==c.Snapshot());
// Two IDs, one budget. Hold the tablet offline with an older copy until
// the desktop and phone have resolved the collision and edited the result.
returned.Dispose();
var desktopLimit=new Entry{Kind="budget",Name="Travel",Category="Travel",Date="2027-03-01",Amount=175};
a.Save(desktopLimit);
await Check("Tablet sees the original limit before disconnect",()=>a.Snapshot()==c.Snapshot());
tablet.Dispose();
b.Save(new Entry{Kind="budget",Name="TRAVEL",Category="TRAVEL",Date="2027-03-01",Amount=200});
using var onlinePhone=Link(b,phone);
await onlinePhone.ResumeAsync();
Entry[] Travel(Ledger db)=>db.Entries.Where(e=>e.Kind=="budget"&&string.Equals(e.Category,"Travel",StringComparison.OrdinalIgnoreCase)).ToArray();
await Check("Concurrent offline budget creation merges into one visible limit",()=>
    a.Snapshot()==b.Snapshot()&&Travel(a).Length==1&&Travel(b).Length==1&&Travel(a)[0].Id==Travel(b)[0].Id);
var before=Travel(b).Single();
var changed=before.Copy();changed.Amount=275;
b.SaveEdit(changed,before);
await Check("Edited phone limit reaches the desktop",()=>a.Snapshot()==b.Snapshot()&&Travel(a).SingleOrDefault()?.Amount==275);
using var onlineTablet=Link(c,slate);
await onlineTablet.ResumeAsync();
await Check("Rejoining tablet accepts the resolved category budget",()=>
    a.Snapshot()==b.Snapshot()&&a.Snapshot()==c.Snapshot()&&peers.All(z=>Travel(z).SingleOrDefault()?.Amount==275));
c.DeleteEdit(Travel(c).Single());
await Check("Deleting the resolved limit preserves unrelated budgets across devices",()=>
    a.Snapshot()==b.Snapshot()&&a.Snapshot()==c.Snapshot()&&
    peers.All(z=>Travel(z).Length==0&&z.Entries.Any(e=>e.Id==budget.Id&&e.Amount==95)));
foreach(var dir in new[]{pc,phone,slate})
    foreach(var filename in new[]{"ledger.json","lan.json"})
        if(!File.ReadAllBytes(Path.Combine(dir,filename)).AsSpan().StartsWith("LUM2"u8))throw new Exception("Private file not encrypted");
onlineTablet.Stop();onlinePhone.Stop();host.Stop();
if(Open(pc).Snapshot()!=Open(phone).Snapshot()||Open(pc).Snapshot()!=Open(slate).Snapshot())throw new Exception("Persistence");
await FamilyIntegration.Run(Path.Combine(root,"family-integration"));
