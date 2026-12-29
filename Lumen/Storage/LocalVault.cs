using System.Security.Cryptography;
using System.Text;

namespace Lumen;

/// <summary>One non-exportable wrapping key in the device store when available.
/// No network, UI or shared key is involved in local file protection.</summary>
public interface IDeviceKeys
{
    byte[] Protect(byte[] key);
    byte[] Unprotect(byte[] box);
}

/// <summary>Records have independent nonces and path-bound associated data.
/// Key wrapping and data use different contexts. Disk failures never fall back to plaintext.</summary>
public sealed class LocalVault
{
    const string KeyFile = "vault.key";
    const string PinContext = "Lumen local key v2";
    const string BackupContext = "Lumen portable backup v2";
    public const string BackupPrefix = "LUMEN-BACKUP-2\n";
    const int KdfWork = 600_000;
    const int MaxFile = 24 * 1024 * 1024;
    const byte LocalMode=0, DeviceMode=1, PinMode=2;
    static ReadOnlySpan<byte> Magic => "LUM2"u8;
    static ReadOnlySpan<byte> KeyMagic => "LVK2"u8;
    static readonly UTF8Encoding Utf8 = new(false,true);
    readonly string folder;
    readonly byte[] key;
    readonly IDeviceKeys? device;
    readonly object gate = new();
    byte mode;
    public bool RequiresPin { get { lock(gate) return mode==PinMode; } }
    public bool DeviceBound { get { lock(gate) return mode==DeviceMode; } }

    LocalVault(string folder, byte[] key, byte mode, IDeviceKeys? device)
    {
        if (key.Length != 32) throw Invalid();
        this.folder = Path.GetFullPath(folder);
        this.key=key;
        this.mode=mode;
        this.device=device;
    }

    static InvalidDataException Invalid() => new("Не удалось открыть зашифрованные данные.");
    static CryptographicException Denied() => new("Неверный код или данные повреждены.");

    public static bool NeedsPin(string folder)
    {
        var path = Path.Combine(folder,KeyFile);
        return File.Exists(path) && Header(path)[5] == PinMode;
    }

    static byte[] Header(string path)
    {
        var header=ReadBounded(path,16384);
        if (header.Length<6+16 || !header.AsSpan(0,4).SequenceEqual(KeyMagic) ||
            header[4]>1 || header[5]>PinMode) throw Invalid();
        return header;
    }

    static byte[] ReadBounded(string path,int max)
    {
        using var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        if(s.Length>max)throw Invalid();
        byte[] bytes=new byte[s.Length];
        s.ReadExactly(bytes);
        return bytes;
    }

    public static LocalVault Open(string folder, IDeviceKeys? device=null, string? pin=null) =>
        OpenCore(folder,device,pin,null);

    public static LocalVault OpenBiometric(string folder, IDeviceKeys? device, byte[] unlockedKey) =>
        OpenCore(folder,device,null,unlockedKey);

    static LocalVault OpenCore(string folder,IDeviceKeys? device,string? pin,byte[]? unlockedKey)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder,KeyFile);
        if(!File.Exists(path))
        {
            if(pin!=null || unlockedKey!=null)throw Denied();
            string ledger=Path.Combine(folder,"ledger.json");
            if(File.Exists(ledger) && ReadBounded(ledger,MaxFile).AsSpan().StartsWith(Magic))throw Invalid();
            var vault=new LocalVault(folder,RandomNumberGenerator.GetBytes(32),device==null ? LocalMode : DeviceMode,device);
            byte[] initial=vault.MakeHeader(null);
            initial[4]=1;
            WriteAtomic(path,initial,false);
            vault.Migrate(initial);
            return vault;
        }
        var header=Header(path);
        byte mode=header[5];
        byte[] key=mode switch
        {
            DeviceMode => device?.Unprotect(header[6..]) ?? throw Invalid(),
            LocalMode when device==null => header[6..],
            PinMode when pin!=null => OpenWithPassword(header[6..],pin,PinContext),
            PinMode when unlockedKey is {Length:32} => unlockedKey.ToArray(),
            _ => throw Denied()
        };
        var result=new LocalVault(folder,key,mode,device);
        if(header[4]!=0)result.Migrate(header);
        if(unlockedKey!=null)
        {
            // Validate biometric key material before allowing any write or showing a view.
            string proof=Path.Combine(folder,"ledger.json");
            if (!File.Exists(proof)) throw Denied();
            CryptographicOperations.ZeroMemory(result.Read(proof));
        }
        return result;
    }

    // Crash-safe upgrade from 1.x. Only known internal files are converted and
    // the migration bit is cleared after the last same-directory atomic rename.
    void Migrate(byte[] header)
    {
        var paths=new List<string> {Path.Combine(folder,"ledger.json"),Path.Combine(folder,"lan.json")};
        var family=Path.Combine(folder,"family");
        if(Directory.Exists(family))
        {
            paths.Add(Path.Combine(family,"membership.json"));
            foreach(string group in Directory.EnumerateDirectories(family))
            {
                if(!Guid.TryParseExact(Path.GetFileName(group),"N",out _) ||
                   File.GetAttributes(group).HasFlag(FileAttributes.ReparsePoint))continue;
                paths.Add(Path.Combine(group,"family-shares.json"));
                foreach(string peer in Directory.EnumerateDirectories(group))
                {
                    if(File.GetAttributes(peer).HasFlag(FileAttributes.ReparsePoint))continue;
                    string id=Path.GetFileName(peer);
                    if(id=="host"||Guid.TryParseExact(id,"N",out _))
                        paths.Add(Path.Combine(peer,"family-lan.json"));
                }
            }
        }
        foreach(string file in paths)
        {
            if (!File.Exists(file)) continue;
            if (File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) throw Invalid();
            var bytes=ReadBounded(file,MaxFile);
            try
            {
                if(bytes.AsSpan().StartsWith(Magic)) CryptographicOperations.ZeroMemory(Unseal(bytes,key,Context(file)));
                else Write(file,bytes);
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        header[4]=0;
        WriteAtomic(Path.Combine(folder,KeyFile),header);
    }

    string Context(string path)
    {
        var relative=Path.GetRelativePath(folder,Path.GetFullPath(path)).Replace('\\','/');
        if (Path.IsPathRooted(relative)||relative.StartsWith("../",StringComparison.Ordinal)||relative=="..")
            throw Invalid();
        return "Lumen file v2\n"+relative;
    }

    public byte[] Read(string path) => Unseal(ReadBounded(path,MaxFile),key,Context(path));
    public void Write(string path,ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length>MaxFile-32)throw Invalid();
        WriteAtomic(path,Seal(bytes,key,Context(path)));
    }

    public static void WriteAtomic(string path,ReadOnlySpan<byte> data,bool overwrite=true)
    {
        string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        var options=new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,Share=FileShare.None};
        if(!OperatingSystem.IsWindows())options.UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite;
        bool pending=false;
        try
        {
            using(var output=new FileStream(temporary,options))
            {
                pending=true;
                output.Write(data);
                output.Flush(true);
            }
            // A Windows reader (e.g. the file indexer) may briefly disallow
            // replacement. Retry the rename only, never truncate the live file.
            RetrySharing(() => File.Move(temporary,path,overwrite));
            pending=false;
        }
        finally { if(pending)RetrySharing(() => File.Delete(temporary)); }
    }

    static void RetrySharing(Action action)
    {
        for(int delay=6;;delay*=2)
        {
            try { action();return; }
            catch(Exception e) when(OperatingSystem.IsWindows() && delay<=192 &&
                (e is UnauthorizedAccessException || e is IOException && (e.HResult&0xffff) is 32 or 33))
            {
                Thread.Sleep(delay);
            }
        }
    }

    byte[] MakeHeader(string? pin)
    {
        byte protection=pin!=null ? PinMode : device!=null ? DeviceMode : LocalMode;
        byte[] payload=pin!=null ? SealWithPassword(key,pin,PinContext) : device?.Protect(key) ?? key;
        return [..KeyMagic,0,protection,..payload];
    }

    public static bool ValidPin(string pin) => pin.Length is >=6 and <=128 &&
        !string.IsNullOrWhiteSpace(pin) && (pin.All(char.IsAsciiDigit) || pin.Length>=10);

    public void SetPin(string? previous,string? next)
    {
        lock(gate)
        {
            if(mode==PinMode && (previous==null || !CheckPin(previous)))throw Denied();
            if(next!=null&&!ValidPin(next))throw new InvalidDataException("Введите минимум 6 цифр или фразу от 10 символов.");
            var header=MakeHeader(next);
            WriteAtomic(Path.Combine(folder,KeyFile),header);
            mode=header[5];
        }
    }

    public bool CheckPin(string pin)
    {
        lock(gate)
        {
            if(mode!=PinMode||!ValidPin(pin))return false;
            var header=Header(Path.Combine(folder,KeyFile));
            if(header[5]!=PinMode)return false;
            try
            {
                var other=OpenWithPassword(header[6..],pin,PinContext);
                try { return Matches(other); }
                finally { CryptographicOperations.ZeroMemory(other); }
            }
            catch(CryptographicException){return false;}
        }
    }

    internal bool Matches(byte[] candidate) => CryptographicOperations.FixedTimeEquals(candidate,key);
    internal byte[] ForBiometrics(string pin)
    {
        if(!CheckPin(pin)) throw Denied();
        return key.ToArray();
    }

    public static string ProtectBackup(string json,string password)
    {
        if(password.Length is <10 or >256 || string.IsNullOrWhiteSpace(password))
            throw new InvalidDataException("Используйте пароль от 10 символов.");
        var plain=Utf8.GetBytes(json);
        try { return BackupPrefix+Convert.ToBase64String(SealWithPassword(plain,password,BackupContext)); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public static string OpenBackup(string backup,string password)
    {
        if (!backup.StartsWith(BackupPrefix,StringComparison.Ordinal) || backup.Length>32_000_000 ||
            password.Length is <10 or >256)throw Denied();
        try
        {
            byte[] data=OpenWithPassword(Convert.FromBase64String(backup[BackupPrefix.Length..]),password,BackupContext);
            try { return Utf8.GetString(data); }
            finally { CryptographicOperations.ZeroMemory(data); }
        }
        catch(FormatException){throw Denied();}
    }

    static byte[] Derive(string password, ReadOnlySpan<byte> salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password,salt,KdfWork,HashAlgorithmName.SHA256,32);

    static byte[] SealWithPassword(ReadOnlySpan<byte> bytes,string password,string scope)
    {
        var salt=RandomNumberGenerator.GetBytes(16);
        byte[] derived=Derive(password,salt);
        try { return [..salt,..Seal(bytes,derived,scope)]; }
        finally { CryptographicOperations.ZeroMemory(derived); }
    }

    static byte[] OpenWithPassword(byte[] payload,string password,string scope)
    {
        if(payload.Length<48||password.Length>256)throw Denied();
        var derived=Derive(password,payload.AsSpan(0,16));
        try { return Unseal(payload.AsSpan(16),derived,scope); }
        finally { CryptographicOperations.ZeroMemory(derived); }
    }

    internal static byte[] Seal(ReadOnlySpan<byte> data,byte[] key,string scope)
    {
        var bytes=new byte[data.Length+32];
        Magic.CopyTo(bytes);
        var nonce=bytes.AsSpan(4,12);
        RandomNumberGenerator.Fill(nonce);
        using var aes=new AesGcm(key,16);
        aes.Encrypt(nonce,data,bytes.AsSpan(32),bytes.AsSpan(16,16),Utf8.GetBytes(scope));
        return bytes;
    }

    internal static byte[] Unseal(ReadOnlySpan<byte> payload,byte[] key,string scope)
    {
        if(payload.Length<32 || !payload.StartsWith(Magic)) throw Denied();
        var plain=new byte[payload.Length-32];
        using var aes=new AesGcm(key,16);
        try
        {
            aes.Decrypt(payload.Slice(4,12),payload[32..],payload.Slice(16,16),plain,Utf8.GetBytes(scope));
            return plain;
        }
        catch(CryptographicException){throw Denied();}
    }
}
