using Avalonia.VisualTree;
using SkiaSharp;
using ZXing;
using static Lumen.L10n;

namespace Lumen;

public static partial class NativeFeatures
{
    public static Func<Task<byte[]?>>? Camera {get;set;}
    public static Func<byte[],string,Task<string>>? ReadReceipt {get;set;}

    // This method accepts the bounded, normalized image returned by DevicePhotos.
    public static string? ReadCode(byte[] jpeg)
    {
        using var bitmap=SKBitmap.Decode(jpeg);
        if(bitmap==null)return null;
        var reader=new BarcodeReaderGeneric
        {
            AutoRotate=true,
            Options=new ZXing.Common.DecodingOptions { TryHarder=true,PossibleFormats=[BarcodeFormat.QR_CODE] }
        };
        var pixels=bitmap.ColorType==SKColorType.Bgra8888?RGBLuminanceSource.BitmapFormat.BGRA32:
            RGBLuminanceSource.BitmapFormat.RGBA32;
        var result=reader.Decode(bitmap.Bytes,bitmap.Width,bitmap.Height,pixels);
        return result?.Text?.Trim();
    }
}

public sealed partial class LumenView
{
    ReceiptDraft? pendingDraft;
    bool scanning;
    Action? afterUnlock;

    internal void ResumeReview()
    {
        var next=afterUnlock;
        afterUnlock=null;
        if(!closed&&next!=null)next();
    }

    void WhenOpen(Action show)
    {
        if(closed)return;
        if(hostRoot?.Locked==true)afterUnlock=show;else show();
    }

    void StartReceipt()
    {
        var buttons=Col(11,T(Tr("Сфотографируйте чек целиком или выберите снимок. Люмен прочитает его на устройстве. Проверьте сумму перед сохранением."),14,muted,470,true));
        if(NativeFeatures.Camera!=null)buttons.Children.Add(Primary(Tr("Снять чек"),()=>Scan(true,null),"Camera"));
        buttons.Children.Add(Soft(Tr("Выбрать снимок"),()=>Scan(false,null)));
        buttons.Children.Add(Link(Tr("Ввести текст чека"),ReceiptText));
        Modal(Tr("Распознать чек"),buttons);
    }

    void ReceiptText()
    {
        var box=Input("","",16000);
        box.TextWrapping=TextWrapping.Wrap;box.AcceptsReturn=true;box.Height=180;
        Modal(Tr("Ввести текст чека"),Col(11,Field(Tr("Текст чека"),box),
            Primary(Tr("Проверить"),()=>Review(Receipt.FromQr(box.Text)??Receipt.ReadText(box.Text,Code)),"Receipt")));
    }

    Control ScanButtons(TextBox target)
    {
        var file=Soft(Tr("QR из файла"),()=>Scan(false,target));
        if(NativeFeatures.Camera==null)return file;
        var scan=Soft(Tr("Сканировать QR"),()=>Scan(true,target));
        return Bounds.Width<480?Col(8,scan,file):Equal(8,scan,file);
    }

    async void Scan(bool camera,TextBox? target)
    {
        if(scanning)return;
        scanning=true;
        try
        {
            var bytes=camera&&NativeFeatures.Camera!=null?
                await NativeFeatures.Camera():await PickPhoto(target==null?Tr("Выбрать снимок"):Tr("QR из файла"));
            if(bytes==null||closed)return;
            Alert(Tr("Читаем изображение…"),2400);
            var jpeg=await Task.Run(()=>DevicePhotos.Optimize(bytes,2200));
            var code=await Task.Run(()=>NativeFeatures.ReadCode(jpeg));
            if(target!=null)
            {
                WhenOpen(()=>FillCode(target,code));
                return;
            }
            var draft=Receipt.FromQr(code);
            if(draft==null)
            {
                if(NativeFeatures.ReadReceipt is not {} recognize)
                {WhenOpen(()=>Alert(Tr("Распознавание текста недоступно. Введите текст чека или снимите фискальный QR.")));return;}
                string language=Code;
                string result=await recognize(jpeg,language);
                draft=await Task.Run(()=>Receipt.ReadText(result,language));
            }
            WhenOpen(()=>Review(draft));
        }
        catch(OperationCanceledException){ }
        catch(Exception ex)
        {
            WhenOpen(()=>Alert(ex is InvalidDataException?Tr(ex.Message):Tr("Не удалось прочитать изображение."),4800));
        }
        finally{scanning=false;}
    }

    void FillCode(TextBox target,string? code)
    {
        if(string.IsNullOrEmpty(code)||code.Length>target.MaxLength||code.Any(char.IsControl))
        {Alert(Tr("QR-код не найден или не подходит."));return;}
        bool valid=target.Name switch
        {
            "FamilyCode"=>code.StartsWith("F1 ")||code.StartsWith("F2 "),
            "CloudCode"=>code.StartsWith("L2 "),
            _=>code.Contains(':')&&char.IsAsciiDigit(code[0])&&code.Contains(' ')
        };
        if(!valid){Alert(Tr("QR-код не найден или не подходит."));return;}
        if(!target.IsAttachedToVisualTree())
        {
            if(target.Name=="CloudCode")OnlinePanel();
            else if(target.Name=="FamilyCode"){Go(7);if(family.Active)Modal(Tr("Подключение"),JoinForm(true));}
            else Pairing();
            var name=target.Name;
            Dispatcher.UIThread.Post(()=>
            {
                if(this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t=>t.Name==name) is {} field)
                    field.Text=code;
            },DispatcherPriority.Loaded);
        }
        else target.Text=code;
        // Never follow a URL or establish a network connection on a scan alone.
        Alert(Tr("Код прочитан. Проверьте его и нажмите «Подключиться»."));
    }

    void Review(ReceiptDraft draft)
    {
        pendingDraft=draft;
        Edit("tx",null,draft.Date??Today);
    }
}
