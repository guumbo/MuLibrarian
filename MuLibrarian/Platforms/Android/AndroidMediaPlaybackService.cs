using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using System.Runtime.Versioning;

namespace MuLibrarian;

[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
public sealed class AndroidMediaPlaybackService : Service
{
    internal const string StartAction = "MuLibrarian.action.START_PLAYBACK";
    internal const string StopAction = "MuLibrarian.action.STOP_PLAYBACK";
    internal const string TrackTitleExtra = "MuLibrarian.extra.TRACK_TITLE";
    internal const string PerformerExtra = "MuLibrarian.extra.PERFORMER";

    private const string ChannelId = "music_playback";
    private const int NotificationId = 1001;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        if (intent?.Action == StopAction)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(24))
                StopForeground(StopForegroundFlags.Remove);
            else
                StopForeground(true);
            StopSelf(startId);
            return StartCommandResult.NotSticky;
        }

        var title = intent?.GetStringExtra(TrackTitleExtra);
        var performer = intent?.GetStringExtra(PerformerExtra);
        Notification notification;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            CreateNotificationChannel();
            notification = BuildNotification(title, performer);
        }
        else
            notification = BuildLegacyNotification(title, performer);

        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            StartForegroundForMediaPlayback(notification);
        else
            StartForeground(NotificationId, notification);

        return StartCommandResult.Sticky;
    }

    [SupportedOSPlatform("android29.0")]
    private void StartForegroundForMediaPlayback(Notification notification) =>
        StartForeground(NotificationId, notification, ForegroundService.TypeMediaPlayback);

    [SupportedOSPlatform("android26.0")]
    private void CreateNotificationChannel()
    {
        var manager = GetSystemService(NotificationService) as NotificationManager
            ?? throw new InvalidOperationException("The Android notification service is unavailable.");
        manager.CreateNotificationChannel(new NotificationChannel(
            ChannelId,
            "Music playback",
            NotificationImportance.Low)
        {
            Description = "Shows the track currently playing."
        });
    }

    [SupportedOSPlatform("android26.0")]
    private Notification BuildNotification(string? title, string? performer)
    {
        var packageName = PackageName;
        var launchIntent = packageName is null ? null : PackageManager?.GetLaunchIntentForPackage(packageName);
        PendingIntent? contentIntent = null;
        if (launchIntent is not null)
        {
            launchIntent.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
            contentIntent = PendingIntent.GetActivity(
                this,
                0,
                launchIntent,
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        }

        var builder = new Notification.Builder(this, ChannelId);
        builder.SetSmallIcon(MuLibrarian.Resource.Mipmap.appicon)
            .SetContentTitle(string.IsNullOrWhiteSpace(title) ? "μLibrarian" : title)
            .SetContentText(string.IsNullOrWhiteSpace(performer) ? "Playing music" : performer)
            .SetCategory(Notification.CategoryTransport)
            .SetVisibility(NotificationVisibility.Public)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true);
        if (contentIntent is not null)
            builder.SetContentIntent(contentIntent);
        return builder.Build();
    }

    private Notification BuildLegacyNotification(string? title, string? performer)
    {
        var packageName = PackageName;
        var launchIntent = packageName is null ? null : PackageManager?.GetLaunchIntentForPackage(packageName);
        PendingIntent? contentIntent = null;
        if (launchIntent is not null)
        {
            launchIntent.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
            contentIntent = PendingIntent.GetActivity(this, 0, launchIntent, PendingIntentFlags.UpdateCurrent);
        }

#pragma warning disable CA1422
        var builder = new Notification.Builder(this);
#pragma warning restore CA1422
        builder.SetSmallIcon(MuLibrarian.Resource.Mipmap.appicon)
            .SetContentTitle(string.IsNullOrWhiteSpace(title) ? "μLibrarian" : title)
            .SetContentText(string.IsNullOrWhiteSpace(performer) ? "Playing music" : performer)
            .SetCategory(Notification.CategoryTransport)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true);
        if (contentIntent is not null)
            builder.SetContentIntent(contentIntent);
        return builder.Build();
    }
}

internal static class AndroidMediaPlaybackServiceController
{
    public static void Start(string title, string performer)
    {
        var context = Android.App.Application.Context;
        var intent = new Intent(context, typeof(AndroidMediaPlaybackService));
        intent.SetAction(AndroidMediaPlaybackService.StartAction);
        intent.PutExtra(AndroidMediaPlaybackService.TrackTitleExtra, title);
        intent.PutExtra(AndroidMediaPlaybackService.PerformerExtra, performer);

        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
                StartForegroundService(context, intent);
            else
                context.StartService(intent);
        }
        catch (Java.Lang.SecurityException ex)
        {
            throw new InvalidOperationException("Android could not start background music playback.", ex);
        }
        catch (Android.App.ForegroundServiceStartNotAllowedException ex)
        {
            throw new InvalidOperationException("Android did not allow background music playback to start.", ex);
        }
    }

    [SupportedOSPlatform("android26.0")]
    private static void StartForegroundService(Context context, Intent intent) =>
        context.StartForegroundService(intent);

    public static void Stop()
    {
        var context = Android.App.Application.Context;
        var intent = new Intent(context, typeof(AndroidMediaPlaybackService));
        intent.SetAction(AndroidMediaPlaybackService.StopAction);
        context.StartService(intent);
    }
}
