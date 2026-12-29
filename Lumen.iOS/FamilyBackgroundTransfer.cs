using System;
using System.Diagnostics;
using Avalonia.Controls.ApplicationLifetimes;
using Foundation;
using UIKit;

namespace Lumen.iOS;

// Only finish edits already in flight. UIKit may refuse or expire this request
// at any time. A listening socket never requests time on its own.
sealed class FamilyBackgroundTransfer : IDisposable
{
    static readonly TimeSpan Limit = TimeSpan.FromSeconds(7);
    readonly NSObject[] observers;
    bool requested;
    Action? finish;

    public FamilyBackgroundTransfer()
    {
        observers =
        [
            UIApplication.Notifications.ObserveWillResignActive(TryBegin),
            UIApplication.Notifications.ObserveDidEnterBackground(TryBegin),
            UIApplication.Notifications.ObserveWillEnterForeground((_, _) => finish?.Invoke()),
            UIApplication.Notifications.ObserveDidBecomeActive((_, _) =>
            {
                finish?.Invoke();
                requested = false;
            }),
            UIApplication.Notifications.ObserveWillTerminate((_, _) => finish?.Invoke())
        ];
    }

    void TryBegin(object? sender, NSNotificationEventArgs args)
    {
        if (requested || Avalonia.Application.Current?.ApplicationLifetime is not
            ISingleViewApplicationLifetime { MainView: LumenView view } || !view.FamilyTransferPending) return;
        requested = true;

        // Notifications, the scheduled timer and UIKit's expiration handler
        // all run on the main thread. Each request ends its own identifier once.
        var app = UIApplication.SharedApplication;
        var identifier = UIApplication.BackgroundTaskInvalid;
        NSTimer? timer = null;
        bool ended = false;
        void End()
        {
            if (ended) return;
            ended = true;
            finish = null;
            timer?.Invalidate();
            timer?.Dispose();
            if (identifier != UIApplication.BackgroundTaskInvalid) app.EndBackgroundTask(identifier);
        }

        var clock = Stopwatch.StartNew();
        identifier = app.BeginBackgroundTask("Lumen.FamilyEdit", End);
        if (identifier == UIApplication.BackgroundTaskInvalid) return;
        if (ended)
        {
            app.EndBackgroundTask(identifier);
            return;
        }
        finish = End;
        timer = NSTimer.CreateRepeatingScheduledTimer(0.25, _ =>
        {
            if (clock.Elapsed >= Limit || !view.FamilyTransferPending) End();
        });
    }

    public void Dispose()
    {
        finish?.Invoke();
        foreach (var observer in observers) observer.Dispose();
    }
}
