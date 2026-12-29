namespace Lumen;

public static class Alerts
{
    public static Func<List<Entry>, bool, Task<string>>? Schedule { get; set; }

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
                "renew" => "Продлить подписку",
                "cancel" => "Отменить подписку",
                _ => "Решить, продлевать ли подписку"
            };
            foreach (var days in new[] { sub.Lead, 0 }.Distinct())
            {
                var at = end.AddDays(-days).AddHours(9);
                if (at <= now) continue;
                var text = days == 0 ? $"{sub.Name} · срок истекает сегодня" : $"{sub.Name} · срок до {end:dd.MM.yyyy}";
                result.Add((at, title, text));
            }
        }
        return result.OrderBy(x => x.At).Take(60).ToArray();
    }

    public static string Status(int count) => count == 0
        ? "Уведомления включены. Ближайших напоминаний нет."
        : $"Напоминания включены. Запланировано на 09:00 — {count}.";
}
