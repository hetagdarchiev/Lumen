using Avalonia;
using System.Security.Cryptography;
using Lumen;
internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        try {
            using var writer=DesktopShell.Acquire();
            if(writer==null)return;
            NativeFeatures.Desktop=true;
            NativeFeatures.SetupDesktop=DesktopShell.Setup;
            if(OperatingSystem.IsWindows())NativeFeatures.DeviceKeys=new WindowsKeys();
            NativeFeatures.ReadReceipt=DesktopPhotos.Read;
            AppBuilder.Configure<App>().UsePlatformDetect().WithLumenFonts().StartWithClassicDesktopLifetime(args); }
        catch(Exception ex)
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Lumen");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir,"startup.log"),ex.ToString());
            throw;
        }
    }
}

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
sealed class WindowsKeys : IDeviceKeys
{
    public byte[] Protect(byte[] key)=>ProtectedData.Protect(key,null,DataProtectionScope.CurrentUser);
    public byte[] Unprotect(byte[] box)=>ProtectedData.Unprotect(box,null,DataProtectionScope.CurrentUser);
}
