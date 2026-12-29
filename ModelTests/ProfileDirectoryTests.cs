using Lumen;

internal static class ProfileDirectoryTests
{
    internal static void Run(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        string temp = Path.Combine(root, "profile-" + Guid.NewGuid().ToString("N"));
        string data = Path.Combine(temp, "new user", "files");
        string first = Path.Combine(temp, "first");
        string second = Path.Combine(temp, "second");
        string original = Environment.CurrentDirectory;
        string? xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        bool linux = OperatingSystem.IsLinux();
        try
        {
            Directory.CreateDirectory(first);
            Directory.CreateDirectory(second);
            Environment.CurrentDirectory = first;
            reject(() => ProfileDirectory.Prepare(""), "empty storage root cannot write into the working directory");
            reject(() => ProfileDirectory.Prepare("../relative"), "relative storage root is refused");

            if (linux)
            {
                Environment.SetEnvironmentVariable("XDG_DATA_HOME", data);
                check(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) == "" &&
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                        Environment.SpecialFolderOption.DoNotVerify) == data,
                    "reproduced the empty data path on a fresh Linux profile");
            }
            string Open() => linux ? ProfileDirectory.Open() : ProfileDirectory.Prepare(data);
            string folder = Open();
            check(folder == Path.Combine(data, "Lumen") && Directory.Exists(folder) &&
                Directory.GetFileSystemEntries(first).Length == 0, "missing profile created at an absolute user data path");
            if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
                check(File.GetUnixFileMode(folder) == (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute),
                    "new Unix profile is private to the current user");

            var ledger = new Ledger(folder, LocalVault.Open(folder));
            ledger.ClearExamples();
            ledger.Save(new Entry { Name = "Private entry", Amount = 23.45m });
            var key = File.ReadAllBytes(Path.Combine(folder, "vault.key"));
            Environment.CurrentDirectory = second;
            string decoy = Path.Combine(second, "Lumen");
            Directory.CreateDirectory(decoy);
            string unrelated = Path.Combine(decoy, "ledger.json");
            File.WriteAllText(unrelated, "unrelated");
            string again = Open();
            var reopened = new Ledger(again, LocalVault.Open(again));
            check(again == folder && ledger.Snapshot() == reopened.Snapshot() &&
                key.SequenceEqual(File.ReadAllBytes(Path.Combine(again, "vault.key"))),
                "changing launch directories retains the same key and encrypted journal");
            check(File.ReadAllText(unrelated) == "unrelated" && Directory.GetFileSystemEntries(decoy).Length == 1,
                "no implicit import or overwrite of a journal in the working directory");

            string blocked = Path.Combine(temp, "file");
            File.WriteAllText(blocked, "occupied");
            bool failed = false;
            try { ProfileDirectory.Prepare(blocked); }
            catch (IOException) { failed = true; }
            check(failed && File.ReadAllText(blocked) == "occupied" && File.ReadAllText(unrelated) == "unrelated",
                "a blocked profile never falls back to local files");
        }
        finally
        {
            Environment.CurrentDirectory = original;
            if (linux) Environment.SetEnvironmentVariable("XDG_DATA_HOME", xdg);
            if (Path.GetDirectoryName(Path.GetFullPath(temp)) == root && Directory.Exists(temp))
                Directory.Delete(temp, true);
        }
    }
}
