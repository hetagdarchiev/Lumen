using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Lumen;

var root = Path.Combine(AppContext.BaseDirectory, "test-" + Guid.NewGuid().ToString("N"));
var received = new ConcurrentDictionary<string, ConcurrentQueue<string>>();
var outgoing = new ConcurrentDictionary<string, string>();
var sessions = new List<LanSync>();

LanSync Open(string id)
{
    outgoing.TryAdd(id, JsonSerializer.Serialize(new { id }));
    var queue = received.GetOrAdd(id, _ => new());
    var sync = new LanSync(Path.Combine(root, id), () => outgoing[id], json =>
    {
        queue.Enqueue(json);
        return Task.CompletedTask;
    }, loopbackOnly: true);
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

try
{
    var host = Open("host");
    var client = Open("client");
    await host.ResumeAsync();
    Check(host.Mode == "off" && host.Code == "" && !Directory.Exists(root), "no listener or settings by default");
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
    await Task.Delay(1600);
    Check(received["client"].Count == 1 && received["host"].Count == 1, "idle heartbeats suppress redundant snapshots");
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
}
finally
{
    foreach (var session in sessions) session.Dispose();
    // All files in this unique, test-owned directory were created by this run.
    if (Directory.Exists(root)) Directory.Delete(root, true);
}
