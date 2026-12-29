using Lumen;
using SkiaSharp;

if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
var native=new Thread(NativeTests.Run);
native.SetApartmentState(ApartmentState.STA);
native.Start();native.Join();
using var bitmap=new SKBitmap(960,1150);
using(var canvas=new SKCanvas(bitmap))
using(var paint=new SKPaint{Color=SKColors.Black,IsAntialias=true,TextSize=54,Typeface=SKTypeface.FromFamilyName("Arial")})
{
    canvas.Clear(SKColors.White);
    int y=125;
    foreach(var line in new[]{"ALPINE MARKET","09/22/2026","Apples     12.30","Bread        3.60","Milk           5.00","Coffee       6.00","TOTAL     26.90","Thank you"})
    {
        canvas.DrawText(line,145,y,paint);y+=115;
    }
}
using var source=bitmap.Encode(SKEncodedImageFormat.Jpeg,96);
var image=DevicePhotos.Optimize(source.ToArray(),2200);
if(Environment.GetEnvironmentVariable("LUMEN_PREVIEWS") is {} directory)File.WriteAllBytes(Path.Combine(directory,"receipt-test.jpg"),image);
string text=await DesktopPhotos.Read(image,"en");
var receipt=Receipt.ReadText(text,"en");
if(receipt.Amount!=26.90m||receipt.Date!=new DateTime(2026,9,22))
    throw new Exception("Unexpected local OCR result for the synthetic receipt: "+text);
Console.WriteLine("OK offline OCR image to total and date");
