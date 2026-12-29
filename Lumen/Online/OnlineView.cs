using static Lumen.L10n;

namespace Lumen;

public sealed partial class LumenView
{
    readonly CloudSync cloud;
    TextBlock? cloudLabel;

    Control ServerSetup(out TextBox address,out TextBox setup)
    {
        address=Input("","https://sync.example.org",180);
        address.Name="RelayAddress";
        setup=Secret("RelaySetup",256);
        return Col(10,Field(Tr("Адрес сервера Люмена"),address),Field(Tr("Ключ создания"),setup),
            T(Tr("Нужен собственный сервер Люмена с HTTPS. Получите ключ у его администратора. Приложение не сохраняет этот ключ."),13,muted,450,true));
    }

    void OnlinePanel()
    {
        var label=cloudLabel=T(Tr(cloud.Status),15,accent,580,true);
        var body=Col(12,label,T(Tr("Для ваших устройств в разных сетях. Журнал и профиль шифруются до отправки. Личный код L2 открывает доступ ко всем записям. Не передавайте его семье."),14,muted,450,true));
        if(!cloud.Enabled)
        {
            var code=Input("","L2 https://…",360);code.TextWrapping=TextWrapping.Wrap;code.Name="CloudCode";
            var server=ServerSetup(out var address,out var setup);
            async void Connect(bool create)
            {
                if(cloud.Enabled)return;
                body.IsEnabled=false;
                try
                {
                    if(create)await cloud.CreateAsync(address.Text??"",setup.Text??"");
                    else await cloud.JoinAsync(code.Text??"");
                    setup.Text=code.Text="";
                    if(!closed&&cloudLabel==label)OnlinePanel();
                }
                catch(Exception e){if(!closed)Alert(Tr(e.Message));}
                finally{body.IsEnabled=true;}
            }
            body.Children.Add(Field(Tr("Код для второго устройства"),code));
            body.Children.Add(ScanButtons(QrSource.Cloud));
            body.Children.Add(Primary(Tr("Подключиться"),()=>Connect(false),"Cloud"));
            body.Children.Add(Rule());
            body.Children.Add(T(Tr("Создать подключение"),16,ink,610));
            body.Children.Add(server);
            body.Children.Add(Soft(Tr("Создать код L2"),()=>Connect(true)));
        }
        else
        {
            if(cloud.Code.Length>0)
            {
                body.Children.Add(Soft(Tr("Показать код L2"),OnlineCode));
                body.Children.Add(Soft(Tr("Синхронизировать сейчас"),cloud.Wake));
            }
            body.Children.Add(Soft(Tr("Отключить и забыть связь"),()=>
                Ask(Tr("Отключить связь?"),cloud.Owner?
                    Tr("Серверная копия останется доступна по коду. После отключения вы потеряете право удалить её с этого устройства."):
                    Tr("Записи останутся на устройствах. Для нового сопряжения понадобится код."),
                    Tr("Отключить"),cloud.Disconnect)));
            if(cloud.Owner)body.Children.Add(Link(Tr("Удалить копию с сервера"),()=>
                Ask(Tr("Удалить копию с сервера?"),
                    Tr("Код L2 перестанет работать на всех устройствах. Локальные данные сохранятся."),
                    Tr("Удалить"),RemoveServerCopy)));
        }
        Modal(Tr("Через интернет"),body);
    }

    async void RemoveServerCopy()
    {
        try{await cloud.DeleteAsync();if(!closed){Refresh();Alert(Tr("Серверная копия удалена"));}}
        catch(Exception){if(!closed)Alert(Tr(RelayAccess.Unavailable));}
    }

    void OnlineCode()
    {
        if(!cloud.Enabled||cloud.Code=="")return;
        var code=Input(cloud.Code,"",360);code.IsReadOnly=true;code.TextWrapping=TextWrapping.Wrap;
        using var buffer=new MemoryStream(App.QrCode(cloud.Code));
        async void Copy()
        {
            try
            {
                var clip=TopLevel.GetTopLevel(this)?.Clipboard??throw new IOException();
                await clip.SetTextAsync(cloud.Code);
                Alert(Tr("Код скопирован"));
            }
            catch{Alert(Tr("Выделите код и скопируйте вручную"));}
        }
        Modal(Tr("Код для второго устройства"),Col(12,
            T(Tr("Код даёт доступ к вашим данным. Используйте его только на собственных устройствах."),14,coral,480,true),
            Center(new Image{Source=new Bitmap(buffer),Width=240,Height=240}),code,Soft(Tr("Скопировать код"),Copy),
            Link(Tr("Назад"),OnlinePanel)));
    }
}
