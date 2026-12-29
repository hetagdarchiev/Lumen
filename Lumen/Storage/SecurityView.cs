using static Lumen.L10n;
using Avalonia.VisualTree;
using System.Security.Cryptography;

namespace Lumen;

public sealed partial class LumenView
{
    TextBox Secret(string name,int max=128)
    {
        var box=Input("","",max);
        box.Name=name;
        box.PasswordChar='●';
        return box;
    }

    void Security()
    {
        if(ledger.Vault is not {} vault || hostRoot==null)return;
        var body=Col(10,T(vault.RequiresPin ? Tr("Записи зашифрованы. Для входа нужен PIN или пароль.") :
            vault.DeviceBound ? Tr("Записи зашифрованы ключом устройства. Добавьте PIN для блокировки входа.") :
            Tr("Ключ хранится рядом с данными. Установите PIN или пароль, чтобы защитить его."),
            14,muted,470,true));
        body.Children.Add(Primary(vault.RequiresPin? Tr("Изменить PIN или пароль"):Tr("Установить PIN или пароль"),()=>ChangePin(false),"LockKeyhole"));
        if(vault.RequiresPin)
        {
            body.Children.Add(Soft(Tr("Заблокировать сейчас"),hostRoot.Lock));
            int[] seconds=[15,60,120,300,900];
            var delay=Select([Tr("15 секунд"),Tr("1 минута"),Tr("2 минуты"),Tr("5 минут"),Tr("15 минут")],
                Array.IndexOf(seconds,hostRoot.Timeout));
            delay.SelectionChanged+=(_,_)=>{
                if(delay.SelectedIndex<0)return;
                try { hostRoot.SetTimeout(seconds[delay.SelectedIndex]); }
                catch { Alert(Tr("Не удалось сохранить настройки.")); }
            };
            body.Children.Add(Field(Tr("Блокировка при бездействии"),delay));
            if(NativeFeatures.Biometrics is {} auth)
            {
                bool active=false, available=false;
                try{active=auth.Enrolled;available=auth.Available;}catch{}
                if(active)body.Children.Add(Soft(Tr("Отключить биометрию"),()=>{
                    try{auth.Forget();Security();}catch{Alert(Tr("Не удалось сохранить настройки."));}
                }));
                else if(available)body.Children.Add(Soft(Tr("Включить биометрию"),EnrollBiometric));
                else body.Children.Add(T(Tr("Добавьте отпечаток пальца или лицо в настройках устройства."),13,muted,450,true));
            }
            body.Children.Add(T(Tr("Код защищает вход. Уведомления скрывают названия. Уже включённый семейный обмен может продолжаться при заблокированном экране."),13,muted,450,true));
            body.Children.Add(Link(Tr("Отключить код"),()=>ChangePin(true)));
        }
        Modal(Tr("Безопасность"),body);
    }

    void ChangePin(bool disable)
    {
        var vault=ledger.Vault!;
        var old=Secret("PreviousPin");
        var next=Secret("NewPin");
        var again=Secret("ConfirmPin");
        var body=Col(12);
        if(vault.RequiresPin)body.Children.Add(Field(Tr("Текущий PIN или пароль"),old));
        if(!disable)
        {
            body.Children.Add(Field(Tr("Новый PIN или пароль"),next));
            body.Children.Add(Field(Tr("Повторите код"),again));
            body.Children.Add(T(Tr("Минимум 6 цифр. Для более надёжной защиты используйте фразу от 10 символов. Без кода и резервной копии восстановить данные будет нельзя."),14,muted,450,true));
        }
        else body.Children.Add(T(Tr("После отключения кода любой, кто может открыть приложение, увидит ваши записи."),14,muted,450,true));
        async void Save()
        {
            if(!body.IsEnabled)return;
            string prior=old.Text??"", value=next.Text??"";
            if(!disable && (!LocalVault.ValidPin(value) || again.Text!=value))
            {
                Alert(Tr(!LocalVault.ValidPin(value)?"Введите минимум 6 цифр или фразу от 10 символов.":"Коды не совпадают."));return;
            }
            body.IsEnabled=false;
            try
            {
                // Invalidate the optional biometric wrapper before changing the primary credential.
                if(vault.RequiresPin && NativeFeatures.Biometrics is { Enrolled:true } auth)
                {
                    if(!await Task.Run(()=>vault.CheckPin(prior)))throw new CryptographicException();
                    auth.Forget();
                }
                await Task.Run(()=>vault.SetPin(prior,disable?null:value));
                old.Text=next.Text=again.Text="";
                lastSchedule="";
                Alerts.Private=vault.RequiresPin||prefs.Privacy;
                Refresh();
                if(hostRoot?.Locked!=true){Security();Alert(Tr("Настройки сохранены"));}
            }
            catch(CryptographicException){Alert(Tr("Неверный код или данные повреждены."));}
            catch(Exception){Alert(Tr("Не удалось сохранить настройки."));}
            finally {body.IsEnabled=true;}
        }
        body.Children.Add(Primary(disable?Tr("Отключить код"):Tr("Сохранить"),Save,"Check"));
        Modal(Tr("Безопасность"),body);
    }

    void EnrollBiometric()
    {
        if(NativeFeatures.Biometrics is not {} auth||ledger.Vault is not {} vault)return;
        var code=Secret("BiometricPin");
        var body=Col(13,Field(Tr("Текущий PIN или пароль"),code),
            T(Tr("После включения приложение можно открыть с помощью биометрии, зарегистрированной на этом устройстве."),14,muted,450,true));
        async void Start()
        {
            if(!body.IsEnabled)return;
            body.IsEnabled=false;
            byte[]? data=null;
            string pin=code.Text??"";
            code.Text="";
            try
            {
                data=await Task.Run(()=>vault.ForBiometrics(pin));
                if(hostRoot?.Locked==true)return;
                await auth.EnrollAsync(data);
                if(hostRoot?.Locked!=true)Security();
            }
            catch(CryptographicException){Alert(Tr("Неверный код или данные повреждены."));}
            catch(OperationCanceledException){Alert(Tr("Вход отменён"));}
            catch{Alert(Tr("Биометрия недоступна. Введите PIN или пароль."));}
            finally
            {
                if(data!=null)CryptographicOperations.ZeroMemory(data);
                body.IsEnabled=true;
            }
        }
        body.Children.Add(Primary(Tr("Включить"),Start,"Check"));
        Modal(Tr("Биометрия"),body);
    }

    void Backup(string? encrypted=null)
    {
        bool saving=encrypted==null;
        var password=Secret("BackupPassword",256);
        var again=Secret("BackupRepeat",256);
        var body=Col(12,Field(Tr("Пароль резервной копии"),password));
        if(saving)
        {
            body.Children.Add(Field(Tr("Повторите пароль"),again));
            body.Children.Add(T(Tr("Не менее 10 символов. Сохраните пароль отдельно. В копию входят личные записи и профиль без кодов синхронизации."),14,muted,450,true));
        }
        async void Run()
        {
            if(!body.IsEnabled)return;
            var secret=password.Text??"";
            if(saving && secret.Length<10){Alert(Tr("Используйте пароль от 10 символов."));return;}
            if(saving && secret!=again.Text){Alert(Tr("Коды не совпадают."));return;}
            body.IsEnabled=false;
            try
            {
                string result=await Task.Run(()=>saving ? LocalVault.ProtectBackup(ledger.Export(),secret)
                    : LocalVault.OpenBackup(encrypted!,secret));
                if(!body.IsAttachedToVisualTree()||hostRoot?.Locked==true)return;
                password.Text=again.Text="";
                if(saving)SaveFile("lumen",result);
                else ConfirmImport(result);
            }
            catch(CryptographicException){Alert(Tr("Неверный пароль или копия повреждена."));}
            catch(Exception ex){Alert(ex.Message);}
            finally {body.IsEnabled=true;}
        }
        body.Children.Add(Primary(saving?Tr("Сохранить"):Tr("Открыть"),Run,"LockKeyhole"));
        if(saving)body.Children.Add(Link(Tr("Экспорт без пароля"),()=>Ask(Tr("Экспорт без пароля"),
            Tr("Копия JSON будет содержать ваши записи в открытом виде. Храните её в защищённом месте."),
            Tr("Сохранить"),()=>SaveFile("json",ledger.Export()))));
        Modal(Tr("Зашифрованная копия"),body);
    }

    void ConfirmImport(string json) => Ask(Tr("Импортировать данные?"),
        Tr("Записи из копии объединятся с вашими записями и будут доступны связанным устройствам."),
        Tr("Загрузить"),()=>{ledger.Import(json);Alert(Tr("Данные загружены"));});
}
