using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Lumen;

public sealed partial class LanSync
{
    const string Name = "lumen.local";
    const int MaxFrame = 5_000_000 * 3; // LedgerJson limit in UTF-16 code units, worst-case UTF-8.
    static readonly UTF8Encoding Utf8 = new(false, true);

    static byte[] NewCertificate(string secret)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=" + Name, key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(Name);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5));
        return certificate.Export(X509ContentType.Pfx, secret);
    }

    static CancellationTokenSource Deadline(CancellationToken ct, int seconds)
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
        return deadline;
    }

    // Both endpoints prove possession of the pairing secret. Include the TLS leaf
    // certificate and fresh challenges in both role-specific authenticators.
    byte[] Proof(string secret, bool server, byte[] pin, byte[] clientNonce, byte[] hostNonce)
    {
        using var mac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, Encoding.ASCII.GetBytes(secret));
        if (family) mac.AppendData(server ? "Lumen/F1 host"u8 : "Lumen/F1 client"u8);
        else mac.AppendData(server ? "Lumen/1 host"u8 : "Lumen/1 client"u8);
        mac.AppendData(pin);
        mac.AppendData(clientNonce);
        mac.AppendData(hostNonce);
        return mac.GetHashAndReset();
    }

    static void Verify(byte[] actual, byte[] expected)
    {
        if (!CryptographicOperations.FixedTimeEquals(actual, expected))
            throw new AuthenticationException();
    }

    async Task AuthenticatePeer(SslStream tls, byte[] pin, string secret, bool isHost, CancellationToken ct)
    {
        if (tls.SslProtocol is not (SslProtocols.Tls12 or SslProtocols.Tls13)) throw new AuthenticationException();
        var peerProof = new byte[32];
        if (isHost)
        {
            var clientNonce = new byte[32];
            await tls.ReadExactlyAsync(clientNonce, ct);
            var hostNonce = RandomNumberGenerator.GetBytes(32);
            await tls.WriteAsync(hostNonce, ct);
            await tls.WriteAsync(Proof(secret, true, pin, clientNonce, hostNonce), ct);
            await tls.ReadExactlyAsync(peerProof, ct);
            Verify(peerProof, Proof(secret, false, pin, clientNonce, hostNonce));
            await tls.WriteAsync(new byte[] { 1 }, ct);
        }
        else
        {
            var hostNonce = new byte[32];
            var clientNonce = RandomNumberGenerator.GetBytes(32);
            await tls.WriteAsync(clientNonce, ct);
            await tls.ReadExactlyAsync(hostNonce, ct);
            await tls.ReadExactlyAsync(peerProof, ct);
            Verify(peerProof, Proof(secret, true, pin, clientNonce, hostNonce));
            await tls.WriteAsync(Proof(secret, false, pin, clientNonce, hostNonce), ct);
            var ack = new byte[1];
            await tls.ReadExactlyAsync(ack, ct);
            if (ack[0] != 1) throw new AuthenticationException();
        }
    }

    async Task ClientAsync(Session session, CancellationToken ct)
    {
        var s = session.Settings;
        using var tcp = new TcpClient(AddressFamily.InterNetwork) { NoDelay = true };
        using var close = ct.Register(tcp.Dispose);
        using var connect = Deadline(ct, 10);
        // Restrict mobile F1 traffic to the same Wi-Fi interface used to host.
        // Do not change routing for existing personal PC connections.
        if (family && IsPhone && !loopback) tcp.Client.Bind(new IPEndPoint(HostAddress(""), 0));
        await tcp.ConnectAsync(IPAddress.Parse(s.Host), s.Port, connect.Token);
        using var tls = new SslStream(tcp.GetStream(), false, (_, cert, _, errors) =>
        {
            // Only a self-signed chain is expected. On first pairing, no user
            // data may flow until the host proves the fingerprint above.
            if (cert == null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != 0) return false;
            return s.Pin == null || CryptographicOperations.FixedTimeEquals(s.Pin, cert.GetCertHash(HashAlgorithmName.SHA256));
        });
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
        {
            TargetHost = Name, AllowRenegotiation = false
        }, connect.Token);
        byte[] pin = tls.RemoteCertificate!.GetCertHash(HashAlgorithmName.SHA256);
        if (s.Pin != null) Verify(pin, s.Pin);
        await AuthenticatePeer(tls, pin, s.Secret, false, connect.Token);
        session.Settings = s with { Pin = pin };
        if (family) await ProveDeviceAsync(tls, session, pin, connect.Token);
        await ExchangeAsync(tls, false, ct, session, () =>
        {
            // A successful handshake alone says nothing about whether the two
            // ledgers are compatible or either device can persist the changes.
            Save(session);
            Update(session, "Подключено к компьютеру", online: true);
            session.Ready.TrySetResult();
        });
    }

    async Task ServeAsync(Session session, TcpClient peer, X509Certificate2 certificate, CancellationToken ct)
    {
        bool joined = false;
        using (peer)
        try
        {
            using var close = ct.Register(peer.Dispose);
            peer.NoDelay = true;
            using var tls = new SslStream(peer.GetStream());
            using var connect = Deadline(ct, 10);
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = certificate, AllowRenegotiation = false
            }, connect.Token);
            byte[] pin = certificate.GetCertHash(HashAlgorithmName.SHA256);
            await AuthenticatePeer(tls, pin, session.Settings.Secret, true, connect.Token);
            if (family) await AdmitDeviceAsync(tls, session, peer, pin, connect.Token);
            await ExchangeAsync(tls, true, ct, session, () =>
            {
                Interlocked.Increment(ref session.Clients);
                joined = true;
                HostStatus(session);
            }, peer);
        }
        catch (Exception) { /* A closed or invalid peer cannot terminate the listener. */ }
        finally
        {
            if (family)
                lock (gate) if (session.FamilyPeer == peer) session.FamilyPeer = null;
            if (joined)
            {
                Interlocked.Decrement(ref session.Clients);
                HostStatus(session);
            }
        }
    }

    // Empty frame = heartbeat. A new connection always sends a complete snapshot.
    async Task ExchangeAsync(SslStream tls, bool host, CancellationToken ct, Session session, Action ready,
                             IDisposable? peer = null)
    {
        var header = new byte[4];
        string? previous = null;
        while (!ct.IsCancellationRequested)
        {
            using var round = Deadline(ct, 35);
            if (host)
            {
                try { await ReadAsync(tls, header, round, session, peer); }
                catch (InvalidDataException)
                {
                    // Report a rejected snapshot without exposing error details.
                    // Older peers already reject negative frame sizes and close.
                    BinaryPrimitives.WriteInt32BigEndian(header, -1);
                    await tls.WriteAsync(header, round.Token);
                    throw;
                }
            }
            ct.ThrowIfCancellationRequested();
            CheckActive(session, peer, ct);
            var json = snapshot();
            CheckActive(session, peer, ct);
            int length = previous == json ? 0 : Utf8.GetByteCount(json);
            if (length > MaxFrame) throw new InvalidDataException();
            BinaryPrimitives.WriteInt32BigEndian(header, length);
            await tls.WriteAsync(header, round.Token);
            if (length != 0) await tls.WriteAsync(Utf8.GetBytes(json), round.Token);
            if (!host) await ReadAsync(tls, header, round, session, peer);
            ct.ThrowIfCancellationRequested();
            if (previous == null) ready();
            previous = json;
            if (!host)
            {
                Volatile.Write(ref session.LastResponse, DateTime.UtcNow.Ticks);
                await Task.Delay(1300, ct);
            }
        }
    }

    void CheckActive(Session session, IDisposable? peer, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (current != session || family && (session.Settings.DeviceKey == null || session.FamilyPeer != peer))
                throw new OperationCanceledException(ct);
        }
    }

    async Task ReadAsync(SslStream tls, byte[] header, CancellationTokenSource round, Session session, IDisposable? peer)
    {
        // Family devices normally exchange headers every 1.3 seconds. A sleeping
        // organiser may disappear without closing TCP. Stop displaying stale
        // rows after several missed heartbeats, but allow full-sized transfers.
        var ct = round.Token;
        if (family) round.CancelAfter(TimeSpan.FromSeconds(7));
        await tls.ReadExactlyAsync(header, ct);
        if (family) round.CancelAfter(TimeSpan.FromSeconds(35));
        int size = BinaryPrimitives.ReadInt32BigEndian(header);
        if (size == 0) return;
        if (size is < 0 or > MaxFrame) throw new InvalidDataException();
        var bytes = GC.AllocateUninitializedArray<byte>(size);
        await tls.ReadExactlyAsync(bytes, ct);
        var message = Utf8.GetString(bytes);
        CheckActive(session, peer, ct);
        try { await receive(message).WaitAsync(ct); }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            throw new InvalidDataException("Unable to apply sync snapshot.", ex);
        }
    }
}
