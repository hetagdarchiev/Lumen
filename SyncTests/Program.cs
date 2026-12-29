using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Lumen;

var root = Path.Combine(AppContext.BaseDirectory, "test-" + Guid.NewGuid().ToString("N"));
var received = new ConcurrentDictionary<string, ConcurrentQueue<string>>();
var outgoing = new ConcurrentDictionary<string, string>();
var sessions = new List<LanSync>();

LanSync Open(string id, Func<IPAddress?>? address = null, Func<string, Task>? apply = null)
{
    outgoing.TryAdd(id, JsonSerializer.Serialize(new { id }));
    var queue = received.GetOrAdd(id, _ => new());
    var sync = new LanSync(Path.Combine(root, id), () => outgoing[id], json =>
    {
        if (apply != null) return apply(json);
        queue.Enqueue(json);
        return Task.CompletedTask;
    }, loopbackOnly: true, loopbackAddress: address);
    sessions.Add(sync);
    return sync;
}

void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    Console.WriteLine("OK  " + description);
}

async Task Eventually(Func<bool> test, string description, int seconds = 8)
{
    var deadline = DateTime.UtcNow.AddSeconds(seconds);
    while (!test() && DateTime.UtcNow < deadline) await Task.Delay(50);
    Check(test(), description);
}

async Task Reject(Func<Task> operation, string description)
{
    try { await operation(); }
    catch (InvalidOperationException) { Check(true, description); return; }
    throw new Exception(description);
}

async Task FamilyChecks()
{
    var sent = new ConcurrentDictionary<string, int>();
    var inbox = new ConcurrentDictionary<string, ConcurrentQueue<string>>();
    var payload = new ConcurrentDictionary<string, string>();
    string PathFor(string id) => Path.Combine(root, id, "family-lan.json");
    LanSettings Settings(string id) => JsonSerializer.Deserialize(File.ReadAllBytes(PathFor(id)), LanJson.Default.LanSettings)!;
    var blocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var pauseForSleep = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    int beforeBinding = 0;
    IPAddress? hostWifi = IPAddress.Loopback;
    LanSync Family(string id)
    {
        LanSync? pipe = null;
        var q = inbox.GetOrAdd(id, _ => new());
        payload.TryAdd(id, "shared-" + id);
        sent.TryAdd(id, 0);
        pipe = new LanSync(Path.Combine(root, id),
            () => { sent[id]++; return payload[id]; },
            message =>
            {
                if (pipe!.Mode == "host" && !pipe.Bound) Interlocked.Increment(ref beforeBinding);
                q.Enqueue(message);
                if (message == "simulate-sleep") return pauseForSleep.Task;
                if (message != "pause-for-revocation") return Task.CompletedTask;
                blocked.TrySetResult();
                return release.Task;
            }, loopbackOnly: true, loopbackAddress: () => Volatile.Read(ref hostWifi), useFamily: true);
        sessions.Add(pipe);
        return pipe;
    }

    var owner = Family("owner");
    var privateHost = Open("owner");
    var privateClient = Open("private");
    var a = Family("a");
    var b = Family("b");
    await privateHost.StartHostAsync();
    await owner.StartHostAsync();
    string invitation = owner.Code;
    Check(invitation.StartsWith("F1 127.0.0.1:") && !owner.Bound && !owner.Connected &&
          File.Exists(PathFor("owner")) && File.Exists(Path.Combine(root, "owner", "lan.json")),
          "independent personal and family endpoints and settings");
    await Reject(() => a.ConnectAsync(privateHost.Code), "family requires the literal F1 prefix");
    await Reject(() => privateClient.ConnectAsync(invitation), "F1 rejected by personal client");
    await Reject(() => a.ConnectAsync("F1 " + privateHost.Code), "adding F1 cannot authenticate a personal server");
    await Reject(() => privateClient.ConnectAsync(invitation[3..]), "removing F1 cannot route personal data to family");
    Check(sent.Values.All(n => n == 0) && inbox.Values.All(q => q.IsEmpty) && received["owner"].IsEmpty &&
          received["private"].IsEmpty && !owner.Bound, "cross-mode attempts cannot exchange data or claim an invitation");
    await privateClient.ConnectAsync(privateHost.Code);
    Check(privateClient.Connected && privateHost.Connected && !privateHost.Bound, "personal pair still works beside F1");

    File.WriteAllText(Path.Combine(root, "bad-storage"), "not a directory");
    var badStorage = Family("bad-storage");
    await Reject(() => badStorage.ConnectAsync(invitation), "storage failure cannot confirm an installation");
    Check(!owner.Bound && sent["owner"] == 0, "failed key storage consumes no invitation");
    int boundEvents = 0, onlineEvents = 0;
    owner.Changed += () =>
    {
        if (owner.Bound) Interlocked.Increment(ref boundEvents);
        if (owner.Connected) Interlocked.Increment(ref onlineEvents);
    };
    async Task<bool> Claim(LanSync link)
    {
        try { await link.ConnectAsync(invitation); return true; }
        catch (InvalidOperationException) { return false; }
    }
    var results = await Task.WhenAll(Claim(a), Claim(b));
    Check(results.Count(won => won) == 1, "exactly one installation can claim a code during a race");
    var (member, memberId, other, otherId) = results[0] ? (a, "a", b, "b") : (b, "b", a, "a");
    await Eventually(() => owner.Bound && owner.Connected && member.Connected && boundEvents > 0 && onlineEvents > 0,
                     "bound and connected changes are observable");
    Check(beforeBinding == 0 && !other.Connected && !File.Exists(PathFor(otherId)) && sent[otherId] == 0 &&
          inbox[otherId].IsEmpty && inbox[memberId].Contains(payload["owner"]) && inbox["owner"].Contains(payload[memberId]),
          "only the bound installation may send and receive the shared snapshot");
    var memberIdentity = Settings(memberId);
    var ownerIdentity = Settings("owner");
    Check(ownerIdentity.DeviceKey?.Length == 32 && memberIdentity.DeviceKey?.Length > 32 &&
          memberIdentity.Pin?.Length == 32 && ownerIdentity.Family && memberIdentity.Family,
          "device private key remains on client with only its public fingerprint on host");
    // Validate certificate persistence with both sets of key-storage flags.
    // The test machine's TLS provider is used, not an actual Android or iOS device.
    foreach (bool android in new[] { true, false })
    {
        var storage = LanSync.KeyStorage(android, !android);
        using var cert = X509CertificateLoader.LoadPkcs12(ownerIdentity.Certificate!, ownerIdentity.Secret, storage);
        using var key = cert.GetECDsaPrivateKey();
        Check(key != null && memberIdentity.Pin!.SequenceEqual(cert.GetCertHash(HashAlgorithmName.SHA256)) &&
              storage.HasFlag(X509KeyStorageFlags.EphemeralKeySet) &&
              storage.HasFlag(X509KeyStorageFlags.Exportable) == android,
              (android ? "Android" : "iOS") + " PFX flags retain the TLS key and peer fingerprint");
    }

    Volatile.Write(ref hostWifi, null);
    await Eventually(() =>
    {
        if (owner.Code == "" && !member.Connected) return true;
        owner.Wake();
        return false;
    }, "family host wake detects a missing Wi-Fi address and closes the old listener");
    Check(owner.Bound && !owner.Connected && privateHost.Connected && privateClient.Connected,
          "Wi-Fi loss preserves the F1 identity without affecting the separate personal pair");
    payload[memberId] = "shared-change-after-wake";
    Volatile.Write(ref hostWifi, IPAddress.Loopback);
    await Eventually(() =>
    {
        if (owner.Code == invitation) return true;
        owner.Wake();
        return false;
    }, "same Wi-Fi address restores the family endpoint after wake");
    member.Wake();
    await Eventually(() => member.Connected && owner.Connected && inbox["owner"].Contains(payload[memberId]),
                     "bound family installation reconnects and sends missed updates", 14);
    member.Dispose();
    await Eventually(() => !owner.Connected && owner.Bound, "disconnect retains family ownership");
    await Reject(() => other.ConnectAsync(invitation), "invite reuse denied even with original client offline");
    member = Family(memberId);
    await member.ResumeAsync();
    await Eventually(() => member.Connected && owner.Connected, "same installation reconnects after restart");
    owner.Dispose();
    await Eventually(() => !member.Connected, "client detects stopped host");
    owner = Family("owner");
    await owner.ResumeAsync();
    await Eventually(() => owner.Code == invitation && owner.Bound && member.Connected && owner.Connected,
                     "both sides retain family identity after host restart", 15);
    await Reject(() => other.ConnectAsync(invitation), "restarting host does not reset consumed invitation");
    var another = Family("different-family");
    await another.StartHostAsync();
    await Reject(() => member.ConnectAsync(another.Code), "already linked client rejects another invitation");
    Check(member.Connected && sent["different-family"] == 0 && !another.Bound, "unrelated code leaves existing link untouched");
    var changed = another.Code.Split(' ')[1];
    await Reject(() => member.ConnectAsync("F1 " + changed + " " + invitation.Split(' ')[2]),
                 "edited address cannot bypass host certificate pin");
    Check(!another.Bound && sent["different-family"] == 0 &&
          Settings(memberId).Pin!.SequenceEqual(memberIdentity.Pin!), "failed address change preserves the saved host pin");
    another.Stop();
    await member.ResumeAsync();
    await Eventually(() => member.Connected, "failed relocation can recover previous connection");
    owner.Dispose();
    using var taken = new TcpListener(IPEndPoint.Parse(invitation.Split(' ')[1]));
    taken.Start();
    owner = Family("owner");
    await owner.ResumeAsync();
    await Eventually(() => owner.Bound && owner.Code != "" && owner.Code != invitation,
                     "host relocation preserves family binding");
    await member.ConnectAsync(owner.Code);
    Check(member.Connected && Settings(memberId).DeviceKey!.SequenceEqual(memberIdentity.DeviceKey!) &&
          Settings(memberId).Pin!.SequenceEqual(memberIdentity.Pin!), "new port keeps both installation key and host pin");
    var relocated = owner.Code;
    payload[memberId] = "pause-for-revocation";
    await blocked.Task.WaitAsync(TimeSpan.FromSeconds(5));
    int beforeStop = sent["owner"];
    owner.Stop();
    payload["owner"] = "private-after-stop";
    release.TrySetResult();
    Check(!owner.Bound && !owner.Connected && owner.Code == "" && !File.Exists(PathFor("owner")),
          "revocation removes family binding, code and live session");
    await Eventually(() => !member.Connected, "revocation closes even a blocked exchange");
    Check(sent["owner"] == beforeStop && !inbox[memberId].Contains(payload["owner"]),
          "a delayed callback cannot send anything after revocation");
    await Reject(() => other.ConnectAsync(relocated), "revoked port rejects old family code");
    outgoing["owner"] = "private-after-family-stop";
    await Eventually(() => received["private"].Contains(outgoing["owner"]) &&
        !inbox[memberId].Contains(outgoing["owner"]), "family revocation preserves personal session and isolation");
    member.Stop();
    privateClient.Stop();
    privateHost.Stop();

    // A locked phone can lose Wi-Fi without either socket seeing a TCP close.
    var organiser = Family("phone-organiser");
    var guest = Family("phone-guest");
    await organiser.StartHostAsync();
    await guest.ConnectAsync(organiser.Code);
    payload["phone-guest"] = "simulate-sleep";
    await Eventually(() => inbox["phone-organiser"].Contains("simulate-sleep"),
                     "simulated phone organiser suspended mid-exchange");
    await Eventually(() => !guest.Connected, "missing family heartbeats clear stale connection promptly", 11);
    pauseForSleep.TrySetResult();
    guest.Wake();
    await Eventually(() => guest.Connected && organiser.Connected, "phones resume F1 without a new code");
    guest.Stop();
    organiser.Stop();
}

try
{
    // Route selection is a pure calculation, no physical interface is used.
    var wifi = IPAddress.Parse("192.168.10.11");
    var otherAdapter = IPAddress.Parse("172.29.2.1");
    var linkLocal = IPAddress.Parse("169.254.10.2");
    Check(LanSync.SelectHostAddress([(otherAdapter, false, false), (wifi, true, true)],
        otherAdapter.ToString()).Equals(wifi), "home network preferred to a stale virtual adapter");
    Check(LanSync.SelectHostAddress([(linkLocal, false, true), (wifi, false, true)],
        linkLocal.ToString()).Equals(wifi), "self-assigned endpoint replaced once a LAN address exists");
    Check(LanSync.SelectHostAddress([(otherAdapter, true, false), (wifi, true, true)],
        otherAdapter.ToString()).Equals(otherAdapter), "saved endpoint kept on equally usable networks");

    var host = Open("host");
    var client = Open("client");
    await host.ResumeAsync();
    Check(host.Mode == "off" && host.Code == "" && !Directory.Exists(root), "no listener or settings by default");
    Check(LanSync.HostAllowed(true, true) && !LanSync.HostAllowed(true, false) &&
          LanSync.HostAllowed(false, true) && LanSync.HostAllowed(false, false),
          "phones can host F1 only, desktop supports both modes");
    Check(LanSync.RequireWifi(wifi).Equals(wifi) &&
          LanSync.MatchesWifi("en4", "en4", OperationalStatus.Up) &&
          LanSync.MatchesWifi("en4", "en4", OperationalStatus.Unknown) &&
          !LanSync.MatchesWifi("en4", "en4", OperationalStatus.Down) &&
          !LanSync.MatchesWifi("en4", "en0", OperationalStatus.Up) &&
          !LanSync.MatchesWifi("en4", "pdp_ip0", OperationalStatus.Up) &&
          !LanSync.MatchesWifi("en4", "utun3", OperationalStatus.Up) &&
          !LanSync.MatchesWifi(null, "en4", OperationalStatus.Up),
          "Wi-Fi interface selection excludes cellular, VPN, stale and missing interfaces");
    foreach (var ip in new IPAddress?[] { null, IPAddress.Any, IPAddress.Loopback, IPAddress.IPv6Loopback,
                                          IPAddress.Broadcast, IPAddress.Parse("203.0.113.8") })
    {
        try { LanSync.RequireWifi(ip); }
        catch (IOException) { continue; }
        throw new Exception("Invalid mobile Wi-Fi endpoint accepted");
    }
    Check(true, "no mobile host fallback to wildcard, loopback, public or unavailable routes");
    await FamilyChecks();
    await Reject(() => client.ConnectAsync("wrong"), "malformed code rejected");
    await Reject(() => client.ConnectAsync("192.168.0.1:1234 " + new string('A', 28)), "test runner restricts peers to loopback");
    await host.StartHostAsync();
    var code = host.Code;
    Check(host.Mode == "host" && code.StartsWith("127.0.0.1:"), "loopback-only listener");
    var wrong = code[..^1] + (code[^1] == 'A' ? 'B' : 'A');
    await Reject(() => client.ConnectAsync(wrong), "wrong pairing secret refused");
    Check(host.Mode == "host" && client.Mode == "off" && !Directory.Exists(Path.Combine(root, "client")) &&
          received["client"].IsEmpty && received["host"].IsEmpty, "no data or settings before authentication");
    await client.ConnectAsync(code.Replace("-", " ").ToLowerInvariant());
    await Eventually(() => received["client"].Contains(outgoing["host"]) && received["host"].Contains(outgoing["client"]),
                     "mutually authenticated, encrypted exchange");
    for (int i = 0; i < 10; ++i) { host.Wake(); client.Wake(); }
    await Task.Delay(1600);
    Check(received["client"].Count == 1 && received["host"].Count == 1, "idle heartbeats suppress redundant snapshots");
    Check(host.Code == code && host.Status.EndsWith(" 1") && client.Mode == "client",
          "repeated foreground events keep a healthy pair and a single listener");
    outgoing["host"] = "{\"name\":\"Расходы 👋\"}";
    outgoing["client"] = "{\"note\":\"" + new string('Я', 128 * 1024) + "\"}";
    await Eventually(() => received["client"].Contains(outgoing["host"]) && received["host"].Contains(outgoing["client"]),
                     "automatic updates, long UTF-8 frames");
    var other = Open("tablet");
    await other.ConnectAsync(code);
    await Eventually(() => received["tablet"].Contains(outgoing["host"]) && received["host"].Contains(outgoing["tablet"]),
                     "multiple peers");
    other.Stop();
    Check(!File.Exists(Path.Combine(root, "tablet", "lan.json")), "Stop forgets pairing");
    var clientFile = Path.Combine(root, "client", "lan.json");
    var good = JsonSerializer.Deserialize(File.ReadAllBytes(clientFile), LanJson.Default.LanSettings)!;
    Check(good.Pin?.Length == 32 && good.Certificate == null, "client stores full certificate fingerprint only");
    client.Dispose();
    File.WriteAllBytes(clientFile, JsonSerializer.SerializeToUtf8Bytes(good with { Pin = new byte[32] }, LanJson.Default.LanSettings));
    var tampered = Open("client");
    int count = received["client"].Count;
    await tampered.ResumeAsync();
    await Eventually(() => tampered.Status.Contains("Повторная"), "mismatched certificate refused");
    Check(received["client"].Count == count, "no data after pin mismatch");
    tampered.Dispose();
    File.WriteAllBytes(clientFile, JsonSerializer.SerializeToUtf8Bytes(good, LanJson.Default.LanSettings));
    client = Open("client");
    await client.ResumeAsync();
    await Eventually(() => received["client"].Count > count, "client resumes with saved credentials");
    host.Dispose();
    await Eventually(() => client.Status.Contains("Повторная"), "detects host going offline");
    host = Open("host");
    outgoing["host"] = "{\"restarted\":true}";
    await host.ResumeAsync();
    await Eventually(() => host.Code == code && received["client"].Contains(outgoing["host"]),
                     "host endpoint and certificate survive restart, automatic reconnection", 16);
    client.Stop();
    host.Stop();
    await host.ResumeAsync();
    Check(host.Mode == "off" && host.Code == "" && client.Mode == "off", "stopped sessions stay off");
    using var check = new TcpClient();
    bool closed = false;
    try { await check.ConnectAsync(IPEndPoint.Parse(code.Split(' ')[0])); }
    catch (SocketException) { closed = true; }
    Check(closed, "listener closed on Stop");

    // Neither side should mistake successful TLS for a successful initial merge.
    var badHost = Open("rejecting-host", apply: _ => throw new InvalidDataException("local details"));
    var cleanClient = Open("new-client");
    await badHost.StartHostAsync();
    await Reject(() => cleanClient.ConnectAsync(badHost.Code), "phone detects host-side merge failure");
    Check(cleanClient.Status.Contains("записи") && !cleanClient.Status.Contains("local details") &&
          !Directory.Exists(Path.Combine(root, "new-client")) && !badHost.Status.Contains("Подключено"),
          "failed initial upload never becomes a working pair and leaks no error details");
    badHost.Stop();
    var cleanHost = Open("new-host");
    var badClient = Open("rejecting-client", apply: _ => Task.FromException(new IOException("disk full")));
    await cleanHost.StartHostAsync();
    await Reject(() => badClient.ConnectAsync(cleanHost.Code), "phone detects local save failure");
    Check(badClient.Status.Contains("записи") && badClient.Mode == "off" &&
          !Directory.Exists(Path.Combine(root, "rejecting-client")), "failed download not reported or persisted as paired");
    cleanHost.Stop();

    // If an old port is taken after a reboot, recover instead of retrying it forever.
    var busy = Open("busy");
    await busy.StartHostAsync();
    var old = busy.Code;
    var busyFile = Path.Combine(root, "busy", "lan.json");
    var original = JsonSerializer.Deserialize(File.ReadAllBytes(busyFile), LanJson.Default.LanSettings)!;
    busy.Dispose();
    using (var occupied = new TcpListener(IPEndPoint.Parse(old.Split(' ')[0])))
    {
        occupied.Start();
        busy = Open("busy");
        await busy.ResumeAsync();
        await Eventually(() => busy.Code != "" && busy.Code != old, "occupied port replaced on resume");
        var rebound = JsonSerializer.Deserialize(File.ReadAllBytes(busyFile), LanJson.Default.LanSettings)!;
        Check(rebound.Secret == original.Secret && rebound.Certificate!.SequenceEqual(original.Certificate!) &&
              rebound.Port != original.Port, "new endpoint keeps pairing identity");
        await cleanClient.ConnectAsync(busy.Code);
        Check(received["new-client"].Contains(outgoing["busy"]), "updated code can be used after endpoint change");
        cleanClient.Stop();
        busy.Stop();
    }

    IPAddress? link = IPAddress.Loopback;
    var roaming = Open("roaming", () => Volatile.Read(ref link));
    var mobile = Open("mobile");
    await roaming.StartHostAsync();
    var homeCode = roaming.Code;
    await mobile.ConnectAsync(homeCode);
    Volatile.Write(ref link, null);
    roaming.Wake();
    await Eventually(() => roaming.Status.Contains("Повторная") && roaming.Code == "" &&
        mobile.Status.Contains("Повторная"), "sleep or lost interface closes stale listener and hides obsolete code");
    Volatile.Write(ref link, IPAddress.Loopback);
    await Task.Delay(1050);
    roaming.Wake();
    await Eventually(() => roaming.Code == homeCode, "host resumes at the same endpoint after network returns");
    outgoing["mobile"] = "{\"offline\":true}";
    mobile.Wake();
    await Eventually(() => received["roaming"].Contains(outgoing["mobile"]),
                     "phone foreground resumes outstanding offline changes");
    // No interface discovery or LAN sockets in this test, only IPv4 loopback aliases.
    var alias = IPAddress.Parse("127.0.0.2");
    bool canBind = false;
    try { using var probe = new TcpListener(alias, 0); probe.Start(); canBind = true; }
    catch (SocketException) { }
    if (canBind)
    {
        await Task.Delay(1050);
        Volatile.Write(ref link, alias);
        roaming.Wake();
        await Eventually(() => roaming.Code.StartsWith("127.0.0.2:"), "live host refreshes code after IP change");
        mobile.Stop();
        await mobile.ConnectAsync(roaming.Code);
        await Eventually(() => roaming.Status.EndsWith(" 1"), "new IP accepts new pairing without duplicate session");
    }
    mobile.Stop();
    roaming.Stop();

    // Simulate a suspended phone with an open but unresponsive stream. The next
    // full conversation must finish without waiting for the old 35 s deadline.
    var stalled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    int conversations = 0;
    var sleepingHost = Open("slow-host", apply: _ =>
        Interlocked.Increment(ref conversations) == 2 ? stalled.Task : Task.CompletedTask);
    var sleepy = Open("sleeping-client");
    await sleepingHost.StartHostAsync();
    await sleepy.ConnectAsync(sleepingHost.Code);
    outgoing["sleeping-client"] = "{\"changed\":true}";
    await Eventually(() => Volatile.Read(ref conversations) == 2, "stalled conversation simulated");
    outgoing["slow-host"] = "{\"awake\":true}";
    await Task.Delay(5150);
    for (int i = 0; i < 10; ++i) sleepy.Wake();
    await Eventually(() => received["sleeping-client"].Contains(outgoing["slow-host"]),
                     "wake replaces a stale stream and downloads missed changes", 6);
    Check(Volatile.Read(ref conversations) == 3, "consecutive activation events triggered just one reconnect");
    stalled.TrySetResult();
    sleepy.Stop();
    sleepingHost.Stop();

    // Stop while the remote peer has accepted TCP but has not started TLS.
    using var silent = new TcpListener(IPAddress.Loopback, 0);
    silent.Start();
    var waiting = Open("waiting");
    var pending = waiting.ConnectAsync(silent.LocalEndpoint + " " + new string('A', 28));
    using var connection = await silent.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(4));
    waiting.Stop();
    try { await pending.WaitAsync(TimeSpan.FromSeconds(3)); }
    catch (OperationCanceledException) { }
    Check(pending.IsCanceled && waiting.Mode == "off" && !Directory.Exists(Path.Combine(root, "waiting")),
          "disconnect cancels in-progress pairing and leaves no state");
}
finally
{
    foreach (var session in sessions) session.Dispose();
    // All files in this unique, test-owned directory were created by this run.
    if (Directory.Exists(root)) Directory.Delete(root, true);
}
