using Avalonia;
using Lumen;
internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        try {
            App.QrCode=s=>QRCoder.PngByteQRCodeHelper.GetQRCode(s,QRCoder.QRCodeGenerator.ECCLevel.M,7);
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
