using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lumen;
using System.Reflection;

internal static class QrJoinTests
{
    internal static void Run(string path,string outdir)
    {
        const string endpoint="192.168.1.34:55240", server="https://sync.example.org:8443";
        string secret=string.Join("-",Enumerable.Repeat("TEST",7));
        string local=endpoint+" "+secret, shared="F1 "+local;
        string token=new('a',64), key=new('b',64);
        string personal=$"L2 {server} {token} {key}";
        string family=$"F2 {server} {token} {secret.Replace("-","")} {key}";
        string dir=Path.Combine(path,"qr");
        Directory.CreateDirectory(dir);
        L10n.Set(dir,"ru");
        var root=new SecureRoot(dir);
        var win=new Window{Width=390,Height=844,Content=root};
        win.Show();
        var view=root.View!;
        var previous=NativeFeatures.ScanQr;
        void Check(bool success,string label)
        {
            if(!success)throw new Exception(label);
            Console.WriteLine("OK "+label);
        }
        void Layout(){Dispatcher.UIThread.RunJobs();win.UpdateLayout();}
        void Call(string method,params object?[] values)
        {
            typeof(LumenView).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(view,values);
            Layout();
        }
        IEnumerable<T> Visible<T>()where T:Control=>root.GetVisualDescendants().OfType<T>().Where(t=>t.IsEffectivelyVisible);
        bool Review()=>Visible<Button>().Any(b=>b.Name=="ConfirmQr");
        void Snap()
        {
            var button=Visible<Button>().Last(b=>b.Name=="QrCamera");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Layout();
        }
        bool NoLink()=>!Directory.GetFiles(dir,"*",SearchOption.AllDirectories)
            .Any(f=>Path.GetFileName(f) is "lan.json" or "online.bin");
        try
        {
            Layout();
            foreach(var (payload,kind,destination) in new[]{
                (local,"Личная синхронизация",endpoint),(shared,"Семья",endpoint),
                (personal,"Личная синхронизация",server),(family,"Семья",server)})
            {
                var png=App.QrCode(payload);
                Check(NativeFeatures.ReadCode(png)==payload&&NativeFeatures.ReadCode(DevicePhotos.Optimize(png,2200))==payload,
                    "PNG and JPEG invitation round trip "+kind+" "+destination);
                NativeFeatures.ScanQr=()=>Task.FromResult<string?>(payload);
                Call("Pairing");Snap();
                var labels=Visible<TextBlock>().Select(t=>t.Text).ToArray();
                Check(Review()&&labels.Contains(kind)&&labels.Contains(destination)&&NoLink(),"QR preview before sync "+kind+" "+destination);
                Check(!labels.Concat(Visible<TextBox>().Select(t=>t.Text)).Any(t=>t!=null&&
                    (t.Contains("TEST")||t.Contains(token)||t.Contains(key))),"QR preview hides credentials");
                if(payload==local)
                {
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                    using var bitmap=win.CaptureRenderedFrame()??throw new InvalidOperationException();
                    bitmap.Save(Path.Combine(outdir,"qr-review.png"));
                }
                var cancel=Visible<Button>().Last(x=>x.GetVisualDescendants().OfType<TextBlock>().Any(b=>b.Text=="Отмена"));
                cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout();
                Check(!Review()&&NoLink(),"Cancel QR leaves pairing state empty");
            }
            Call("Pairing");
            foreach(string? invalid in new[]{null,"","https://example.org",local.Replace("192.168.1.34","8.8.8.8"),
                "F1 "+local+"!","L2 https://example.org",local+"\n",personal.Replace("https://","http://"),
                family.Replace(server,"https://localhost"),local.Replace("192.168.1.34","127.0.0.1"),new string('x',441)})
            {
                NativeFeatures.ScanQr=()=>Task.FromResult(invalid);
                Snap();
                if(Review()||!NoLink())throw new Exception("Invalid or cancelled scan reached confirmation");
            }
            Check(true,"Unrelated, cancelled, malformed and unsupported invitations rejected");
            var result=new TaskCompletionSource<string?>();
            int opened=0;
            NativeFeatures.ScanQr=()=>{opened++;return result.Task;};
            Snap();Snap();
            Call("HideModal");
            Call("Edit","tasks",null,null);
            result.SetResult(local);
            Layout();
            Check(opened==1&&!Review()&&Visible<TextBox>().Any()&&NoLink(),"Repeated tap and delayed QR cannot replace an editor");
            Call("HideModal");
            NativeFeatures.ScanQr=()=>Task.FromResult<string?>(shared);
            Call("OnlinePanel");Snap();
            Check(!Review()&&NoLink(),"Family QR cannot start personal internet sync");
            Call("HideModal");
            NativeFeatures.ScanQr=()=>Task.FromResult<string?>(personal);
            Call("Go",7);Snap();
            Check(!Review()&&NoLink(),"Personal QR cannot start family sync");
        }
        finally{NativeFeatures.ScanQr=previous;root.CloseApp();win.Close();}
    }
}
