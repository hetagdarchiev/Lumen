using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;

namespace Lumen;

public sealed partial class LanSync
{
    // F1 is an invitation for one app installation. After the ordinary mutual
    // authentication (with separate F1 labels), require proof of the installation
    // key. The host persists only its public fingerprint. Neither the invitation
    // code nor family snapshots contain the private key.
    static byte[] DeviceChallenge(byte[] pin, byte[] random) =>
        [.. "Lumen/F1 device"u8, .. pin, .. random];

    static async Task ExpectGrant(SslStream tls, CancellationToken ct)
    {
        var result = new byte[1];
        await tls.ReadExactlyAsync(result, ct);
        if (result[0] != 1) throw new AuthenticationException();
    }

    async Task ProveDeviceAsync(SslStream tls, Session session, byte[] pin, CancellationToken ct)
    {
        var challenge = new byte[32];
        await tls.ReadExactlyAsync(challenge, ct);
        var settings = session.Settings;
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (settings.DeviceKey != null)
        {
            key.ImportPkcs8PrivateKey(settings.DeviceKey, out int used);
            if (used != settings.DeviceKey.Length) throw new AuthenticationException();
        }
        var publicKey = key.ExportSubjectPublicKeyInfo();
        var signature = key.SignData(DeviceChallenge(pin, challenge), HashAlgorithmName.SHA256,
                                     DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        await tls.WriteAsync(new byte[] { checked((byte)publicKey.Length) }, ct);
        await tls.WriteAsync(publicKey, ct);
        await tls.WriteAsync(signature, ct);
        await ExpectGrant(tls, ct);

        // Only confirm the invitation once the private key survives a restart.
        // An unavailable client disk cannot consume a new invitation.
        if (!session.Saved)
            Save(session, settings with { DeviceKey = settings.DeviceKey ?? key.ExportPkcs8PrivateKey() });
        await tls.WriteAsync(new byte[] { 1 }, ct);
        await ExpectGrant(tls, ct);
    }

    async Task AdmitDeviceAsync(SslStream tls, Session session, IDisposable peer, byte[] pin, CancellationToken ct)
    {
        byte[] challenge = RandomNumberGenerator.GetBytes(32);
        await tls.WriteAsync(challenge, ct);
        var length = new byte[1];
        await tls.ReadExactlyAsync(length, ct);
        var publicKey = new byte[length[0]];
        var signature = new byte[64];
        await tls.ReadExactlyAsync(publicKey, ct);
        await tls.ReadExactlyAsync(signature, ct);
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(publicKey, out int used);
        if (used != publicKey.Length || key.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value ||
            !key.VerifyData(DeviceChallenge(pin, challenge), signature, HashAlgorithmName.SHA256,
                            DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            throw new AuthenticationException();

        byte[] identity = SHA256.HashData(publicKey);
        bool allowed;
        IDisposable? previous;
        lock (gate)
        {
            ct.ThrowIfCancellationRequested();
            if (current != session) throw new OperationCanceledException(ct);
            previous = session.FamilyPeer;
            var bound = session.Settings.DeviceKey;
            // Reserve exactly one first claimant. A returning, already bound
            // installation may replace its stale connection after sleep.
            allowed = bound == null ? previous == null : CryptographicOperations.FixedTimeEquals(bound, identity);
            if (allowed) session.FamilyPeer = peer;
        }
        if (!allowed)
        {
            await tls.WriteAsync(new byte[] { 0 }, ct);
            throw new AuthenticationException();
        }
        previous?.Dispose();
        await tls.WriteAsync(new byte[] { 1 }, ct);
        await ExpectGrant(tls, ct);
        bool changed;
        lock (gate)
        {
            ct.ThrowIfCancellationRequested();
            if (current != session || session.FamilyPeer != peer) throw new OperationCanceledException(ct);
            changed = session.Settings.DeviceKey == null;
            if (changed) Save(session, session.Settings with { DeviceKey = identity });
        }
        if (changed) Changed?.Invoke();
        await tls.WriteAsync(new byte[] { 1 }, ct);
    }
}
