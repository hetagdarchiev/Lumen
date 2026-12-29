using System;
using System.Globalization;
using System.IO;

namespace Lumen;

public sealed class Entry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Kind { get; set; } = "tx";
    public string Name { get; set; } = "";
    public string Date { get; set; } = Iso(DateTime.Today);
    public string Type { get; set; } = "out";
    public string Category { get; set; } = "Другое";
    public string Note { get; set; } = "";
    public string Time { get; set; } = "";
    public string Period { get; set; } = "month";
    public string Action { get; set; } = "decide";
    public string Priority { get; set; } = "normal";
    public bool Done { get; set; }
    public bool Active { get; set; } = true;
    public decimal Amount { get; set; }
    public int Lead { get; set; } = 3;
    public int Anchor { get; set; }
    // The original, unassigned wallet always exists and is represented by "".
    public string Wallet { get; set; } = "";
    public string Destination { get; set; } = "";
    public decimal Progress { get; set; }
    public decimal Plan { get; set; }

    public Entry Copy() => (Entry)MemberwiseClone();
    public decimal Monthly => Period switch
    {
        "week" => Amount * 52m / 12m,
        "quarter" => Amount / 3m,
        "year" => Amount / 12m,
        _ => Amount
    };

    public string NextDate
    {
        get
        {
            DateTime d = Day();
            try
            {
                if (Period == "week") return Iso(d.AddDays(7));
                var month = d.AddMonths(Period switch { "year" => 12, "quarter" => 3, _ => 1 });
                int day = Math.Min(Anchor is >= 1 and <= 31 ? Anchor : d.Day,
                    DateTime.DaysInMonth(month.Year, month.Month));
                return Iso(new DateTime(month.Year, month.Month, day));
            }
            catch (ArgumentOutOfRangeException ex)
            {
                throw new InvalidDataException("Проверьте дату записи.", ex);
            }
        }
    }

    internal static string Iso(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private DateTime Day()
    {
        if (!DateTime.TryParseExact(Date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var day) || day.Year < 1900)
            throw new InvalidDataException("Проверьте дату записи.");
        return day;
    }

    internal static bool ValidId(string id) =>
        id is { Length: > 0 and <= 128 } && id.AsSpan().IndexOfAnyExcept(
            "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-".AsSpan()) < 0;

    // Canonical storage ignores editor fields that do not belong to this kind.
    internal void Validate()
    {
        var day = Day();
        if (!ValidId(Id) || Kind is not ("subs" or "tasks" or "tx" or "wallet" or "move" or
                "repeat" or "budget" or "goal" or "debt"))
            throw new InvalidDataException("Неверный тип или идентификатор записи.");
        if (Kind == "tx" && string.IsNullOrWhiteSpace(Name)) Name = Category;
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 300)
            throw new InvalidDataException("Введите название длиной до 300 символов.");
        if (Kind != "subs" && Note is null or { Length: > 5000 })
            throw new InvalidDataException("Заметка не должна превышать 5000 символов.");
        if (Kind == "wallet" && (Amount is < -999999999.99m or > 999999999.99m || decimal.Round(Amount, 2) != Amount))
            throw new InvalidDataException("Проверьте начальный остаток.");
        if (Kind is not ("tasks" or "wallet") && (Amount is < 0.01m or > 999999999.99m || decimal.Round(Amount, 2) != Amount))
            throw new InvalidDataException("Введите сумму от 0,01 до 999 999 999,99.");
        if (Kind is "tx" or "repeat" or "debt" && Type is not ("in" or "out") ||
            Kind is "tx" or "repeat" or "budget" && (string.IsNullOrWhiteSpace(Category) || Category.Length > 120))
            throw new InvalidDataException("Проверьте тип операции и категорию.");
        if (Kind is "tx" or "repeat" or "move" or "subs" && Wallet != "" && !ValidId(Wallet) ||
            Kind == "move" && (Wallet == Destination || Destination != "" && !ValidId(Destination)))
            throw new InvalidDataException("Выберите разные кошельки.");
        if (Kind is "goal" or "debt" && (Progress < 0 || Progress > Amount || decimal.Round(Progress,2) != Progress) ||
            Kind == "goal" && (Plan < 0 || Plan > Amount - Progress || decimal.Round(Plan,2) != Plan))
            throw new InvalidDataException("Проверьте сумму и остаток.");
        if (Kind == "tasks" && (Priority is not ("normal" or "high" or "low") ||
            (Time != "" && !TimeOnly.TryParseExact(Time, "HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _))))
            throw new InvalidDataException("Проверьте приоритет и время задачи.");
        if (Kind is "subs" or "repeat")
        {
            if (Period is not ("month" or "week" or "quarter" or "year") ||
                Action is not ("decide" or "renew" or "cancel") || Anchor is < 0 or > 31 || Lead is < 0 or > 90)
                throw new InvalidDataException("Проверьте период, действие и срок напоминания о подписке.");
            if (Anchor == 0) Anchor = day.Day;
        }
    }
}

public sealed class Profile
{
    public string Name { get; set; } = "";
    public string Currency { get; set; } = "RUB";
    public string Accent { get; set; } = "mint";
    public string Theme { get; set; } = "dark";
    public bool Compact { get; set; }
    public bool Privacy { get; set; }
    public bool Wallpaper { get; set; } = true;
    public bool Demo { get; set; }
    public int Payday { get; set; } = 1;

    public Profile Copy() => (Profile)MemberwiseClone();

    internal void Validate()
    {
        if (Name == null || Name.Length > 120 || Theme is not ("dark" or "light" or "auto" or "oled") ||
            Payday is < 1 or > 31 ||
            Accent is not ("mint" or "blue" or "lilac" or "amber" or "rose" or "jade" or "sky" or "peach") &&
                !(Accent is { Length: 7 } && Accent[0] == '#' && Accent.AsSpan(1).IndexOfAnyExcept("0123456789ABCDEFabcdef") < 0) ||
            Currency is not ("RUB" or "USD" or "EUR" or "KZT" or "BYN" or "UAH" or "GEL" or "UZS" or
                "GBP" or "JPY" or "CNY" or "MXN" or "INR" or "TRY" or "BRL" or "CAD" or "AUD"))
            throw new InvalidDataException("Проверьте имя, валюту и оформление в профиле.");
    }
}
