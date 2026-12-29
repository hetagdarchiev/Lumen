using System;
using System.IO;
using System.Threading.Tasks;
using Android.App;
using Android.Content.PM;
using Android.Content;
using Android.Provider;
using static Lumen.L10n;

namespace Lumen.Droid;

public sealed partial class MainActivity
{
    TaskCompletionSource<byte[]?>? capture;
    string? captureFile;
    Android.Net.Uri? captureUri;
    const int CameraPermissionRequest=861;
    TaskCompletionSource<bool>? cameraPermission;
    QrScanner? qrScanner;

    // Both direct preview and ACTION_IMAGE_CAPTURE need this grant once the
    // camera permission is declared. Only ask following a user action.
    async Task RequireCamera(bool qr)
    {
        const string camera=global::Android.Manifest.Permission.Camera;
        if(CheckSelfPermission(camera)!=Permission.Granted)
        {
            var request=cameraPermission;
            if(request==null)
            {
                cameraPermission=request=new(TaskCreationOptions.RunContinuationsAsynchronously);
                try { RequestPermissions([camera],CameraPermissionRequest); }
                catch { cameraPermission=null; request.TrySetResult(false); }
            }
            if(!await request.Task)
                throw new InvalidDataException(qr
                    ? Tr("Нет доступа к камере. Разрешите его в настройках или выберите QR из файла.")
                    : Tr("Камера недоступна. Выберите снимок из файла."));
        }
        if(!started||IsDestroyed||IsFinishing||NativeFeatures.Root?.Locked==true)throw new OperationCanceledException();
    }

    async Task<string?> ScanQr()
    {
        await RequireCamera(qr:true);
        if(qrScanner!=null)return null;
        var scanner=qrScanner=new QrScanner(this);
        try { return await scanner.ShowAsync(); }
        finally { scanner.Cancel(); qrScanner=null; }
    }

    // Grant the system camera temporary access to one random, cache-only photo.
    async Task<byte[]?> Capture()
    {
        await RequireCamera(qr:false);
        if(capture!=null)return await capture.Task;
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
        return await ready.Task;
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
