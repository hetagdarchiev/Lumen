namespace Lumen;

/// <summary>One opt-in family session per process. The Android service and the UI
/// always share the same ledger, including when Android restores the service first.</summary>
public abstract class FamilyBackground
{
    public static FamilyBackground? Current { get; set; }
    public static bool Supported => Current != null;
    public static bool Enabled => Current?.running == true;
    public static bool Pending => Current?.pending == true;
    public static Task SetEnabledAsync(bool enable) =>
        Current?.ChangeAsync(enable) ?? Task.FromException(new PlatformNotSupportedException());

    public Ledger Ledger { get; }
    public FamilyHub Hub { get; }
    public bool Visible { get; private set; }
    public event Action? Changed;
    bool running, pending;

    protected FamilyBackground(string folder, LocalVault? vault=null)
    {
        Ledger = new Ledger(folder,vault);
        Hub = new FamilyHub(folder, Ledger);
        Hub.Left += Stop;
    }

    protected abstract Task StartAsync(string group);
    protected abstract void RequestStop();
    public abstract void LanguageChanged();

    async Task ChangeAsync(bool enable)
    {
        if(pending || running == enable)return;
        if(!enable){Stop();return;}
        if(!Hub.Active || !Visible)throw new InvalidOperationException("Сначала подключитесь к семье.");
        pending=true;
        Changed?.Invoke();
        try { await StartAsync(Hub.GroupId); }
        finally { pending=false; Changed?.Invoke(); }
    }

    public void SetVisible(bool visible)
    {
        if(Visible==visible)return;
        Visible=visible;
        Apply();
    }

    protected void SetRunning(bool value)
    {
        if(running==value)return;
        running=value;
        Apply();
    }

    void Apply()
    {
        if(running || Visible)Hub.Wake();
        else Hub.Pause();
        Changed?.Invoke();
    }

    protected void Stop()
    {
        try { RequestStop(); }
        finally { SetRunning(false); }
    }
}
