using static Lumen.L10n;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Foundation;
using UserNotifications;

namespace Lumen.iOS;

internal static class PhoneAlerts
{
    static readonly SemaphoreSlim Gate = new(1, 1);
    public static async Task<ScheduleResult> ScheduleAsync(List<Entry> items, bool ask)
    {
        await Gate.WaitAsync();
        try
        {
            var center = UNUserNotificationCenter.Current;
            if (ask)
                await center.RequestAuthorizationAsync(UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound);
            center.RemoveAllPendingNotificationRequests();
            if(Alerts.Private||items.Count==0&&!ask)center.RemoveAllDeliveredNotifications();
            if (items.Count == 0 && !ask) return new ScheduleResult(true,Tr("Напоминания отключены."));
            var settings = await center.GetNotificationSettingsAsync();
            if (settings.AuthorizationStatus != UNAuthorizationStatus.Authorized &&
                settings.AuthorizationStatus != UNAuthorizationStatus.Provisional)
                return Tr("Разрешите уведомления для Люмена в настройках iPhone.");
            var plan = Alerts.Plan(items);
            int index = 0;
            foreach (var (time, title, body) in plan)
            {
                using var parts = new NSDateComponents { Year=time.Year, Month=time.Month, Day=time.Day,
                    Hour=time.Hour, Minute=time.Minute, Second=0 };
                using var content = new UNMutableNotificationContent { Title=title, Body=body, Sound=UNNotificationSound.Default };
                using var trigger = UNCalendarNotificationTrigger.CreateTrigger(parts, false);
                using var request = UNNotificationRequest.FromIdentifier("lumen-" + index++, content, trigger);
                await center.AddNotificationRequestAsync(request);
            }
            return Alerts.Status(plan.Length);
        }
        catch { return Tr("Не удалось запланировать напоминания. Проверьте настройки iPhone."); }
        finally { Gate.Release(); }
    }
}
