using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Lumen;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

internal static class StressTests
{
    // Test the reader's row ceiling without publishing an artificial timing
    // target. Timings are diagnostics and depend on the machine and renderer.
    internal static void Run(string path)
    {
        const int count=20000;
        Directory.CreateDirectory(path);
        L10n.Set(path,"en");
        var vault=LocalVault.Open(path);
        var db=new Ledger(path,vault);
        db.ClearExamples();
        var dates=Enumerable.Range(0,1000).Select(i=>DateTime.Today.AddDays(-i)
            .ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)).ToArray();
        using var sample=JsonDocument.Parse(db.Export());
        string data=JsonSerializer.Serialize(new
        {
            version=1,demo=false,settings=sample.RootElement.GetProperty("settings"),
            subs=Array.Empty<object>(),tasks=Array.Empty<object>(),
            tx=Enumerable.Range(0,count).Select(i=>new
            {
                id="row-"+i,name="Item "+i,date=dates[i%dates.Length],note="",amount=(i%50)+.25m,
                type=i%7==0?"in":"out",category=i%7==0?"Job":"Food"
            })
        });
        var watch=Stopwatch.StartNew();
        db.Import(data);
        if(db.Entries.Count!=count)throw new InvalidOperationException();
        Console.WriteLine($"OK {count} encrypted entries imported in {watch.ElapsedMilliseconds} ms");
        watch.Restart();
        var root=new SecureRoot(path);
        var window=new Window{Content=root,Width=1250,Height=820};
        var view=root.View!;
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var go=typeof(LumenView).GetMethod("Go",flags)!;
        List<Entry> Rows()=>(List<Entry>)typeof(LumenView).GetField("all",flags)!.GetValue(view)!;
        var ledger=(Ledger)typeof(LumenView).GetField("ledger",flags)!.GetValue(view)!;
        void Draw()
        {
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            using var image=window.CaptureRenderedFrame()??throw new InvalidOperationException();
        }
        try
        {
            window.Show();Draw();
            Console.WriteLine($"OK encrypted reopen and first headless frame {watch.ElapsedMilliseconds} ms");
            var snapshot=Rows();
            var samples=new List<double>();
            for(int cycle=0;cycle<3;cycle++)
            {
                foreach(int tab in new[]{5,8,4,1,0})
                {
                    watch.Restart();
                    go.Invoke(view,[tab]);
                    Draw();
                    if(!ReferenceEquals(snapshot,Rows()))throw new Exception("Unchanged list rebuilt");
                    if(cycle!=0)samples.Add(watch.Elapsed.TotalMilliseconds);
                }
            }
            samples.Sort();
            Console.WriteLine($"OK cached tab switching at {count} rows, headless median {samples[samples.Count/2]:0} ms, max {samples[^1]:0} ms");
            var phone=Path.Combine(path,"phone");
            var remote=new Ledger(phone);
            remote.ClearExamples();
            remote.Merge(ledger.Snapshot());
            var update=remote.Entries.First(t=>t.Id=="row-0");
            update.Amount=876.35m;
            remote.Save(update);
            if(!ledger.Merge(remote.Snapshot()))throw new Exception("Merge missed");
            go.Invoke(view,[0]);Draw();
            if(ReferenceEquals(snapshot,Rows())||Rows().Single(e=>e.Id==update.Id).Amount!=876.35m)
                throw new Exception("Change not visible");
            Console.WriteLine("OK incoming change invalidates cached lists at the row limit");
            // Move a future rule into the present, as if the app had stayed
            // closed overnight while the ledger was at capacity.
            var fullPath=Path.Combine(phone,"ledger.json");
            remote.Delete("row-1");
            remote.Save(new Entry{Kind="repeat",Name="Monthly bill",Amount=12m,Date=
                DateTime.Today.AddDays(1).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)});
            var full=System.Text.Json.Nodes.JsonNode.Parse(remote.Export())!;
            full["repeat"]![0]!["date"]=dates[0];
            File.WriteAllText(fullPath,full.ToJsonString());
            var capVault=LocalVault.Open(phone);
            var before=File.ReadAllBytes(fullPath);
            var limited=new Ledger(phone,capVault);
            if(!limited.AutoPostDeferred||limited.Entries.Count!=count||!before.SequenceEqual(File.ReadAllBytes(fullPath)))
                throw new Exception("Could not open a full journal containing a due rule");
            Console.WriteLine("OK full journal with due rule stays readable and unchanged");
            limited.Delete("row-2");
            if(!limited.PostDue(DateTime.Today)||limited.AutoPostDeferred||limited.PostDue(DateTime.Today)||
                new Ledger(phone,capVault).Entries.Count(x=>x.Kind=="tx"&&x.Name=="Monthly bill")!=1)
                throw new Exception("Pending bill not posted exactly once");
            Console.WriteLine("OK deferred regular payment retries once when capacity is available");
        }
        finally{root.CloseApp();window.Close();}
    }
}
