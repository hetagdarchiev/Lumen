using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumen;

internal sealed record CloudAccount(RelayAccess Relay,byte[] Key,long Revision)
{
    public override string ToString()=>"CloudAccount (private)";
}

[JsonSerializable(typeof(CloudAccount))]
internal partial class CloudCodec : JsonSerializerContext { }

/// <summary>Merge authenticated snapshots on the device. Optimistic concurrency
/// prevents one upload erasing another device's changes. Disabled by default.</summary>
public sealed class CloudSync : IDisposable
{
    const string Ready="Облачная синхронизация включена";
    const string Busy="Подключаемся…";
    const string Inactive="Синхронизация выключена";
    const string Failed="Не удалось проверить облачную копию. Данные не перезаписаны.";
    const string Deleted="Сервер не нашёл общую копию. Проверьте код подключения.";
    const string JournalPath="/v1/journal";
    readonly string file;
    readonly Ledger ledger;
    readonly bool test;
    readonly object gate=new();
    readonly SemaphoreSlim pending=new(0,1);
    CancellationTokenSource? active;
    CloudAccount? account;
    string status=Inactive;
    bool closed;
    public event Action<bool>? Changed;
    public bool Enabled {get{lock(gate)return active!=null;}}
    public bool Owner {get{lock(gate)return account?.Relay.Remove.Length>0;}}
    public string Status {get{lock(gate)return status;}}
    public string Code
    {
        get
        {
            lock(gate)return account is {} x?
                "L2 "+x.Relay.Server+" "+x.Relay.Room+" "+Convert.ToHexStringLower(x.Key):"";
        }
    }

    public CloudSync(string folder,Ledger ledger):this(folder,ledger,false){}
    internal CloudSync(string folder,Ledger ledger,bool loopbackOnly)
    {
        this.ledger=ledger;
        file=Path.Combine(folder,"online.bin");
        test=loopbackOnly;
        ledger.Committed+=Wake;
    }

    public void Wake()
    {
        if(pending.CurrentCount==0)try{pending.Release();}catch(SemaphoreFullException){}
    }

    static string Tag(long n)=>"\""+n.ToString(CultureInfo.InvariantCulture)+"\"";
    static string Scope(CloudAccount config,long n)=>"Lumen journal L2\n"+config.Relay.Room+"\n"+n.ToString(CultureInfo.InvariantCulture);

    public Task CreateAsync(string url,string setup)=>Connect(async token=>
    {
        var handle=await RelayAccess.CreateAsync(url,setup,false,test,token);
        return new CloudAccount(handle,RandomNumberGenerator.GetBytes(32),0);
    });

    internal static CloudAccount ParseInvitation(string invitation,bool test)
    {
        var words=invitation.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        if(words.Length!=4||words[0]!="L2"||!RelayAccess.ValidToken(words[2])||!RelayAccess.ValidToken(words[3]))
            throw new InvalidDataException(RelayAccess.Invalid);
        var handle=new RelayAccess(RelayAccess.Address(words[1],test),words[2],"");
        return new CloudAccount(handle,Convert.FromHexString(words[3]),0);
    }

    public Task JoinAsync(string invitation)=>Connect(_=>Task.FromResult(ParseInvitation(invitation,test)));

    public void Resume()
    {
        lock(gate)
        {
            if(closed||active!=null||!File.Exists(file))return;
            try
            {
                var raw=ledger.Vault?.Read(file)??throw new InvalidDataException();
                var stored=JsonSerializer.Deserialize(raw,CloudCodec.Default.CloudAccount);
                if(stored?.Relay==null||!stored.Relay.Valid(test)||stored.Key?.Length!=32||stored.Revision<1)throw new InvalidDataException();
                account=stored;
                active=new CancellationTokenSource();
                status=Busy;
                _=Loop(stored,active.Token,null);
            }
            catch(Exception){status=Failed;}
        }
        Changed?.Invoke(false);
    }

    async Task Connect(Func<CancellationToken,Task<CloudAccount>> configure)
    {
        CancellationToken cancel;
        lock(gate)
        {
            ObjectDisposedException.ThrowIf(closed,this);
            if(active!=null||ledger.Vault==null)throw new InvalidOperationException("Сначала отключите текущую синхронизацию.");
            active=new CancellationTokenSource();
            cancel=active.Token;
            status=Busy;
        }
        Changed?.Invoke(false);
        CloudAccount? config=null;
        try
        {
            config=await configure(cancel).ConfigureAwait(false);
            var result=await Exchange(config,null,cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            _=Loop(result.Config,cancel,result.Snapshot);
        }
        catch(Exception e)
        {
            if(config?.Relay.Remove.Length>0)
                try{await config.Relay.DeleteAsync(CancellationToken.None).ConfigureAwait(false);}catch{ }
            string message=Explain(e);
            lock(gate)
            {
                if(cancel.IsCancellationRequested)return;
                active?.Dispose();active=null;account=null;status=message;
            }
            Changed?.Invoke(false);
            throw new InvalidOperationException(message);
        }
    }

    static string Explain(Exception e)=>e switch
    {
        CryptographicException=>Failed,
        InvalidDataException when e.Message==Deleted=>Deleted,
        InvalidDataException when e.Message==RelayAccess.Invalid=>RelayAccess.Invalid,
        InvalidDataException=>Failed,
        _=>RelayAccess.Unavailable
    };

    async Task Loop(CloudAccount start,CancellationToken cancel,string? last)
    {
        var item=start;
        int errors=0;
        while(!cancel.IsCancellationRequested)
        {
            try
            {
                if(last!=null||errors>0)
                {
                    int delay=errors>0?Math.Min(120,4<<Math.Min(5,errors)):4;
                    await pending.WaitAsync(TimeSpan.FromSeconds(delay),cancel).ConfigureAwait(false);
                    await Task.Delay(180,cancel).ConfigureAwait(false);
                }
                (item,last)=await Exchange(item,last,cancel).ConfigureAwait(false);
                errors=0;
            }
            catch(Exception e)
            {
                string message=Explain(e);
                lock(gate)
                {
                    if(cancel.IsCancellationRequested)return;
                    errors++;
                    if(message==status)continue;
                    status=message;
                }
                Changed?.Invoke(false);
            }
        }
    }

    async Task<(CloudAccount Config,string Snapshot)> Exchange(CloudAccount config,string? previous,CancellationToken cancel)
    {
        for(int attempt=0;attempt<6;attempt++)
        {
            using var get=config.Relay.Request(HttpMethod.Get,JournalPath);
            if(previous!=null)get.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(Tag(config.Revision)));
            using var remote=await RelayAccess.Http.SendAsync(get,HttpCompletionOption.ResponseHeadersRead,cancel).ConfigureAwait(false);
            if(remote.StatusCode==HttpStatusCode.NotFound)throw new InvalidDataException(Deleted);
            if(remote.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.NoContent or HttpStatusCode.NotModified))
                throw new IOException();
            var etag=remote.Headers.ETag?.Tag;
            if(etag==null||!long.TryParse(etag.Trim('"'),NumberStyles.None,CultureInfo.InvariantCulture,out long version)||
                etag!=Tag(version)||version<config.Revision||version==long.MaxValue)throw new InvalidDataException();
            string? known;
            if(remote.StatusCode==HttpStatusCode.OK)
            {
                if(version<1)throw new InvalidDataException();
                var box=await RelayAccess.ReadAsync(remote,16*1024*1024,cancel).ConfigureAwait(false);
                var plain=LocalVault.Unseal(box,config.Key,Scope(config,version));
                try{known=new UTF8Encoding(false,true).GetString(plain);}
                finally{CryptographicOperations.ZeroMemory(plain);}
                bool changed;
                lock(gate)
                {
                    cancel.ThrowIfCancellationRequested();
                    changed=ledger.Merge(known);
                }
                if(changed)Changed?.Invoke(true);
            }
            else if(remote.StatusCode==HttpStatusCode.NoContent)
            {
                if(version!=0||config.Relay.Remove.Length==0)throw new InvalidDataException(Deleted);
                known=null;
            }
            else
            {
                if(previous==null||version!=config.Revision)throw new InvalidDataException();
                known=previous;
            }
            string current=ledger.Snapshot();
            if(current!=known)
            {
                var plain=Encoding.UTF8.GetBytes(current);
                byte[] box;
                try{box=LocalVault.Seal(plain,config.Key,Scope(config,version+1));}
                finally{CryptographicOperations.ZeroMemory(plain);}
                using var put=config.Relay.Request(HttpMethod.Put,JournalPath);
                put.Headers.IfMatch.Add(new EntityTagHeaderValue(Tag(version)));
                put.Content=new ByteArrayContent(box);
                put.Content.Headers.ContentType=new MediaTypeHeaderValue("application/octet-stream");
                using var reply=await RelayAccess.Http.SendAsync(put,HttpCompletionOption.ResponseHeadersRead,cancel).ConfigureAwait(false);
                if(reply.StatusCode==HttpStatusCode.PreconditionFailed){previous=null;continue;}
                if(reply.StatusCode!=HttpStatusCode.NoContent||reply.Headers.ETag?.Tag!=Tag(version+1))throw new IOException();
                version++;
            }
            bool notify;
            var saved=config with {Revision=version};
            lock(gate)
            {
                cancel.ThrowIfCancellationRequested();
                notify=status!=Ready;
                if(account?.Revision!=version)
                {
                    var bytes=JsonSerializer.SerializeToUtf8Bytes(saved,CloudCodec.Default.CloudAccount);
                    try{ledger.Vault!.Write(file,bytes);}
                    finally{CryptographicOperations.ZeroMemory(bytes);}
                }
                account=saved;
                status=Ready;
            }
            if(notify)Changed?.Invoke(false);
            return (saved,current);
        }
        throw new IOException();
    }

    public async Task DeleteAsync()
    {
        CloudAccount item;
        lock(gate)item=account??throw new InvalidOperationException();
        await item.Relay.DeleteAsync(CancellationToken.None).ConfigureAwait(false);
        lock(gate)if(account?.Relay!=item.Relay)return;
        Disconnect();
    }

    public void Disconnect()=>End(false);
    public void Pause()
    {
        lock(gate)
        {
            if(closed||active==null||account==null)return;
            active.Cancel();active.Dispose();active=null;
        }
    }
    public void Dispose()=>End(true);
    void End(bool closing)
    {
        lock(gate)
        {
            if(closed)return;
            if(!closing&&File.Exists(file))File.Delete(file);
            if(closing){closed=true;ledger.Committed-=Wake;}
            active?.Cancel();active?.Dispose();active=null;
            account=null;status=Inactive;
        }
        if(!closing)Changed?.Invoke(false);
    }
}
