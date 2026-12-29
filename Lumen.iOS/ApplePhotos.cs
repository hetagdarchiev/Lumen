using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Foundation;
using UIKit;
using Vision;
using static Lumen.L10n;

namespace Lumen.iOS;

static class ApplePhotos
{
    internal static UIViewController CameraPresenter()
    {
        if(!UIImagePickerController.IsSourceTypeAvailable(UIImagePickerControllerSourceType.Camera))
            throw new InvalidDataException(Tr("Камера недоступна. Выберите снимок из файла."));
        UIViewController? presenter=null;
        foreach(var scene in UIApplication.SharedApplication.ConnectedScenes)
            if(scene is UIWindowScene windowScene&&scene.ActivationState==UISceneActivationState.ForegroundActive)
                presenter=windowScene.Windows.FirstOrDefault(w=>w.IsKeyWindow)?.RootViewController;
        while(presenter?.PresentedViewController!=null)presenter=presenter.PresentedViewController;
        return presenter??throw new InvalidDataException(Tr("Камера недоступна. Выберите снимок из файла."));
    }

    internal static Task<byte[]?> Capture()
    {
        var presenter=CameraPresenter();
        var result=new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var picker=new UIImagePickerController{SourceType=UIImagePickerControllerSourceType.Camera,AllowsEditing=false};
        picker.FinishedPickingMedia+=(_,e)=>
        {
            try
            {
                using var jpeg=e.OriginalImage?.AsJPEG(.94f);
                if(jpeg==null||jpeg.Length>DevicePhotos.Limit)throw new InvalidDataException(Tr("Слишком большой файл."));
                result.TrySetResult(jpeg.ToArray());
            }
            catch(Exception ex){result.TrySetException(ex);}
            finally{picker.DismissViewController(true,picker.Dispose);}
        };
        picker.Canceled+=(_,_)=>{result.TrySetResult(null);picker.DismissViewController(true,picker.Dispose);};
        presenter.PresentViewController(picker,true,null);
        return result.Task;
    }

    internal static Task<string> Read(byte[] jpeg,string language)=>Task.Run(()=>
    {
        using var data=NSData.FromArray(jpeg);
        using var handler=new VNImageRequestHandler(data,new VNImageOptions());
        using var request=new VNRecognizeTextRequest(null);
        request.RecognitionLevel=VNRequestTextRecognitionLevel.Accurate;
        request.UsesLanguageCorrection=true;
        var preferred=language switch{"ru"=>"ru-RU","es"=>"es-ES","ja"=>"ja-JP","zh"=>"zh-Hans",_=>"en-US"};
        if(OperatingSystem.IsIOSVersionAtLeast(16))request.RecognitionLanguages=preferred=="en-US"?["en-US"]:[preferred,"en-US"];
        if(!handler.Perform([request],out var error))throw new IOException(error?.LocalizedDescription);
        var rows=request.GetResults<VNRecognizedTextObservation>()??[];
        return Receipt.Align(rows.Select(r=>new ReceiptWord(r.TopCandidates(1).FirstOrDefault()?.String??"",
            r.BoundingBox.X,1-r.BoundingBox.Y-r.BoundingBox.Height/2,r.BoundingBox.Height)));
    });
}
