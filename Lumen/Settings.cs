using static Lumen.L10n;
using Avalonia.Platform.Storage;
using System.Text;
namespace Lumen;

public sealed partial class LumenView
{
    readonly string alertConfig;
    bool alertsEnabled;
    string lastSchedule="";
    TextBlock? pairStatus;
    string pairCode="",pairMode="";
    List<Entry> PersonalSubs()=>subs.Where(s=>s.Active&&!s.Id.StartsWith("demo-")).ToList();
    async void ScheduleIfNeeded(){
        Alerts.Private=ledger.PrivateNotifications;
        if(!alertsEnabled||Alerts.Schedule==null)return;
        var entries=PersonalSubs();
        var key=Code+Alerts.Private+Iso(Today)+string.Join(";",entries.Select(e=>e.Id+e.Name+e.Date+e.Action+e.Lead));
        if(lastSchedule==key)return;
        lastSchedule=key;
        try{
            var scheduled=await Alerts.Schedule(entries,false);
            if(!scheduled.Success && lastSchedule==key && alertsEnabled){
                lastSchedule="";
                alertsEnabled=false;
                if(File.Exists(alertConfig))File.Delete(alertConfig);
                Alert(scheduled.Text,5200);
                if(page==6)Dispatcher.UIThread.Post(()=>{if(!closed)Refresh();});
            }
        }
        catch(Exception e){lastSchedule="";Alert(e.Message);}
    }
    bool changingAlerts;
    async void ChangeAlerts(){
        if(Alerts.Schedule==null||changingAlerts)return;
        changingAlerts=true;
        try{
            if(alertsEnabled){
                var result=await Alerts.Schedule([],false);
                if(!result.Success){Alert(result.Text,5200);return;}
                if(File.Exists(alertConfig))File.Delete(alertConfig);
                alertsEnabled=false;lastSchedule="";Alert(Tr("Уведомления отключены"));
            }else{
                var message=await Alerts.Schedule(PersonalSubs(),true);
                if(message.Success){
                    File.WriteAllText(alertConfig,"1");alertsEnabled=true;
                }
                Alert(message.Text,4700);
            }
            Refresh();
        }catch(Exception e){Alert(e.Message);}
        finally{changingAlerts=false;}
    }
    Control SettingsPage(){
        Control ToggleSetting(string label,bool value,Action<Profile,bool> setter){
            var toggle=new ToggleSwitch{IsChecked=value,OffContent="",OnContent="",Width=54,MinWidth=0,VerticalAlignment=V.Center};
            toggle.IsCheckedChanged+=(_,_)=>{try{Change(p=>setter(p,toggle.IsChecked==true));}catch(Exception e){Alert(e.Message);}};
            return Across("*,Auto",T(label,14.5,ink,490,true),toggle);
        }
        var language=Select(Names,Array.IndexOf(Codes,Code));
        language.Name="AppLanguage";
        language.SelectionChanged+=(_,_)=>{
            int index=language.SelectedIndex;
            if(index<0||Code==Codes[index])return;
            try{
                L10n.Set(dataFolder,Codes[index]);
                NativeFeatures.LanguageChanged?.Invoke();
                FamilyBackground.Current?.LanguageChanged();
                if(TopLevel.GetTopLevel(this) is Window window)window.Title=Tr("Люмен");
                toast.IsVisible=false;lastAlert="";Refresh();
            }catch(Exception e){Alert(e.Message);}
        };
        var appearance=AppearanceOptions(language,ToggleSetting);
        var devices=Card(Col(9,Heading(Tr("Устройства")),MenuItem("Wifi",Tr("Синхронизация"),LocalStatus(sync.Status),Pairing),Rule(),
            MenuItem("Cloud",Tr("Через интернет"),cloud.Enabled?Tr(cloud.Status):Tr("Свой сервер · по желанию"),OnlinePanel),Rule(),
            FamilyPanel(),Rule(),MenuItem("UserRound",prefs.Name==""?Tr("Мой профиль"):prefs.Name,Tr("Имя и валюта · ")+prefs.Currency,ProfileEditor)));
        var list=Col(6,Heading(Tr("Данные")));
        if(ledger.Vault!=null){
            list.Children.Add(MenuItem("LockKeyhole",Tr("Безопасность"),Tr("Шифрование и блокировка"),Security));
            list.Children.Add(Rule());
        }
        list.Children.Add(MenuItem("Download",Tr("Сохранить копию"),Tr("Зашифрованная копия"),()=>Backup()));
        list.Children.Add(Rule());
        list.Children.Add(MenuItem("Upload",Tr("Загрузить копию"),Tr("Объединить с записями на устройстве"),ImportFile));
        list.Children.Add(T(Tr("Храните пароль от резервной копии отдельно от файла."),13,muted,450,true));
        list.Children.Add(Rule());
        list.Children.Add(MenuItem("Download",Tr("Приложение и обновления"),
            newer!=null?Fmt("Доступна версия {0}",newer):"Lumen "+ReleaseCheck.Current,VersionsPanel));
        var backups=Card(list);
        var alerts=Card(Col(8,Heading(Tr("Напоминания")),MenuItem("Bell",Tr("Ближайшие сроки"),Tr("Подписки, требующие внимания"),Reminders),Rule(),MenuItem("CalendarPlus",Tr("В системный календарь"),Tr("Сохранить файл .ics для уведомлений вне приложения"),Ics)));
        if(Alerts.Schedule!=null&&alerts.Child is StackPanel block){
            block.Children.Add(Rule());
            block.Children.Add(MenuItem(alertsEnabled?"BellOff":"BellRing",alertsEnabled?Tr("Отключить уведомления"):Tr("Включить уведомления"),Tr("О личных подписках на этом устройстве"),ChangeAlerts));
        }
        return mobile?Col(14,devices,appearance,alerts,backups):Across("*,18,*",Col(18,devices,appearance),Gap(),Col(18,alerts,backups));
    }
    void Pairing(){
        pairCode=sync.Code;pairMode=sync.Mode;
        var status=pairStatus=T(LocalStatus(sync.Status),15,accent,610,true);
        var body=Col(12,status);
        bool desktop=!OperatingSystem.IsAndroid()&&!OperatingSystem.IsIOS();
        if(sync.Mode=="off"&&desktop)
        {
            body.Children.Add(T(Tr("Создайте код для своего телефона в доверенной домашней сети. Если Windows запросит сетевой доступ, выберите только частные сети."),14,muted,450,true));
        }
        if(sync.Mode=="off"){
            var code=Input("",Tr("Адрес и код с компьютера"),155);code.Name="PairingCode";
            code.TextWrapping=TextWrapping.Wrap;code.AcceptsReturn=false;
            async void LinkDevices(bool host){
                string entered=(code.Text??"").Trim();
                if(!host&&(entered.StartsWith("F1 ",StringComparison.OrdinalIgnoreCase)||entered.StartsWith("F2 ",StringComparison.OrdinalIgnoreCase))){
                    Alert(Tr("Семейный код вводится в разделе «Подписки» → «Семья»."));return;
                }
                try{
                    status.Text=host?Tr("Готовим подключение…"):Tr("Подключаемся…");
                    if(host)await sync.StartHostAsync();else await sync.ConnectAsync((code.Text??"").Trim());
                    if(shade.IsVisible&&pairStatus==status)Pairing();
                    Refresh();if(!host)Alert(Tr("Устройства связаны"));
                }
                catch(Exception e){status.Text=Tr(e.Message);Alert(e.Message);}
            }
            if(desktop){
                body.Children.Add(Primary(Tr("Создать код на этом ПК"),()=>LinkDevices(true),"Monitor"));
                body.Children.Add(Rule());
            }
            body.Children.Add(ScanButtons(QrSource.Sync));
            body.Children.Add(T(Tr("Покажите QR-код на другом устройстве. Для связи с ПК откройте на нём «Синхронизация» → «Создать код на этом ПК»."),14,muted,450,true));
            body.Children.Add(Rule());
            body.Children.Add(Field(Tr("Подключиться к другому ПК"),code));
            body.Children.Add(Soft(Tr("Подключиться"),()=>LinkDevices(false)));
            body.Children.Add(T(Tr("Личная синхронизация передаёт все записи. Для доступа только к выбранным подпискам используйте раздел «Семья»."),14,accent,510,true));
            body.Children.Add(T(Tr("Записи объединятся. При одновременной правке одной записи сохранится последняя версия. Перед подключением можно сохранить резервную копию."),13,muted,420,true));
        }else{
            if(sync.Mode=="host"&&sync.Code.Length>0){
                var text=Input(pairCode);text.IsReadOnly=true;text.TextWrapping=TextWrapping.Wrap;
                if(App.QrCode!=null){
                    using var bytes=new MemoryStream(App.QrCode(pairCode));
                    body.Children.Add(Center(new Image{Source=new Bitmap(bytes),Width=205,Height=205}));
                    body.Children.Add(T(Tr("На телефоне откройте «Ещё» → «Синхронизация» → «Сканировать QR». Сверьте адрес и подтвердите подключение."),14,muted,450,true));
                }
                body.Children.Add(Field(Tr("Код для второго устройства"),text));
                async void Copy(){
                    try{var clipboard=TopLevel.GetTopLevel(this)?.Clipboard;if(clipboard!=null){await clipboard.SetTextAsync(sync.Code);Alert(Tr("Код скопирован"));}}
                    catch{Alert(Tr("Выделите код и скопируйте вручную"));}
                }
                body.Children.Add(Soft(Tr("Скопировать код"),Copy));
                body.Children.Add(T(Tr("Код даёт доступ к вашим данным. Используйте его только на собственных устройствах."),13,muted,450,true));
            }
            body.Children.Add(Soft(Tr("Отключить и забыть связь"),()=>Ask(Tr("Отключить связь?"),Tr("Записи останутся на устройствах. Для нового сопряжения понадобится код."),Tr("Отключить"),sync.Stop)));
            body.Children.Add(Rule());
            body.Children.Add(ScanButtons(QrSource.Sync));
        }
        body.Children.Add(T(Tr("Откройте Люмен на обоих устройствах в одной домашней сети. После подключения изменения будут передаваться автоматически, пока приложения работают."),13,muted,450,true));
        Modal(Tr("Синхронизация"),body);
    }
    static FilePickerSaveOptions ExportOptions(string ext,DateTime day,bool android)
    {
        var (label,mime,uti)=ext switch {
            "ics"=>(Tr("Календарь"),"text/calendar","com.apple.ical.ics"),
            "txt"=>(Tr("Лицензии компонентов"),"text/plain","public.plain-text"),
            "json"=>(Tr("Резервная копия"),"application/json","public.json"),
            _=>(Tr("Резервная копия"),"application/octet-stream","public.data")
        };
        return new FilePickerSaveOptions{
            Title=Tr("Сохранить файл"),
            // Avalonia Android appends DefaultExtension even for a complete suggested name.
            DefaultExtension=android?null:ext,
            SuggestedFileName=ext=="txt"?"Lumen-Licenses.txt":"Lumen-"+Iso(day)+"."+ext,
            FileTypeChoices=[new FilePickerFileType(label){Patterns=["*."+ext],MimeTypes=[mime],AppleUniformTypeIdentifiers=[uti]}]};
    }
    async void SaveFile(string ext,string raw){
        try{
            var storage=TopLevel.GetTopLevel(this)?.StorageProvider;
            if(storage==null||!storage.CanSave){Alert(Tr("На этом устройстве выбор файла недоступен"));return;}
            var file=await storage.SaveFilePickerAsync(ExportOptions(ext,Today,OperatingSystem.IsAndroid()));
            if(file==null)return;
            await using(var stream=await file.OpenWriteAsync()){
                if(stream.CanSeek)stream.SetLength(0);
                await stream.WriteAsync(Encoding.UTF8.GetBytes(raw));
            }
            HideModal();Alert(ext=="ics"?Tr("Откройте файл в календаре и проверьте напоминания"):ext=="txt"?Tr("Файл сохранён"):Tr("Копия сохранена"));
        }catch(Exception e){Alert(Tr("Не удалось сохранить файл. ")+Tr(e.Message));}
    }
    async void ImportFile(){
        try{
            var storage=TopLevel.GetTopLevel(this)?.StorageProvider;
            if(storage==null)return;
            var files=await storage.OpenFilePickerAsync(new FilePickerOpenOptions{Title=Tr("Выберите копию Люмена"),AllowMultiple=false,FileTypeFilter=[FilePickerFileTypes.All]});
            if(files.Count!=1)return;
            await using var input=await files[0].OpenReadAsync();
            using var reader=new StreamReader(input,Encoding.UTF8,true);
            var buffer=new char[8192];var result=new StringBuilder();int n;
            while((n=await reader.ReadAsync(buffer))>0){if(result.Length+n>32000000)throw new InvalidDataException(Tr("Слишком большой файл."));result.Append(buffer,0,n);}
            var json=result.ToString();
            WhenOpen(()=>{if(json.StartsWith(LocalVault.BackupPrefix,StringComparison.Ordinal))Backup(json);
                else ConfirmImport(json);});
        }catch(Exception e){Alert(Tr("Не удалось прочитать файл. ")+Tr(e.Message));}
    }
    void Ics(){
        var active=PersonalSubs();
        if(active.Count==0){Alert(Tr("Добавьте активную подписку"));return;}
        var sb=new StringBuilder();
        void Line(string value){
            int bytes=0;
            foreach(var rune in value.EnumerateRunes()){
                if(bytes+rune.Utf8SequenceLength>75){sb.Append("\r\n ");bytes=1;}
                sb.Append(rune.ToString());bytes+=rune.Utf8SequenceLength;
            }
            sb.Append("\r\n");
        }
        Line("BEGIN:VCALENDAR");Line("VERSION:2.0");Line("PRODID:-//Lumen//Subscriptions//RU");Line("CALSCALE:GREGORIAN");
        foreach(var s in active){
            var d=s.Date.Replace("-","");
            string title=(ActionText(s)+" · "+EntryName(s)).Replace("\\","\\\\").Replace(",","\\,").Replace(";","\\;").Replace("\r","").Replace("\n"," ");
            Line("BEGIN:VEVENT");Line("UID:"+s.Id+"@lumen.local");Line("DTSTAMP:"+DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'",CultureInfo.InvariantCulture));
            Line("DTSTART:"+d+"T090000");Line("DTEND:"+d+"T091500");Line("SUMMARY:"+title);Line("BEGIN:VALARM");
            Line("ACTION:DISPLAY");Line("TRIGGER:"+(s.Lead==0?"PT0S":"-P"+s.Lead+"D"));Line("DESCRIPTION:"+title);Line("END:VALARM");Line("END:VEVENT");
        }
        Line("END:VCALENDAR");SaveFile("ics",sb.ToString());
    }
}
