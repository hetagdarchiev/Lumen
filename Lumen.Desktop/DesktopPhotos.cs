using System.Diagnostics;
using System.Text;
using Lumen;
using static Lumen.L10n;
#if WINDOWS
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
#endif

internal static class DesktopPhotos
{
    internal static async Task<string> Read(byte[] jpeg,string language)
    {
#if WINDOWS
        if(OperatingSystem.IsWindowsVersionAtLeast(10,0,19041))
        {
            try
            {
                var preferred=new Language(language=="zh"?"zh-Hans":language);
                var engine=OcrEngine.TryCreateFromLanguage(preferred)??OcrEngine.TryCreateFromUserProfileLanguages();
                if(engine!=null)
                {
                    using var memory=new InMemoryRandomAccessStream();
                    using(var writer=new DataWriter(memory))
                    {
                        writer.WriteBytes(jpeg);await writer.StoreAsync();writer.DetachStream();
                    }
                    memory.Seek(0);
                    var decoder=await BitmapDecoder.CreateAsync(memory);
                    using var pixels=await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore);
                    var result=await engine.RecognizeAsync(pixels);
                    return Receipt.Align(result.Lines.SelectMany(x=>x.Words).Select(w=>
                        new ReceiptWord(w.Text,w.BoundingRect.X,w.BoundingRect.Y+w.BoundingRect.Height/2,w.BoundingRect.Height)));
                }
            }
            catch(Exception){ /* Fall back to an installed local Tesseract. */ }
        }
#endif
        string[] paths=OperatingSystem.IsWindows()?
            [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Tesseract-OCR","tesseract.exe")]:
            ["/usr/bin/tesseract","/usr/local/bin/tesseract","/opt/homebrew/bin/tesseract","/opt/local/bin/tesseract"];
        var exe=paths.FirstOrDefault(path=>Path.IsPathFullyQualified(path)&&File.Exists(path));
        if(exe==null)throw Unavailable();
        var code=language switch{"ru"=>"rus","es"=>"spa","zh"=>"chi_sim","ja"=>"jpn",_=>"eng"};
        async Task<string?> Run(string lang)
        {
            var psi=new ProcessStartInfo(exe)
            {
                WorkingDirectory=Path.GetDirectoryName(exe)!,
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,
                ArgumentList={"stdin","stdout","-l",lang,"--psm","6"}
            };
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var process=Process.Start(psi)??throw Unavailable();
            using var cancel=timeout.Token.Register(()=>{try{process.Kill();}catch{}});
            var text=process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors=process.StandardError.ReadToEndAsync(timeout.Token);
            try{await process.StandardInput.BaseStream.WriteAsync(jpeg,timeout.Token);}
            catch(IOException){ }
            finally{process.StandardInput.Close();}
            await process.WaitForExitAsync(timeout.Token);
            await errors;
            var result=await text;
            return process.ExitCode==0?result:null;
        }
        var parsed=await Run(code);
        if(parsed==null&&code!="eng")parsed=await Run("eng");
        return parsed??throw Unavailable();
    }
    static InvalidDataException Unavailable()=>new(Tr("Установите Tesseract OCR с языком чека или введите текст вручную."));
}
