using System;
using System.Collections.Generic;
using System.Globalization;

namespace Lumen;

// Frozen reference for recognising the original 1.0–2.0 sample rows during
// migration. New journals never insert these. Screenshot tests reuse the data.
internal static class LegacyExamples
{
    internal static IReadOnlyList<Entry> Rows(DateTime today)
    {
        var rows = new List<Entry>(121);
        static string Iso(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        void Add(Entry e)
        {
            e.Id = "demo-" + (rows.Count + 1).ToString(CultureInfo.InvariantCulture);
            rows.Add(e);
        }

        int[] income = [68000,87500,79500,116000,101500,132500,113000,148000,128500,139000,124000,162500];
        int[] expenses = [34500,49800,38000,69500,55700,81800,60200,83400,74500,96700,83900,69320];
        for (int j = 0; j < 12; j++)
        {
            var month = new DateTime(today.Year, today.Month, 1).AddMonths(j - 11);
            int last = j == 11 ? today.Day : 28;
            int rent = expenses[j] / 1000 * 500;
            int extra = j == 11 ? 22500 : (int)Math.Round(income[j] * 0.16m / 500, MidpointRounding.AwayFromZero) * 500;
            void Transaction(int day, string type, string category, string name, int amount) => Add(new Entry
            {
                Kind = "tx", Name = name, Type = type, Category = category, Amount = amount,
                Date = Iso(month.AddDays(Math.Clamp(day, 1, last) - 1))
            });
            Transaction(3, "in", "Зарплата", "Зарплата", income[j] - extra);
            Transaction(4, "out", "Жильё", "Аренда квартиры", rent);
            Transaction(7, "out", "Продукты", "Продукты на неделю", 7800);
            Transaction(10, "out", "Транспорт", "Проездной", 2500);
            Transaction(12, "out", "Покупки", "Покупки для дома", expenses[j] - rent - 7800 - 2500 - 2350 - 480 - 760);
            Transaction(last - 2, "out", "Транспорт", "Такси", 760);
            Transaction(last - 1, "in", "Фриланс", "Дизайн проекта", extra);
            Transaction(last, "out", "Кафе и рестораны", "Кофейня", 480);
            Transaction(last, "out", "Продукты", "Супермаркет", 2350);
        }

        void Subscription(string name, int amount, int offset, string action, string period = "month") => Add(new Entry
        {
            Kind = "subs", Name = name, Amount = amount, Date = Iso(today.AddDays(offset)), Anchor = today.AddDays(offset).Day,
            Action = action, Period = period
        });
        Subscription("Spotify Premium", 299, 1, "renew");
        Subscription("YouTube Premium", 399, 4, "decide");
        Subscription("iCloud+", 149, 7, "renew");
        Subscription("Кинопоиск", 399, 11, "cancel");
        Subscription("Figma", 12000, 19, "decide", "year");

        void Task(string name, string time, int offset, string priority = "normal", bool done = false) => Add(new Entry
        {
            Kind = "tasks", Name = name, Time = time, Date = Iso(today.AddDays(offset)),
            Priority = priority, Done = done
        });
        Task("Проверить бюджет", "10:00", 0, "normal", true);
        Task("Созвон с командой", "12:30", 0, "high");
        Task("Оплатить интернет", "15:00", 0);
        Task("Тренировка", "19:00", 0, "low");
        Task("Купить продукты", "18:30", 1);
        Task("Забрать заказ", "14:00", 2);
        Task("Отправить отчёт", "11:30", 4, "high");
        Task("Проверить подписки", "", 6);
        return rows;
    }
}
