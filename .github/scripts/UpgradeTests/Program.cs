using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Lumen;

// Only run on disposable GitHub-hosted VMs, with a profile created by this test.
// Abort before opening any app or reading any journal on a populated machine.
if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
    Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted" ||
    !OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
    throw new InvalidOperationException("This test requires a clean GitHub-hosted runner");

string scratch = Directory.CreateTempSubdirectory("lumen-upgrade-").FullName;
if (OperatingSystem.IsLinux())
{
    string data = Directory.CreateDirectory(Path.Combine(scratch, "data")).FullName;
    Environment.SetEnvironmentVariable("XDG_DATA_HOME", data);
}
string parent = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
if (!Path.IsPathFullyQualified(parent)) throw new InvalidOperationException("No data directory");
string folder = Path.Combine(parent, "Lumen");
if (Path.Exists(folder)) throw new InvalidOperationException("Profile already exists");
string journal = Path.Combine(folder, "ledger.json");
string key = Path.Combine(folder, "vault.key");
string log = Path.Combine(folder, "startup.log");
string launcher = OperatingSystem.IsWindows() ? "Lumen.exe" : "Lumen/Lumen";

async Task Launch(string version, bool encrypted)
{
    var info = new ProcessStartInfo(Path.GetFullPath(Path.Combine(version, launcher)))
    {
        WorkingDirectory = Directory.CreateTempSubdirectory("lumen-cwd-").FullName,
        UseShellExecute = false,
        WindowStyle = ProcessWindowStyle.Hidden
    };
    using var app = Process.Start(info) ?? throw new Exception("Launch failed");
    try
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(50));
        while (true)
        {
            await Task.Delay(350, limit.Token);
            app.Refresh();
            if (app.HasExited || File.Exists(log)) throw new Exception("Startup failed");
            if (!File.Exists(journal) || (encrypted && !File.Exists(key))) continue;
            if (OperatingSystem.IsWindows() && app.MainWindowHandle == 0) continue;
            if (encrypted && !File.ReadAllBytes(journal).AsSpan().StartsWith("LUM2"u8)) continue;
            await Task.Delay(2500, limit.Token);
            if (app.HasExited || File.Exists(log)) throw new Exception("Application did not stay open");
            break;
        }
        if (Directory.Exists(Path.Combine(info.WorkingDirectory, "Lumen")))
            throw new Exception("Unexpected local profile");
        if (OperatingSystem.IsWindows() &&
            (!app.CloseMainWindow() || !app.WaitForExit(15000) || app.ExitCode != 0))
            throw new Exception("Could not close the app");
    }
    finally
    {
        if (!app.HasExited)
        {
            app.Kill();
            if (!app.WaitForExit(15000)) throw new Exception("Could not stop the test process");
        }
    }
}

await Launch("legacy", false);
if (File.Exists(key)) throw new Exception("Expected a 1.x profile");
var initial = JsonNode.Parse(File.ReadAllText(journal))!.AsObject();
if (initial["version"]!.GetValue<int>() != 1) throw new Exception("Expected a 1.x journal");
var ids = new Dictionary<string, string>();
string marker = "Lumen-" + Guid.NewGuid().ToString("N")[..8];
initial["settings"]!["name"] = marker;
foreach (string group in new[] { "tx", "subs", "tasks" })
{
    var entries = initial[group]!.AsArray();
    var extra = entries[0]!.DeepClone();
    string id = Guid.NewGuid().ToString("N");
    ids[group] = id;
    extra["id"] = id;
    extra["name"] = marker + "-" + group;
    if (group == "tasks") extra["done"] = true;
    else extra["amount"] = group == "subs" ? 789.01m : 45.67m;
    entries.Add(extra);
    initial["_lumen"]!["modified"]![id] = DateTime.UtcNow.Ticks;
}
File.WriteAllText(journal, initial.ToJsonString());
await Launch("legacy", false);
var original = File.ReadAllBytes(journal);
if (File.Exists(key) || !Encoding.UTF8.GetString(original).Contains(marker))
    throw new Exception("The old app did not preserve the synthetic fixture");
Console.WriteLine("OK 1.3.0 reopened its journal with three non-demo records");
byte[]? previousKey = null;
for (int n = 1; n <= 2; n++)
{
    await Launch("candidate", true);
    var ciphertext = File.ReadAllBytes(journal);
    if (!ciphertext.AsSpan().StartsWith("LUM2"u8) || ciphertext.AsSpan().IndexOf(Encoding.UTF8.GetBytes(marker)) >= 0)
        throw new Exception("Expected encrypted journal");
    var currentKey = File.ReadAllBytes(key);
    if (previousKey != null && !previousKey.SequenceEqual(currentKey))
        throw new Exception("The app did not reuse its key");
    previousKey = currentKey;
    // Inspect a copy only. Opening a vault on the original could itself perform a migration.
    string copy = Directory.CreateDirectory(Path.Combine(scratch, "check-" + n)).FullName;
    string copiedJournal = Path.Combine(copy, "ledger.json");
    File.Copy(journal, copiedJournal);
    File.Copy(key, Path.Combine(copy, "vault.key"));
    var vault = LocalVault.Open(copy, OperatingSystem.IsWindows() ? new UserKeys() : null);
    if (vault.DeviceBound != OperatingSystem.IsWindows() || !original.SequenceEqual(vault.Read(copiedJournal)))
        throw new Exception("The original journal was not preserved byte for byte");
    var migrated = new Ledger(copy, vault);
    var rows = migrated.Entries;
    if (rows.Count != 3 || migrated.Profile.Demo || migrated.Profile.Name != marker ||
        rows.Single(e => e.Id == ids["tx"]).Amount != 45.67m ||
        rows.Single(e => e.Id == ids["subs"]).Amount != 789.01m || !rows.Single(e => e.Id == ids["tasks"]).Done)
        throw new Exception("Unexpected values after import");
    Console.WriteLine($"OK {ReleaseCheck.Current} launch {n} preserved the original journal and shows only the three inserted records");
}

[SupportedOSPlatform("windows")]
sealed class UserKeys : IDeviceKeys
{
    public byte[] Protect(byte[] key) => throw new InvalidOperationException("Expected an existing key");
    public byte[] Unprotect(byte[] box) => ProtectedData.Unprotect(box, null, DataProtectionScope.CurrentUser);
}
