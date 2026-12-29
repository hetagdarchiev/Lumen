using System.Net;
using System.Text.Json;
using Avalonia.Platform.Storage;
using static Lumen.L10n;

namespace Lumen;

public static partial class NativeFeatures
{
    public static Action? LanguageChanged { get; set; }
    public static Func<bool>? GetAutoStart { get; set; }
    public static Action<bool>? SetAutoStart { get; set; }
    public static Func<bool>? GetTray { get; set; }
    public static Action<bool>? SetTray { get; set; }
    public static bool Desktop { get; set; }
}

// The only update URL opened by the app is the repository's fixed release page.
// A response may suggest a version number, never a download URL or executable.
public static class ReleaseCheck
{
    public static readonly Uri Page=new("https://github.com/hetagdarchiev/Lumen/releases/latest");
    public static readonly Version Current=Version.Parse(typeof(ReleaseCheck).Assembly.GetName().Version!.ToString(3));
    const string Endpoint="https://api.github.com/repos/hetagdarchiev/Lumen/releases/latest";
    const int Limit=256*1024;
    public static Version Parse(ReadOnlyMemory<byte> response)
    {
        if(response.Length>Limit)throw new InvalidDataException();
        using var doc=JsonDocument.Parse(response,new(){MaxDepth=20});
        if(doc.RootElement.ValueKind!=JsonValueKind.Object||
            !doc.RootElement.TryGetProperty("tag_name",out var tag)||tag.ValueKind!=JsonValueKind.String||
            (doc.RootElement.TryGetProperty("draft",out var draft)&&draft.ValueKind!=JsonValueKind.False)||
            (doc.RootElement.TryGetProperty("prerelease",out var pre)&&pre.ValueKind!=JsonValueKind.False))
            throw new InvalidDataException();
        return ParseVersion(tag.GetString()!);
    }
    static Version ParseVersion(string value)
    {
        if(value.StartsWith('v'))value=value[1..];
        if(value.Length>30||!Version.TryParse(value,out var version)||version.Build<0||version.Revision>=0||version.ToString()!=value)
            throw new InvalidDataException();
        return version;
    }
    public static Version ParseLocation(string? location)
    {
        const string prefix="https://github.com/hetagdarchiev/Lumen/releases/tag/";
        if(location==null||!location.StartsWith(prefix,StringComparison.Ordinal))throw new InvalidDataException();
        return ParseVersion(location[prefix.Length..]);
    }
    public static async Task<Version> Latest(CancellationToken cancel)
    {
        using var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false};
        using var http=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=Limit};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Lumen/"+Current);
        // A HEAD request usually identifies the stable tag without reading the full release
        // or consuming the public REST quota shared by everyone on the same network.
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(12));
        using var head=new HttpRequestMessage(HttpMethod.Head,Page);
        using var page=await http.SendAsync(head,HttpCompletionOption.ResponseHeadersRead,limit.Token).ConfigureAwait(false);
        if(page.StatusCode==HttpStatusCode.Found)return ParseLocation(page.Headers.Location?.OriginalString);
        if(page.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented))
            throw new HttpRequestException();
        // Keep the REST endpoint as a fallback for servers that do not return a HEAD redirect.
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response=await http.GetAsync(Endpoint,limit.Token).ConfigureAwait(false);
        if(response.StatusCode!=HttpStatusCode.OK)throw new HttpRequestException();
        return Parse(await response.Content.ReadAsByteArrayAsync(limit.Token).ConfigureAwait(false));
    }
}

public sealed partial class LumenView
{
    string UpdateFile=>Path.Combine(dataFolder,"updates.enabled");
    bool AutoUpdate=>File.Exists(UpdateFile);
    Version? newer;
    bool checking;
    readonly CancellationTokenSource updateLifetime=new();
    DateTime nextCheck;
    void CheckIfDue()
    {
        var now=DateTime.UtcNow;
        if(StoreEdition.Enabled || !NativeFeatures.Desktop || now<nextCheck || closed || hostRoot?.Locked==true)return;
        nextCheck=now.AddDays(1);
        if(!AutoUpdate)return;
        var last=File.GetLastWriteTimeUtc(UpdateFile);
        if(last<=now && now-last<TimeSpan.FromDays(1)){nextCheck=last.AddDays(1);return;}
        CheckUpdates();
    }
    async void CheckUpdates(TextBlock? status=null)
    {
        if(StoreEdition.Enabled || checking || closed)return;
        checking=true;
        if(status!=null)status.Text=Tr("Проверяем обновления…");
        try
        {
            if(AutoUpdate)
            {
                nextCheck=DateTime.UtcNow.AddDays(1);
                File.SetLastWriteTimeUtc(UpdateFile,DateTime.UtcNow);
            }
            var latest=await ReleaseCheck.Latest(updateLifetime.Token);
            if(closed)return;
            newer=latest>ReleaseCheck.Current?latest:null;
            if(newer!=null)
            {
                string message=Fmt("Доступна версия {0}",latest);
                if(status!=null)status.Text=message;
                else if(AutoUpdate && hostRoot?.Locked!=true)Alert(message+" · "+Tr("Настройки"),6500);
            }
            else if(status!=null)status.Text=Tr("Установлена актуальная версия.");
            if(page==6)Refresh();
        }
        catch(Exception){if(!closed && status!=null)status.Text=Tr("Не удалось проверить обновления. Попробуйте позже.");}
        finally{checking=false;}
    }
    async void ReleasePage()
    {
        if(StoreEdition.Enabled)return;
        try
        {
            if(TopLevel.GetTopLevel(this) is {} top && await top.Launcher.LaunchUriAsync(ReleaseCheck.Page))return;
        }
        catch { }
        Alert(ReleaseCheck.Page.ToString(),7000);
    }
    Control LocalToggle(string label,bool value,Action<bool> apply)
    {
        bool changing=false;
        var toggle=new ToggleSwitch{IsChecked=value,OffContent="",OnContent="",Width=54,MinWidth=0,VerticalAlignment=V.Center};
        toggle.IsCheckedChanged+=(_,_)=>{
            if(changing)return;
            changing=true;
            try {apply(toggle.IsChecked==true);}
            catch {toggle.IsChecked=toggle.IsChecked!=true;Alert(Tr("Не удалось сохранить настройки."));}
            finally{changing=false;}
        };
        return Across("*,Auto",T(label,14.5,ink,490,true),toggle);
    }
    void VersionsPanel()
    {
        var status=T(newer!=null?Fmt("Доступна версия {0}",newer):Fmt("Установлена версия {0}",ReleaseCheck.Current),15,accent,600,true);
        var body=StoreEdition.Enabled?Col(11,status,
            T(Tr("Обновления этой версии устанавливаются через Microsoft Store."),14,muted,450,true)):Col(11,status,
            T(Tr("Проверка обращается к GitHub. Личные записи остаются на устройстве. Новую версию вы устанавливаете самостоятельно."),14,muted,450,true),
            Primary(Tr("Проверить обновления"),()=>CheckUpdates(status),"Download"),
            Soft(Tr("Открыть релизы на GitHub"),ReleasePage));
        if(NativeFeatures.Desktop)
        {
            if(!StoreEdition.Enabled)body.Children.Add(LocalToggle(Tr("Проверять раз в сутки"),AutoUpdate,on=>{
                if(on){File.WriteAllText(UpdateFile,"1");CheckUpdates(status);}
                else File.Delete(UpdateFile);
            }));
            body.Children.Add(Rule());
            if(NativeFeatures.GetTray is {} tray && NativeFeatures.SetTray is {} setTray)
                body.Children.Add(LocalToggle(Tr("При сворачивании убирать в трей"),tray(),setTray));
            if(!StoreEdition.Enabled && NativeFeatures.GetAutoStart is {} startup && NativeFeatures.SetAutoStart is {} setStartup)
                body.Children.Add(LocalToggle(Tr("Запускать при входе в Windows"),startup(),setStartup));
            body.Children.Add(T(Tr("Горячие клавиши в приложении"),15,ink,610,true));
            string key=OperatingSystem.IsMacOS()?"⌘":"Ctrl + ";
            foreach(var pair in new[]{("N",Tr("Расход")),("T",Tr("Задача")),("B",Tr("Подписки")),("R",Tr("Распознать чек")),("L",Tr("Заблокировать сейчас"))})
                body.Children.Add(Across("*,Auto",T(pair.Item2,14,muted,480,true),T(key+pair.Item1,14,accent,600)));
        }
        body.Children.Add(Soft(Tr("Политика конфиденциальности"),async()=>{
            if(!await StoreEdition.OpenPolicy(this))Alert(StoreEdition.Policy.AbsoluteUri,8000);
        }));
        if(StoreEdition.Enabled)body.Children.Add(Soft(Tr("Отозвать согласие и выйти"),()=>{
            Modal(Tr("Отозвать согласие и выйти"),Col(12,
                T(Tr("Люмен закроется. Журнал останется на устройстве. После повторного согласия ранее настроенная синхронизация возобновится."),15,ink,490,true),
                Primary(Tr("Отозвать согласие и выйти"),()=>{
                    try{StoreEdition.Withdraw();(TopLevel.GetTopLevel(this) as Window)?.Close();}
                    catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Alert(Tr("Не удалось сохранить настройки."));}
                },"Lock"),Soft(Tr("Отмена"),HideModal)));
        }));
        body.Children.Add(Soft(Tr("Сохранить лицензии компонентов"),()=>
        {
            using var stream=typeof(ReleaseCheck).Assembly.GetManifestResourceStream("Lumen.notices.txt");
            if(stream==null){Alert(Tr("Не удалось прочитать файл."));return;}
            using var reader=new StreamReader(stream);
            using var license=typeof(ReleaseCheck).Assembly.GetManifestResourceStream("Lumen.license.txt");
            using var mit=new StreamReader(license!);
            SaveFile("txt",mit.ReadToEnd()+"\n\n"+reader.ReadToEnd());
        }));
        Modal(Tr("Приложение и обновления"),body);
    }
}
