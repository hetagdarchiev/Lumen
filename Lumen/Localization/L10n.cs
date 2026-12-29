using System.Globalization;
using System.Text.Json;

namespace Lumen;

/// <summary>One UI language per app process. The ledger, backups and network messages remain language-independent.</summary>
public static class L10n
{
    public static readonly string[] Codes = ["ru", "en", "zh", "es", "ja"];
    public static readonly string[] Names = ["Русский", "English", "简体中文", "Español", "日本語"];
    static readonly string[] Cultures = ["ru-RU", "en-US", "zh-CN", "es-ES", "ja-JP"];
    static readonly string SystemLanguage = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
    public static string Code { get; private set; } = "ru";
    public static CultureInfo Locale { get; private set; } = CultureInfo.GetCultureInfo("ru-RU");
    static IReadOnlyDictionary<string,string> translations = new Dictionary<string,string>();

    static IReadOnlyDictionary<string,string> Load(string code)
    {
        if (code == "ru") return new Dictionary<string,string>();
        using var stream = typeof(L10n).Assembly.GetManifestResourceStream("Lumen.strings." + code + ".json")
            ?? throw new InvalidDataException("Translation missing: " + code);
        using var doc = JsonDocument.Parse(stream);
        return doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);
    }

    public static void Initialize(string folder)
    {
        string file = Path.Combine(folder, "language.txt");
        string code = SystemLanguage;
        try { if (File.Exists(file)) code = File.ReadAllText(file).Trim(); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Activate(Array.IndexOf(Codes, code) < 0 ? "ru" : code);
    }

    public static void Set(string folder, string code)
    {
        if (!Codes.Contains(code)) throw new ArgumentOutOfRangeException(nameof(code));
        string path = Path.Combine(folder, "language.txt");
        LocalVault.WriteAtomic(path,System.Text.Encoding.UTF8.GetBytes(code));
        Activate(code);
    }

    static void Activate(string code)
    {
        if (Code != code) translations = Load(code);
        Locale = CultureInfo.GetCultureInfo(Cultures[Array.IndexOf(Codes, code)]);
        Code = code;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = Locale;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = Locale;
    }

    public static string Tr(string key) => translations.TryGetValue(key, out string? text) ? text : key;

    // Keep family currencies explicit. In a private wallet the symbol follows
    // the UI language's convention. Only presentation is rounded.
    public static string Price(decimal value,string unit,bool iso=false)
    {
        decimal rounded=decimal.Round(value,2,MidpointRounding.AwayFromZero);
        string amount=Math.Abs(rounded).ToString(rounded==decimal.Truncate(rounded)?"#,##0":"#,##0.00",Locale);
        bool prefix=!iso && Code is "en" or "zh" or "ja" && unit is not ("Br" or "сум" or "UZS") &&
            (unit.Length==1 || unit.EndsWith('$') || unit.EndsWith('¥'));
        return (rounded<0?Locale.NumberFormat.NegativeSign:"")+(prefix?unit+amount:amount+" "+unit);
    }
    public static string Fmt(string key, params object[] args) => string.Format(Locale, Tr(key), args);

    public static string LocalStatus(string status)
    {
        const string prefix = "Подключено устройств: ";
        const string retry = " Повторная попытка…";
        if (status.StartsWith(prefix, StringComparison.Ordinal))
            return Fmt("Подключено устройств: {0}", status[prefix.Length..]);
        if (status.EndsWith(retry, StringComparison.Ordinal))
            return Tr(status[..^retry.Length]) + Tr(retry);
        return Tr(status);
    }

    public static string DisplayDate(DateTime date, bool year)
    {
        string pattern = Code switch
        {
            "zh" or "ja" => year ? "yyyy年M月d日" : "M月d日",
            "es" => year ? "d 'de' MMMM 'de' yyyy" : "d 'de' MMMM",
            "en" => year ? "MMMM d, yyyy" : "MMMM d",
            _ => year ? "d MMMM yyyy" : "d MMMM"
        };
        return date.ToString(pattern, Locale);
    }

    public static string MonthTitle(DateTime date) => Code is "zh" or "ja"
        ? date.ToString("yyyy年M月", Locale)
        : Locale.TextInfo.ToTitleCase(date.ToString("MMMM yyyy", Locale));

    public static string ChartDay(DateTime d, string month) => Code switch
    {
        "zh" or "ja" => d.ToString("M'/'d", Locale),
        "en" => month + " " + d.Day,
        _ => d.Day + " " + month.ToLower(Locale)
    };
}
