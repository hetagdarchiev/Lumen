using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumen;

internal sealed record LanSettings(string Host, int Port, string Secret, byte[]? Pin, byte[]? Certificate,
    bool Family = false, byte[]? DeviceKey = null, RelayAccess? Relay=null);

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(LanSettings))]
internal partial class LanJson : JsonSerializerContext { }

/// <summary>One opt-in LAN session. The caller owns conflict resolution and persistence of app data.</summary>
public sealed partial class LanSync : IDisposable
{
    const string Off = "Синхронизация выключена";
    const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    const int SecretLength = 28;
    const string BadCode = "Проверьте адрес и код с компьютера.";
    readonly object gate = new();
    readonly string file;
    public LocalVault? Vault { private get; init; }
    readonly Func<string> snapshot;
    readonly Func<string, Task> receive;
    readonly bool loopback;
    readonly bool family;
    readonly Func<IPAddress?>? loopbackAddress;
    Session? current;
    bool disposed;
    bool identitySaved;

    sealed class Session(LanSettings settings, bool resume)
    {
        internal LanSettings Settings = settings;
        internal readonly CancellationTokenSource Stop = new();
        internal readonly TaskCompletionSource Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TcpListener? Listener;
        internal volatile bool Saved = resume;
        internal CancellationTokenSource? Attempt, Accept;
        internal bool Retrying;
        internal long LastResponse, LastWake;
        internal int Clients;
        internal bool Online;
        internal IDisposable? FamilyPeer;
        internal readonly bool Resuming = resume;
    }

    public string Code { get; private set; } = "";
    public string Status { get; private set; } = Off;
    public string Mode { get; private set; } = "off";
    public bool ViaRelay { get { lock(gate)return current?.Settings.Relay!=null; } }
    public bool Connected
    {
        get { lock (gate) return current is { } s && (s.Online || Volatile.Read(ref s.Clients) > 0); }
    }
    public bool Bound
    {
        get { lock (gate) return family && Mode == "host" && current?.Settings.DeviceKey != null; }
    }
    public event Action? Changed;

    public LanSync(string folder, Func<string> snapshot, Func<string, Task> receive)
        : this(folder, snapshot, receive, false) { }

    public LanSync(string folder, Func<string> snapshot, Func<string, Task> receive, bool familyChannel, bool loopbackOnly)
        : this(folder, snapshot, receive, loopbackOnly, null, familyChannel) { }

    // The test runner never discovers or opens a physical interface.
    internal LanSync(string folder, Func<string> snapshot, Func<string, Task> receive, bool loopbackOnly,
                     Func<IPAddress?>? loopbackAddress = null, bool useFamily = false)
    {
        family = useFamily;
        file = Path.Combine(folder, family ? "family-lan.json" : "lan.json");
        this.snapshot = snapshot;
        this.receive = receive;
        loopback = loopbackOnly;
        this.loopbackAddress = loopbackAddress;
    }

    static bool IsPhone => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
    public static Func<IPAddress?>? AndroidWifiAddress { get; set; }
    public static Func<string?>? AppleWifiInterface { get; set; }
    internal static bool HostAllowed(bool phone, bool familyChannel) => !phone || familyChannel;

    public Task StartHostAsync()
    {
        if (!HostAllowed(IsPhone, family)) throw new InvalidOperationException("Включите приём подключений на компьютере.");
        var settings = new LanSettings("", 0, RandomNumberGenerator.GetString(Alphabet, SecretLength), null, null, family);
        return Begin(settings, true, false);
    }

    // Shared by manual entry and the offline QR preview. Parsing never starts a session.
    internal static LanSettings ParseLocal(string code, bool family, bool loopback)
    {
        if (code.StartsWith("F1 ", StringComparison.Ordinal) != family)
            throw new InvalidOperationException(BadCode);
        if (family) code = code[3..];
        var parts = code.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || !IPEndPoint.TryParse(parts[0], out var ep) ||
            ep.Port < 1024 || !Allowed(ep.Address,loopback))
            throw new InvalidOperationException(BadCode);
        var secret = new string(parts[1].Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray())
            .ToUpperInvariant().Replace('O', '0').Replace('I', '1').Replace('L', '1');
        if (!ValidSecret(secret)) throw new InvalidOperationException(BadCode);
        return new LanSettings(ep.Address.ToString(), ep.Port, secret, null, null, family);
    }

    public Task ConnectAsync(string code)
    {
        code = code.Trim();
        if(family&&code.StartsWith("F2 ",StringComparison.Ordinal))return JoinRelay(code);
        var target = ParseLocal(code,family,loopback);
        if (!family) return Begin(target, false, false);
        string secret = target.Secret;
        Session session;
        bool relocate;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (current != null && (Mode != "client" || !current.Saved))
                throw new InvalidOperationException("Сначала отключите текущую синхронизацию.");
            // A changed host IP/port must not discard the device key or silently
            // replace the host identity. Only Stop explicitly forgets a pairing.
            relocate = File.Exists(file);
            if (relocate)
            {
                var previous = Load();
                if (previous.Certificate != null || previous.Secret != secret || previous.Relay!=null)
                    throw new InvalidOperationException(BadCode);
                target = previous with { Host = target.Host, Port = target.Port };
            }
            else if (identitySaved) throw new InvalidOperationException(BadCode);
            if (current != null)
            {
                if (target.DeviceKey == null || current.Settings.Secret != secret)
                    throw new InvalidOperationException(BadCode);
                if (current.Online && current.Settings.Host == target.Host && current.Settings.Port == target.Port)
                    return Task.CompletedTask;
                CancelSession();
            }
            session = Prepare(target, false, false);
        }
        return ConnectFamilyAsync(session, relocate);
    }

    async Task ConnectFamilyAsync(Session session, bool relocate)
    {
        try { await RunSession(session, false).ConfigureAwait(false); }
        catch (InvalidOperationException) when (relocate)
        {
            // A typo in the new address must not strand a previously paired
            // client. A failed TLS check never overwrites the trusted endpoint.
            await ResumeAsync().ConfigureAwait(false);
            throw;
        }
    }

    static bool ValidSecret(string? s) => s?.Length == SecretLength && s.All(Alphabet.Contains);

    LanSettings Load()
    {
        var s = JsonSerializer.Deserialize(Vault?.Read(file) ?? File.ReadAllBytes(file), LanJson.Default.LanSettings);
        if (s == null || s.Family != family || !ValidSecret(s.Secret) ||
            (s.Relay!=null? !family||!s.Relay.Valid(loopback)||s.Host!=""||s.Port!=0||
                (s.Certificate!=null)!=(s.Relay.Remove!=""):
                s.Port is <1024 or >65535||!IPAddress.TryParse(s.Host,out var address)||!Allowed(address)) ||
            (s.Certificate == null ? s.Pin?.Length != 32 : !HostAllowed(IsPhone, family) || s.Certificate.Length == 0 || s.Pin != null) ||
            (family ? (s.Certificate == null ? s.DeviceKey is not { Length: > 0 and <= 512 }
                : s.DeviceKey != null && s.DeviceKey.Length != 32) : s.DeviceKey != null))
            throw new InvalidDataException();
        identitySaved = true;
        return s;
    }

    public Task ResumeAsync()
    {
        Session? session = null;
        lock (gate)
        {
            if (disposed || current != null || !File.Exists(file)) return Task.CompletedTask;
            try
            {
                var s = Load();
                session = Prepare(s, s.Certificate != null, true);
            }
            catch
            {
                Status = "Не удалось прочитать настройки. Повторите сопряжение.";
            }
        }
        if (session != null) return RunSession(session, session.Settings.Certificate != null);
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    Task Begin(LanSettings settings, bool host, bool resume)
    {
        Session session;
        lock (gate) session = Prepare(settings, host, resume);
        return RunSession(session, host);
    }

    // Must run under gate. Notify observers only after the lock is released.
    Session Prepare(LanSettings settings, bool host, bool resume)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (current != null) throw new InvalidOperationException("Сначала отключите текущую синхронизацию.");
        var session = current = new Session(settings, resume);
        Mode = host ? "host" : "client";
        Status = host ? "Подготовка подключения…" : "Подключение к компьютеру…";
        return session;
    }

    Task RunSession(Session session, bool host)
    {
        _ = Task.Run(() => RunAsync(session, host));
        Changed?.Invoke();
        return session.Resuming ? Task.CompletedTask : session.Ready.Task;
    }

    internal void Pause()
    {
        lock (gate)
        {
            if (disposed || current == null) return;
            CancelSession();
        }
        Changed?.Invoke();
    }

    public void Stop() => End(false);
    public void Dispose() => End(true);

    // OS activation may fire repeatedly. Keep live connections and settings, but
    // interrupt a stale socket or backoff without waiting for the old TCP timeout.
    public void Wake()
    {
        lock (gate)
        {
            if (current is not { Saved: true, Attempt: { } attempt } s || attempt.IsCancellationRequested) return;
            long now = DateTime.UtcNow.Ticks;
            if (Math.Abs(now - s.LastWake) < TimeSpan.TicksPerSecond) return;
            if (s.Retrying) _ = attempt.CancelAsync();
            else if (Mode == "host")
            {
                // Re-evaluate the bound address without dropping healthy peers.
                if (s.Accept is not { } accept || accept.IsCancellationRequested) return;
                _ = accept.CancelAsync();
            }
            else
            {
                if (Math.Abs(now - Volatile.Read(ref s.LastResponse)) < 5 * TimeSpan.TicksPerSecond) return;
                _ = attempt.CancelAsync();
            }
            s.LastWake = now;
        }
    }

    void CancelSession()
    {
        var old = current;
        current = null;
        Mode = "off";
        Code = "";
        Status = Off;
        old?.Stop.Cancel();
        old?.Listener?.Stop();
        old?.Ready.TrySetCanceled();
    }

    void End(bool dispose)
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = dispose;
            if(!dispose&&current?.Settings.Relay is { Remove.Length:>0 } channel)_=ForgetRelay(channel);
            CancelSession();
            if (!dispose)
            {
                if (File.Exists(file)) File.Delete(file);
                identitySaved = false;
            }
        }
        if (!dispose) Changed?.Invoke();
    }

    void Update(Session session, string status, bool online = false)
    {
        lock (gate)
        {
            if (current != session || (Status == status && Code == "" && session.Online == online)) return;
            Status = status;
            Code = "";
            session.Online = online;
        }
        Changed?.Invoke();
    }

    void Save(Session session, LanSettings? replacement = null)
    {
        lock (gate)
        {
            if (current != session) throw new OperationCanceledException();
            session.Stop.Token.ThrowIfCancellationRequested();
            if (!session.Saved || replacement != null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                var data=JsonSerializer.SerializeToUtf8Bytes(replacement ?? session.Settings, LanJson.Default.LanSettings);
                try
                {
                    if(Vault==null)LocalVault.WriteAtomic(file,data);
                    else Vault.Write(file,data);
                }
                finally { CryptographicOperations.ZeroMemory(data); }
                if (replacement != null) session.Settings = replacement;
                session.Saved = true;
                identitySaved = true;
            }
        }
    }

    async Task RunAsync(Session session, bool host)
    {
        var ct = session.Stop.Token;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
                lock (gate)
                {
                    if (current != session) return;
                    session.Attempt = attempt;
                    session.Retrying = false;
                    session.LastResponse = DateTime.UtcNow.Ticks;
                }
                try
                {
                    if(session.Settings.Relay!=null)await InternetFamily(session,host,attempt.Token);
                    else if (host) await HostAsync(session, attempt.Token);
                    else
                    {
                        Update(session, "Подключение к компьютеру…");
                        await ClientAsync(session, attempt.Token);
                    }
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    if (attempt.IsCancellationRequested) continue;
                    var message = ex switch
                    {
                        InvalidDataException => "Не удалось обновить записи. Проверьте свободное место и версию приложения.",
                        AuthenticationException => "Не удалось подтвердить сопряжение. Проверьте код.",
                        UnauthorizedAccessException => "Нет доступа к папке приложения.",
                        CryptographicException => "Не удалось открыть сертификат. Повторите сопряжение.",
                        _ when session.Settings.Relay!=null=>RelayAccess.Unavailable,
                        _ when host => "Проверьте подключение к домашней сети.",
                        _ => "Компьютер недоступен. Проверьте Wi-Fi и код."
                    };
                    if (!session.Saved || (!session.Resuming && !session.Ready.Task.IsCompleted))
                    {
                        lock (gate)
                        {
                            if (current != session) return;
                            current = null;
                            Mode = "off";
                            Code = "";
                            Status = message;
                        }
                        session.Ready.TrySetException(new InvalidOperationException(message));
                        Changed?.Invoke();
                        return;
                    }
                    lock (gate) session.Retrying = true;
                    Update(session, message + " Повторная попытка…");
                    try { await Task.Delay(3500, attempt.Token); }
                    catch (OperationCanceledException) when (attempt.IsCancellationRequested) { }
                }
                finally
                {
                    lock (gate) session.Attempt = null;
                }
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        finally { session.Stop.Dispose(); }
    }

    bool Allowed(IPAddress ip) => Allowed(ip, loopback);
    static bool Allowed(IPAddress ip,bool loopback) => loopback
        ? ip.AddressFamily == AddressFamily.InterNetwork && IPAddress.IsLoopback(ip)
        : IsLocalAddress(ip);

    static bool IsLocalAddress(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 ||
               b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254;
    }

    internal static IPAddress RequireWifi(IPAddress? selected) =>
        selected != null && IsLocalAddress(selected) ? selected : throw new IOException("Нет локальной сети.");

    // A mobile data interface can have a private IPv4 address too. Apple
    // identifies the actual Wi-Fi adapter through Network.framework, and its
    // BSD name may differ between devices. Do not fall back to another adapter.
    internal static bool MatchesWifi(string? wifiName, string adapter, OperationalStatus status) =>
        !string.IsNullOrEmpty(wifiName) && wifiName == adapter &&
        status is OperationalStatus.Up or OperationalStatus.Unknown;

    static bool HasGateway(IPInterfaceProperties properties)
    {
        // A gateway is only a preference. Some platforms omit routing metadata.
        try { return properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork); }
        catch (NotSupportedException) { return false; }
        catch (NetworkInformationException) { return false; }
    }

    // Keep an old endpoint only among equally usable interfaces. A virtual adapter
    // or self-assigned address can remain Up even after home Wi-Fi comes back.
    internal static IPAddress SelectHostAddress(
        IEnumerable<(IPAddress Address, bool Gateway, bool Wifi)> candidates, string preferred)
    {
        return candidates
            .OrderByDescending(x => x.Address.GetAddressBytes()[0] != 169)
            .ThenByDescending(x => x.Gateway)
            .ThenByDescending(x => x.Address.ToString() == preferred)
            .ThenByDescending(x => x.Wifi)
            .Select(x => x.Address)
            .FirstOrDefault() ?? throw new IOException("Нет локальной сети.");
    }

    IPAddress HostAddress(string preferred)
    {
        if (loopback)
        {
            var local = loopbackAddress == null ? IPAddress.Loopback : loopbackAddress();
            return local != null && Allowed(local) ? local : throw new IOException("Нет локальной сети.");
        }
        if (OperatingSystem.IsAndroid()) return RequireWifi(AndroidWifiAddress?.Invoke());
        if (OperatingSystem.IsIOS())
        {
            string? wifiName = AppleWifiInterface?.Invoke();
            var addresses = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => MatchesWifi(wifiName, n.Name, n.OperationalStatus))
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => IsLocalAddress(a.Address))
                .Select(a => (a.Address, false, true));
            return SelectHostAddress(addresses, preferred);
        }
        var candidates = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
            .Select(n => (Properties: n.GetIPProperties(), Wifi: n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
            .SelectMany(n => n.Properties.UnicastAddresses
                .Where(a => Allowed(a.Address))
                .Select(a => (a.Address, HasGateway(n.Properties), n.Wifi)));
        return SelectHostAddress(candidates, preferred);
    }

    void HostStatus(Session session)
    {
        var s = session.Settings;
        var code = s.Host + ":" + s.Port + " " + string.Join("-", s.Secret.Chunk(4).Select(c => new string(c)));
        if (family) code = "F1 " + code;
        lock (gate)
        {
            if (current != session) return;
            int n = Volatile.Read(ref session.Clients);
            if (family && n > 1) n = 1;
            var status = n == 0 ? "Ожидание устройств в домашней сети" : $"Подключено устройств: {n}";
            if (Status == status && Code == code) return;
            Status = status;
            Code = code;
        }
        Changed?.Invoke();
    }

    internal static X509KeyStorageFlags KeyStorage(bool android, bool ios) =>
        android ? X509KeyStorageFlags.EphemeralKeySet | X509KeyStorageFlags.Exportable :
        ios ? X509KeyStorageFlags.EphemeralKeySet : X509KeyStorageFlags.DefaultKeySet;

    async Task HostAsync(Session session, CancellationToken ct)
    {
        var s = session.Settings;
        var address = HostAddress(s.Host);
        var pfx = s.Certificate ?? NewCertificate(s.Secret);
        // Android's SslStream exports its temporary ECDSA key into the platform
        // TLS provider. iOS supports ephemeral keys but disallows Exportable.
        var storage = KeyStorage(OperatingSystem.IsAndroid(), OperatingSystem.IsIOS());
        using var cert = X509CertificateLoader.LoadPkcs12(pfx, s.Secret, storage);
        if (!cert.HasPrivateKey) throw new CryptographicException();
        var listener = new TcpListener(address, s.Port);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var peers = new List<Task>();
        try
        {
            lock (gate)
            {
                ct.ThrowIfCancellationRequested();
                try { listener.Start(12); }
                catch (SocketException e) when (s.Port != 0 && e.SocketErrorCode == SocketError.AddressAlreadyInUse)
                {
                    // A different local program claimed the saved port while we were
                    // offline. Keep our identity, bind a fresh port, show the new code.
                    listener.Dispose();
                    listener = new TcpListener(address, 0);
                    listener.Start(12);
                }
                session.Listener = listener;
            }
            var endpoint = (IPEndPoint)listener.LocalEndpoint;
            if (s.Host != address.ToString() || s.Port != endpoint.Port)
            {
                session.Settings = s with { Host = address.ToString(), Port = endpoint.Port, Certificate = pfx };
                session.Saved = false;
            }
            Save(session);
            HostStatus(session);
            session.Ready.TrySetResult();
            while (!ct.IsCancellationRequested)
            {
                using var check = CancellationTokenSource.CreateLinkedTokenSource(ct);
                check.CancelAfter(TimeSpan.FromSeconds(IsPhone ? 5 : 15));
                TcpClient peer;
                lock (gate) session.Accept = check;
                try { peer = await listener.AcceptTcpClientAsync(check.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    if (!address.Equals(HostAddress(session.Settings.Host))) return;
                    continue;
                }
                finally { lock (gate) session.Accept = null; }
                peers.RemoveAll(t => t.IsCompleted);
                if (peers.Count >= 12 || peer.Client.RemoteEndPoint is not IPEndPoint remote || !Allowed(remote.Address))
                    peer.Dispose();
                else peers.Add(ServeAsync(session, peer, cert, lifetime.Token));
            }
        }
        finally
        {
            lock (gate)
            {
                session.Listener = null;
                listener.Dispose();
            }
            lifetime.Cancel();
            await Task.WhenAll(peers);
        }
    }
}
