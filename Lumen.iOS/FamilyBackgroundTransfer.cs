using System;
using System.Diagnostics;
using System.Collections.Generic;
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
    bool requested, wasInBackground;
    ResumeSurface? surface;
    Action? finish;
    readonly List<UIView> covers=new();

    public FamilyBackgroundTransfer()
    {
        observers =
        [
            UIApplication.Notifications.ObserveWillResignActive((sender,args)=>
            {
                if(covers.Count==0)
                    foreach(var scene in UIApplication.SharedApplication.ConnectedScenes)
                        if(scene is UIWindowScene windowScene)
                            foreach(var window in windowScene.Windows)
                            {
                                if(!window.IsKeyWindow)continue;
                                var cover=new UIView(window.Bounds) {
                                    AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight,
                                    BackgroundColor=UIColor.FromRGB(10,18,31) };
                                window.AddSubview(cover);
                                covers.Add(cover);
                            }
                TryBegin(sender,args);
            }),
            UIApplication.Notifications.ObserveDidEnterBackground((sender,args)=>
            {
                wasInBackground = true;
                NativeFeatures.Background();
                TryBegin(sender,args);
            }),
            UIApplication.Notifications.ObserveWillEnterForeground((_, _) => finish?.Invoke()),
            UIApplication.Notifications.ObserveDidBecomeActive((_, _) =>
            {
                finish?.Invoke();
                requested = false;
                if (wasInBackground && NativeFeatures.Root is { } root)
                    (surface ??= new ResumeSurface()).Refresh(root);
                wasInBackground = false;
                NativeFeatures.Foreground();
                foreach(var cover in covers){cover.RemoveFromSuperview();cover.Dispose();}
                covers.Clear();
            }),
            UIApplication.Notifications.ObserveWillTerminate((_, _) => finish?.Invoke())
        ];
    }

    void TryBegin(object? sender, NSNotificationEventArgs args)
    {
        if (requested || Avalonia.Application.Current?.ApplicationLifetime is not
            ISingleViewApplicationLifetime { MainView: SecureRoot { View: LumenView view } } || !view.FamilyTransferPending) return;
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
