using Avalonia.Input;
namespace Lumen;
public sealed partial class LumenView
{
    static readonly string[] OutCats=["Продукты","Транспорт","Кафе и рестораны","Покупки","Жильё","Здоровье","Развлечения","Связь","Подписки","Образование","Путешествия","Подарки","Другое"];
    static readonly string[] InCats=["Зарплата","Фриланс","Инвестиции","Подарки","Другое"];
    TextBox Input(string value,string hint="",int max=300)=>new(){Text=value,Watermark=hint,MaxLength=max,Foreground=B(ink),Background=B(field),BorderBrush=B(line),BorderThickness=new(1),
        CornerRadius=new(10),Padding=new(12,9),VerticalContentAlignment=V.Center,FontSize=15,MinHeight=43,HorizontalAlignment=H.Stretch};
    ComboBox Select(string[] items,int selected)=>new(){ItemsSource=items,SelectedIndex=Math.Max(0,selected),
        Foreground=B(ink),Background=B(field),BorderBrush=B(line),BorderThickness=new(1),CornerRadius=new(10),
        Padding=new(11,8),VerticalContentAlignment=V.Center,FontSize=14,MinHeight=42,MinWidth=0,HorizontalAlignment=H.Stretch};
    Control Field(string title,Control input)=>Col(6,T(title,13.5,muted,530,true),input);
    CheckBox Toggle(string title,bool initial)=>new(){IsChecked=initial,Foreground=B(ink),FontSize=14,Content=title};
    void AddMenu(){
        if(page is 1 or 5){Edit("tx");return;}
        if(page==2){Edit("subs");return;}
        if(page==3){Edit("tasks");return;}
        Modal(page==4?"Добавить · "+DateText(date):"Добавить",Col(5,
            MenuItem("ArrowRightLeft","Операция","Доход или расход",()=>Edit("tx")),
            MenuItem("Layers","Подписка","Цена, срок и напоминание",()=>Edit("subs")),
            MenuItem("SquareCheckBig","Задача","Дата, время и приоритет",()=>Edit("tasks"))));
    }
    void Edit(string kind,Entry? old=null,DateTime? when=null){
        var start=when??(page==4?date:kind=="subs"?Today.AddDays(7):kind=="tasks"?(page==0?day:Today):month.Year==Today.Year&&month.Month==Today.Month?Today:month);
        var item=old?.Copy()??new Entry{Kind=kind,Date=Iso(start)};
        bool isTx=kind=="tx",isSub=kind=="subs";
        string title=(old==null?"Новая ":"Изменить ")+(isTx?old==null?"операция":"операцию":isSub?old==null?"подписка":"подписку":old==null?"задача":"задачу");
        var form=Col(14);
        var name=Input(item.Name,isTx?"Можно оставить пустым":isSub?"Название сервиса":"Что нужно сделать?");
        var amount=Input(old==null?"":item.Amount.ToString("0.##",Ru),"0,00",18);
        var note=Input(item.Note,"Необязательно",5000);note.TextWrapping=TextWrapping.Wrap;note.AcceptsReturn=true;note.Height=66;
        var dt=new CalendarDatePicker{SelectedDate=Date(item),SelectedDateFormat=CalendarDatePickerFormat.Short,HorizontalAlignment=H.Stretch,
            DisplayDateStart=new DateTime(1900,1,1),DisplayDateEnd=new DateTime(9998,12,31),MinWidth=0,MinHeight=43,CornerRadius=new(10),Background=B(field),Foreground=B(ink),Padding=new(10,8)};
        var types=Select(["Расход","Доход"],item.Type=="in"?1:0);
        var cat=Select(["Другое"],0);var custom=Input("","Новая категория",120);
        var cycle=new[]{"month","quarter","year","week"};
        var actions=new[]{"decide","renew","cancel"};
        var priorities=new[]{"normal","high","low"};
        var period=Select(["Месяц","Квартал","Год","Неделя"],Array.IndexOf(cycle,item.Period));
        var lead=Input(item.Lead.ToString(),"3",2);
        var active=Toggle("Подписка активна",item.Active);
        var action=Select(["Решить позже","Продлить","Отменить"],Array.IndexOf(actions,item.Action));
        var time=Input(item.Time,"ЧЧ:ММ",5);
        var priority=Select(["Обычный","Высокий","Низкий"],Array.IndexOf(priorities,item.Priority));
        var done=Toggle("Выполнено",item.Done);
        if(isTx){
            void LoadCats(string? current){
                var source=types.SelectedIndex==1?InCats:OutCats;
                string moneyType=types.SelectedIndex==1?"in":"out";
                var options=source.Concat(tx.Where(t=>t.Type==moneyType).Select(t=>t.Category)).Distinct().Append("+ Своя категория").ToArray();
                cat.ItemsSource=options;cat.SelectedIndex=current==null?0:Math.Max(0,Array.IndexOf(options,current));custom.IsVisible=false;
            }
            LoadCats(old?.Category);
            cat.SelectionChanged+=(_,_)=>custom.IsVisible=cat.SelectedIndex==cat.ItemCount-1;
            types.SelectionChanged+=(_,_)=>LoadCats(null);
            form.Children.Add(Equal(11,Field("Операция",types),Field("Сумма, "+currency,amount)));
            form.Children.Add(Field("Категория",cat));form.Children.Add(custom);
            form.Children.Add(Field("Дата",dt));
            form.Children.Add(Field("Название",name));
        }else if(isSub){
            form.Children.Add(Field("Сервис",name));
            form.Children.Add(Equal(11,Field("Сумма, "+currency,amount),Field("Период",period)));
            form.Children.Add(Field("Срок окончания",dt));
            form.Children.Add(Across("1.45*,12,*",Field("О чём напомнить",action),Gap(),Field("За сколько дней",lead)));
            form.Children.Add(active);
            if(old?.Active==true){
                form.Children.Add(T(Money(item.Monthly)+" в месяц · "+Money(item.Monthly*12)+" в год",14,muted,480,true));
                form.Children.Add(Soft("Отметить продление",()=>Renew(old)));
            }
            form.Children.Add(T("Люмен напомнит о действии. Продление и отмена выполняются в самом сервисе.",13,muted,430,true));
        }else{
            form.Children.Add(Field("Задача",name));
            form.Children.Add(Across("1.65*,10,*",Field("Дата",dt),Gap(),Field("Время",time)));
            form.Children.Add(Field("Приоритет",priority));
        }
        if(!isSub)form.Children.Add(Field("Заметка",note));
        if(kind=="tasks")form.Children.Add(done);
        void Submit(){
            if(dt.SelectedDate is not {} picked){Alert("Выберите дату");return;}
            item.Date=Iso(picked);item.Name=name.Text?.Trim()??"";item.Note=note.Text?.Trim()??"";
            if(kind!="tasks"){
                if(!decimal.TryParse((amount.Text??"").Replace(" ","").Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var number)||number<=0){Alert("Введите сумму больше нуля");return;}
                item.Amount=number;
            }
            if(isTx){
                item.Category=custom.IsVisible?custom.Text?.Trim()??"":cat.SelectedItem?.ToString()??"";
                if(item.Category.Length==0){Alert("Укажите категорию");return;}
                item.Type=types.SelectedIndex==1?"in":"out";if(item.Name.Length==0)item.Name=item.Category;
            }else if(isSub){
                item.Active=active.IsChecked==true;item.Action=actions[action.SelectedIndex];item.Period=cycle[period.SelectedIndex];
                if(!int.TryParse(lead.Text,out var n)||n<0||n>90){Alert("Укажите от 0 до 90 дней");return;}
                item.Lead=n;if(old==null||old.Date!=item.Date||old.Period!=item.Period)item.Anchor=picked.Day;
            }else{
                item.Done=done.IsChecked==true;item.Priority=priorities[priority.SelectedIndex];item.Time=time.Text?.Trim()??"";
                if(item.Time.Length==4&&item.Time[1]==':')item.Time="0"+item.Time;
            }
            if(item.Name.Length==0){Alert("Введите название");return;}
            ledger.Save(item);
            if(isTx)month=new DateTime(picked.Year,picked.Month,1);
            if(page==4)date=picked;
            if(kind=="tasks"&&page==0)day=picked;
            query="";category="";filter=0;limit=60;HideModal();Refresh();Alert("Сохранено");
        }
        var buttons=Row(10,Soft("Отмена",HideModal),Primary(old==null?"Добавить":"Сохранить",Submit,"Check"));
        Control trash=old==null?Gap():IconBtn("Trash2",()=>Ask("Удалить запись?","«"+old.Name+"» будет удалена и на связанных устройствах.","Удалить",()=>ledger.Delete(old.Id)),"Удалить",field,coral,42);
        form.Children.Add(Across("*,Auto",trash,buttons));
        Modal(title,form);
        if(!mobile)Dispatcher.UIThread.Post(()=>{if(isTx)amount.Focus();else name.Focus();},DispatcherPriority.Loaded);
    }
    void Renew(Entry old){
        var pay=Toggle("Записать расход за сегодня",true);
        var copy=old.Copy();copy.Date=old.NextDate;copy.Action="renew";
        Modal("Отметить продление",Col(16,T(old.Name+" · "+Money(old.Amount),17,ink,610,true),
            T("После оплаты в сервисе подтвердите продление до "+Date(copy).ToString("d MMMM yyyy",Ru)+". Берутся сохранённые значения.",14,muted,450,true),
            pay,Equal(10,Soft("Назад",()=>Edit("subs",old)),Primary("Готово",()=>{
                ledger.Save(copy);
                if(pay.IsChecked==true)ledger.Save(new Entry{Id=(old.Id.StartsWith("demo-")?"demo-":"")+Guid.NewGuid().ToString("N"),Name=old.Name,Category="Подписки",Amount=old.Amount});
                HideModal();Refresh();Alert("Срок обновлён");
            },"Check"))));
    }
    void ProfileEditor(){
        var name=Input(prefs.Name,"Ваше имя",120);
        var currency=Select(Units.Select((code,i)=>code+"  ·  "+Marks[i]).ToArray(),Array.IndexOf(Units,prefs.Currency));
        Modal("Мой профиль",Col(16,Field("Имя",name),Field("Валюта",currency),T("Меняется обозначение всех сумм без пересчёта по курсу.",14,muted,450,true),
           Primary("Сохранить",()=>{Change(p=>{p.Name=name.Text?.Trim()??"";p.Currency=Units[currency.SelectedIndex];});HideModal();},"Check")));
    }
}
