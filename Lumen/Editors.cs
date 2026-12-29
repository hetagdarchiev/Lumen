using static Lumen.L10n;
using Avalonia.Input;
namespace Lumen;
public sealed partial class LumenView
{
    static readonly string[] OutCats=["Продукты","Транспорт","Кафе и рестораны","Покупки","Жильё","Здоровье","Развлечения","Связь","Подписки","Образование","Путешествия","Подарки","Другое"];
    static readonly string[] InCats=["Зарплата","Фриланс","Инвестиции","Подарки","Другое"];
    // Stable category names are part of the v1 backup format. Translate only built-ins and examples.
    static readonly Dictionary<string,string> BuiltInCategories=OutCats.Concat(InCats)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(key=>key,StringComparer.OrdinalIgnoreCase);
    static string CategoryText(string key)=>BuiltInCategories.TryGetValue(key,out var name)?Tr(name):key;
    static int CategoryIndex(string[] choices,string key,int start=0)=>
        Math.Max(0,Array.FindIndex(choices,start,c=>string.Equals(c,key,StringComparison.OrdinalIgnoreCase)));
    static string EntryName(Entry item)=>item.Id.StartsWith("demo-",StringComparison.Ordinal)
        ?Tr(item.Name):item.Kind is "tx" or "repeat" &&item.Name==item.Category?CategoryText(item.Name):item.Name;

    internal static bool TryAmount(string? input,out decimal amount){
        var s=(input??"").Trim().Replace(" ","").Replace("\u00A0","").Replace("\u202F","");
        // Accept a decimal comma or point. Validate grouping before removing it to prevent silent amount changes.
        string group=Locale.NumberFormat.NumberGroupSeparator, point=Locale.NumberFormat.NumberDecimalSeparator;
        if(group is "." or "," && s.Contains(group) && (s.Contains(point)||s.Length-s.LastIndexOf(group,StringComparison.Ordinal)==4)){
            var parts=s.Split(point);
            var groups=parts[0].Split(group);
            if(parts.Length>2||parts.Length==2&&parts[1].Contains(group)||groups.Length<2||groups[0].Length is 0 or >3||groups.Skip(1).Any(g=>g.Length!=3)){
                amount=0;return false;
            }
            s=s.Replace(group,"");
        }
        return decimal.TryParse(s.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out amount);
    }
    TextBox Input(string value,string hint="",int max=300)=>new(){Text=value,Watermark=hint,MaxLength=max,Foreground=B(ink),Background=B(field),BorderBrush=B(line),BorderThickness=new(1),
        CornerRadius=new(10),Padding=new(12,9),VerticalContentAlignment=V.Center,FontSize=15,MinHeight=43,HorizontalAlignment=H.Stretch};
    ComboBox Select(string[] items,int selected)=>new(){ItemsSource=items,SelectedIndex=Math.Max(0,selected),
        Foreground=B(ink),Background=B(field),BorderBrush=B(line),BorderThickness=new(1),CornerRadius=new(10),
        Padding=new(11,8),VerticalContentAlignment=V.Center,FontSize=14,MinHeight=42,MinWidth=0,HorizontalAlignment=H.Stretch};
    Control Field(string title,Control input)=>Col(6,T(title,13.5,muted,530,true),input);
    CheckBox Toggle(string title,bool initial)=>new(){IsChecked=initial,Foreground=B(ink),FontSize=14,Content=title};
    void AddMenu(){
        if(page==8){PlanMenu();return;}
        if(page is 1 or 5){Edit("tx");return;}
        if(page==2){Edit("subs");return;}
        if(page==3){Edit("tasks");return;}
        Modal(page==4?Tr("Добавить · ")+DateText(date):Tr("Добавить"),Col(5,
            MenuItem("ArrowRightLeft",Tr("Операция"),Tr("Доход или расход"),()=>Edit("tx")),
            MenuItem("Receipt",Tr("Распознать чек"),Tr("Фото или фискальный QR"),StartReceipt),
            MenuItem("Layers",Tr("Подписка"),Tr("Цена, срок и напоминание"),()=>Edit("subs")),
            MenuItem("SquareCheckBig",Tr("Задача"),Tr("Дата, время и приоритет"),()=>Edit("tasks")),
            MenuItem("Wallet",Tr("План"),Tr("Кошельки, бюджет и цели"),PlanMenu)));
    }
    void Edit(string kind,Entry? old=null,DateTime? when=null){
        var start=when??(page==4?date:kind=="subs"?Today.AddDays(7):kind=="tasks"?(page==0?day:Today):month.Year==Today.Year&&month.Month==Today.Month?Today:month);
        var draft=kind=="tx"&&old==null?pendingDraft:null;
        pendingDraft=null;
        var item=old?.Copy()??new Entry{Kind=kind,Date=Iso(start),Name=draft?.Store??"",Amount=draft?.Amount??0};
        bool isRepeat=kind=="repeat",isTx=kind=="tx"||isRepeat,isSub=kind=="subs";
        string title=isRepeat?Tr("Регулярная операция"):isTx?(old==null?Tr("Новая операция"):Tr("Изменить операцию"))
            :isSub?(old==null?Tr("Новая подписка"):Tr("Изменить подписку"))
            :(old==null?Tr("Новая задача"):Tr("Изменить задачу"));
        var form=Col(14);
        var initial=EntryName(item);
        var name=Input(initial,isTx?Tr("Можно оставить пустым"):isSub?Tr("Название сервиса"):Tr("Что нужно сделать?"));
        var amount=Input(old==null&&draft?.Amount==null?"":item.Amount.ToString("0.##",Locale),0m.ToString("0.00",Locale),18);
        if(draft!=null)form.Children.Add(T(draft.Amount==null?Tr("Итог не найден. Введите сумму вручную."):
            Tr("Проверьте сумму, дату и категорию перед сохранением."),14,draft.Amount==null?coral:accent,520,true));
        var note=Input(item.Note,Tr("Необязательно"),5000);note.TextWrapping=TextWrapping.Wrap;note.AcceptsReturn=true;note.Height=66;
        var dt=new CalendarDatePicker{SelectedDate=Date(item),SelectedDateFormat=CalendarDatePickerFormat.Short,HorizontalAlignment=H.Stretch,
            DisplayDateStart=new DateTime(1900,1,1),DisplayDateEnd=new DateTime(9998,12,31),MinWidth=0,MinHeight=43,CornerRadius=new(10),Background=B(field),Foreground=B(ink),Padding=new(10,8)};
        var types=Select([Tr("Расход"),Tr("Доход")],item.Type=="in"?1:0);
        var cat=Select([Tr("Другое")],0);var custom=Input("",Tr("Новая категория"),120);
        var cycle=new[]{"month","quarter","year","week"};
        var actions=new[]{"decide","renew","cancel"};
        var priorities=new[]{"normal","high","low"};
        var period=Select([Tr("Месяц"),Tr("Квартал"),Tr("Год"),Tr("Неделя")],Array.IndexOf(cycle,item.Period));
        var lead=Input(item.Lead.ToString(),"3",2);
        var active=Toggle(Tr("Подписка активна"),item.Active);
        var shareBoard=family.Board;
        bool canShare=isSub&&shareBoard!=null&&!Book.IsExample(item.Id);
        bool wasShared=canShare&&shareBoard!.IsShared(item.Id);
        var familyToggle=Toggle(Tr("Видна семье"),wasShared);
        var action=Select([Tr("Решить позже"),Tr("Продлить"),Tr("Отменить")],Array.IndexOf(actions,item.Action));
        var time=Input(item.Time,Tr("ЧЧ:ММ"),5);
        var priority=Select([Tr("Обычный"),Tr("Высокий"),Tr("Низкий")],Array.IndexOf(priorities,item.Priority));
        var done=Toggle(Tr("Выполнено"),item.Done);
        var wallets=WalletPicker(item.Wallet,out var selectedWallet);
        var automatic=Toggle(Tr("Добавлять автоматически"),item.Active);
        string[] options=[];
        if(isTx){
            void LoadCats(string? current){
                string moneyType=types.SelectedIndex==1?"in":"out";
                options=Categories(moneyType).Append(Tr("+ Своя категория")).ToArray();
                cat.ItemsSource=options.Select(CategoryText).ToArray();cat.SelectedIndex=current==null?0:CategoryIndex(options,current);custom.IsVisible=false;
            }
            LoadCats(old?.Category);
            cat.SelectionChanged+=(_,_)=>custom.IsVisible=cat.SelectedIndex==cat.ItemCount-1;
            types.SelectionChanged+=(_,_)=>LoadCats(null);
            form.Children.Add(Equal(11,Field(Tr("Операция"),types),Field(Tr("Сумма, ")+currency,amount)));
            form.Children.Add(Field(Tr("Категория"),cat));form.Children.Add(custom);
            if(wallets.ItemCount>1)form.Children.Add(Field(Tr("Кошелёк"),wallets));
            form.Children.Add(Field(isRepeat?Tr("Следующая дата"):Tr("Дата"),dt));
            if(isRepeat)
            {
                form.Children.Add(Field(Tr("Период"),period));
                form.Children.Add(automatic);
                form.Children.Add(T(Tr("Люмен создаст записи за прошедшие даты и продолжит по расписанию. Деньги в банке не списываются."),13,muted,450,true));
            }
            form.Children.Add(Field(Tr("Название"),name));
        }else if(isSub){
            form.Children.Add(Field(Tr("Сервис"),name));
            form.Children.Add(Equal(11,Field(Tr("Сумма, ")+currency,amount),Field(Tr("Период"),period)));
            form.Children.Add(Field(Tr("Срок окончания"),dt));
            if(wallets.ItemCount>1)form.Children.Add(Field(Tr("Кошелёк"),wallets));
            var reminder=Field(Tr("О чём напомнить"),action);
            var days=Field(Tr("За сколько дней"),lead);
            form.Children.Add(Bounds.Width<360?Col(12,reminder,days):Across("1.45*,12,*",reminder,Gap(),days));
            form.Children.Add(active);
            if(canShare){
                form.Children.Add(familyToggle);
                form.Children.Add(T(Tr("Участники смогут менять название, цену, период, срок и активность подписки."),13,muted,450,true));
            }
            if(old?.Active==true){
                form.Children.Add(T(Money(item.Monthly)+Tr(" в месяц · ")+Money(item.Monthly*12)+Tr(" в год"),14,muted,480,true));
                form.Children.Add(Soft(Tr("Отметить продление"),()=>Renew(old)));
            }
            form.Children.Add(T(Tr("Люмен напомнит о действии. Продление и отмена выполняются в самом сервисе."),13,muted,430,true));
        }else{
            form.Children.Add(Field(Tr("Задача"),name));
            form.Children.Add(Across("1.65*,10,*",Field(Tr("Дата"),dt),Gap(),Field(Tr("Время"),time)));
            form.Children.Add(Field(Tr("Приоритет"),priority));
        }
        if(!isSub)form.Children.Add(Field(Tr("Заметка"),note));
        if(kind=="tasks")form.Children.Add(done);
        void Submit(){
            if(dt.SelectedDate is not {} picked){Alert(Tr("Выберите дату"));return;}
            item.Date=Iso(picked);item.Name=name.Text==initial?old?.Name??draft?.Store??"":name.Text?.Trim()??"";item.Note=note.Text?.Trim()??"";
            if(kind!="tasks"){
                if(!TryAmount(amount.Text,out var number)||number<=0){Alert(Tr("Введите сумму больше нуля"));return;}
                item.Amount=number;
                item.Wallet=selectedWallet();
            }
            if(isTx){
                item.Category=custom.IsVisible?custom.Text?.Trim()??"":options.ElementAtOrDefault(cat.SelectedIndex)??"";
                if(item.Category.Length==0){Alert(Tr("Укажите категорию"));return;}
                item.Type=types.SelectedIndex==1?"in":"out";if(item.Name.Length==0||old!=null&&old.Name==old.Category&&initial==name.Text)item.Name=item.Category;
                if(isRepeat)
                {
                    item.Active=automatic.IsChecked==true;
                    item.Period=cycle[period.SelectedIndex];
                    if(old==null||old.Date!=item.Date||old.Period!=item.Period)item.Anchor=picked.Day;
                }
            }else if(isSub){
                item.Active=active.IsChecked==true;item.Action=actions[action.SelectedIndex];item.Period=cycle[period.SelectedIndex];
                if(!int.TryParse(lead.Text,out var n)||n<0||n>90){Alert(Tr("Укажите от 0 до 90 дней"));return;}
                item.Lead=n;if(old==null||old.Date!=item.Date||old.Period!=item.Period)item.Anchor=picked.Day;
            }else{
                item.Done=done.IsChecked==true;item.Priority=priorities[priority.SelectedIndex];item.Time=time.Text?.Trim()??"";
                if(item.Time.Length==4&&item.Time[1]==':')item.Time="0"+item.Time;
            }
            if(item.Name.Length==0){Alert(Tr("Введите название"));return;}
            bool sharingChange=canShare&&wasShared!=(familyToggle.IsChecked==true);
            if(sharingChange&&shareBoard!=family.Board){Alert(Tr("Подписка больше недоступна."));return;}
            // Stop sharing first so an edit made while hiding a row is never sent to the family.
            if(sharingChange&&wasShared)shareBoard!.Share(item.Id,false);
            ledger.SaveEdit(item,old);
            if(sharingChange&&!wasShared){
                try{shareBoard!.Share(item.Id,true);}
                catch(Exception e){HideModal();Refresh();Alert(Tr(e.Message));return;}
            }
            if(kind=="tx")month=new DateTime(picked.Year,picked.Month,1);
            if(page==4)date=picked;
            if(kind=="tasks"&&page==0)day=picked;
            query="";category="";filter=0;limit=60;HideModal();Refresh();Alert(Tr("Сохранено"));
        }
        var buttons=Row(10,Soft(Tr("Отмена"),HideModal),Primary(old==null?Tr("Добавить"):Tr("Сохранить"),Submit,"Check"));
        Control trash=old==null?Gap():IconBtn("Trash2",()=>Ask(Tr("Удалить запись?"),Fmt("«{0}» будет удалена и на связанных устройствах.",EntryName(old)),Tr("Удалить"),()=>ledger.DeleteEdit(old)),Tr("Удалить"),field,coral,42);
        if(Bounds.Width<410 && old!=null){
            form.Children.Add(Across("Auto,*,Auto",trash,Gap(),Soft(Tr("Отмена"),HideModal)));
            form.Children.Add(Primary(Tr("Сохранить"),Submit,"Check"));
        }else form.Children.Add(Across("*,Auto",trash,buttons));
        Modal(title,form);
        if(!mobile)Dispatcher.UIThread.Post(()=>{if(isTx)amount.Focus();else name.Focus();},DispatcherPriority.Loaded);
    }
    void Renew(Entry old){
        var pay=Toggle(Tr("Записать расход за сегодня"),true);
        if(Date(old).Year>=9999){Alert(Tr("Проверьте дату записи."));return;}
        var copy=old.Copy();copy.Date=old.NextDate;copy.Action="renew";
        Modal(Tr("Отметить продление"),Col(16,T(EntryName(old)+" · "+Money(old.Amount),17,ink,610,true),
            T(Fmt("После оплаты в сервисе подтвердите продление до {0}. Берутся сохранённые значения.",DisplayDate(Date(copy),true)),14,muted,450,true),
            pay,Equal(10,Soft(Tr("Назад"),()=>Edit("subs",old)),Primary(Tr("Готово"),()=>{
                ledger.Renew(old,pay.IsChecked==true);
                HideModal();Refresh();Alert(Tr("Срок обновлён"));
            },"Check"))));
    }
    void ProfileEditor(){
        var name=Input(prefs.Name,Tr("Ваше имя"),120);
        var currency=Select(Units.Select((code,i)=>code+"  ·  "+Marks[i]).ToArray(),Array.IndexOf(Units,prefs.Currency));
        var payday=PaydayPicker();
        Modal(Tr("Мой профиль"),Col(16,Field(Tr("Имя"),name),Field(Tr("Валюта"),currency),T(Tr("Меняется обозначение всех сумм без пересчёта по курсу."),14,muted,450,true),
           Field(Tr("День зарплаты"),payday),
           Primary(Tr("Сохранить"),()=>{Change(p=>{p.Name=name.Text?.Trim()??"";p.Currency=Units[currency.SelectedIndex];p.Payday=payday.SelectedIndex+1;});HideModal();},"Check")));
    }
}
