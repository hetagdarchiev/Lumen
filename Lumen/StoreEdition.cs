using static Lumen.L10n;

namespace Lumen;

// Only the MSIX entry point supplies this root. An unpackaged copy cannot
// silently fall back to another installation's journal or consent.
public static class StoreEdition
{
    public static string? LocalState
    {
        get=>ProfileDirectory.StoreRoot;
        set=>ProfileDirectory.StoreRoot=value;
    }
    public static bool Enabled=>LocalState!=null;
    const string ConsentVersion="lumen-finance-1";
    static string Marker=>Path.Combine(ProfileDirectory.Open(),"finance-consent.txt");
    public static Uri Policy=>new("https://github.com/hetagdarchiev/Lumen/blob/main/docs/"+
        (Code=="ru"?"PRIVACY.ru.md":"PRIVACY.md"));

    public static bool Accepted()
    {
        if(!Enabled)return false;
        try { return File.Exists(Marker) && new FileInfo(Marker).Length<64 && File.ReadAllText(Marker)==ConsentVersion; }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return false;}
    }

    public static void Withdraw()
    {
        if(Enabled)File.Delete(Marker);
    }

    public static async Task<bool> OpenPolicy(Control view)
    {
        try { return TopLevel.GetTopLevel(view) is {} top && await top.Launcher.LaunchUriAsync(Policy); }
        catch {return false;}
    }

    public static Control Consent(Action accept,Action decline)
    {
        if(!Enabled)throw new InvalidOperationException();
        var directory=ProfileDirectory.Open();
        Initialize(directory);
        var text=Brush.Parse("#F2F6FB");
        var dim=Brush.Parse("#B7C7DA");
        var accent=Brush.Parse("#60E7CE");
        var body=new StackPanel{Spacing=16};
        var card=new Border{Child=body,Padding=new Thickness(28),CornerRadius=new CornerRadius(24),
            MaxWidth=550,HorizontalAlignment=H.Stretch,VerticalAlignment=V.Center,Margin=new Thickness(16),
            Background=Brush.Parse("#142132"),BorderBrush=Brush.Parse("#384F64"),BorderThickness=new(1)};
        var scroll=new ScrollViewer{Content=card,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        bool completed=false;
        void Draw()
        {
            body.Children.Clear();
            TextBlock Line(string value,double size,IBrush brush,FontWeight weight=default)=>
                new(){Text=value,FontSize=size,Foreground=brush,FontWeight=weight==default?FontWeight.Normal:weight,
                    TextWrapping=TextWrapping.Wrap};
            Button ActionButton(string name,string label,bool primary=false)=>new(){
                Name=name,Content=Line(label,15,primary?Brush.Parse("#081723"):text,FontWeight.SemiBold),
                Background=primary?accent:Brush.Parse("#25364C"),Padding=new(14,12),CornerRadius=new(12),
                HorizontalAlignment=H.Stretch,HorizontalContentAlignment=H.Center
            };
            var selector=new ComboBox{ItemsSource=Names,SelectedIndex=Array.IndexOf(Codes,Code),MinWidth=140,
                HorizontalAlignment=H.Right,FontSize=14};
            selector.SelectionChanged+=(_,_)=>{
                int n=selector.SelectedIndex;
                if(n<0||Codes[n]==Code||completed)return;
                try { Set(directory,Codes[n]);Draw(); }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException)
                {selector.SelectedIndex=Array.IndexOf(Codes,Code);}
            };
            var name=Line("Lumen",21,accent,FontWeight.Bold);
            name.VerticalAlignment=V.Center;
            var header=new Grid{ColumnDefinitions=new("*,Auto")};
            Grid.SetColumn(selector,1);header.Children.Add(name);header.Children.Add(selector);
            body.Children.Add(header);
            body.Children.Add(Line(Tr("Ваши данные"),27,text,FontWeight.SemiBold));
            body.Children.Add(Line(Tr("Люмен обрабатывает и хранит ваши финансовые записи в зашифрованном журнале на этом устройстве для учёта и расчёта статистики."),16,text));
            body.Children.Add(Line(Tr("Синхронизация выключена по умолчанию. При подключении личных устройств передаётся весь журнал. Для семьи передаются выбранные подписки, общие покупки и семейный бюджет."),15,dim));
            body.Children.Add(Line(Tr("Вы можете отключить обмен и отозвать согласие в настройках. Локальные данные можно удалить сбросом приложения в Windows. Без согласия журнал останется закрытым."),15,dim));
            var status=Line("",14,dim);
            status.IsVisible=false;
            var privacy=ActionButton("PrivacyPolicy",Tr("Политика конфиденциальности"));
            privacy.Click+=async(_,_)=>{if(!await OpenPolicy(scroll)){status.Text=Policy.AbsoluteUri;status.IsVisible=true;}};
            var yes=ActionButton("AcceptFinance",Tr("Согласен на обработку и хранение данных"),true);
            yes.Click+=(_,_)=>{
                if(completed)return;
                try {LocalVault.WriteAtomic(Marker,System.Text.Encoding.UTF8.GetBytes(ConsentVersion));}
                catch(Exception e) when(e is IOException or UnauthorizedAccessException)
                {status.Text=Tr("Не удалось сохранить настройки.");status.IsVisible=true;return;}
                completed=true;accept();
            };
            var no=ActionButton("DeclineFinance",Tr("Выйти"));
            no.Click+=(_,_)=>{if(!completed){completed=true;decline();}};
            body.Children.Add(privacy);body.Children.Add(status);body.Children.Add(yes);body.Children.Add(no);
        }
        Draw();
        return scroll;
    }
}
