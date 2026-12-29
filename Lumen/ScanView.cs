using SkiaSharp;
using ZXing;
using static Lumen.L10n;

namespace Lumen;

public static partial class NativeFeatures
{
    public static Func<Task<byte[]?>>? Camera {get;set;}
    public static Func<Task<string?>>? ScanQr {get;set;}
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
        // A saved QR PNG may be Gray8 even though camera JPEGs decode to 32-bit pixels.
        using var converted=bitmap.ColorType is SKColorType.Bgra8888 or SKColorType.Rgba8888?
            null:bitmap.Copy(SKColorType.Rgba8888);
        var input=converted??bitmap;
        if(input.BytesPerPixel!=4||input.RowBytes!=input.Width*4)return null;
        var pixels=input.ColorType==SKColorType.Bgra8888?RGBLuminanceSource.BitmapFormat.BGRA32:
            RGBLuminanceSource.BitmapFormat.RGBA32;
        var result=reader.Decode(input.Bytes,input.Width,input.Height,pixels);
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

    enum QrSource { Sync, Family, Cloud }
    bool joiningQr;
    Control ScanButtons(QrSource source)
    {
        var file=Soft(Tr("QR из файла"),()=>Scan(false,source));
        file.Name="QrFile";
        if(NativeFeatures.ScanQr==null && NativeFeatures.Camera==null)return file;
        var scan=Primary(Tr("Сканировать QR"),()=>Scan(true,source),"QrCode");
        scan.Name="QrCamera";
        return Bounds.Width<480?Col(8,scan,file):Equal(8,scan,file);
    }

    async void Scan(bool camera,QrSource? source)
    {
        if(scanning||closed||hostRoot?.Locked==true||source!=null&&joiningQr)return;
        scanning=true;
        var dialog=shade.Child;
        int originalPage=page;
        try
        {
            if(source is {} origin && camera && NativeFeatures.ScanQr is {} live)
            {
                var value=await live();
                if(value!=null)Preview(origin,value);
                return;
            }
            var bytes=camera&&NativeFeatures.Camera!=null?
                await NativeFeatures.Camera():await PickPhoto(source==null?Tr("Выбрать снимок"):Tr("QR из файла"));
            if(bytes==null||closed)return;
            Alert(Tr("Читаем изображение…"),2400);
            var jpeg=await Task.Run(()=>DevicePhotos.Optimize(bytes,2200));
            var code=await Task.Run(()=>NativeFeatures.ReadCode(jpeg));
            if(source is {} from)
            {
                Preview(from,code);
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

        void Preview(QrSource from,string? code)
        {
            // The camera or file picker can outlive a view or PIN lock. Never
            // replace an editor opened in the meantime, or retain its text box.
            if(closed||page!=originalPage||shade.Child!=null&&shade.Child!=dialog)return;
            WhenOpen(()=>ReviewQr(from,code));
        }
    }

    void ReviewQr(QrSource source,string? value)
    {
        var invite=QrInvitation.Read(value);
        if(invite==null||source==QrSource.Cloud&&invite.Kind!=QrKind.Cloud||
           source==QrSource.Family&&!invite.Family)
        {
            Alert(Tr("QR-код не найден или не подходит."));
            return;
        }
        if(!CanJoin())return;
        toast.IsVisible=false;
        var heading=invite.Family?Tr("Семья"):Tr("Личная синхронизация");
        var network=invite.Online?Tr("Через интернет"):Tr("Домашний Wi-Fi");
        var description=invite.Family?
            Tr("Семья видит только выбранные подписки, общие покупки и семейный бюджет. Личные операции и задачи остаются у вас."):
            Tr("Все записи на ваших устройствах объединятся. Подключайтесь только по коду со своего устройства.");
        var status=T("",14,coral,510,true);
        status.IsVisible=false;
        Control? review=null;
        var body=Col(12,
            Across("32,*",Glyph(invite.Family?"Users":"Monitor",accent),T(heading,17,ink,610,true)),
            T(network,14,muted,510,true),
            T(invite.Destination,16,accent,610,true),
            T(description,14,ink,470,true),status);
        var connect=Primary(Tr("Подключиться"),Join,"Check");
        connect.Name="ConfirmQr";
        body.Children.Add(connect);
        body.Children.Add(Soft(Tr("Отмена"),HideModal));
        Modal(Tr("Синхронизация по QR"),body);
        review=shade.Child;

        bool CanJoin()
        {
            if(joiningQr)return false;
            if(invite.Family)
            {
                if(family.Busy||family.Host||family.Active&&(invite.Online||
                    !family.Members.Any(m=>!m.Link.ViaRelay&&!m.Link.Connected)))
                {Alert(Tr("На этом устройстве уже есть семья."));return false;}
            }
            else if(invite.Online?cloud.Enabled:sync.Mode!="off")
            {Alert(Tr("Сначала отключите текущую синхронизацию."));return false;}
            return true;
        }

        async void Join()
        {
            if(closed||hostRoot?.Locked==true||review==null||shade.Child!=review||!CanJoin())return;
            joiningQr=true;
            body.IsEnabled=false;
            status.IsVisible=true;status.Text=Tr("Подключаемся…");
            try
            {
                if(invite.Family)await family.JoinAsync(invite.Code);
                else if(invite.Online)await cloud.JoinAsync(invite.Code);
                else await sync.ConnectAsync(invite.Code);
                if(closed||shade.Child!=review||hostRoot?.Locked==true)return;
                HideModal();
                if(invite.Family)Go(7);
                else {Refresh();if(invite.Online)OnlinePanel();else Pairing();}
                Alert(invite.Family?Tr("Семья на связи"):Tr("Устройства связаны"));
            }
            catch(Exception e)
            {
                if(!closed&&shade.Child==review)
                    status.Text=invite.Family?FamilyStatus(e.Message):LocalStatus(e.Message);
            }
            finally{joiningQr=false;body.IsEnabled=true;}
        }
    }

    void Review(ReceiptDraft draft)
    {
        pendingDraft=draft;
        Edit("tx",null,draft.Date??Today);
    }
}
