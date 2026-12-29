using Lumen;
using System.Security.Cryptography;
using System.Text;

internal static class VaultTests
{
    internal static void Run(string root, Action<bool,string> check, Action<Action,string> reject)
    {
        void Deny(Action op,string label)
        {
            try { op(); }
            catch(CryptographicException) { check(true,label); return; }
            throw new Exception("expected rejection: "+label);
        }
        var dir=Path.Combine(root,"vault-"+Guid.NewGuid().ToString("N"));
        string PathFor(string name)=>Path.Combine(dir,name);
        try
        {
            const string text="Private notes — 秘密";
            var old=new Ledger(dir);
            if(OperatingSystem.IsWindows())WindowsSharing(dir,old,check);
            old.ClearExamples();
            old.Save(new Entry{Name=text,Amount=239});
            var group="family/"+Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(PathFor(group+"/host"));
            var files=new[]{"lan.json","family/membership.json",group+"/family-shares.json",group+"/host/family-lan.json"};
            foreach(string name in files)File.WriteAllText(PathFor(name),text);
            var vault=LocalVault.Open(dir);
            var ledger=new Ledger(dir,vault);
            check(!LocalVault.NeedsPin(dir) && !vault.DeviceBound && ledger.Snapshot()==old.Snapshot() &&
                !File.ReadAllText(PathFor("ledger.json")).Contains(text),"upgrade encrypts legacy journal without changing records");
            check(files.All(file=>!File.ReadAllText(PathFor(file)).Contains(text) &&
                Encoding.UTF8.GetString(vault.Read(PathFor(file)))==text),"settings and family pairings migrate in place");
            // Restart between two atomic file replacements in a 1.x migration.
            byte[] migrating=File.ReadAllBytes(PathFor("vault.key"));
            migrating[4]=1;
            File.WriteAllBytes(PathFor("vault.key"),migrating);
            File.WriteAllText(PathFor("lan.json"),text);
            byte[] first=File.ReadAllBytes(PathFor("ledger.json"));
            vault=LocalVault.Open(dir);
            check(Encoding.UTF8.GetString(vault.Read(PathFor("lan.json")))==text &&
                first.SequenceEqual(File.ReadAllBytes(PathFor("ledger.json"))) &&
                File.ReadAllBytes(PathFor("vault.key"))[4]==0,"resume an interrupted migration without encrypting files twice");
            var box=File.ReadAllBytes(PathFor("lan.json"));
            vault.Write(PathFor("lan.json"),Encoding.UTF8.GetBytes(text));
            check(!box.SequenceEqual(File.ReadAllBytes(PathFor("lan.json"))),"each write uses a fresh nonce");
            File.WriteAllBytes(PathFor("substitute"),box);
            Deny(()=>vault.Read(PathFor("substitute")),"ciphertext bound to intended path");
            File.WriteAllText(PathFor("substitute"),"{}");
            Deny(()=>vault.Read(PathFor("substitute")),"no silent fallback to plaintext");
            reject(()=>vault.Write(Path.Combine(root,"other"),[1]),"refuse out-of-root private file");
            reject(()=>vault.SetPin(null,"1234"),"short PIN rejected");
            vault.SetPin(null,"452936");
            check(vault.RequiresPin && LocalVault.NeedsPin(dir) && vault.CheckPin("452936"),"PIN protects data key");
            Deny(()=>LocalVault.Open(dir),"cold start locked");
            Deny(()=>LocalVault.Open(dir,pin:"542936"),"wrong PIN rejected");
            Deny(()=>vault.SetPin("542936",null),"old PIN verified before disabling protection");
            Deny(()=>LocalVault.OpenBiometric(dir,null,new byte[32]),"invalid platform key cannot unlock");
            byte[] handle=vault.ForBiometrics("452936");
            check(new Ledger(dir,LocalVault.OpenBiometric(dir,null,handle)).Snapshot()==ledger.Snapshot(),"authenticated platform key reopens vault");
            CryptographicOperations.ZeroMemory(handle);
            var unlocked=LocalVault.Open(dir,pin:"452936");
            unlocked.SetPin("452936","an example test passphrase");
            Deny(()=>LocalVault.Open(dir,pin:"452936"),"old code retired");
            var next=LocalVault.Open(dir,pin:"an example test passphrase");
            var pinned=new Ledger(dir,next);
            pinned.Save(new Entry{Kind="tasks",Name=text});
            check(new Ledger(dir,LocalVault.Open(dir,pin:"an example test passphrase")).Snapshot()==pinned.Snapshot(),
                "PIN change leaves encrypted ledger readable");
            var backup=LocalVault.ProtectBackup(pinned.Export(),"a separate backup password");
            check(backup.StartsWith(LocalVault.BackupPrefix) && !backup.Contains(text) &&
                LocalVault.OpenBackup(backup,"a separate backup password")==pinned.Snapshot(),"encrypted backup portable round-trip");
            Deny(()=>LocalVault.OpenBackup(backup,"wrong passphrase"),"incorrect backup password fails");
            char[] chars=backup.ToCharArray();chars[75]=chars[75]=='z'?'b':'z';
            Deny(()=>LocalVault.OpenBackup(new string(chars),"a separate backup password"),"edited backup rejected");
            next.SetPin("an example test passphrase",null);
            check(!LocalVault.NeedsPin(dir) && new Ledger(dir,LocalVault.Open(dir)).Snapshot()==pinned.Snapshot(),
                "turning off PIN keeps records encrypted and readable");
            var data=File.ReadAllBytes(PathFor("ledger.json"));
            data[^2]^=3;
            File.WriteAllBytes(PathFor("ledger.json"),data);
            Deny(()=>new Ledger(dir,LocalVault.Open(dir)),"corrupt file is never silently replaced");
            File.Delete(PathFor("vault.key"));
            reject(()=>LocalVault.Open(dir),"missing key never replaced over existing ciphertext");
            check(File.ReadAllBytes(PathFor("ledger.json")).SequenceEqual(data),"failed unlock preserved original bytes");
        }
        finally { if(Directory.Exists(dir)) Directory.Delete(dir,true); }
    }

    static void WindowsSharing(string dir,Ledger ledger,Action<bool,string> check)
    {
        string file=Path.Combine(dir,"ledger.json");
        using(var reader=File.OpenRead(file))
        {
            var release=new Thread(()=>{Thread.Sleep(60);reader.Dispose();});
            release.Start();
            ledger.Save(new Entry{Name="Brief lock",Amount=1});
            release.Join();
        }
        check(new Ledger(dir).Entries.Count(x=>x.Name=="Brief lock")==1,"temporary Windows file lock retries one atomic commit");
        string snapshot=ledger.Snapshot();
        bool failed=false;
        using(var reader=File.OpenRead(file))
        {
            try{ledger.Save(new Entry{Name="Long lock",Amount=2});}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException){failed=true;}
        }
        check(failed && ledger.Snapshot()==snapshot && new Ledger(dir).Snapshot()==snapshot &&
            !Directory.EnumerateFiles(dir,"*.tmp").Any(),"persistent write error keeps memory and file unchanged, removes staging file");
        ledger.Delete(ledger.Entries.Single(x=>x.Name=="Brief lock").Id);
    }
}
