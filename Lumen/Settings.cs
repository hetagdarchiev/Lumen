using Avalonia.Platform.Storage;
using System.Text;
namespace Lumen;

public sealed partial class LumenView
{
    readonly string alertConfig;
    bool alertsEnabled;
    string lastSchedule="";
    TextBlock? pairStatus;
    List<Entry> PersonalSubs()=>subs.Where(s=>s.Active&&!s.Id.StartsWith("demo-")).ToList();
    async void ScheduleIfNeeded(){
        if(!alertsEnabled||Alerts.Schedule==null)return;
        var entries=PersonalSubs();
        var key=Iso(Today)+string.Join(";",entries.Select(e=>e.Id+e.Name+e.Date+e.Action+e.Lead));
        if(lastSchedule==key)return;
        lastSchedule=key;
        try{await Alerts.Schedule(entries,false);}
        catch(Exception e){lastSchedule="";Alert(e.Message);}
    }
    async void ChangeAlerts(){
        if(Alerts.Schedule==null)return;
        try{
            if(alertsEnabled){
                await Alerts.Schedule([],false);
                if(File.Exists(alertConfig))File.Delete(alertConfig);
                alertsEnabled=false;lastSchedule="";Alert("Уведомления отключены");
            }else{
                var message=await Alerts.Schedule(PersonalSubs(),true);
                if(message.StartsWith("Напоминания включены")||message.StartsWith("Уведомления включены")){
                    File.WriteAllText(alertConfig,"1");alertsEnabled=true;
                }
                Alert(message,4700);
            }
            Refresh();
        }catch(Exception e){Alert(e.Message);}
    }
    Control SettingsPage(){
        Control ToggleSetting(string label,bool value,Action<Profile,bool> setter){
            var toggle=new ToggleSwitch{IsChecked=value,OffContent="",OnContent="",Width=54,MinWidth=0,VerticalAlignment=V.Center};
            toggle.IsCheckedChanged+=(_,_)=>{try{Change(p=>setter(p,toggle.IsChecked==true));}catch(Exception e){Alert(e.Message);}};
            return Across("*,Auto",T(label,14.5,ink,490,true),toggle);
        }
        var themes=Select(["Тёмная","Светлая"],dark?0:1);themes.Width=130;
        themes.SelectionChanged+=(_,_)=>{if(themes.SelectedIndex>=0)Change(p=>p.Theme=themes.SelectedIndex==1?"light":"dark");};
        var dots=Row(6);
        foreach(var x in new[]{("mint","#65E3C9"),("blue","#80C8FF"),("lilac","#BEA7FF"),("amber","#FFCC7D")}){
            var b=Tap(prefs.Accent==x.Item1?Center(Glyph("Check","#0D2A2A",18)):Gap(),()=>Change(p=>p.Accent=x.Item1),x.Item2,31,0,18);b.Width=31;dots.Children.Add(b);
        }
        var appearance=Card(Col(13,Heading("Оформление"),Across("*,Auto",T("Тема"),themes),Across("*,Auto",T("Акцент"),dots),Rule(),
          ToggleSetting("Обложка с сиянием",prefs.Wallpaper,(p,v)=>p.Wallpaper=v),
          ToggleSetting("Компактные списки",prefs.Compact,(p,v)=>p.Compact=v),ToggleSetting("Скрыть суммы",prefs.Privacy,(p,v)=>p.Privacy=v)));
        var devices=Card(Col(9,Heading("Устройства"),MenuItem("Wifi","Синхронизация",sync.Status,Pairing),Rule(),
            MenuItem("UserRound",prefs.Name==""?"Мой профиль":prefs.Name,"Имя и валюта · "+prefs.Currency,ProfileEditor)));
        var list=Col(6,Heading("Данные"));
        if(prefs.Demo){list.Children.Add(MenuItem("Sparkles","Убрать примеры","Сохранить свои записи",Clean));list.Children.Add(Rule());}
        list.Children.Add(MenuItem("Download","Сохранить копию","Выгрузить записи в JSON",()=>SaveFile("json",ledger.Export())));
        list.Children.Add(Rule());
        list.Children.Add(MenuItem("Upload","Загрузить копию","Объединить с записями на устройстве",ImportFile));
        list.Children.Add(T("Данные хранятся на устройстве. Резервная копия содержит суммы и заметки в открытом виде.",13,muted,450,true));
        var backups=Card(list);
        var alerts=Card(Col(8,Heading("Напоминания"),MenuItem("Bell","Ближайшие сроки","Подписки, требующие внимания",Reminders),Rule(),MenuItem("CalendarPlus","В системный календарь","Сохранить файл .ics для уведомлений вне приложения",Ics)));
        if(Alerts.Schedule!=null&&alerts.Child is StackPanel block){
            block.Children.Add(Rule());
            block.Children.Add(MenuItem(alertsEnabled?"BellOff":"BellRing",alertsEnabled?"Отключить уведомления":"Включить уведомления","О личных подписках на этом устройстве",ChangeAlerts));
        }
        return mobile?Col(14,devices,appearance,alerts,backups):Across("*,18,*",Col(18,devices,appearance),Gap(),Col(18,alerts,backups));
    }
    void Pairing(){
        var status=pairStatus=T(sync.Status,15,accent,610,true);
        var body=Col(14,status,T("Откройте Люмен на обоих устройствах в одной домашней сети. После подключения изменения будут передаваться автоматически, пока приложения работают.",14,muted,450,true));
        if(sync.Mode=="off"){
            var code=Input("","Адрес и код с компьютера",155);
            code.TextWrapping=TextWrapping.Wrap;code.AcceptsReturn=false;
            async void LinkDevices(bool host){
                try{
                    status.Text=host?"Готовим подключение…":"Подключаемся…";
                    if(host)await sync.StartHostAsync();else await sync.ConnectAsync((code.Text??"").Trim());
                    if(shade.IsVisible&&status.IsVisible)Pairing();
                    Refresh();if(!host)Alert("Устройства связаны");
                }
                catch(Exception e){status.Text=e.Message;Alert(e.Message);}
            }
            if(!OperatingSystem.IsAndroid()&&!OperatingSystem.IsIOS()){
                body.Children.Add(Primary("Создать код на этом ПК",()=>LinkDevices(true),"Monitor"));
                body.Children.Add(Rule());
            }
            body.Children.Add(Field("Подключиться к другому ПК",code));
            body.Children.Add(Soft("Подключиться",()=>LinkDevices(false)));
            body.Children.Add(T("Записи объединятся. При одновременной правке одной записи сохранится последняя версия. Перед подключением можно сохранить резервную копию.",13,muted,420,true));
        }else{
            if(sync.Mode=="host"&&sync.Code.Length>0){
                var text=Input(sync.Code);text.IsReadOnly=true;text.TextWrapping=TextWrapping.Wrap;
                if(App.QrCode!=null){
                    using var bytes=new MemoryStream(App.QrCode(sync.Code));
                    body.Children.Add(Center(new Image{Source=new Bitmap(bytes),Width=205,Height=205}));
                    body.Children.Add(T("Скопируйте текст из QR-кода камерой телефона или введите строку целиком.",13,muted,450,true));
                }
                body.Children.Add(Field("Код для второго устройства",text));
                async void Copy(){
                    try{var clipboard=TopLevel.GetTopLevel(this)?.Clipboard;if(clipboard!=null){await clipboard.SetTextAsync(sync.Code);Alert("Код скопирован");}}
                    catch{Alert("Выделите код и скопируйте вручную");}
                }
                body.Children.Add(Soft("Скопировать код",Copy));
                body.Children.Add(T("Код даёт доступ к вашим данным. Используйте его только на собственных устройствах.",13,muted,450,true));
            }
            body.Children.Add(Soft("Отключить и забыть связь",()=>Ask("Отключить связь?","Записи останутся на устройствах. Для нового сопряжения понадобится код.","Отключить",sync.Stop)));
        }
        Modal("Синхронизация",body);
    }
    async void SaveFile(string ext,string raw){
        try{
            var storage=TopLevel.GetTopLevel(this)?.StorageProvider;
            if(storage==null||!storage.CanSave){Alert("На этом устройстве выбор файла недоступен");return;}
            var file=await storage.SaveFilePickerAsync(new FilePickerSaveOptions{
                Title="Сохранить файл",DefaultExtension=ext,SuggestedFileName="Lumen-"+Iso(Today)+"."+ext,
                FileTypeChoices=[new FilePickerFileType(ext=="ics"?"Календарь":"Резервная копия"){Patterns=["*."+ext],MimeTypes=[ext=="ics"?"text/calendar":"application/json"],
                    AppleUniformTypeIdentifiers=[ext=="ics"?"com.apple.ical.ics":"public.json"]}]});
            if(file==null)return;
            await using(var stream=await file.OpenWriteAsync()){
                if(stream.CanSeek)stream.SetLength(0);
                await stream.WriteAsync(Encoding.UTF8.GetBytes(raw));
            }
            HideModal();Alert(ext=="ics"?"Откройте файл в календаре и проверьте напоминания":"Копия сохранена");
        }catch(Exception e){Alert("Не удалось сохранить файл. "+e.Message);}
    }
    async void ImportFile(){
        try{
            var storage=TopLevel.GetTopLevel(this)?.StorageProvider;
            if(storage==null)return;
            var files=await storage.OpenFilePickerAsync(new FilePickerOpenOptions{Title="Выберите копию Люмена",AllowMultiple=false,FileTypeFilter=[FilePickerFileTypes.All]});
            if(files.Count!=1)return;
            await using var input=await files[0].OpenReadAsync();
            using var reader=new StreamReader(input,Encoding.UTF8,true);
            var buffer=new char[8192];var result=new StringBuilder();int n;
            while((n=await reader.ReadAsync(buffer))>0){if(result.Length+n>16000000)throw new InvalidDataException("Слишком большой файл.");result.Append(buffer,0,n);}
            var json=result.ToString();
            Ask("Импортировать данные?","Записи из копии объединятся с вашими записями и будут доступны связанным устройствам.","Загрузить",()=>{ledger.Import(json);Alert("Данные загружены");});
        }catch(Exception e){Alert("Не удалось прочитать файл. "+e.Message);}
    }
    void Ics(){
        var active=subs.Where(s=>s.Active).ToList();
        if(active.Count==0){Alert("Добавьте активную подписку");return;}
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
            string title=(ActionText(s)+" · "+s.Name).Replace("\\","\\\\").Replace(",","\\,").Replace(";","\\;").Replace("\r","").Replace("\n"," ");
            Line("BEGIN:VEVENT");Line("UID:"+s.Id+"@lumen.local");Line("DTSTAMP:"+DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'",CultureInfo.InvariantCulture));
            Line("DTSTART:"+d+"T090000");Line("DTEND:"+d+"T091500");Line("SUMMARY:"+title);Line("BEGIN:VALARM");
            Line("ACTION:DISPLAY");Line("TRIGGER:"+(s.Lead==0?"PT0S":"-P"+s.Lead+"D"));Line("DESCRIPTION:"+title);Line("END:VALARM");Line("END:VEVENT");
        }
        Line("END:VCALENDAR");SaveFile("ics",sb.ToString());
    }
}
