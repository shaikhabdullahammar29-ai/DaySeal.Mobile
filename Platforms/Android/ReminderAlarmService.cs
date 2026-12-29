#if ANDROID
#pragma warning disable CS8602
using System.Diagnostics.CodeAnalysis;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Media;
using Android.OS;
using AndroidX.Core.App;
using AndroidX.Core.Content;
using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;
using MediaAudioAttributes = Android.Media.AudioAttributes;
using MediaStream = Android.Media.Stream;
using Uri = Android.Net.Uri;

namespace DaySeal.Mobile.Platforms.Android.Services;

/// <summary>
/// Bounded foreground service that plays the configured alarm ringtone reliably across
/// screen lock and backgrounding (including Android 8.1 Oreo / Vivo Funtouch OS 4.0)
/// and silences playback the instant ACCEPT, SNOOZE, SKIP, DISMISS, or expiry occurs.
/// </summary>
[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
[Service(Enabled = true, Exported = false, ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
public sealed class ReminderAlarmService : Service
{
    internal const string ActionStartRing = "com.dayseal.action.START_ALARM_RING";
    internal const string ActionTestRing = "com.dayseal.action.TEST_ALARM_RING";

    private const string ExtraTaskName = "dayseal_extra_task_name";
    private const string ExtraReminderDisplay = "dayseal_extra_reminder_display";
    private const string ExtraDurationMinutes = "dayseal_extra_duration_minutes";
    private const int TestNotificationId = 999999;
    private const int TaskRingTimeoutMs = 45_000;
    private const int TestRingTimeoutMs = 15_000;

    private static readonly object StateGate = new();
    private static ReminderAlarmService? _activeInstance;
    private static int _activeTaskId;
    private static TaskCompletionSource<bool>? _foregroundConfirmedTcs;
    private static int _pendingConfirmTaskId;

    private MediaPlayer? _player;
    private AudioManager? _audioManager;
    private AudioFocusRequestClass? _audioFocusRequest;
    private PowerManager.WakeLock? _wakeLock;
    private Handler? _timeoutHandler;
    private Java.Lang.Runnable? _timeoutRunnable;
    private int _currentTaskId;
    private bool _currentIsSecond;
    private bool _currentIsTest;

    public override IBinder? OnBind(Intent? intent) => null;

    public static bool TryStartRingingAndWaitConfirmation(Context context, DaySealTask task, bool isSecond, int timeoutMs = 800)
        => TryStartWithConfirmation(task.Id, () => TryStartRinging(context, task, isSecond), timeoutMs);

    public static bool TryStartTestRingingAndWaitConfirmation(Context context, int timeoutMs = 800)
        => TryStartWithConfirmation(TestNotificationId, () => TryStartTestRinging(context), timeoutMs);

    private static bool TryStartWithConfirmation(int targetTaskId, Func<bool> startService, int timeoutMs)
    {
        if (Looper.MainLooper?.IsCurrentThread == true)
            return startService();

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (StateGate)
        {
            _pendingConfirmTaskId = targetTaskId;
            _foregroundConfirmedTcs = tcs;
        }

        if (!startService())
        {
            lock (StateGate)
            {
                if (ReferenceEquals(_foregroundConfirmedTcs, tcs))
                {
                    _foregroundConfirmedTcs = null;
                    _pendingConfirmTaskId = 0;
                }
            }
            return false;
        }

        bool confirmed = false;
        try
        {
            confirmed = tcs.Task.Wait(timeoutMs) && tcs.Task.Result;
        }
        catch { }

        lock (StateGate)
        {
            if (ReferenceEquals(_foregroundConfirmedTcs, tcs))
            {
                _foregroundConfirmedTcs = null;
                _pendingConfirmTaskId = 0;
            }
        }

        if (!confirmed)
        {
            ReminderDiagnosticLog.Warn("ReminderAlarmService",
                $"StartForeground confirmation timed out after {timeoutMs}ms for #{targetTaskId}; falling back to direct audible NotificationManager post.");
        }

        return confirmed;
    }

    public static bool TryStartRinging(Context context, DaySealTask task, bool isSecond)
    {
        try
        {
            var intent = new Intent(context, typeof(ReminderAlarmService));
            intent.SetAction(ActionStartRing);
            intent.PutExtra(AndroidReminderScheduler.ExtraTaskId, task.Id);
            intent.PutExtra(AndroidReminderScheduler.ExtraSecondReminder, isSecond);
            intent.PutExtra(ExtraTaskName, task.Name);
            intent.PutExtra(ExtraReminderDisplay, task.ReminderDisplay);
            intent.PutExtra(ExtraDurationMinutes, task.TotalDurationMinutes);

            ContextCompat.StartForegroundService(context, intent);
            return true;
        }
        catch (Exception ex)
        {
            ReminderDiagnosticLog.Warn("ReminderAlarmService",
                $"StartForegroundService unavailable ({ex.GetType().Name}: {ex.Message}); falling back to notification alert.");
            return false;
        }
    }

    public static bool TryStartTestRinging(Context context)
    {
        try
        {
            var intent = new Intent(context, typeof(ReminderAlarmService));
            intent.SetAction(ActionTestRing);
            intent.PutExtra(AndroidReminderScheduler.ExtraTaskId, TestNotificationId);
            ContextCompat.StartForegroundService(context, intent);
            return true;
        }
        catch (Exception ex)
        {
            ReminderDiagnosticLog.Warn("ReminderAlarmService",
                $"Test StartForegroundService unavailable ({ex.GetType().Name}: {ex.Message}); falling back to notification alert.");
            return false;
        }
    }

    public static void StopRinging(Context context, int? taskId = null)
    {
        try
        {
            ReminderAlarmService? instanceToStop = null;
            lock (StateGate)
            {
                if (_activeInstance != null)
                {
                    if (!taskId.HasValue || taskId.Value <= 0 || _activeTaskId == taskId.Value || _activeTaskId == 0)
                    {
                        instanceToStop = _activeInstance;
                    }
                }
            }

            instanceToStop?.StopAudioAndTimeout();

            lock (StateGate)
            {
                if (taskId.HasValue && taskId.Value > 0 && _activeTaskId > 0 && _activeTaskId != taskId.Value)
                {
                    // Another task is currently actively ringing; do not kill its foreground service.
                    return;
                }
            }

            context.StopService(new Intent(context, typeof(ReminderAlarmService)));
        }
        catch (Exception ex)
        {
            ReminderDiagnosticLog.Warn("ReminderAlarmService", $"StopRinging notice: {ex.Message}");
        }
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        var action = intent?.Action ?? ActionStartRing;
        var isTest = action == ActionTestRing;
        var taskId = isTest
            ? TestNotificationId
            : intent?.GetIntExtra(AndroidReminderScheduler.ExtraTaskId, 0) ?? 0;
        var isSecond = intent?.GetBooleanExtra(AndroidReminderScheduler.ExtraSecondReminder, false) ?? false;

        AndroidReminderScheduler.EnsureActiveChannels(this);

        // Immediately promote to foreground (required within 5s on Android 8.0+ including Vivo 1803 API 27).
        var notifId = taskId > 0 ? taskId : TestNotificationId;
        var title = isTest
            ? "DaySeal Alarm Test (Ringing)"
            : (isSecond
                ? $"DaySeal Reminder (Pending): {intent?.GetStringExtra(ExtraTaskName) ?? "Task Reminder"}"
                : $"DaySeal: {intent?.GetStringExtra(ExtraTaskName) ?? "Task Reminder"}");

        var duration = intent?.GetIntExtra(ExtraDurationMinutes, 30) ?? 30;
        var remDisplay = intent?.GetStringExtra(ExtraReminderDisplay) ?? DateTimeOffset.Now.ToLocalTime().ToString("h:mm tt");
        var body = isTest
            ? "System AlarmManager + Foreground Service ringtone active. Tap DISMISS to stop."
            : $"Scheduled {remDisplay} · {duration}m duration · Press ACCEPT to begin";

        var foregroundNotification = isTest
            ? AlarmReceiver.BuildTestNotification(this, body, ringingChannel: true)
            : AlarmReceiver.BuildTaskReminderNotification(
                this,
                notifId,
                title,
                body,
                useSilentRingingChannel: true,
                ongoingWhileRinging: true,
                quietUpdate: false,
                isSecond: isSecond);

        StartForegroundCompat(notifId, foregroundNotification);

        var ringingChannelId = AndroidReminderScheduler.GetRingingChannelId();
        var (notifEnabled, postNotif, chImp) = AndroidReminderScheduler.GetNotificationDiagnosticState(this, ringingChannelId);
        var execUtc = DateTimeOffset.UtcNow;
        var execLocal = execUtc.ToLocalTime();

        if (!notifEnabled || chImp == "None")
        {
            ReminderDiagnosticLog.Warn("F:NOTIFICATION_FAILED",
                $"kind={(isTest ? "TestAlarm" : "TaskReminder")}; taskId=#{notifId}; execLocal={execLocal:yyyy-MM-dd HH:mm:ss.fff zzz}; " +
                $"execUtc={execUtc:yyyy-MM-dd HH:mm:ss.fff}Z; apiLevel={(int)Build.VERSION.SdkInt}; notifEnabled={notifEnabled}; " +
                $"postNotif={postNotif}; channelId={ringingChannelId}; channelImp={chImp}; " +
                $"notificationManagerResult={(!notifEnabled ? "Blocked_NotificationsDisabled" : "Blocked_ChannelImportanceNone")}");
        }
        else
        {
            ReminderDiagnosticLog.Info("F:NOTIFICATION_DISPLAYED",
                $"kind={(isTest ? "TestAlarm" : "TaskReminder")}; taskId=#{notifId}; execLocal={execLocal:yyyy-MM-dd HH:mm:ss.fff zzz}; " +
                $"execUtc={execUtc:yyyy-MM-dd HH:mm:ss.fff}Z; apiLevel={(int)Build.VERSION.SdkInt}; notifEnabled={notifEnabled}; " +
                $"postNotif={postNotif}; channelId={ringingChannelId}; channelImp={chImp}; " +
                $"notificationManagerResult=Posted_FGS_StartForeground; test={isTest}; repeat={isSecond}");
        }

        TaskCompletionSource<bool>? pendingTcs = null;
        lock (StateGate)
        {
            _activeInstance = this;
            _activeTaskId = notifId;
            if (_foregroundConfirmedTcs != null && (_pendingConfirmTaskId == notifId || _pendingConfirmTaskId == 0))
            {
                pendingTcs = _foregroundConfirmedTcs;
                _foregroundConfirmedTcs = null;
                _pendingConfirmTaskId = 0;
            }
        }
        pendingTcs?.TrySetResult(true);

        _currentTaskId = notifId;
        _currentIsSecond = isSecond;
        _currentIsTest = isTest;

        if (!isTest)
        {
            if (taskId <= 0)
            {
                StopAndCleanup(repostStaticBanner: false);
                return StartCommandResult.NotSticky;
            }

            var latest = DaySealTaskStorage.Find(taskId);
            if (latest == null || latest.Done || latest.Accepted || latest.Dismissed || latest.IsMissed)
            {
                ReminderDiagnosticLog.Info("ReminderAlarmService",
                    $"Task #{taskId} no longer pending; stopping foreground service immediately.");
                StopAndCleanup(repostStaticBanner: false);
                return StartCommandResult.NotSticky;
            }
        }

        StopAudioAndTimeout();
        AcquireBoundedWakeLock(isTest ? TestRingTimeoutMs + 5000 : TaskRingTimeoutMs + 5000);

        var (soundMode, _) = DaySealTaskStorage.GetNotificationAudioPreferences();
        if (soundMode != ReminderSoundMode.Silent)
        {
            StartRingtonePlayback(soundMode);
        }

        ScheduleTimeoutStop(isTest ? TestRingTimeoutMs : TaskRingTimeoutMs);
        ReminderDiagnosticLog.Info("ReminderAlarmService",
            $"Foreground alarm ringing started for #{notifId} (test={isTest}, mode={soundMode}).");

        return StartCommandResult.NotSticky;
    }

    public override void OnDestroy()
    {
        StopAndCleanupInternal(stopForegroundAndSelf: false, repostStaticBanner: false);
        base.OnDestroy();
    }

    private void StartForegroundCompat(int notificationId, Notification notification)
    {
#pragma warning disable CA1416
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Q)
        {
            StartForeground(notificationId, notification, ForegroundService.TypeMediaPlayback);
        }
        else
        {
            StartForeground(notificationId, notification);
        }
#pragma warning restore CA1416
    }

    private void StartRingtonePlayback(ReminderSoundMode soundMode)
    {
        try
        {
            var uri = SelectRingtoneUri(soundMode);
            if (uri == null)
            {
                ReminderDiagnosticLog.Warn("ReminderAlarmService", "No ringtone URI resolved on device.");
                return;
            }

            _audioManager = GetSystemService(Context.AudioService) as AudioManager;
            RequestAlarmAudioFocus();

            var usage = soundMode == ReminderSoundMode.AlarmTone
                ? AudioUsageKind.Alarm
                : AudioUsageKind.Notification;

            var attrs = new MediaAudioAttributes.Builder()
                ?.SetUsage(usage)
                ?.SetContentType(AudioContentType.Sonification)
                ?.Build();

            var player = new MediaPlayer();
            if (attrs != null)
                player.SetAudioAttributes(attrs);

            player.SetDataSource(this, uri);
            player.Looping = soundMode == ReminderSoundMode.AlarmTone;
            player.Completion += (_, _) =>
            {
                if (!player.Looping)
                {
                    StopAndCleanup(repostStaticBanner: !_currentIsTest);
                }
            };
            player.Prepare();
            player.Start();
            _player = player;
        }
        catch (Exception ex)
        {
            ReminderDiagnosticLog.Error("ReminderAlarmService", $"MediaPlayer playback failed: {ex.Message}");
        }
    }

    private static Uri? SelectRingtoneUri(ReminderSoundMode soundMode)
    {
        var primary = soundMode == ReminderSoundMode.AlarmTone
            ? RingtoneType.Alarm
            : RingtoneType.Notification;

        return RingtoneManager.GetDefaultUri(primary)
               ?? RingtoneManager.GetDefaultUri(RingtoneType.Alarm)
               ?? RingtoneManager.GetDefaultUri(RingtoneType.Notification)
               ?? RingtoneManager.GetDefaultUri(RingtoneType.Ringtone);
    }

    private void RequestAlarmAudioFocus()
    {
        try
        {
            if (_audioManager == null) return;
#pragma warning disable CA1416
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            {
                var attrs = new MediaAudioAttributes.Builder()
                    ?.SetUsage(AudioUsageKind.Alarm)
                    ?.SetContentType(AudioContentType.Sonification)
                    ?.Build();
                var builder = new AudioFocusRequestClass.Builder(AudioFocus.GainTransient);
                if (attrs != null)
                    builder.SetAudioAttributes(attrs);
                _audioFocusRequest = builder.Build();
                if (_audioFocusRequest != null)
                    _audioManager.RequestAudioFocus(_audioFocusRequest);
            }
            else
            {
#pragma warning disable CS0618, CA1422
                _audioManager.RequestAudioFocus(null, MediaStream.Alarm, AudioFocus.GainTransient);
#pragma warning restore CS0618, CA1422
            }
#pragma warning restore CA1416
        }
        catch { }
    }

    private void AbandonAlarmAudioFocus()
    {
        try
        {
            if (_audioManager == null) return;
#pragma warning disable CA1416
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O && _audioFocusRequest != null)
            {
                _audioManager.AbandonAudioFocusRequest(_audioFocusRequest);
                _audioFocusRequest = null;
            }
            else
            {
#pragma warning disable CS0618, CA1422
                _audioManager.AbandonAudioFocus(null);
#pragma warning restore CS0618, CA1422
            }
#pragma warning restore CA1416
        }
        catch { }
    }

    private void ScheduleTimeoutStop(int timeoutMs)
    {
        _timeoutHandler = new Handler(Looper.MainLooper!);
        _timeoutRunnable = new Java.Lang.Runnable(() =>
        {
            ReminderDiagnosticLog.Info("ReminderAlarmService",
                $"Ringtone timeout ({timeoutMs / 1000}s) reached for #{_currentTaskId}; stopping audio while preserving pending banner.");
            StopAndCleanup(repostStaticBanner: !_currentIsTest);
        });
        _timeoutHandler.PostDelayed(_timeoutRunnable, timeoutMs);
    }

    private void AcquireBoundedWakeLock(int timeoutMs)
    {
        try
        {
            ReleaseWakeLock();
            var pm = GetSystemService(Context.PowerService) as PowerManager;
            _wakeLock = pm?.NewWakeLock(WakeLockFlags.Partial, "DaySeal:RingtoneServiceWakeLock");
            _wakeLock?.Acquire(timeoutMs);
        }
        catch { }
    }

    private void ReleaseWakeLock()
    {
        try
        {
            if (_wakeLock != null && _wakeLock.IsHeld)
                _wakeLock.Release();
        }
        catch { }
        _wakeLock = null;
    }

    private void StopAudioAndTimeout()
    {
        try
        {
            if (_timeoutHandler != null && _timeoutRunnable != null)
            {
                _timeoutHandler.RemoveCallbacks(_timeoutRunnable);
            }
        }
        catch { }
        _timeoutRunnable = null;
        _timeoutHandler = null;

        try
        {
            if (_player != null)
            {
                if (_player.IsPlaying)
                    _player.Stop();
                _player.Reset();
                _player.Release();
                _player.Dispose();
                _player = null;
            }
        }
        catch { }

        AbandonAlarmAudioFocus();
        ReleaseWakeLock();
    }

    private void StopAndCleanup(bool repostStaticBanner)
    {
        StopAndCleanupInternal(stopForegroundAndSelf: true, repostStaticBanner: repostStaticBanner);
    }

    private void StopAndCleanupInternal(bool stopForegroundAndSelf, bool repostStaticBanner)
    {
        StopAudioAndTimeout();

        var taskId = _currentTaskId;
        var isSecond = _currentIsSecond;
        var isTest = _currentIsTest;

        lock (StateGate)
        {
            if (ReferenceEquals(_activeInstance, this))
            {
                _activeInstance = null;
                _activeTaskId = 0;
            }
        }

        if (stopForegroundAndSelf)
        {
            try
            {
                ServiceCompat.StopForeground(this, ServiceCompat.StopForegroundRemove);
            }
            catch { }

            try
            {
                StopSelf();
            }
            catch { }
        }

        // If timed out unanswered, keep a static silent notification banner with ACCEPT visible in the shade.
        if (repostStaticBanner && !isTest && taskId > 0)
        {
            try
            {
                var task = DaySealTaskStorage.Find(taskId);
                if (task != null && !task.Done && !task.Accepted && !task.Dismissed && !task.IsMissed)
                {
                    AlarmReceiver.PostSilentReminderBanner(ApplicationContext ?? this, task, isSecond);
                }
            }
            catch (Exception ex)
            {
                ReminderDiagnosticLog.Warn("ReminderAlarmService", $"Static banner repost notice: {ex.Message}");
            }
        }
    }
}
#endif
