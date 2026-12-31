// SPDX-License-Identifier: GPL-3.0-only
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace MiHomeHub.Mobile;

// 不另起调度器。仅当桌面端存在已启用的定时或联动时，维持同一进程运行。
[Service(Name = "io.mearc.mihomehub.climate.HubService", Exported = false,
    ForegroundServiceType = ForegroundService.TypeConnectedDevice)]
public sealed class HubService : Service
{
    private const string ChannelId = "mihomehub-timers";
    private static bool _requested;
    private readonly CancellationTokenSource _stop = new();

    internal static void Sync(Context context, bool needed)
    {
        if (_requested == needed) return;
        using var intent = new Intent(context, typeof(HubService));
        try
        {
            if (needed) _requested = context.StartForegroundService(intent) != null;
            else { context.StopService(intent); _requested = false; }
        }
        catch (Java.Lang.Exception ex) { Android.Util.Log.Warn("MiHomeHub", ex.ToString()); }
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        var manager = (NotificationManager)GetSystemService(NotificationService)!;
        manager.CreateNotificationChannel(new NotificationChannel(ChannelId, "定时与本地联动", NotificationImportance.Low));
        using var open = new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var tap = PendingIntent.GetActivity(this, 0, open, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var notification = new Notification.Builder(this, ChannelId).SetSmallIcon(Resource.Drawable.hub)!
            .SetContentTitle("MiHomeHub")!.SetContentText("定时与本地联动正在运行")!
            .SetOngoing(true)!.SetOnlyAlertOnce(true)!.SetContentIntent(tap)!.Build();
        StartForeground(126, notification!);
        _requested = true;
        _ = WatchAsync(_stop.Token);
        return StartCommandResult.Sticky;
    }

    private async Task WatchAsync(CancellationToken ct)
    {
        try
        {
            do
            {
                await Task.Delay(TimeSpan.FromSeconds(15), ct);
            } while (await MainActivity.Desktop.HasActiveTimersAsync(ct));
            StopSelf();
        }
        catch (System.OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { Android.Util.Log.Warn("MiHomeHub", ex.ToString()); StopSelf(); }
    }

    public override void OnDestroy()
    {
        _requested = false;
        _stop.Cancel();
        base.OnDestroy();
    }
}
