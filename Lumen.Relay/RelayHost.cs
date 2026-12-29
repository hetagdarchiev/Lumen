using System.Buffers.Binary;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;

namespace Lumen.Relay;

/// <summary>A single-instance, capability-addressed relay. The service never
/// receives journal encryption keys or terminates the inner family TLS stream.</summary>
public static class RelayHost
{
    const int MaxBody=16*1024*1024;
    const int HeaderSize=41;
    const byte Journal=1,Family=2;
    static byte[] Hash(string value)=>SHA256.HashData(Encoding.UTF8.GetBytes(value));
    static string? Credential(HttpContext context)
    {
        string header=context.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ",StringComparison.Ordinal)&&header.Length is >=39 and <=263?
            header[7..]:null;
    }

    public static WebApplication Build(string[] args,string data,string token)
    {
        if(token.Length is <32 or >256||token.Any(c=>c<'!'||c>'~'))
            throw new InvalidOperationException("Set LUMEN_SETUP_TOKEN to a random secret of 32–256 printable ASCII characters.");
        var setup=Hash(token);
        data=Path.GetFullPath(data);
        Directory.CreateDirectory(data);
        var guard=new object();
        var locks=Enumerable.Range(0,128).Select(_=>new SemaphoreSlim(1,1)).ToArray();
        var tunnels=new FamilyBridge();
        var builder=WebApplication.CreateBuilder(args);
        builder.WebHost.ConfigureKestrel(server=>
        {
            server.AddServerHeader=false;
            server.Limits.MaxRequestBodySize=MaxBody;
            server.Limits.MaxConcurrentConnections=512;
            server.Limits.MaxConcurrentUpgradedConnections=256;
        });
        builder.Services.AddRateLimiter(options=>
        {
            options.RejectionStatusCode=429;
            options.GlobalLimiter=PartitionedRateLimiter.Create<HttpContext,string>(c=>
                RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString()??"unknown",
                    _=>new FixedWindowRateLimiterOptions {PermitLimit=1200,Window=TimeSpan.FromMinutes(1),QueueLimit=0}));
        });
        var app=builder.Build();
        app.UseRateLimiter();
        app.UseWebSockets(new WebSocketOptions{KeepAliveInterval=TimeSpan.FromSeconds(20),KeepAliveTimeout=TimeSpan.FromSeconds(20)});
        app.Use(async (c,next)=>
        {
            c.Response.Headers.CacheControl="no-store";
            c.Response.Headers.XContentTypeOptions="nosniff";
            await next();
        });
        app.MapGet("/health",()=>Results.Text("Lumen relay 2"));
        app.MapPost("/v1/create/{kind}",(HttpContext c,string kind)=>
        {
            if(Credential(c) is not {} auth||!CryptographicOperations.FixedTimeEquals(setup,Hash(auth)))return Results.Unauthorized();
            if(kind is not ("journal" or "family"))return Results.BadRequest();
            string room=Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            string remove=Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            var header=new byte[HeaderSize];
            header[0]=kind=="journal"?Journal:Family;
            Hash(remove).CopyTo(header,1);
            lock(guard)
            {
                if(Directory.EnumerateFiles(data,"*.room").Take(512).Count()>=512)return Results.StatusCode(507);
                using var output=new FileStream(FilePath(room),FileMode.CreateNew,FileAccess.Write,FileShare.None);
                output.Write(header);output.Flush(true);
            }
            return Results.Text(room+" "+remove);
        });

        string FilePath(string room)=>Path.Combine(data,Convert.ToHexStringLower(Hash(room))+".room");
        async Task WithRoom(HttpContext c,byte kind,Func<string,byte[],Task> handle)
        {
            if(Credential(c) is not {Length:64} room){c.Response.StatusCode=401;return;}
            string path=FilePath(room);
            var barrier=locks[Hash(room)[0]%locks.Length];
            await barrier.WaitAsync(c.RequestAborted);
            try
            {
                if(!File.Exists(path)){c.Response.StatusCode=404;return;}
                var header=new byte[HeaderSize];
                using(var file=File.OpenRead(path))file.ReadExactly(header);
                if(kind!=0&&header[0]!=kind){c.Response.StatusCode=404;return;}
                await handle(path,header);
            }
            finally{barrier.Release();}
        }
        app.MapGet("/v1/journal",async (HttpContext c)=>
        {
            byte[]? body=null;
            await WithRoom(c,Journal,(path,header)=>
            {
                long version=BinaryPrimitives.ReadInt64BigEndian(header.AsSpan(33));
                string revision="\""+version+"\"";
                c.Response.Headers.ETag=revision;
                if(c.Request.Headers.IfNoneMatch==revision)c.Response.StatusCode=304;
                else if(version==0)c.Response.StatusCode=204;
                else
                {
                    using var file=File.OpenRead(path);
                    file.Position=HeaderSize;
                    if(file.Length-HeaderSize is <32 or >MaxBody)throw new InvalidDataException();
                    body=new byte[file.Length-HeaderSize];file.ReadExactly(body);
                }
                return Task.CompletedTask;
            });
            if(body!=null)
            {
                c.Response.ContentType="application/octet-stream";
                c.Response.ContentLength=body.Length;
                await c.Response.Body.WriteAsync(body,c.RequestAborted);
            }
        });
        app.MapPut("/v1/journal",async (HttpContext c)=>
        {
            if(c.Request.ContentLength is not (>=32 and <=MaxBody)){c.Response.StatusCode=413;return;}
            if(Credential(c) is not {Length:64} token||!File.Exists(FilePath(token))){c.Response.StatusCode=404;return;}
            await WithRoom(c,Journal,async (path,header)=>
            {
                long version=BinaryPrimitives.ReadInt64BigEndian(header.AsSpan(33));
                if(c.Request.Headers.IfMatch.ToString()!="\""+version+"\""){c.Response.StatusCode=412;return;}
                BinaryPrimitives.WriteInt64BigEndian(header.AsSpan(33),checked(version+1));
                string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    await using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
                    {
                        await output.WriteAsync(header,c.RequestAborted);
                        await c.Request.Body.CopyToAsync(output,c.RequestAborted);
                        if(output.Length-HeaderSize!=c.Request.ContentLength){c.Response.StatusCode=400;return;}
                        output.Flush(true);
                    }
                    File.Move(temp,path,true);
                    c.Response.Headers.ETag="\""+(version+1)+"\"";
                    c.Response.StatusCode=204;
                }
                finally{if(File.Exists(temp))File.Delete(temp);}
            });
        });
        app.MapDelete("/v1/room",(HttpContext c)=>WithRoom(c,0,(path,header)=>
        {
            string secret=c.Request.Headers["Lumen-Owner"].ToString();
            if(!CryptographicOperations.FixedTimeEquals(Hash(secret),header.AsSpan(1,32)))c.Response.StatusCode=403;
            else {File.Delete(path);tunnels.Remove(path);c.Response.StatusCode=204;}
            return Task.CompletedTask;
        }));
        app.MapGet("/v1/family/{side}",async (HttpContext c,string side)=>
        {
            if(!c.WebSockets.IsWebSocketRequest||c.Request.Headers.ContainsKey("Origin")||side is not ("host" or "guest"))
            {c.Response.StatusCode=400;return;}
            string? key=null;
            await WithRoom(c,Family,(path,_)=>{key=path;return Task.CompletedTask;});
            if(key!=null)await tunnels.ConnectAsync(c,key,side=="host");
        });
        return app;
    }
}

sealed class FamilyBridge
{
    sealed class Seat(WebSocket socket,CancellationToken cancel)
    {
        public readonly WebSocket Socket=socket;
        public readonly CancellationToken Cancel=cancel;
        public readonly TaskCompletionSource Finished=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Announced=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public volatile bool Taken;
    }
    readonly object gate=new();
    readonly Dictionary<string,Seat> hosts=new();

    internal void Remove(string key)
    {
        lock(gate)if(hosts.Remove(key,out var old)){old.Finished.TrySetResult();old.Socket.Abort();}
    }

    public async Task ConnectAsync(HttpContext context,string key,bool host)
    {
        using var socket=await context.WebSockets.AcceptWebSocketAsync();
        if(host)
        {
            var next=new Seat(socket,context.RequestAborted);
            lock(gate)
            {
                if(!File.Exists(key)||!hosts.TryAdd(key,next)){socket.Abort();return;}
            }
            try
            {
                // Keep a read pending while idle so pongs and closed sockets are observed.
                await socket.SendAsync(new byte[]{0},WebSocketMessageType.Binary,true,context.RequestAborted);
                next.Announced.TrySetResult();
                var response=new byte[1];
                var ack=await socket.ReceiveAsync(response,context.RequestAborted);
                if(ack.Count!=1||ack.MessageType!=WebSocketMessageType.Binary||response[0]!=1||!next.Taken)return;
                next.Ready.TrySetResult();
                await next.Finished.Task.WaitAsync(context.RequestAborted);
            }
            catch(Exception e) when(e is IOException or OperationCanceledException or WebSocketException or ObjectDisposedException){ }
            finally
            {
                next.Announced.TrySetCanceled();
                next.Ready.TrySetCanceled();
                lock(gate)if(hosts.TryGetValue(key,out var current)&&current==next)hosts.Remove(key);
                socket.Abort();
            }
            return;
        }
        Seat? peer;
        lock(gate)
        {
            if(!hosts.TryGetValue(key,out peer)||peer.Taken){socket.Abort();return;}
            peer.Taken=true;
        }
        using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted,peer.Cancel);
        var ct=lifetime.Token;
        try
        {
            // A guest may arrive immediately after the host is registered.
            // Avoid two concurrent sends on the same socket, even on reconnect.
            await peer.Announced.Task.WaitAsync(TimeSpan.FromSeconds(10),ct);
            await peer.Socket.SendAsync(new byte[]{1},WebSocketMessageType.Binary,true,ct);
            await peer.Ready.Task.WaitAsync(TimeSpan.FromSeconds(10),ct);
            await socket.SendAsync(new byte[]{1},WebSocketMessageType.Binary,true,ct);
            using var a=WebSocketStream.Create(socket,WebSocketMessageType.Binary,false);
            using var b=WebSocketStream.Create(peer.Socket,WebSocketMessageType.Binary,false);
            var left=a.CopyToAsync(b,32768,ct);
            var right=b.CopyToAsync(a,32768,ct);
            await Task.WhenAny(left,right);
            lifetime.Cancel();socket.Abort();peer.Socket.Abort();
            await Task.WhenAll(left,right);
        }
        catch(Exception e) when(e is IOException or OperationCanceledException or WebSocketException or ObjectDisposedException or TimeoutException){ }
        finally { peer.Finished.TrySetResult(); }
    }
}
