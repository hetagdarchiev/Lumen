using static Lumen.L10n;

namespace Lumen;

public sealed partial class LumenView
{
    DateTime familyMonth=new(Today.Year,Today.Month,1);
    string lastFamilyEvent="";
    static readonly string[] Portraits=["#426DB0","#5A50A6","#A44676","#336682","#985928","#267659","#80577F","#3F6979"];
    string SharedMoney(decimal amount,string unit)=>prefs.Privacy?"•••••":Price(amount,unit,iso:true);
    static string Who(Household state,string actor)=>actor==FamilyHub.Organiser?Tr("Организатор"):
        state.People.FirstOrDefault(x=>x.Id==actor)?.Name??Tr("Бывший участник");
    Control Portrait(Household state,FamilyPerson person)=>
        Badge("UserRound",Portraits[person.Avatar],StringInfo.GetNextTextElement(Who(state,person.Id)).ToUpper(Locale));

    static string ActivityLabel(string op)=>op switch
    {
        "add"=>Tr("Новая покупка"),"check"=>Tr("Статус покупки изменён"),
        "delete"=>Tr("Общая запись удалена"),"budget"=>Tr("Бюджет изменён"),"spend"=>Tr("Новый общий расход"),
        "role"=>Tr("Права изменены"),"avatar"=>Tr("Аватар обновлён"),
        "pay"=>Tr("Оплата обновлена"),"repay"=>Tr("Расчёт обновлён"),
        "join"=>Tr("Участник подключён"),"leave"=>Tr("Доступ отозван"),
        "share"=>Tr("Новая общая подписка"),"hide"=>Tr("Подписка скрыта"),
        _=>Tr("Подписка изменена")
    };

    void FamilyNotices()
    {
        var board=family.Board;
        if(board?.Home is not {} state||state.History.FirstOrDefault() is not {} latest)
        {
            if(board==null)lastFamilyEvent="";
            return;
        }
        if(lastFamilyEvent==latest.Id)return;
        bool fresh=lastFamilyEvent!=""||DateTimeOffset.UtcNow.ToUnixTimeSeconds()-latest.Time is >=0 and <20;
        lastFamilyEvent=latest.Id;
        if(fresh&&latest.Author!=board.Seat&&hostRoot?.Locked!=true)
            Alert(prefs.Privacy?Tr("В семье есть изменения"):Who(state,latest.Author)+" · "+ActivityLabel(latest.Operation),4500);
    }

    void InFamily(FamilyBoard board,Action execute)
    {
        if(board!=family.Board||board.Home==null){HideModal();Alert(Tr("Изменение не отправлено. Проверьте подключение."));return;}
        execute();
        HideModal();Refresh();
        if(board.AwaitingConfirmation)Alert(Tr("Ждём подтверждения"));
    }

    Control HouseSection(FamilyBoard board,Household state,Control subsCard)
    {
        bool edit=board.CanEdit&&!board.AwaitingConfirmation;
        var body=Col(12);
        if(!board.CanEdit)body.Children.Add(T(Tr("У вас доступ только для просмотра."),13,muted,470,true));
        else if(board.AwaitingConfirmation)body.Children.Add(T(Tr("Ждём подтверждения"),13,accent,510));
        var nav=new[]{Tr("Подписки"),Tr("Покупки"),Tr("Бюджет"),Tr("История")};
        var selected=nav.Select((label,i)=>(Control)Tap(Center(T(label,mobile&&Bounds.Width<405?11.2:13,i==filter?accent:muted,560)),
            ()=>{filter=i;limit=60;Refresh();},i==filter?smallBg:field,41,2,12,label)).ToArray();
        body.Children.Add(mobile&&Bounds.Width<370?Col(5,Equal(6,selected[..2]),Equal(6,selected[2..])):Equal(5,selected));
        if(filter==0){body.Children.Add(subsCard);return body;}
        var rows=Col(10);
        if(filter==1)
        {
            var shopping=state.Lines.Where(x=>x.Amount==0).OrderBy(x=>x.Done).ToList();
            rows.Children.Add(Heading(Tr("Список покупок"),edit?IconBtn("Plus",()=>SharedInput(board,false),Tr("Добавить"),smallBg,accent,36):null));
            if(shopping.Count==0)rows.Children.Add(Empty("ShoppingCart",Tr("В списке пока ничего нет"),edit?()=>SharedInput(board,false):null));
            foreach(var item in shopping.Take(limit))
            {
                var check=new CheckBox{IsChecked=item.Done,IsEnabled=edit,VerticalAlignment=V.Center,Width=28,MinWidth=24};
                check.IsCheckedChanged+=(_,_)=>{
                    try{InFamily(board,()=>board.CheckShopping(item.Id,check.IsChecked==true));}
                    catch(Exception ex){Alert(ex.Message);Refresh();}
                };
                var text=T(item.Name,15,item.Done?muted:ink,520,true);
                if(item.Done)text.TextDecorations=TextDecorations.Strikethrough;
                rows.Children.Add(Across("Auto,6,*,Auto",check,Gap(),Col(3,text,T(Who(state,item.Author),12,muted)),Remove(item)));
            }
            More(shopping.Count);
        }
        else if(filter==2)
        {
            rows.Children.Add(Heading(Tr("Семейный бюджет"),edit?IconBtn("Pencil",()=>SharedBudget(board,state),Tr("Изменить"),smallBg,accent,35):null));
            rows.Children.Add(Across("Auto,*,Auto",
                IconBtn("ChevronLeft",()=>Shift(-1),Tr("Назад"),size:32),
                Center(T(MonthText(familyMonth),15,ink,560)),IconBtn("ChevronRight",()=>Shift(1),Tr("Вперёд"),size:32)));
            var sum=state.Spent(familyMonth);
            var remaining=state.Limit-sum;
            var color=state.Limit>0&&remaining<0?coral:accent;
            rows.Children.Add(T(SharedMoney(sum,state.Currency),25,color,680,true));
            if(state.Limit>0)
            {
                rows.Children.Add(Progress((double)Math.Min(1,sum/state.Limit),color));
                rows.Children.Add(T(remaining<0?Fmt("Сверх лимита · {0}",SharedMoney(-remaining,state.Currency)):
                    Fmt("Осталось · {0}",SharedMoney(remaining,state.Currency)),14,muted,560,true));
            }
            else if(edit)rows.Children.Add(Link(Tr("Установить лимит"),()=>SharedBudget(board,state)));
            rows.Children.Add(T(Tr("Сюда входят только расходы, добавленные в семье. Личный журнал не меняется."),13,muted,450,true));
            if(edit)rows.Children.Add(Primary(Tr("Общий расход"),()=>SharedInput(board,true)));
            string prefix=Iso(familyMonth)[..7];
            var bills=state.Lines.Where(x=>x.Amount>0&&x.Day.StartsWith(prefix,StringComparison.Ordinal)).OrderByDescending(x=>x.Day).ToList();
            foreach(var item in bills.Take(limit))
            {
                rows.Children.Add(Rule());
                var date=DateTime.ParseExact(item.Day,"yyyy-MM-dd",CultureInfo.InvariantCulture);
                rows.Children.Add(Across("*,Auto,Auto",InfoText(item.Name,DateText(date)+" · "+Who(state,item.Author)),
                    T(SharedMoney(item.Amount,state.Currency),14,ink,570),Remove(item)));
            }
            More(bills.Count);
        }
        else
        {
            rows.Children.Add(Heading(Tr("История семьи")));
            if(state.History.Length==0)rows.Children.Add(Empty("Clock",Tr("Изменений пока нет")));
            foreach(var activity in state.History.Take(limit))
            {
                var time=DateTimeOffset.FromUnixTimeSeconds(activity.Time).ToLocalTime();
                string title=ActivityLabel(activity.Operation);
                var name=state.Lines.FirstOrDefault(x=>x.Id==activity.Subject)?.Name;
                if(name!=null&&!prefs.Privacy)title+=" · "+name;
                var icon=state.People.FirstOrDefault(p=>p.Id==activity.Author) is {} person?
                    Portrait(state,person):Badge("UserRound",muted);
                rows.Children.Add(Across("Auto,11,*",icon,Gap(),Col(3,T(title,14,ink,560,true),
                    T(Who(state,activity.Author)+" · "+time.ToString("g",Locale),12,muted))));
            }
            More(state.History.Length);
        }
        body.Children.Add(Card(rows));
        return body;

        Control Remove(FamilyLine item)=>edit?IconBtn("Trash2",()=>Ask(Tr("Удалить запись?"),
            Fmt("«{0}» будет удалена и на связанных устройствах.",item.Name),Tr("Удалить"),
            ()=>InFamily(board,()=>board.DeleteLine(item.Id))),Tr("Удалить"),null,muted,33):Gap();
        void More(int count){if(count>limit)rows.Children.Add(Soft(Tr("Показать ещё"),()=>{limit+=60;Refresh();}));}
        void Shift(int n)
        {
            var d=familyMonth.AddMonths(n);
            if(d.Year is >=1900 and <=9998){familyMonth=d;Refresh();}
        }
    }

    void SharedInput(FamilyBoard board,bool expense)
    {
        if(board.Home is not {} displayed)return;
        var name=Input("","",140);name.Name="SharedLine";
        var value=Input("","0",17);value.Name="SharedAmount";
        var date=new CalendarDatePicker{SelectedDate=familyMonth.Year==Today.Year&&familyMonth.Month==Today.Month?Today:familyMonth,
            HorizontalAlignment=H.Stretch,DisplayDateStart=new DateTime(1900,1,1),DisplayDateEnd=new DateTime(9998,12,31)};
        var body=Col(12,Field(Tr("Название"),name));
        if(expense){body.Children.Add(Field(Tr("Сумма, ")+displayed.Currency,value));body.Children.Add(Field(Tr("Дата"),date));}
        body.Children.Add(T(Tr("Запись увидят все участники семьи."),13,muted,450,true));
        body.Children.Add(Primary(Tr("Добавить"),()=>
        {
            string label=name.Text?.Trim()??"";
            if(label.Length==0){Alert(Tr("Введите название"));return;}
            if(!expense)InFamily(board,()=>board.AddShopping(label));
            else
            {
                if(!TryAmount(value.Text,out var price)||price<=0){Alert(Tr("Введите сумму больше нуля"));return;}
                if(date.SelectedDate is not {} when){Alert(Tr("Выберите дату"));return;}
                familyMonth=new(when.Year,when.Month,1);
                InFamily(board,()=>board.AddSpending(label,price,when,displayed));
            }
        }));
        Modal(expense?Tr("Общий расход"):Tr("Добавить покупку"),body);
    }

    void SharedBudget(FamilyBoard board,Household state)
    {
        var limit=Input(state.Limit.ToString("0.##",Locale),"0",17);
        var unit=Select(Units,Array.IndexOf(Units,state.Currency));
        unit.IsEnabled=!state.Lines.Any(x=>x.Amount>0);
        Modal(Tr("Семейный бюджет"),Col(13,Field(Tr("Лимит на месяц"),limit),Field(Tr("Валюта"),unit),
            T(Tr("Этот лимит повторяется каждый месяц. Укажите 0, чтобы отключить его."),13,muted,450,true),
            Primary(Tr("Сохранить"),()=>{
                if(!TryAmount(limit.Text,out var value)){Alert(Tr("Проверьте сумму и остаток."));return;}
                InFamily(board,()=>board.SetBudget(value,Units[unit.SelectedIndex],state));
            },"Check")));
    }

    void ChooseAvatar(FamilyBoard board,Household state)
    {
        var me=state.People.First(x=>x.Id==board.Seat);
        var options=Portraits.Select((color,i)=>(Control)Tap(Center(Portrait(state,me with{Avatar=i})),
            ()=>InFamily(board,()=>board.Avatar(i)),i==me.Avatar?smallBg:field,64,3,15,Tr("Аватар")+" "+(i+1))).ToArray();
        Modal(Tr("Аватар"),Col(9,Equal(7,options[..4]),Equal(7,options[4..])));
    }

    void ShareDetails(FamilyBoard board,Entry item,string owner,string key,string currency,Action edit)
    {
        if(board!=family.Board||board.Home is not {} state)return;
        var paid=state.Payments.FirstOrDefault(x=>x.Owner==owner&&x.Key==key&&x.Term==item.Date&&
            x.Amount==item.Amount&&x.Period==item.Period&&x.Currency==currency&&item.Active);
        var people=state.People;
        var allocation=Household.Split(item.Amount,paid?.Participants??people.Select(p=>p.Id));
        var summary=Col(11,T(SharedMoney(item.Amount,currency)+" · "+Unit(item),18,accent,620,true),
            T(Tr("Стоимость делится поровну между участниками. Округление учитывает каждую копейку."),13,muted,450,true));
        bool can=board.CanEdit&&!board.AwaitingConfirmation&&item.Active;
        var by=Select([Tr("Ещё не оплачено"),..people.Select(p=>Who(state,p.Id))],
            paid==null?0:Array.FindIndex(people,p=>p.Id==paid.PaidBy)+1);
        by.IsEnabled=can;
        summary.Children.Add(Field(Tr("Кто оплатил"),by));
        if(can)summary.Children.Add(Soft(Tr("Отметить оплату"),()=>
        {
            string person=by.SelectedIndex<=0?"":people[by.SelectedIndex-1].Id;
            if(person==(paid?.PaidBy??"")){HideModal();return;}
            InFamily(board,()=>board.MarkPaid(owner,key,item.Date,person));
        }));
        summary.Children.Add(Rule());
        foreach(var p in people)
        {
            if(!allocation.ContainsKey(p.Id))continue;
            bool payer=paid?.PaidBy==p.Id;
            var repaid=paid?.Repaid.Contains(p.Id)==true;
            var badge=payer?Tr("Оплачено"):paid==null?Tr("Доля"):repaid?Tr("Возвращено"):Tr("К возврату");
            var row=Across("Auto,10,*,Auto",Portrait(state,p),Gap(),InfoText(Who(state,p.Id),badge),
                T(SharedMoney(allocation[p.Id],currency),14,ink,580));
            if(can&&paid!=null&&!payer&&(family.Host||board.Seat==paid.PaidBy||board.Seat==p.Id))
                summary.Children.Add(Tap(Across("*,Auto",row,Glyph(repaid?"CircleCheck":"CheckSquare",repaid?green:muted,19)),
                    ()=>InFamily(board,()=>board.Reimburse(owner,key,item.Date,p.Id,!repaid)),null,55,0,10,Tr("Изменить статус возврата")));
            else summary.Children.Add(row);
        }
        summary.Children.Add(T(Tr("Отметки об оплате действуют для текущего срока. Записи в личных кошельках не создаются."),13,muted,450,true));
        if(board.CanEdit||board.Seat==owner)summary.Children.Add(Primary(Tr("Изменить подписку"),edit,"Pencil"));
        Modal(item.Name,summary);
        openPayment=(board,owner,key,Quote(state,item,owner,key,currency));
    }

    // Close only when this bill, its distribution or the access rights change.
    // An unrelated grocery checkmark should not interrupt the payment picker.
    static string Quote(Household state,Entry item,string owner,string key,string currency)
    {
        var payment=state.Payments.FirstOrDefault(x=>x.Owner==owner&&x.Key==key);
        return string.Join("\n",item.Name,item.Amount.ToString(CultureInfo.InvariantCulture),currency,
            item.Date,item.Active,item.Period,payment?.PaidBy,string.Join(",",payment?.Repaid??[]),
            string.Join(",",state.People.Select(p=>p.Id+(p.Edit?"+":"-"))));
    }

    (FamilyBoard Board,string Owner,string Key,string Quote)? openPayment;
}
