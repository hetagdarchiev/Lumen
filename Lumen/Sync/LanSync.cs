using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumen;

internal sealed record LanSettings(string Host, int Port, string Secret, byte[]? Pin, byte[]? Certificate);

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
    readonly Func<string> snapshot;
    readonly Func<string, Task> receive;
    readonly bool loopback;
    Session? current;
    bool disposed;

    sealed class Session(LanSettings settings, bool resume)
    {
        internal LanSettings Settings = settings;
        internal readonly CancellationTokenSource Stop = new();
        internal readonly TaskCompletionSource Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TcpListener? Listener;
        internal bool Saved = resume;
        internal int Clients;
    }

    public string Code { get; private set; } = "";
    public string Status { get; private set; } = Off;
    public string Mode { get; private set; } = "off";
    public event Action? Changed;

    public LanSync(string folder, Func<string> snapshot, Func<string, Task> receive)
        : this(folder, snapshot, receive, false) { }

    // The test runner never discovers or opens a physical interface.
    internal LanSync(string folder, Func<string> snapshot, Func<string, Task> receive, bool loopbackOnly)
    {
        file = Path.Combine(folder, "lan.json");
        this.snapshot = snapshot;
        this.receive = receive;
        loopback = loopbackOnly;
    }

    static bool IsPhone => OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

    public Task StartHostAsync()
    {
        if (IsPhone) throw new InvalidOperationException("Включите приём подключений на компьютере.");
        var settings = new LanSettings("", 0, RandomNumberGenerator.GetString(Alphabet, SecretLength), null, null);
        return Begin(settings, true, false);
    }

    public Task ConnectAsync(string code)
    {
        var parts = code.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || !IPEndPoint.TryParse(parts[0], out var ep) ||
            ep.Port < 1024 || !Allowed(ep.Address))
            throw new InvalidOperationException(BadCode);
        var secret = new string(parts[1].Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray())
            .ToUpperInvariant().Replace('O', '0').Replace('I', '1').Replace('L', '1');
        if (!ValidSecret(secret)) throw new InvalidOperationException(BadCode);
        return Begin(new LanSettings(ep.Address.ToString(), ep.Port, secret, null, null), false, false);
    }

    static bool ValidSecret(string? s) => s?.Length == SecretLength && s.All(Alphabet.Contains);

    public Task ResumeAsync()
    {
        lock (gate)
        {
            if (disposed || current != null || !File.Exists(file)) return Task.CompletedTask;
            try
            {
                var s = JsonSerializer.Deserialize(File.ReadAllBytes(file), LanJson.Default.LanSettings);
                if (s == null || !ValidSecret(s.Secret) || s.Port is < 1024 or > 65535 ||
                    !IPAddress.TryParse(s.Host, out var address) || !Allowed(address) ||
                    (s.Certificate == null ? s.Pin?.Length != 32 : IsPhone || s.Certificate.Length == 0))
                    throw new InvalidDataException();
                return Begin(s, s.Certificate != null, true);
            }
            catch
            {
                Status = "Не удалось прочитать настройки. Повторите сопряжение.";
            }
        }
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    Task Begin(LanSettings settings, bool host, bool resume)
    {
        Session session;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (current != null) throw new InvalidOperationException("Сначала отключите текущую синхронизацию.");
            session = current = new Session(settings, resume);
            Mode = host ? "host" : "client";
            Status = host ? "Подготовка подключения…" : "Подключение к компьютеру…";
        }
        _ = Task.Run(() => RunAsync(session, host));
        Changed?.Invoke();
        return resume ? Task.CompletedTask : session.Ready.Task;
    }

    public void Stop() => End(false);
    public void Dispose() => End(true);

    void End(bool dispose)
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = dispose;
            var old = current;
            current = null;
            Mode = "off";
            Code = "";
            Status = Off;
            old?.Stop.Cancel();
            old?.Listener?.Stop();
            old?.Ready.TrySetCanceled();
            if (!dispose && File.Exists(file)) File.Delete(file);
        }
        if (!dispose) Changed?.Invoke();
    }

    void Update(Session session, string status, string code = "")
    {
        lock (gate)
        {
            if (current != session || (Status == status && Code == code)) return;
            Status = status;
            Code = code;
        }
        Changed?.Invoke();
    }

    void Save(Session session)
    {
        lock (gate)
        {
            session.Stop.Token.ThrowIfCancellationRequested();
            if (!session.Saved)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
                if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                string temp = file + "." + Guid.NewGuid().ToString("N");
                try
                {
                    using (var stream = new FileStream(temp, options))
                        JsonSerializer.Serialize(stream, session.Settings, LanJson.Default.LanSettings);
                    File.Move(temp, file, true);
                }
                finally { File.Delete(temp); }
                session.Saved = true;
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
                try
                {
                    if (host) await HostAsync(session, ct);
                    else await ClientAsync(session, ct);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    var message = ex switch
                    {
                        AuthenticationException => "Не удалось подтвердить сопряжение. Проверьте код.",
                        UnauthorizedAccessException => "Нет доступа к папке приложения.",
                        CryptographicException => "Не удалось открыть сертификат. Повторите сопряжение.",
                        _ when host => "Проверьте подключение к домашней сети.",
                        _ => "Компьютер недоступен. Проверьте Wi-Fi и код."
                    };
                    if (!session.Saved)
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
                    Update(session, message + " Повторная попытка…");
                    await Task.Delay(3500, ct);
                }
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        finally { session.Stop.Dispose(); }
    }

    bool Allowed(IPAddress ip)
    {
        if (loopback) return ip.Equals(IPAddress.Loopback);
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 ||
               b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254;
    }

    static bool HasGateway(IPInterfaceProperties properties)
    {
        // A gateway is only a preference. Some platforms omit routing metadata.
        try { return properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork); }
        catch (NotSupportedException) { return false; }
        catch (NetworkInformationException) { return false; }
    }

    IPAddress HostAddress(string preferred)
    {
        if (loopback) return IPAddress.Loopback;
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
            .Select(n => (Properties: n.GetIPProperties(), Wifi: n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
            .OrderByDescending(n => HasGateway(n.Properties))
            .ThenByDescending(n => n.Wifi)
            .SelectMany(n => n.Properties.UnicastAddresses.Select(a => a.Address))
            .Where(Allowed)
            .OrderByDescending(ip => ip.ToString() == preferred)
            .FirstOrDefault() ?? throw new IOException("Нет локальной сети.");
    }

    void HostStatus(Session session)
    {
        var s = session.Settings;
        var code = s.Host + ":" + s.Port + " " + string.Join("-", s.Secret.Chunk(4).Select(c => new string(c)));
        int n = Volatile.Read(ref session.Clients);
        Update(session, n == 0 ? "Ожидание устройств в домашней сети" : $"Подключено устройств: {n}", code);
    }

    async Task HostAsync(Session session, CancellationToken ct)
    {
        var s = session.Settings;
        var address = HostAddress(s.Host);
        var pfx = s.Certificate ?? NewCertificate(s.Secret);
        using var cert = X509CertificateLoader.LoadPkcs12(pfx, s.Secret);
        using var listener = new TcpListener(address, s.Port);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var peers = new List<Task>();
        try
        {
            lock (gate)
            {
                ct.ThrowIfCancellationRequested();
                session.Listener = listener;
                listener.Start(12);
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
                check.CancelAfter(TimeSpan.FromSeconds(30));
                TcpClient peer;
                try { peer = await listener.AcceptTcpClientAsync(check.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    if (!address.Equals(HostAddress(session.Settings.Host))) throw new IOException();
                    continue;
                }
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
                listener.Stop();
            }
            lifetime.Cancel();
            await Task.WhenAll(peers);
        }
    }
}
