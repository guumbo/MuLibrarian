using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using System.Runtime.Versioning;

namespace MusicPlayer;

[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeDataSync)]
public sealed class AndroidLibraryScanService : Service
{
    internal const string StartAction = "MusicPlayer.action.START_LIBRARY_SCAN";

    private const string ChannelId = "library_scan";
    private const int NotificationId = 1002;
    private PowerManager.WakeLock? _wakeLock;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        Notification notification;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            CreateNotificationChannel();
            notification = BuildNotification();
        }
        else
            notification = BuildLegacyNotification();

        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            StartForegroundForDataSync(notification);
        else
            StartForeground(NotificationId, notification);

        AcquireWakeLock();
        return StartCommandResult.NotSticky;
    }

    [SupportedOSPlatform("android29.0")]
    private void StartForegroundForDataSync(Notification notification) =>
        StartForeground(NotificationId, notification, ForegroundService.TypeDataSync);

    [SupportedOSPlatform("android26.0")]
    private void CreateNotificationChannel()
    {
        var manager = GetSystemService(NotificationService) as NotificationManager
            ?? throw new InvalidOperationException("The Android notification service is unavailable.");
        manager.CreateNotificationChannel(new NotificationChannel(
            ChannelId,
            "Library scan",
            NotificationImportance.Low)
        {
            Description = "Keeps the music library scan running while the screen is locked."
        });
    }

    [SupportedOSPlatform("android26.0")]
    private Notification BuildNotification()
    {
        var builder = new Notification.Builder(this, ChannelId);
        builder.SetSmallIcon(MuLibrarian.Resource.Mipmap.appicon)
            .SetContentTitle("Scanning music library")
            .SetContentText("The scan will continue while the screen is locked.")
            .SetCategory(Notification.CategoryProgress)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true);
        return builder.Build();
    }

    private Notification BuildLegacyNotification()
    {
#pragma warning disable CA1422
        var builder = new Notification.Builder(this);
#pragma warning restore CA1422
        builder.SetSmallIcon(MuLibrarian.Resource.Mipmap.appicon)
            .SetContentTitle("Scanning music library")
            .SetContentText("The scan will continue while the screen is locked.")
            .SetOngoing(true)
            .SetOnlyAlertOnce(true);
        return builder.Build();
    }

    private void AcquireWakeLock()
    {
        var powerManager = GetSystemService(PowerService) as PowerManager
            ?? throw new InvalidOperationException("The Android power service is unavailable.");
        var wakeLock = _wakeLock ??= powerManager.NewWakeLock(WakeLockFlags.Partial, $"{PackageName}:LibraryScan")
            ?? throw new InvalidOperationException("Android could not create the library-scan wake lock.");
        if (!wakeLock.IsHeld)
            wakeLock.Acquire();
    }

    private void ReleaseWakeLock()
    {
        if (_wakeLock?.IsHeld == true)
            _wakeLock.Release();
        _wakeLock?.Dispose();
        _wakeLock = null;
    }

    public override void OnDestroy()
    {
        ReleaseWakeLock();
        base.OnDestroy();
    }
}

internal static class AndroidLibraryScanServiceController
{
    public static void Start()
    {
        var context = Android.App.Application.Context;
        var intent = new Intent(context, typeof(AndroidLibraryScanService));
        intent.SetAction(AndroidLibraryScanService.StartAction);
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
                StartForegroundService(context, intent);
            else
                context.StartService(intent);
        }
        catch (Java.Lang.SecurityException ex)
        {
            throw new InvalidOperationException("Android could not start the foreground library scan.", ex);
        }
        catch (Android.App.ForegroundServiceStartNotAllowedException ex)
        {
            throw new InvalidOperationException("Android did not allow the library scan to continue in the background.", ex);
        }
    }

    [SupportedOSPlatform("android26.0")]
    private static void StartForegroundService(Context context, Intent intent) =>
        context.StartForegroundService(intent);

    public static void Stop()
    {
        var context = Android.App.Application.Context;
        var intent = new Intent(context, typeof(AndroidLibraryScanService));
        context.StopService(intent);
    }
}
