using static Lumen.L10n;
namespace Lumen;

public readonly record struct ScheduleResult(bool Success,string Text)
{
    public static implicit operator ScheduleResult(string error) => new(false,error);
}

public static class Alerts
{
    public static bool Private { get; set; }
    public static Func<List<Entry>, bool, Task<ScheduleResult>>? Schedule { get; set; }

    public static (DateTime At, string Title, string Body)[] Plan(List<Entry> entries)
    {
        var now = DateTime.Now;
        var result = new List<(DateTime At, string Title, string Body)>();
        foreach (var sub in entries.Where(item => item.Kind == "subs" && item.Active))
        {
            if (!DateTime.TryParseExact(sub.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var end) || end < now.Date) continue;
            var title = sub.Action switch
            {
                "renew" => Tr("Продлить подписку"),
                "cancel" => Tr("Отменить подписку"),
                _ => Tr("Решить, продлевать ли подписку")
            };
            foreach (var days in new[] { sub.Lead, 0 }.Distinct())
            {
                var at = end.AddDays(-days).AddHours(9);
                if (at <= now) continue;
                var text = days == 0 ? Fmt("{0} · срок истекает сегодня",sub.Name) : Fmt("{0} · срок до {1}",sub.Name,end.ToString("d",Locale));
                result.Add(Private ? (at,Tr("Люмен"),Tr("Проверьте подписки")) : (at, title, text));
            }
        }
        return result.OrderBy(x => x.At).Take(60).ToArray();
    }

    public static ScheduleResult Status(int count) => new(true,count == 0
        ? Tr("Уведомления включены. Ближайших напоминаний нет.")
        : Fmt("Напоминания включены. Запланировано на 09:00 — {0}.",count));
}
