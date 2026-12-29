using static Lumen.L10n;

namespace Lumen;

public sealed partial class LumenView
{
    void PlanEdit(string kind,Entry? old=null)
    {
        if(kind=="repeat"){Edit(kind,old);return;}
        bool wallet=kind=="wallet",transfer=kind=="move",goal=kind=="goal",budget=kind=="budget",debt=kind=="debt";
        if(transfer&&!all.Any(e=>e.Kind=="wallet"))
        {
            Modal(Tr("Перевод"),Col(15,T(Tr("Для перевода нужен второй кошелёк."),14,muted,450,true),
                Primary(Tr("Новый кошелёк"),()=>PlanEdit("wallet"))));
            return;
        }
        var when=page==4?date:budget?month:goal||debt?Today.AddMonths(1):Today;
        var item=old?.Copy()??new Entry{Kind=kind,Date=Iso(when)};
        var name=Input(item.Name,goal?Tr("На что вы копите?"):debt?Tr("Имя или организация"):Tr("Название"));
        name.Name="PlanName";
        string Num(decimal amount)=>amount.ToString("0.##",Locale);
        var amount=Input(old==null&&!wallet?"":Num(item.Amount),Num(0),18);
        amount.Name="PlanAmount";
        var progress=Input(Num(item.Progress),"0",18);
        progress.Name="PlanProgress";
        var plan=Input(Num(item.Plan),"0",18);
        plan.Name="PlanContribution";
        var dt=new CalendarDatePicker{SelectedDate=Date(item),SelectedDateFormat=CalendarDatePickerFormat.Short,
            DisplayDateStart=new DateTime(1900,1,1),DisplayDateEnd=new DateTime(9998,12,31),
            HorizontalAlignment=H.Stretch,MinWidth=0,MinHeight=43,CornerRadius=new(10),
            Background=B(field),Foreground=B(ink),Padding=new(10,8)};
        var type=Select([Tr("Я должен"),Tr("Мне должны")],item.Type=="in"?1:0);
        var source=WalletPicker(item.Wallet,out var from);
        var target=WalletPicker(item.Destination,out var to);
        if(old==null&&target.ItemCount>1)target.SelectedIndex=1;
        string[] categories=Categories("out");
        var category=Select([..categories.Select(CategoryText),Tr("+ Своя категория")],old==null?0:CategoryIndex(categories,item.Category));
        var custom=Input("",Tr("Новая категория"),120);
        custom.IsVisible=false;
        category.SelectionChanged+=(_,_)=>custom.IsVisible=category.SelectedIndex==categories.Length;
        var note=Input(item.Note,Tr("Необязательно"),5000);
        note.TextWrapping=TextWrapping.Wrap;note.AcceptsReturn=true;note.Height=65;
        var form=Col(12);
        if(debt)form.Children.Add(Field(Tr("Тип долга"),type));
        if(!budget&&!transfer)form.Children.Add(Field(debt?Tr("Кому или от кого"):Tr("Название"),name));
        if(budget)
        {
            form.Children.Add(Field(Tr("Категория"),category));form.Children.Add(custom);
            form.Children.Add(T(Tr("Лимит действует с выбранного месяца. Чтобы сохранить историю, добавьте новый лимит на другой месяц."),13,muted,450,true));
        }
        if(transfer)
        {
            form.Children.Add(Field(Tr("Откуда"),source));
            form.Children.Add(Field(Tr("Куда"),target));
        }
        form.Children.Add(Field((wallet?Tr("Начальный остаток"):goal?Tr("Нужно накопить"):Tr("Сумма"))+" · "+currency,amount));
        if(goal||debt)
        {
            form.Children.Add(Field(goal?Tr("Уже отложено"):Tr("Уже возвращено"),progress));
            if(goal)form.Children.Add(Field(Tr("План до зарплаты"),plan));
            form.Children.Add(T(goal?Tr("Сбережения остаются в кошельках. Вычитаем их из свободных денег."):
                Tr("Остаток долга учитывается в прогнозе. Перевод денег внесите отдельной операцией."),13,muted,450,true));
        }
        form.Children.Add(Field(goal||debt?Tr("Срок"):budget?Tr("Начало действия"):Tr("Дата"),dt));
        form.Children.Add(Field(Tr("Заметка"),note));

        void Save()
        {
            if(dt.SelectedDate is not {} picked){Alert(Tr("Выберите дату"));return;}
            string number=amount.Text?.Trim()??"";
            bool negative=wallet&&number.StartsWith('-');
            if(!TryAmount(negative?number[1..]:number,out decimal value)||!wallet&&value<=0)
            {Alert(wallet?Tr("Проверьте начальный остаток."):Tr("Введите сумму больше нуля"));return;}
            item.Amount=negative?-value:value;
            item.Date=Iso(budget?new DateTime(picked.Year,picked.Month,1):picked);
            item.Note=note.Text?.Trim()??"";
            item.Name=name.Text?.Trim()??"";
            if(transfer)
            {
                item.Wallet=from();item.Destination=to();
                item.Name=Tr("Перевод");
            }
            if(debt||goal)
            {
                if(!TryAmount(progress.Text,out var done)||!TryAmount(plan.Text,out var reserve))
                {Alert(Tr("Проверьте сумму и остаток."));return;}
                item.Progress=done;item.Plan=goal?reserve:0;
                if(debt)item.Type=type.SelectedIndex==1?"in":"out";
            }
            if(budget)
            {
                item.Category=custom.IsVisible?custom.Text?.Trim()??"":categories[category.SelectedIndex];
                if(item.Category.Length==0){Alert(Tr("Укажите категорию"));return;}
                item.Name=item.Category;
            }
            if(item.Name.Length==0){Alert(Tr("Введите название"));return;}
            ledger.SaveEdit(item,old);
            if(budget||transfer||wallet)month=new DateTime(picked.Year,picked.Month,1);
            HideModal();Refresh();Alert(Tr("Сохранено"));
        }
        form.Children.Add(Primary(old==null?Tr("Добавить"):Tr("Сохранить"),Save,"Check"));
        if(old!=null)form.Children.Add(Link(Tr("Удалить"),()=>
            Ask(Tr("Удалить запись?"),Fmt("«{0}» будет удалена и на связанных устройствах.",budget?CategoryText(old.Category):transfer?Tr("Перевод"):old.Name),
                Tr("Удалить"),()=>ledger.DeleteEdit(old))));
        Modal(kind switch {"budget"=>Tr("Лимит"),"wallet"=>Tr("Кошелёк"),"move"=>Tr("Перевод"),"debt"=>Tr("Долг"),_=>Tr("Цель")},form);
    }
}
