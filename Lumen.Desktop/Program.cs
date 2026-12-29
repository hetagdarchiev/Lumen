using Avalonia;
using System.Security.Cryptography;
using Lumen;
internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        string? dir = null;
        try {
#if LUMEN_STORE
            // MSIX has its own lifecycle. Never share the portable app's vault,
            // writer lock, sync settings or update preferences.
            StoreEdition.LocalState=Windows.Storage.ApplicationData.Current.LocalFolder.Path;
#endif
            dir = ProfileDirectory.Open();
            using var writer=DesktopShell.Acquire(dir);
            if(writer==null)return;
            NativeFeatures.Desktop=true;
            NativeFeatures.SetupDesktop=DesktopShell.Setup;
            if(OperatingSystem.IsWindows())NativeFeatures.DeviceKeys=new WindowsKeys();
            NativeFeatures.ReadReceipt=DesktopPhotos.Read;
            AppBuilder.Configure<App>().UsePlatformDetect().WithLumenFonts().StartWithClassicDesktopLifetime(args); }
        catch(Exception ex)
        {
            if (dir != null)
            {
                try { File.WriteAllText(Path.Combine(dir,"startup.log"),ex.ToString()); }
                catch (Exception logError) when (logError is IOException or UnauthorizedAccessException) { }
            }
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
