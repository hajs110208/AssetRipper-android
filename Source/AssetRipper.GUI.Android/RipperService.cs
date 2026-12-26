using Android.Content;
using Android.Content.PM;
using Android.OS;
using AssetRipper.GUI.Web;

namespace AssetRipper.GUI.Android;

/// <summary>
/// Keeps the process alive, so that long exports continue while the app is in the background.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeSpecialUse)]
[MetaData("android.app.PROPERTY_SPECIAL_USE_FGS_SUBTYPE", Value = "Extraction of user selected files, which can take a long time")]
internal sealed class RipperService : Service
{
	private const int NotificationId = 1;
	private const string ChannelId = "processing";
	private const string QuitAction = "quit";

	private PowerManager.WakeLock? wakeLock;

	public override IBinder? OnBind(Intent? intent) => null;

	public override void OnCreate()
	{
		base.OnCreate();
		NotificationChannel channel = new(ChannelId, GetString(Resource.String.notification_channel), NotificationImportance.Low);
		GetNotificationManager().CreateNotificationChannel(channel);

		PowerManager power = (PowerManager)GetSystemService(PowerService)!;
		wakeLock = power.NewWakeLock(WakeLockFlags.Partial, "AssetRipper:processing");
		wakeLock!.SetReferenceCounted(false);

		Notification notification = CreateNotification(HostIntegration.IsBusy);
		if (OperatingSystem.IsAndroidVersionAtLeast(34))
		{
			StartForeground(NotificationId, notification, ForegroundService.TypeSpecialUse);
		}
		else
		{
			StartForeground(NotificationId, notification);
		}
		HostIntegration.BusyChanged += OnBusyChanged;
	}

	public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
	{
		if (intent?.Action == QuitAction)
		{
			Quit();
		}
		return StartCommandResult.NotSticky;
	}

	public override void OnTaskRemoved(Intent? rootIntent)
	{
		// A running export continues and can be cancelled from the notification.
		if (!HostIntegration.IsBusy)
		{
			Quit();
		}
	}

	public override void OnDestroy()
	{
		HostIntegration.BusyChanged -= OnBusyChanged;
		wakeLock?.Release();
		base.OnDestroy();
	}

	private void Quit()
	{
		MainActivity.Current?.FinishAndRemoveTask();
		StopForeground(StopForegroundFlags.Remove);
		StopSelf();
		Process.KillProcess(Process.MyPid());
	}

	private void OnBusyChanged(bool busy)
	{
		if (busy)
		{
			wakeLock?.Acquire();
		}
		else
		{
			wakeLock?.Release();
		}
		GetNotificationManager().Notify(NotificationId, CreateNotification(busy));
	}

	private NotificationManager GetNotificationManager() => (NotificationManager)GetSystemService(NotificationService)!;

	private Notification CreateNotification(bool busy)
	{
		PendingIntent open = PendingIntent.GetActivity(this, 0,
			new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.SingleTop), PendingIntentFlags.Immutable)!;
		PendingIntent quit = PendingIntent.GetService(this, 0,
			new Intent(this, typeof(RipperService)).SetAction(QuitAction), PendingIntentFlags.Immutable)!;

		Notification.Builder builder = new(this, ChannelId);
		builder.SetSmallIcon(Resource.Drawable.ic_notification);
		builder.SetContentTitle(GetString(busy ? Resource.String.working : Resource.String.notification_idle));
		builder.SetContentIntent(open);
		builder.SetOngoing(true);
		builder.AddAction(new Notification.Action.Builder(null, GetString(Resource.String.quit), quit).Build());
		if (busy)
		{
			builder.SetProgress(0, 0, true);
		}
		return builder.Build()!;
	}
}
