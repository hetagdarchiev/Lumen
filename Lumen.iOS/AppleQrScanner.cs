using System;
using System.IO;
using System.Threading.Tasks;
using AVFoundation;
using CoreFoundation;
using Foundation;
using UIKit;
using static Lumen.L10n;

namespace Lumen.iOS;

// AVFoundation delivers QR text directly. No photo is taken or saved.
sealed class AppleQrScanner : UIViewController
{
    readonly TaskCompletionSource<string?> result=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly DispatchQueue worker=new("app.lumen.personal.qr-camera");
    readonly AVCaptureSession session=new();
    readonly AVCaptureMetadataOutput output=new();
    readonly UIView target=new() { TranslatesAutoresizingMaskIntoConstraints=false,UserInteractionEnabled=false };
    readonly Reader reader;
    readonly LumenView? journal=NativeFeatures.Root?.View;
    AVCaptureDeviceInput? input;
    AVCaptureVideoPreviewLayer? preview;
    AVCaptureDeviceRotationCoordinator? rotation;
    IDisposable? angleObservation;
    NSObject? background,interrupted,failed;
    bool started,closing;

    AppleQrScanner()
    {
        ModalPresentationStyle=UIModalPresentationStyle.FullScreen;
        reader=new Reader(this);
    }

    internal static Task<string?> Scan()
    {
        var presenter=ApplePhotos.CameraPresenter();
        var scanner=new AppleQrScanner();
        presenter.PresentViewController(scanner,true,null);
        return scanner.result.Task;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        var view=View!;
        view.BackgroundColor=UIColor.FromRGB(10,18,31);
        var safe=view.SafeAreaLayoutGuide;
        var tint=UIColor.FromRGB(95,227,204);
        var panel=UIColor.FromRGBA(10,18,31,218);
        var guide=new UILabel {
            TranslatesAutoresizingMaskIntoConstraints=false, Lines=0,
            Text=Tr("Наведите камеру на QR-код Люмена"),
            Font=UIFont.BoldSystemFontOfSize(17)!,TextColor=UIColor.White,
            TextAlignment=UITextAlignment.Center,BackgroundColor=panel,ClipsToBounds=true
        };
        guide.Layer.CornerRadius=16;
        var cancel=new UIButton(UIButtonType.System) {
            TranslatesAutoresizingMaskIntoConstraints=false,BackgroundColor=tint
        };
        cancel.Layer.CornerRadius=16;
        cancel.SetTitle(Tr("Отмена"),UIControlState.Normal);
        cancel.SetTitleColor(UIColor.FromRGB(10,18,31),UIControlState.Normal);
        cancel.TouchUpInside+=(_,_)=>Finish();
        target.Layer.CornerRadius=22;
        target.Layer.BorderColor=tint.CGColor;
        target.Layer.BorderWidth=3;
        view.AddSubviews(guide,target,cancel);
        // Fit portrait and landscape without changing the source QR aspect ratio.
        var width=target.WidthAnchor.ConstraintEqualTo(320);
        width.Priority=750;
        NSLayoutConstraint.ActivateConstraints([
            guide.CenterXAnchor.ConstraintEqualTo(safe.CenterXAnchor),
            guide.TopAnchor.ConstraintEqualTo(safe.TopAnchor,14),
            guide.WidthAnchor.ConstraintEqualTo(safe.WidthAnchor,0.92f),
            guide.HeightAnchor.ConstraintGreaterThanOrEqualTo(66),
            cancel.BottomAnchor.ConstraintEqualTo(safe.BottomAnchor,-14),
            cancel.CenterXAnchor.ConstraintEqualTo(safe.CenterXAnchor),
            cancel.WidthAnchor.ConstraintEqualTo(156),cancel.HeightAnchor.ConstraintEqualTo(48),
            target.CenterXAnchor.ConstraintEqualTo(safe.CenterXAnchor),
            target.CenterYAnchor.ConstraintEqualTo(safe.CenterYAnchor),
            target.WidthAnchor.ConstraintLessThanOrEqualTo(safe.WidthAnchor,0.8f),
            target.HeightAnchor.ConstraintEqualTo(target.WidthAnchor),
            target.TopAnchor.ConstraintGreaterThanOrEqualTo(guide.BottomAnchor,12),
            target.BottomAnchor.ConstraintLessThanOrEqualTo(cancel.TopAnchor,-12),
            width
        ]);
        background=UIApplication.Notifications.ObserveDidEnterBackground((_,_)=>Finish());
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        if(started||!CanScan())return;
        started=true;
        journal!.PropertyChanged+=JournalChanged;
        var access=AVCaptureDevice.GetAuthorizationStatus(AVAuthorizationMediaType.Video);
        if(access==AVAuthorizationStatus.NotDetermined)
            AVCaptureDevice.RequestAccessForMediaType(AVAuthorizationMediaType.Video,
                granted=>DispatchQueue.MainQueue.DispatchAsync(()=>Authorized(granted)));
        else Authorized(access==AVAuthorizationStatus.Authorized);
    }

    // SecureRoot.Lock hides its journal immediately, even while the native
    // camera covers it. Stop there without polling or waiting for the next QR.
    bool Unlocked=>journal!=null&&NativeFeatures.Root is { Locked:false } root&&root.View==journal;

    void JournalChanged(object? sender,Avalonia.AvaloniaPropertyChangedEventArgs args)
    {
        if(args.Property==Avalonia.Visual.IsVisibleProperty&&!Unlocked)Finish();
    }

    bool CanScan()
    {
        if(closing)return false;
        if(Unlocked)return true;
        Finish();
        return false;
    }

    void Authorized(bool granted)
    {
        if(!CanScan())return;
        if(!granted)
        {
            Finish(error:new InvalidDataException(Tr("Нет доступа к камере. Разрешите его в настройках или выберите QR из файла.")));
            return;
        }
        failed=AVCaptureSession.Notifications.ObserveRuntimeError(session,(_,_)=>DispatchQueue.MainQueue.DispatchAsync(Unavailable));
        interrupted=AVCaptureSession.Notifications.ObserveWasInterrupted(session,(_,_)=>DispatchQueue.MainQueue.DispatchAsync(Unavailable));
        worker.DispatchAsync(Configure);
    }

    // Keep session configuration, blocking start/stop calls and teardown ordered
    // even when a user closes the view during camera startup.
    void Configure()
    {
        try
        {
            var camera=AVCaptureDevice.GetDefaultDevice(AVMediaTypes.Video)??throw new IOException();
            input=AVCaptureDeviceInput.FromDevice(camera,out _)??throw new IOException();
            if(!session.CanAddInput(input))throw new IOException();
            session.AddInput(input);
            if(!session.CanAddOutput(output))throw new IOException();
            session.AddOutput(output);
            if((output.AvailableMetadataObjectTypes&AVMetadataObjectType.QRCode)==0)throw new IOException();
            output.SetDelegate(reader,DispatchQueue.MainQueue);
            output.MetadataObjectTypes=AVMetadataObjectType.QRCode;
            DispatchQueue.MainQueue.DispatchAsync(ShowCamera);
        }
        catch(Exception){DispatchQueue.MainQueue.DispatchAsync(Unavailable);}
    }

    void ShowCamera()
    {
        if(!CanScan())return;
        try
        {
            preview=new AVCaptureVideoPreviewLayer(session){VideoGravity=AVLayerVideoGravity.ResizeAspectFill};
            View!.Layer.InsertSublayer(preview,0);
            if(OperatingSystem.IsIOSVersionAtLeast(17))
            {
                rotation=new AVCaptureDeviceRotationCoordinator(input!.Device,preview);
                angleObservation=rotation.AddObserver("videoRotationAngleForHorizonLevelPreview",
                    NSKeyValueObservingOptions.New,_=>DispatchQueue.MainQueue.DispatchAsync(LayoutPreview));
            }
            LayoutPreview();
            worker.DispatchAsync(()=>
            {
                try
                {
                    session.StartRunning();
                    if(!session.Running)DispatchQueue.MainQueue.DispatchAsync(Unavailable);
                }
                catch(Exception){DispatchQueue.MainQueue.DispatchAsync(Unavailable);}
            });
        }
        catch(Exception){Unavailable();}
    }

    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        LayoutPreview();
    }

    void LayoutPreview()
    {
        if(closing||preview==null)return;
        preview.Frame=View!.Bounds;
        if(preview.Connection is not {} connection)return;
        if(OperatingSystem.IsIOSVersionAtLeast(17))
        {
            if(rotation is not {} coordinator)return;
            var angle=coordinator.VideoRotationAngleForHorizonLevelPreview;
            if(connection.VideoRotationAngle!=angle&&connection.IsVideoRotationAngleSupported(angle))
                connection.VideoRotationAngle=angle;
        }
        else if(connection.SupportsVideoOrientation)
            connection.VideoOrientation=View.Window?.WindowScene?.InterfaceOrientation switch{
                UIInterfaceOrientation.LandscapeLeft=>AVCaptureVideoOrientation.LandscapeLeft,
                UIInterfaceOrientation.LandscapeRight=>AVCaptureVideoOrientation.LandscapeRight,
                UIInterfaceOrientation.PortraitUpsideDown=>AVCaptureVideoOrientation.PortraitUpsideDown,
                _=>AVCaptureVideoOrientation.Portrait
            };
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        Finish();
    }

    void Unavailable()=>Finish(error:new InvalidDataException(Tr("Камера недоступна. Выберите снимок из файла.")));

    // All completions (including metadata callbacks) run on the main queue.
    void Finish(string? code=null,Exception? error=null)
    {
        if(closing)return;
        closing=true;
        if(journal!=null)journal.PropertyChanged-=JournalChanged;
        background?.Dispose();
        interrupted?.Dispose();
        failed?.Dispose();
        angleObservation?.Dispose();
        rotation?.Dispose();
        preview?.RemoveFromSuperLayer();
        worker.DispatchAsync(()=>
        {
            try
            {
                if(session.Running)session.StopRunning();
                output.SetDelegate(null,null);
            }
            catch(Exception){ /* Dispose the entire session if iOS already interrupted it. */ }
            DispatchQueue.MainQueue.DispatchAsync(Close);
        });
        void Close()
        {
            preview?.Dispose();
            session.Dispose();
            output.Dispose();
            input?.Dispose();
            reader.Dispose();
            worker.Dispose();
            if(PresentingViewController!=null&&!IsBeingDismissed)DismissViewController(false,Complete);
            else Complete();
        }
        void Complete()
        {
            // A lock can also arrive during asynchronous camera shutdown.
            if(!Unlocked)result.TrySetResult(null);
            else if(error==null)result.TrySetResult(code);
            else result.TrySetException(error);
            Dispose();
        }
    }

    sealed class Reader(AppleQrScanner owner) : AVCaptureMetadataOutputObjectsDelegate
    {
        public override void DidOutputMetadataObjects(AVCaptureMetadataOutput captureOutput,
            AVMetadataObject[] metadataObjects,AVCaptureConnection connection)
        {
            if(!owner.CanScan()||owner.preview is not {} layer)return;
            foreach(var item in metadataObjects)
                if(item is AVMetadataMachineReadableCodeObject { StringValue:{Length:>0} code })
                {
                    // Ignore a neighbouring QR outside the user's viewfinder.
                    var bounds=layer.MapToLayerCoordinates(item.Bounds);
                    if(!owner.target.Frame.Contains(bounds.X+bounds.Width/2,bounds.Y+bounds.Height/2))continue;
                    owner.Finish(code);
                    return;
                }
        }
    }
}
