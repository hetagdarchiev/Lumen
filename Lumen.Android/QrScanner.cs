using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Hardware.Camera2;
using Android.Hardware.Camera2.Params;
using ImageReader = Android.Media.ImageReader;
using Handler = Android.OS.Handler;
using Looper = Android.OS.Looper;
using Android.Views;
using Android.Widget;
using ZXing;
using static Lumen.L10n;
using CameraDevice = Android.Hardware.Camera2.CameraDevice;
using FrameParams = Android.Widget.FrameLayout.LayoutParams;
using RowParams = Android.Widget.LinearLayout.LayoutParams;

namespace Lumen.Droid;

// The dialog keeps the current activity and its pairing form alive. The activity
// dismisses it on pause, including when a different app takes over the camera.
sealed class QrScanner(MainActivity activity) : CameraDevice.StateCallback,
    TextureView.ISurfaceTextureListener, ImageReader.IOnImageAvailableListener
{
    readonly TaskCompletionSource<string?> result=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly BarcodeReaderGeneric decoder=new()
    {
        Options=new ZXing.Common.DecodingOptions { PossibleFormats=[BarcodeFormat.QR_CODE],TryHarder=true }
    };
    Dialog? dialog;
    TextureView? finder;
    CameraDevice? device;
    CameraCaptureSession? session;
    ImageReader? reader;
    Surface? preview;
    Handler? handler;
    LumenView? watched;
    int width,height,sensor,lastRotation=-1;
    long nextFrame;
    byte[]? luminance;
    bool decoding,closed;

    int Dp(int value)=>(int)Math.Round((activity.Resources!.DisplayMetrics!.Density)*value);

    internal Task<string?> ShowAsync()
    {
        try
        {
            // SecureRoot hides the journal when it locks, even if the camera
            // is still opening or no new image is arriving.
            watched=NativeFeatures.Root?.View;
            if(watched==null||!watched.IsVisible||NativeFeatures.Root?.Locked!=false)
            {
                Cancel();
                return result.Task;
            }
            watched.PropertyChanged+=JournalChanged;
            handler=new Handler(Looper.MainLooper!);
            dialog=new Dialog(activity,global::Android.Resource.Style.ThemeMaterialNoActionBar);
            dialog.SetCanceledOnTouchOutside(false);
            dialog.CancelEvent+=(_,_)=>Cancel();
            dialog.DismissEvent+=(_,_)=>Cancel();
            var accent=Color.Rgb(97,229,203);
            var layout=new LinearLayout(activity){Orientation=Orientation.Vertical};
            layout.SetBackgroundColor(Color.Rgb(10,17,28));
            layout.SetPadding(Dp(20),Dp(28),Dp(20),Dp(32));
            if(OperatingSystem.IsAndroidVersionAtLeast(30))
                layout.SetOnApplyWindowInsetsListener(new Insets(Dp(20)));
            var title=new TextView(activity)
            {
                Text=Tr("Наведите камеру на QR-код Люмена"),
                Gravity=GravityFlags.Center,TextSize=19
            };
            title.SetTextColor(Color.White);
            layout.AddView(title,new RowParams(-1,-2));

            // The preview and the decoder use the same centered square, even
            // when the device turns or the app is resized in split screen.
            var area=new FrameLayout(activity);
            var border=new GradientDrawable();
            border.SetCornerRadius(Dp(6));
            border.SetStroke(Dp(2),accent);
            var frame=new FrameLayout(activity){Background=border};
            frame.SetPadding(Dp(4),Dp(4),Dp(4),Dp(4));
            finder=new TextureView(activity){SurfaceTextureListener=this};
            frame.AddView(finder,new FrameParams(-1,-1));
            area.AddView(frame,new FrameParams(1,1,GravityFlags.Center));
            area.LayoutChange+=(_,_)=>{
                int size=Math.Max(1,Math.Min(area.Width,area.Height-Dp(24)));
                if(frame.LayoutParameters?.Width!=size)frame.LayoutParameters=new FrameParams(size,size,GravityFlags.Center);
                Transform();
            };
            layout.AddView(area,new RowParams(-1,0,1));

            var cancel=new Button(activity){Text=Tr("Отмена"),TextSize=16};
            cancel.SetAllCaps(false);
            cancel.SetTextColor(Color.Rgb(10,17,28));
            var pill=new GradientDrawable();
            pill.SetColor(accent);
            pill.SetCornerRadius(Dp(16));
            cancel.Background=pill;
            cancel.Click+=(_,_)=>Cancel();
            layout.AddView(cancel,new RowParams(-1,Dp(52)));
            dialog.SetContentView(layout);
            dialog.Window!.AddFlags(WindowManagerFlags.Secure|WindowManagerFlags.KeepScreenOn);
            dialog.Window.SetSoftInputMode(SoftInput.StateAlwaysHidden);
            dialog.Show();
            dialog.Window.SetLayout(-1,-1);
        }
        catch { Fail(); }
        return result.Task;
    }

    void JournalChanged(object? sender,global::Avalonia.AvaloniaPropertyChangedEventArgs args)
    {
        if(NativeFeatures.Root?.Locked!=false||watched?.IsVisible!=true)Cancel();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android30.0")]
    sealed class Insets(int gap) : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View? view,WindowInsets? insets)
        {
            var safe=insets!.GetInsets(WindowInsets.Type.SystemBars()|WindowInsets.Type.DisplayCutout());
            view!.SetPadding(safe.Left+gap,safe.Top+gap,safe.Right+gap,safe.Bottom+gap);
            return insets;
        }
    }

    public void OnSurfaceTextureAvailable(SurfaceTexture texture,int w,int h)
    {
        if(closed)return;
        try
        {
            var cameras=(CameraManager)activity.GetSystemService(Context.CameraService)!;
            var ids=cameras.GetCameraIdList();
            var id=ids.FirstOrDefault(name=>{
                using var camera=cameras.GetCameraCharacteristics(name);
                return (camera.Get(CameraCharacteristics.LensFacing!) as Java.Lang.Integer)?.IntValue()==(int)LensFacing.Back;
            })??ids.First();
            using var info=cameras.GetCameraCharacteristics(id);
            sensor=(info.Get(CameraCharacteristics.SensorOrientation!) as Java.Lang.Integer)?.IntValue()??90;
            using var map=(StreamConfigurationMap)info.Get(CameraCharacteristics.ScalerStreamConfigurationMap!)!;
            var outputs=map.GetOutputSizes(Java.Lang.Class.FromType(typeof(SurfaceTexture)))!;
            var size=map.GetOutputSizes((int)ImageFormatType.Yuv420888)!
                .Where(s=>s.Width<=1920&&s.Height<=1080&&outputs.Any(x=>x.Width==s.Width&&x.Height==s.Height))
                .OrderBy(s=>Math.Abs(s.Height-720)).ThenBy(s=>s.Width).First();
            width=size.Width;height=size.Height;
            texture.SetDefaultBufferSize(width,height);
            Transform();
            preview=new Surface(texture);
            reader=ImageReader.NewInstance(width,height,ImageFormatType.Yuv420888,2)!;
            reader.SetOnImageAvailableListener(this,handler);
            cameras.OpenCamera(id,this,handler);
        }
        catch { Fail(); }
    }

    void Transform()
    {
        if(closed||finder==null||width==0||finder.Width==0||finder.Height==0)return;
        int rotation=(int)(finder.Display?.Rotation??SurfaceOrientation.Rotation0);
        bool rotated=sensor%180!=0;
        float side=Math.Min(width,height);
        float x=(rotated?height:width)/side,y=(rotated?width:height)/side;
        using var matrix=new Matrix();
        matrix.SetScale(x,y,finder.Width/2f,finder.Height/2f);
        matrix.PostRotate(-90*rotation,finder.Width/2f,finder.Height/2f);
        lastRotation=rotation;
        finder.SetTransform(matrix);
    }

    public void OnSurfaceTextureSizeChanged(SurfaceTexture texture,int w,int h)=>Transform();
    public void OnSurfaceTextureUpdated(SurfaceTexture texture)
    {
        // A 180° turn leaves the surface dimensions unchanged.
        if(!closed&&finder?.Display is {} display&&(int)display.Rotation!=lastRotation)Transform();
    }
    public bool OnSurfaceTextureDestroyed(SurfaceTexture texture){Cancel();return true;}

    public override void OnOpened(CameraDevice camera)
    {
        if(closed){camera.Close();return;}
        device=camera;
        try
        {
            // The list overload is also available on Android 6 and 7.
#pragma warning disable CA1422
            camera.CreateCaptureSession([preview!,reader!.Surface!],new Session(this),handler);
#pragma warning restore CA1422
        }
        catch { Fail(); }
    }

    sealed class Session(QrScanner owner) : CameraCaptureSession.StateCallback
    {
        public override void OnConfigureFailed(CameraCaptureSession cameraSession)=>owner.Fail();
        public override void OnConfigured(CameraCaptureSession cameraSession)=>owner.Start(cameraSession);
    }

    void Start(CameraCaptureSession cameraSession)
    {
        if(closed){cameraSession.Close();return;}
        session=cameraSession;
        try
        {
            using var builder=device!.CreateCaptureRequest(CameraTemplate.Preview)!;
            builder.AddTarget(preview!);
            builder.AddTarget(reader!.Surface!);
            using var request=builder.Build();
            session.SetRepeatingRequest(request!,null,handler);
        }
        catch { Fail(); }
    }

    // Camera callbacks run on the main looper. Always drain the queue, but
    // copy at most five Y planes per second and decode only one at a time.
    public async void OnImageAvailable(ImageReader? source)
    {
        if(closed||source==null)return;
        if(NativeFeatures.Root?.Locked==true){Cancel();return;}
        try
        {
            int stride;
            using(var image=source.AcquireLatestImage())
            {
                if(image==null)return;
                try
                {
                    if(decoding||Environment.TickCount64<nextFrame)return;
                    using var plane=image.GetPlanes()![0];
                    using var buffer=plane.Buffer!;
                    stride=plane.RowStride;
                    if(plane.PixelStride!=1||stride<width||stride>8192)throw new InvalidDataException();
                    int bytes=stride*(height-1)+width;
                    if(buffer.Remaining()<bytes)return;
                    if(luminance==null||luminance.Length<stride*height)luminance=new byte[stride*height];
                    buffer.Get(luminance,0,bytes);
                }
                // Disposing the JNI wrapper alone does not return the buffer.
                finally { image.Close(); }
            }
            nextFrame=Environment.TickCount64+200;
            decoding=true;
            int side=Math.Min(width,height);
            var frame=new PlanarYUVLuminanceSource(luminance,stride,height,(width-side)/2,(height-side)/2,side,side,false);
            var code=await Task.Run(()=>decoder.Decode(frame)?.Text);
            decoding=false;
            if(NativeFeatures.Root?.Locked!=false)Cancel();
            else if(code!=null)Finish(code.Trim(),false);
        }
        catch { Fail(); }
    }

    public override void OnDisconnected(CameraDevice camera)=>DeviceFailed(camera);
    public override void OnError(CameraDevice camera,CameraError error)=>DeviceFailed(camera);

    void DeviceFailed(CameraDevice camera)
    {
        // Android can report disconnection before OnOpened has stored the device.
        if(!ReferenceEquals(device,camera))try { camera.Close(); } catch { }
        Fail();
    }

    internal void Cancel()=>Finish(null,false);
    void Fail()=>Finish(null,true);

    void Finish(string? code,bool failed)
    {
        if(closed)return;
        closed=true;
        if(watched!=null)watched.PropertyChanged-=JournalChanged;
        watched=null;
        if(finder!=null)try { finder.SurfaceTextureListener=null; } catch { }
        try { session?.Close(); } catch { }
        try { device?.Close(); } catch { }
        try { reader?.SetOnImageAvailableListener(null,null); } catch { }
        try { reader?.Close(); } catch { }
        try { preview?.Release(); } catch { }
        try { dialog?.Dismiss(); } catch { }
        luminance=null;
        finder=null;
        dialog=null;
        if(failed)result.TrySetException(new InvalidDataException(Tr("Камера недоступна. Выберите снимок из файла.")));
        else result.TrySetResult(code);
    }
}
