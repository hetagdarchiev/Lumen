using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Lumen;

public sealed partial class LanSync
{
    // One tunnel per F2 invitation. The code includes a pinned host certificate,
    // a separate end-to-end secret, and a relay ticket with no removal rights.
    // The setup token is needed only to provision the room.
    internal async Task StartRelayAsync(string server,string setup)
    {
        if(!family)throw new InvalidOperationException();
        var relay=await RelayAccess.CreateAsync(server,setup,true,loopback,CancellationToken.None).ConfigureAwait(false);
        try
        {
            string secret=RandomNumberGenerator.GetString(Alphabet,SecretLength);
            var settings=new LanSettings("",0,secret,null,NewCertificate(secret),true,null,relay);
            await Begin(settings,true,false).ConfigureAwait(false);
        }
        catch{await ForgetRelay(relay);throw;}
    }

    static async Task ForgetRelay(RelayAccess relay)
    {
        try{await relay.DeleteAsync(CancellationToken.None).ConfigureAwait(false);}
        catch{ /* Local revocation is immediate even while the relay is offline. */ }
    }

    internal static LanSettings ParseFamilyRelay(string code,bool loopback)
    {
        var parts=code.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length!=5||parts[0]!="F2"||!RelayAccess.ValidToken(parts[2])||!ValidSecret(parts[3])||
            !RelayAccess.ValidToken(parts[4]))throw new InvalidDataException(RelayAccess.Invalid);
        var relay=new RelayAccess(RelayAccess.Address(parts[1],loopback),parts[2],"");
        return new LanSettings("",0,parts[3],Convert.FromHexString(parts[4]),null,true,null,relay);
    }

    Task JoinRelay(string code)
    {
        var target=ParseFamilyRelay(code,loopback);
        lock(gate)
        {
            if(identitySaved||current!=null||File.Exists(file))
                throw new InvalidOperationException("Сначала отключите текущую синхронизацию.");
        }
        return Begin(target,false,false);
    }

    void RelayStatus(Session session,byte[] pin,bool connected)
    {
        lock(gate)
        {
            if(current!=session)return;
            var endpoint=session.Settings.Relay!;
            Code="F2 "+endpoint.Server+" "+endpoint.Room+" "+session.Settings.Secret+" "+Convert.ToHexStringLower(pin);
            Status=connected?"Семья на связи":"Ожидание участника через интернет";
            session.Online=connected;
        }
        Changed?.Invoke();
    }

    static async Task ExpectSignal(ClientWebSocket socket,byte expected,CancellationToken ct)
    {
        var value=new byte[1];
        var message=await socket.ReceiveAsync(value.AsMemory(),ct);
        if(message.Count!=1||!message.EndOfMessage||message.MessageType!=WebSocketMessageType.Binary||value[0]!=expected)
            throw new InvalidDataException();
    }

    async Task InternetFamily(Session session,bool host,CancellationToken ct)
    {
        var settings=session.Settings;
        var endpoint=settings.Relay!;
        var remote=new UriBuilder(endpoint.Server)
        {
            Scheme=endpoint.Server.StartsWith("https:",StringComparison.Ordinal)?"wss":"ws",
            Path=host?"/v1/family/host":"/v1/family/guest"
        };
        using var socket=new ClientWebSocket();
        using var cancel=ct.Register(socket.Abort);
        using var establish=Deadline(ct,15);
        using var transport=new HttpMessageInvoker(new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=false});
        socket.Options.SetRequestHeader("Authorization","Bearer "+endpoint.Room);
        socket.Options.KeepAliveInterval=TimeSpan.FromSeconds(20);
        socket.Options.KeepAliveTimeout=TimeSpan.FromSeconds(20);
        await socket.ConnectAsync(remote.Uri,transport,establish.Token).ConfigureAwait(false);
        using var certificate=host?X509CertificateLoader.LoadPkcs12(settings.Certificate!,settings.Secret,
            KeyStorage(OperatingSystem.IsAndroid(),OperatingSystem.IsIOS())):null;
        byte[] pin=host?certificate!.GetCertHash(HashAlgorithmName.SHA256):settings.Pin!;
        if(host)
        {
            await ExpectSignal(socket,0,establish.Token);
            Save(session);
            RelayStatus(session,pin,false);
            session.Ready.TrySetResult();
            await ExpectSignal(socket,1,ct);
            await socket.SendAsync(new byte[]{1},WebSocketMessageType.Binary,true,ct);
        }
        else await ExpectSignal(socket,1,establish.Token);

        // The relay sees an opaque TLS stream. Preserve the same on-device
        // invitation binding and authenticated application protocol as LAN.
        using var handshake=Deadline(ct,15);
        using var pipe=WebSocketStream.Create(socket,WebSocketMessageType.Binary,false);
        using var tls=host?new SslStream(pipe,false):
            new SslStream(pipe,false,(_,cert,_,errors)=>cert!=null&&
                (errors&~SslPolicyErrors.RemoteCertificateChainErrors)==0&&
                CryptographicOperations.FixedTimeEquals(pin,cert.GetCertHash(HashAlgorithmName.SHA256)));
        try
        {
            if(host)
            {
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {ServerCertificate=certificate,AllowRenegotiation=false},handshake.Token);
                await AuthenticatePeer(tls,pin,settings.Secret,true,handshake.Token);
                await AdmitDeviceAsync(tls,session,socket,pin,handshake.Token);
            }
            else
            {
                await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                {TargetHost=Name,AllowRenegotiation=false},handshake.Token);
                Verify(tls.RemoteCertificate!.GetCertHash(HashAlgorithmName.SHA256),pin);
                await AuthenticatePeer(tls,pin,settings.Secret,false,handshake.Token);
                await ProveDeviceAsync(tls,session,pin,handshake.Token);
            }
            await ExchangeAsync(tls,host,ct,session,()=>
            {
                if(host)RelayStatus(session,pin,true);
                else
                {
                    Save(session);
                    Update(session,"Семья на связи",true);
                    session.Ready.TrySetResult();
                }
            },host?socket:null);
        }
        finally
        {
            lock(gate)if(session.FamilyPeer==socket)session.FamilyPeer=null;
        }
    }
}
