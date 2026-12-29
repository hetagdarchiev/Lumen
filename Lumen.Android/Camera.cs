using System;
using System.IO;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Provider;
using static Lumen.L10n;

namespace Lumen.Droid;

public sealed partial class MainActivity
{
    TaskCompletionSource<byte[]?>? capture;
    string? captureFile;
    Android.Net.Uri? captureUri;

    // Grant the system camera temporary access to one random, cache-only photo.
    // No camera or general media permission is required.
    Task<byte[]?> Capture()
    {
        if(capture!=null)return capture.Task;
        var ready=new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var directory=Path.Combine(CacheDir!.AbsolutePath,"scan");
            Directory.CreateDirectory(directory);
            foreach(string stale in Directory.EnumerateFiles(directory,"*.jpg"))File.Delete(stale);
            captureFile=Path.Combine(directory,Guid.NewGuid().ToString("N")+".jpg");
            captureUri=AndroidX.Core.Content.FileProvider.GetUriForFile(this,"app.lumen.personal.camera",new Java.IO.File(captureFile));
            var camera=new Intent(MediaStore.ActionImageCapture);
            camera.PutExtra(MediaStore.ExtraOutput,captureUri);
            camera.ClipData=ClipData.NewRawUri("Lumen",captureUri);
            camera.AddFlags(ActivityFlags.GrantWriteUriPermission|ActivityFlags.GrantReadUriPermission);
            capture=ready;
            StartActivityForResult(camera,860);
        }
        catch(Exception)
        {
            ClearCapture();
            ready.TrySetException(new InvalidDataException(Tr("Камера недоступна. Выберите снимок из файла.")));
        }
        return ready.Task;
    }

    void ClearCapture()
    {
        try
        {
            if(captureUri!=null)RevokeUriPermission(captureUri,ActivityFlags.GrantReadUriPermission|ActivityFlags.GrantWriteUriPermission);
            if(captureFile!=null)File.Delete(captureFile);
        }
        catch{ }
        capture=null;captureFile=null;captureUri=null;
    }

    protected override async void OnActivityResult(int requestCode,Result resultCode,Intent? data)
    {
        base.OnActivityResult(requestCode,resultCode,data);
        if(requestCode!=860||capture is not {} ready)return;
        try
        {
            if(resultCode!=Result.Ok||captureFile==null){ready.TrySetResult(null);return;}
            await using var stream=File.OpenRead(captureFile);
            ready.TrySetResult(await DevicePhotos.ReadAsync(stream));
        }
        catch(Exception ex){ready.TrySetException(ex);}
        finally{ClearCapture();}
    }
}
