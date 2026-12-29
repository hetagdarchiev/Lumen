using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using SkiaSharp;

namespace Lumen.Droid;

internal static class OfflineOcr
{
    const string Lib="libtesseract.so";
    [DllImport(Lib)] static extern IntPtr TessBaseAPICreate();
    [DllImport(Lib)] static extern int TessBaseAPIInit3(IntPtr api,[MarshalAs(UnmanagedType.LPUTF8Str)]string data,[MarshalAs(UnmanagedType.LPUTF8Str)]string lang);
    [DllImport(Lib)] static extern void TessBaseAPISetImage(IntPtr api,IntPtr data,int width,int height,int bytes,int stride);
    [DllImport(Lib)] static extern void TessBaseAPISetPageSegMode(IntPtr api,int mode);
    [DllImport(Lib)] static extern IntPtr TessBaseAPIGetUTF8Text(IntPtr api);
    [DllImport(Lib)] static extern void TessDeleteText(IntPtr text);
    [DllImport(Lib)] static extern void TessBaseAPIDelete(IntPtr api);

    internal static Task<string> Read(byte[] jpeg,string language)=>Task.Run(()=>
    {
        var code=language switch{"ru"=>"rus","es"=>"spa","zh"=>"chi_sim","ja"=>"jpn",_=>"eng"};
        var context=global::Android.App.Application.Context;
        string folder=Path.Combine(context.CacheDir!.AbsolutePath,"ocr-4.1.0","tessdata");
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,code+".traineddata");
        if(!File.Exists(file))
        {
            using var asset=context.Assets!.Open("ocr/"+code+".traineddata");
            using var buffer=new MemoryStream();
            asset.CopyTo(buffer);
            LocalVault.WriteAtomic(file,buffer.ToArray());
        }
        using var bitmap=SKBitmap.Decode(jpeg);
        if(bitmap==null||bitmap.BytesPerPixel!=4)throw new IOException();
        var api=TessBaseAPICreate();
        if(api==IntPtr.Zero)throw new IOException();
        try
        {
            if(TessBaseAPIInit3(api,folder,code)!=0)throw new IOException();
            TessBaseAPISetPageSegMode(api,6);
            TessBaseAPISetImage(api,bitmap.GetPixels(),bitmap.Width,bitmap.Height,4,bitmap.RowBytes);
            var text=TessBaseAPIGetUTF8Text(api);
            if(text==IntPtr.Zero)return "";
            try{return Marshal.PtrToStringUTF8(text)??"";}
            finally{TessDeleteText(text);}
        }
        finally{TessBaseAPIDelete(api);GC.KeepAlive(bitmap);}
    });
}
