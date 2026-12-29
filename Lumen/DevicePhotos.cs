using Avalonia.Platform.Storage;
using SkiaSharp;
using static Lumen.L10n;

namespace Lumen;

/// <summary>One bounded decode path for wallpapers, QR codes and receipts.
/// Drop metadata and apply camera orientation before saving any thumbnail.</summary>
public static class DevicePhotos
{
    public const int Limit=16*1024*1024;
    public static async Task<byte[]> ReadAsync(Stream stream)
    {
        if(stream.CanSeek && stream.Length>Limit)throw new InvalidDataException(Tr("Слишком большой файл."));
        using var buffer=new MemoryStream();
        var chunk=new byte[32768];
        int n;
        while((n=await stream.ReadAsync(chunk).ConfigureAwait(false))!=0)
        {
            if(buffer.Length+n>Limit)throw new InvalidDataException(Tr("Слишком большой файл."));
            buffer.Write(chunk,0,n);
        }
        return buffer.ToArray();
    }

    public static byte[] Optimize(byte[] image,int longSide, bool wallpaper=false)
    {
        if(image.Length is 0 or >Limit||longSide is <128 or >3200)
            throw new InvalidDataException(Tr("Слишком большой файл."));
        using var data=SKData.CreateCopy(image);
        using var codec=SKCodec.Create(data)??throw new InvalidDataException(Tr("Не удалось прочитать изображение."));
        var info=codec.Info;
        if(info.Width<=0||info.Height<=0||Math.Max(info.Width,info.Height)>16384||
            (long)info.Width*info.Height>52_000_000)throw new InvalidDataException(Tr("Слишком большой файл."));
        double scale=Math.Min(1,(double)longSide/Math.Max(info.Width,info.Height));
        var size=codec.GetScaledDimensions((float)scale);
        if((long)size.Width*size.Height>24_000_000)throw new InvalidDataException(Tr("Слишком большой файл."));
        var format=new SKImageInfo(size.Width,size.Height,SKColorType.Rgba8888,SKAlphaType.Premul);
        using var input=new SKBitmap(format);
        if(codec.GetPixels(format,input.GetPixels())!=SKCodecResult.Success)
            throw new InvalidDataException(Tr("Не удалось прочитать изображение."));
        var origin=codec.EncodedOrigin;
        bool turn=origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        int w=Math.Max(1,(int)Math.Round(info.Width*scale)),h=Math.Max(1,(int)Math.Round(info.Height*scale));
        using var output=new SKBitmap(turn?h:w,turn?w:h);
        using(var canvas=new SKCanvas(output))
        {
            canvas.Clear(SKColors.White);
            canvas.Translate(output.Width*0.5f,output.Height*0.5f);
            switch(origin)
            {
                case SKEncodedOrigin.TopRight:canvas.Scale(-1,1);break;
                case SKEncodedOrigin.BottomRight:canvas.RotateDegrees(180);break;
                case SKEncodedOrigin.BottomLeft:canvas.Scale(1,-1);break;
                case SKEncodedOrigin.LeftTop:canvas.RotateDegrees(90);canvas.Scale(1,-1);break;
                case SKEncodedOrigin.RightTop:canvas.RotateDegrees(90);break;
                case SKEncodedOrigin.RightBottom:canvas.RotateDegrees(90);canvas.Scale(-1,1);break;
                case SKEncodedOrigin.LeftBottom:canvas.RotateDegrees(-90);break;
            }
            using var paint=new SKPaint{FilterQuality=SKFilterQuality.Medium,IsAntialias=true};
            canvas.DrawBitmap(input,new SKRect(-w*.5f,-h*.5f,w*.5f,h*.5f),paint);
        }
        using var encoded=output.Encode(SKEncodedImageFormat.Jpeg,wallpaper?86:94);
        return encoded.ToArray();
    }
}

public sealed partial class LumenView
{
    async Task<byte[]?> PickPhoto(string title)
    {
        var storage=TopLevel.GetTopLevel(this)?.StorageProvider;
        if(storage==null||!storage.CanOpen)throw new InvalidDataException(Tr("На этом устройстве выбор файла недоступен"));
        var photos=await storage.OpenFilePickerAsync(new FilePickerOpenOptions {
            Title=title,AllowMultiple=false,FileTypeFilter=[new FilePickerFileType(Tr("Изображения"))
            { Patterns=["*.png","*.jpg","*.jpeg","*.webp"],MimeTypes=["image/jpeg","image/png","image/webp"],
                AppleUniformTypeIdentifiers=["public.jpeg","public.png","org.webmproject.webp"] }]});
        if(photos.Count!=1)return null;
        using var file=photos[0];
        await using var stream=await file.OpenReadAsync();
        return await DevicePhotos.ReadAsync(stream);
    }
}
