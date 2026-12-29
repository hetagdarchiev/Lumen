using static Lumen.L10n;
namespace Lumen;

public sealed partial class LumenView
{
    readonly FamilyHub family;
    FamilyHub.Member? openInvitation;
    FamilyItem? editingShared;
    bool changingFamilyBackground;
    string displayedCode="";
    string FamilySummary() => !family.Active ? Tr("Открыть доступ к выбранным подпискам") :
        family.Host ? Fmt("На связи · {0}",family.Members.Count(x=>x.Link.Connected)) :
        family.Members.FirstOrDefault()?.Link.Connected==true ? Tr("Семья на связи") : Tr("Ожидание подключения к семье");

    // Both channels use LanSync. Only personal sync requires the host to be a computer.
    static string FamilyStatus(string message)
    {
        const string retry=" Повторная попытка…";
        bool again=message.EndsWith(retry,StringComparison.Ordinal);
        string status=again ? message[..^retry.Length] : message;
        var text=status switch
        {
            "Проверьте адрес и код с компьютера." => Tr("Проверьте адрес и код в приглашении организатора."),
            "Подключение к компьютеру…" => Tr("Подключение к организатору…"),
            "Подключено к компьютеру" => Tr("Семья на связи"),
            "Компьютер недоступен. Проверьте Wi-Fi и код." => Tr("Нет связи с организатором. Проверьте, что оба устройства в одной сети и у организатора запущен Люмен."),
            "Не удалось подтвердить сопряжение. Проверьте код." => Tr("Проверьте код или попросите организатора создать новое приглашение."),
            "Нет локальной сети." or "Проверьте подключение к домашней сети." or "Включите приём подключений на компьютере."
                => Tr("Проверьте подключение к сети и разрешите Люмену доступ к локальной сети."),
            _ => LocalStatus(status)
        };
        return again ? text+Tr(retry) : text;
    }

    void FamilyChanged() => Dispatcher.UIThread.Post(()=>{
        if(closed||FamilyBackground.Current?.Visible==false)return;
        FamilyNotices();
        if(openPayment is {} bill&&shade.IsVisible)
        {
            var state=family.Board==bill.Board?bill.Board.Home:null;
            var remote=bill.Board.Others.FirstOrDefault(x=>x.Owner==bill.Owner&&x.Value.Id==bill.Key);
            var entry=bill.Owner==bill.Board.Seat?ledger.Entries.FirstOrDefault(e=>e.Kind=="subs"&&bill.Board.PublicKey(e.Id)==bill.Key):remote?.Value;
            if(state==null||entry==null){HideModal();Alert(Tr("Подписка больше недоступна."));}
            else if(Quote(state,entry,bill.Owner,bill.Key,remote?.Currency??ledger.Profile.Currency)!=bill.Quote)
            {HideModal();Alert(Tr("Общие данные изменились. Проверьте их и повторите действие."));}
        }
        if(editingShared is {} open && shade.IsVisible){
            var latest=family.Board?.Others.FirstOrDefault(x=>x.Owner==open.Owner&&x.Value.Id==open.Value.Id);
            if(latest==null){HideModal();Alert(Tr("Подписка больше недоступна."));}
            else if(latest.Revision!=open.Revision){HideModal();Alert(Tr("Не удалось изменить подписку. Откройте её заново."));}
        }
        if(openInvitation is {} current && shade.IsVisible){
            if(!family.Members.Contains(current))HideModal();
            else if(displayedCode!=current.Link.Code+current.Link.Bound)Invitation(current);
        }
        Refresh();NotifyDue();
    });
    Control FamilyPanel() => MenuItem("Layers",Tr("Семья"),FamilySummary(),()=>Go(7));

    Control FamilyBackgroundCard(FamilyBoard board)
    {
        bool enabled=FamilyBackground.Enabled;
        bool pending=changingFamilyBackground||FamilyBackground.Pending;
        string state=pending?Tr("Меняем режим обмена…"):
            enabled?Tr("Фоновый обмен включён"):Tr("Фоновый обмен выключен");
        string hint=enabled
            ? Tr("Люмен можно свернуть. Остановить обмен можно здесь или в уведомлении Android.")
            : Tr("Включите, чтобы получать изменения семьи, когда Люмен свёрнут. Android покажет уведомление.");
        string action=enabled?Tr("Остановить"):Tr("Включить");
        async void ToggleBackground()
        {
            // A network refresh may replace this control while Android asks for permission.
            if(closed||board!=family.Board||changingFamilyBackground||FamilyBackground.Pending||
                !FamilyBackground.Supported||enabled!=FamilyBackground.Enabled)return;
            changingFamilyBackground=true;
            try{
                Refresh();
                await FamilyBackground.SetEnabledAsync(!enabled);
            }catch(Exception ex){
                if(!closed&&board==family.Board)Alert(Tr(ex.Message),5200);
            }finally{
                changingFamilyBackground=false;
                if(!closed&&page==7)Refresh();
            }
        }
        var toggle=Tap(Center(T(action,14,enabled?ink:contrast,600)),ToggleBackground,
            enabled?field:accent,44,13,13,action);
        toggle.Name="FamilyBackgroundToggle";
        toggle.IsEnabled=!pending;
        var title=T(state,15,enabled&&!pending?green:ink,620,true);
        title.Name="FamilyBackgroundStatus";
        return Card(Col(9,Across("*,10,Auto",title,Gap(),toggle),T(hint,13,muted,450,true)),mobile?15:19);
    }

    Control FamilyPage()
    {
        var main=Col(14);
        var backButton=Link("‹ "+Tr("Подписки"),()=>Go(2));
        backButton.HorizontalAlignment=H.Left;
        if(StoreEdition.Enabled)
        {
            var rules=Link(Tr("Правила семейного доступа"),async()=>{
                var url=new Uri("https://github.com/hetagdarchiev/Lumen/blob/main/docs/store/FAMILY.md");
                try {if(TopLevel.GetTopLevel(this) is {} view && await view.Launcher.LaunchUriAsync(url))return;}
                catch { }
                Alert(url.AbsoluteUri,8000);
            });
            rules.HorizontalAlignment=H.Left;
            main.Children.Add(mobile?Col(5,backButton,rules):Across("Auto,*,Auto",backButton,Gap(),rules));
        }
        else main.Children.Add(backButton);
        if(!family.Active || family.Busy && !family.Host)
        {
            var intro=Col(12,Heading(Tr("Семейные подписки")),
                T(Tr("Семья видит только выбранные подписки, общие покупки и семейный бюджет. Личные операции и задачи остаются у вас."),15,ink,450,true),
                T(Tr("Создайте семью на телефоне или ПК. Выберите права и способ подключения для каждого участника."),14,muted,450,true));
            if(family.Busy)intro.Children.Add(T(Tr("Подключаемся…"),15,accent));
            else intro.Children.Add(Primary(Tr("Создать семью"),()=>{family.Create();Refresh(true);},"Plus"));
            main.Children.Add(Card(intro));
            if(!family.Busy)main.Children.Add(Card(JoinForm(false)));
            return main;
        }

        var board=family.Board!;
        if(FamilyBackground.Supported)main.Children.Add(FamilyBackgroundCard(board));
        else if(OperatingSystem.IsIOS())
            main.Children.Add(T(Tr("На iPhone и iPad держите Люмен открытым во время обмена."),14,muted,450,true));
        var own=subs.Where(x=>!Book.IsExample(x.Id)&&board.IsShared(x.Id)).ToList();
        var other=board.Others;
        var shared=Col(10,Heading(Tr("Общие подписки"),T((own.Count+other.Count).ToString(),15,accent,610)),
            T(Tr("Чужие подписки видны, пока вы и их владелец на связи. Они не входят в ваши расходы."),13,muted,450,true));
        if(own.Count+other.Count==0)
            shared.Children.Add(T(Tr("Пока никто не поделился подпиской"),14,muted,450,true));
        foreach(var entry in own){
            shared.Children.Add(Rule());
            shared.Children.Add(SharedLine(entry,Tr("Моя подписка"),prefs.Currency,()=>
            {
                if(board.Home!=null&&board.PublicKey(entry.Id) is {} key)
                    ShareDetails(board,entry,board.Seat,key,prefs.Currency,()=>Edit("subs",entry));
                else Edit("subs",entry);
            }));
        }
        foreach(var item in other){
            shared.Children.Add(Rule());
            shared.Children.Add(SharedLine(item.Value,Person(item),item.Currency,()=>
            {
                if(board.Home!=null)ShareDetails(board,item.Value,item.Owner,item.Value.Id,item.Currency,()=>EditShared(item));
                else EditShared(item);
            }));
        }
        shared.Children.Add(Soft(Tr("Выбрать подписки"),SelectShares));

        var participants=Col(11,Heading(family.Host?Tr("Участники"):Tr("Подключение")),T(FamilySummary(),14,accent,570,true));
        if(board.Home is {} household)
        {
            var people=new WrapPanel{Orientation=Orientation.Horizontal};
            foreach(var person in household.People)
            {
                string text=Who(household,person.Id);
                var button=Tap(Center(Portrait(household,person)),()=>
                {
                    if(person.Id==board.Seat)ChooseAvatar(board,household);
                    else if(family.Host&&family.Members.FirstOrDefault(x=>x.Id==person.Id) is {} member)Invitation(member);
                    else Alert(text+" · "+(person.Edit?Tr("Редактирование"):Tr("Просмотр")));
                },null,46,3,14,text);
                people.Children.Add(button);
            }
            participants.Children.Add(Across("*,Auto",people,Link(Tr("Аватар"),()=>ChooseAvatar(board,household))));
        }
        if(family.Host){
            var hint=!mobile&&!FamilyBackground.Supported&&!OperatingSystem.IsAndroid()&&!OperatingSystem.IsIOS()
                ? Tr("Оставьте Люмен запущенным на компьютере. Для каждого участника создайте отдельный код.")
                : Tr("Для каждого участника создайте отдельный код.");
            participants.Children.Add(T(hint,14,muted,450,true));
            foreach(var m in family.Members){
                string status=m.Link.Connected?Tr("На связи"):m.Link.Bound?Tr("Не в сети"):m.Link.Code==""?FamilyStatus(m.Link.Status):Tr("Ожидает приглашения");
                if(board.Home?.People.FirstOrDefault(x=>x.Id==m.Id) is {} seat)
                    status+=" · "+(seat.Edit?Tr("Редактирование"):Tr("Просмотр"));
                participants.Children.Add(MenuItem("UserRound",m.Name,status,()=>Invitation(m)));
            }
            participants.Children.Add(Primary(Tr("Пригласить участника"),Invite,"Plus"));
        }else if(family.Members.FirstOrDefault() is {} link){
            if(!link.Link.Connected){
                participants.Children.Add(T(FamilyStatus(link.Link.Status),13,muted,450,true));
                if(!link.Link.ViaRelay)participants.Children.Add(Soft(Tr("Обновить адрес организатора"),()=>Modal(Tr("Подключение"),JoinForm(true))));
            }
        }
        participants.Children.Add(T(Tr("Доступ получают только приглашённые устройства. Не передавайте код личной синхронизации членам семьи."),13,muted,450,true));
        var leave=family.Host?Tr("Распустить семью"):Tr("Выйти из семьи");
        participants.Children.Add(Link(leave,()=>Ask(leave+"?",Tr("Семейный доступ прекратится. Личные подписки сохранятся. Для повторного входа потребуется новое приглашение."),leave,()=>{family.Leave();HideModal();})));
        var sharedCard=Card(shared);
        var peopleCard=Card(participants);
        peopleCard.VerticalAlignment=sharedCard.VerticalAlignment=V.Top;
        bool setup=family.Host?family.Members.Count==0:!family.Members.Any(m=>m.Link.Connected);
        var area=board.Home is {} state?HouseSection(board,state,sharedCard):sharedCard;
        main.Children.Add(mobile?(setup?Col(14,peopleCard,area):Col(14,area,peopleCard)):Across("1.2*,18,*",area,Gap(),peopleCard));
        return main;
    }

    Control JoinForm(bool update)
    {
        var input=Input("","F1 192.168.… / F2 https://…",440);input.Name="FamilyCode";
        input.TextWrapping=TextWrapping.Wrap;
        async void Join()
        {
            if(family.Busy)return;
            string code=(input.Text??"").Trim();
            if(!code.StartsWith("F1 ",StringComparison.OrdinalIgnoreCase)&&!code.StartsWith("F2 ",StringComparison.OrdinalIgnoreCase)){
                Alert(Tr("Нужен семейный код F1 или F2."));return;
            }
            try{
                await family.JoinAsync("F"+code[1..]);
                if(closed)return;
                HideModal();Refresh(true);Alert(Tr("Семья на связи"));
            }catch(Exception e){if(!closed){Alert(FamilyStatus(e.Message),5200);Refresh();}}
        }
        return Col(10,Field(update?Tr("Новый адрес с прежним кодом"):Tr("Код приглашения от организатора"),input),
            ScanButtons(QrSource.Family),
            T(update ? Tr("Попросите организатора открыть ваше приглашение. Вставьте обновлённую строку F1 целиком.") :
                Tr("F1 подключает по Wi-Fi. F2 подключает через сервер организатора."),13,muted,450,true),
            Primary(Tr("Подключиться"),Join,"Wifi"));
    }

    void Invite()
    {
        var name=Input("",Tr("Имя участника"),40);name.Name="MemberName";
        var mode=Select([Tr("Домашний Wi-Fi"),Tr("Через интернет")],0);
        var rights=Select([Tr("Просмотр"),Tr("Редактирование")],0);
        rights.Name="InviteRights";
        var server=ServerSetup(out var address,out var setup);
        server.IsVisible=false;
        mode.SelectionChanged+=(_,_)=>server.IsVisible=mode.SelectedIndex==1;
        var hint=T(Tr("Это имя увидят остальные участники. Приглашение привязывается к первому подключённому устройству."),14,muted,450,true);
        async void Add()
        {
            if(family.Busy)return;
            string value=name.Text??"";
            if(string.IsNullOrWhiteSpace(value)){Alert(Tr("Укажите имя участника"));return;}
            try{
                var seat=server.IsVisible?
                    await family.InviteOnlineAsync(value,address.Text??"",setup.Text??"",rights.SelectedIndex==1):
                    await family.InviteAsync(value,rights.SelectedIndex==1);
                setup.Text="";
                if(!closed&&shade.IsVisible)Invitation(seat);
            }catch(Exception ex){if(!closed)Alert(FamilyStatus(ex.Message),5000);}
        }
        Modal(Tr("Пригласить участника"),Col(14,hint,name,Field(Tr("Доступ к общим данным"),rights),
            mode,server,Primary(Tr("Получить код"),Add,"Plus")));
    }

    void Invitation(FamilyHub.Member member)
    {
        var link=member.Link;
        var code=link.Code;
        var panel=Col(12,T(member.Name,18,ink,620,true),T(link.ViaRelay?
            Tr("Код F2 действует для одного устройства. Обмен требует подключения организатора и владельца подписки."):link.Bound?
            Tr("Приглашение уже использовано. Этой строкой можно обновить адрес только на привязанном устройстве."):
            Tr("Передайте код только этому участнику. На своём устройстве он должен открыть «Подписки» → «Семья» и ввести код F1."),14,muted,450,true));
        if(family.Board is {} board&&board.Home?.People.FirstOrDefault(p=>p.Id==member.Id) is {} seat)
        {
            var rights=Select([Tr("Просмотр"),Tr("Редактирование")],seat.Edit?1:0);
            panel.Children.Add(Field(Tr("Доступ к общим данным"),rights));
            panel.Children.Add(Soft(Tr("Сохранить права"),()=>InFamily(board,()=>board.Permission(member.Id,rights.SelectedIndex==1))));
            panel.Children.Add(T(Tr("Участник всегда может управлять своими подписками и скрывать их."),13,muted,450,true));
        }
        else panel.Children.Add(T(Tr("Доступ к общим данным")+" · "+(member.InitialEdit?Tr("Редактирование"):Tr("Просмотр")),14,accent,600,true));
        if(code.Length>0){
            if(App.QrCode!=null){
                using var buffer=new MemoryStream(App.QrCode(code));
                panel.Children.Add(Center(new Image{Source=new Bitmap(buffer),Width=201,Height=201}));
            }
            var value=Input(code);value.IsReadOnly=true;value.TextWrapping=TextWrapping.Wrap;
            panel.Children.Add(value);
            async void Copy(){
                try{
                    if(TopLevel.GetTopLevel(this)?.Clipboard is not {} clipboard)throw new IOException();
                    await clipboard.SetTextAsync(code);Alert(Tr("Код скопирован"));
                }catch{Alert(Tr("Выделите код и скопируйте вручную"));}
            }
            panel.Children.Add(Soft(Tr("Скопировать код"),Copy));
        }else panel.Children.Add(T(FamilyStatus(link.Status),14,muted,420,true));
        panel.Children.Add(Link(Tr("Отозвать доступ"),()=>Ask(Tr("Отозвать доступ?"),
            Fmt("Участник «{0}» потеряет доступ к семье. Старый код перестанет работать.",member.Name),
            Tr("Отключить"),()=>family.Revoke(member))));
        Modal(Tr("Приглашение"),panel);
        openInvitation=member;displayedCode=code+link.Bound;
    }
    void SelectShares(){
        var available=subs.Where(s=>!Book.IsExample(s.Id)).ToList();
        var panel=Col(8,T(Tr("Только отмеченные подписки доступны семье для просмотра и редактирования. Чтобы скрыть подписку, снимите отметку."),14,muted,450,true));
        if(available.Count==0)panel.Children.Add(T(Tr("Сначала добавьте собственную подписку"),14,ink,470,true));
        if(family.Board is not {} board)return;
        foreach(var e in available){
            var box=Toggle(EntryName(e),board.IsShared(e.Id));
            box.Content=T(EntryName(e),15,ink,550,true);
            box.IsCheckedChanged+=(_,_)=>{
                try{
                    if(board!=family.Board)return;
                    board.Share(e.Id,box.IsChecked==true);
                    Refresh();
                }catch(Exception ex){Alert(Tr(ex.Message));SelectShares();}
            };
            panel.Children.Add(Across("*,Auto",box,T(Money(e.Amount),14,muted)));
        }
        panel.Children.Add(Primary(Tr("Готово"),()=>{HideModal();Refresh();},"Check"));
        Modal(Tr("Выбрать подписки"),panel);
    }
    string Person(FamilyItem item)=>item.Owner==FamilyHub.Organiser?Tr("Организатор"):item.OwnerName;
    Control SharedLine(Entry sub,string owner,string unit,Action open)
    {
        string money=SharedMoney(sub.Amount,unit);
        var line1=Across("*,Auto",T(sub.Name,15,ink,600,true),T(money,14,ink,580));
        var line2=Across("*,Auto",T(owner,13,accent),T((sub.Active?DateText(Date(sub)):Tr("Неактивна"))+" · "+Unit(sub),12,muted));
        var button=Tap(Col(6,line1,line2),open,null,0,1);
        button.Padding=new(1,11);button.MinHeight=59;return button;
    }

    void EditShared(FamilyItem original)
    {
        var board=family.Board;
        if(board==null)return;
        if(!board.CanEdit)
        {
            Alert(board.Home==null ? Tr("Подключаемся…") : Tr("У вас доступ только для просмотра."));
            return;
        }
        var sub=original.Value.Copy();
        var name=Input(sub.Name);
        var amount=Input(sub.Amount.ToString("0.##",Locale),"",18);
        var dates=new CalendarDatePicker{SelectedDate=Date(sub),HorizontalAlignment=H.Stretch,DisplayDateStart=new DateTime(1900,1,1),
            DisplayDateEnd=new DateTime(9998,12,31),MinWidth=0,MinHeight=43,Foreground=B(ink),Background=B(field)};
        string[] cycles=["month","quarter","year","week"];
        var period=Select([Tr("Месяц"),Tr("Квартал"),Tr("Год"),Tr("Неделя")],Array.IndexOf(cycles,sub.Period));
        var active=Toggle(Tr("Подписка активна"),sub.Active);
        void Send(){
            if(family.Board!=board){Alert(Tr("Подписка больше недоступна."));return;}
            if(dates.SelectedDate is not {} date){Alert(Tr("Выберите дату"));return;}
            if(!TryAmount(amount.Text,out decimal price)||price<=0){Alert(Tr("Введите сумму больше нуля"));return;}
            sub.Name=name.Text?.Trim()??"";sub.Date=Iso(date);sub.Amount=price;
            sub.Active=active.IsChecked==true;sub.Period=cycles[period.SelectedIndex];sub.Validate();
            board.Edit(original,sub);HideModal();Alert(Tr("Изменения отправлены владельцу"));
        }
        Modal(Tr("Общая подписка"),Col(13,T(Person(original),14,accent,580),
            Field(Tr("Сервис"),name),Equal(9,Field(Tr("Сумма, ")+original.Currency,amount),Field(Tr("Период"),period)),
            Field(Tr("Срок окончания"),dates),active,
            T(Tr("Правки увидят все участники. Личные напоминания владельца сохранятся."),13,muted,450,true),
            Primary(Tr("Сохранить"),Send,"Check")));
        editingShared=original;
    }
}
