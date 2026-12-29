#if ANDROID
#pragma warning disable CS8602
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using Android.App;
using Android.Content;
using Android.Media;
using Android.OS;
using AndroidX.Core.App;
using AndroidX.Core.Content;
using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;
using AndroidApplication = Android.App.Application;

namespace DaySeal.Mobile.Platforms.Android.Services;

[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
public sealed class AndroidReminderScheduler : IReminderScheduler
{
    public const string ChannelPrefix = "dayseal_rem_v6";
    public const string TimerChannelPrefix = "dayseal_timer_v6";
    public const string RingingChannelPrefix = "dayseal_ringing_v1";

    internal const string ExtraTaskId = "dayseal_task_id";
    internal const string ExtraSecondReminder = "dayseal_second_reminder";
    internal const string ExtraScheduleVersion = "dayseal_schedule_version";
    internal const string ExtraTriggerAtMillis = "dayseal_trigger_at_millis";

    // Canonical single action for both initial and 5-minute repeat reminders so PendingIntent overwrites atomically
    internal const string TaskReminderAction = "com.dayseal.action.TASK_REMINDER";
    // Legacy action names retained purely to cancel any pre-upgrade orphaned alarms
    internal const string FirstReminderAction = "com.dayseal.action.FIRST_REMINDER";
    internal const string SecondReminderAction = "com.dayseal.action.SECOND_REMINDER";

    internal const string TimerCompletedAction = "com.dayseal.action.TIMER_COMPLETED";
    internal const string ExpireTaskAction = "com.dayseal.action.EXPIRE_TASK";
    internal const string TestReminderAction = "com.dayseal.action.TEST_REMINDER";

    internal const string AcceptAction = "com.dayseal.action.ACCEPT_TASK";
    internal const string SnoozeAction = "com.dayseal.action.SNOOZE_TASK";
    internal const string DismissAction = "com.dayseal.action.DISMISS_TASK";
    internal const string CompleteAction = "com.dayseal.action.COMPLETE_TASK";
    internal const string StopRingtoneAction = "com.dayseal.action.STOP_RINGTONE";
    internal const string FullScreenReminderAction = "com.dayseal.action.FULL_SCREEN_REMINDER";

    internal static int ReminderRequestCode(int taskId) => taskId;
    internal static int TimerCompleteRequestCode(int taskId) => 1_000_000 + taskId;
    internal static int AcceptRequestCode(int taskId) => 2_000_000 + taskId;
    internal static int SnoozeRequestCode(int taskId) => 3_000_000 + taskId;
    internal static int DismissRequestCode(int taskId) => 4_000_000 + taskId;
    internal static int ExpireRequestCode(int taskId) => 5_000_000 + taskId;
    internal static int OpenActivityRequestCode(int taskId) => taskId > 0 ? 6_000_000 + taskId : 999998;
    internal static int StopRingtoneRequestCode(int taskId) => 7_000_000 + taskId;
    internal static int FullScreenAlertRequestCode(int taskId) => taskId > 0 ? 8_000_000 + taskId : 999997;

    public void InitializeChannels()
    {
        try
        {
            var context = AndroidApplication.Context;
            if (context != null)
            {
                EnsureActiveChannels(context);
            }
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Warn("DAYSEAL_STARTUP", $"Notification channel init warning: {ex.Message}");
        }
    }

    public bool AreNotificationsEnabled()
    {
        try
        {
            var context = AndroidApplication.Context;
            if (context == null) return false;
            var enabled = NotificationManagerCompat.From(context)?.AreNotificationsEnabled() ?? false;
            if (!enabled) return false;

            if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu)
            {
                return ContextCompat.CheckSelfPermission(context, "android.permission.POST_NOTIFICATIONS") ==
                       global::Android.Content.PM.Permission.Granted;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool IsReminderChannelEnabled()
    {
        try
        {
            var context = AndroidApplication.Context;
            if (context == null || !OperatingSystem.IsAndroidVersionAtLeast(26))
                return true;

            EnsureActiveChannels(context);
            var manager = context.GetSystemService(Context.NotificationService) as NotificationManager;
            if (manager == null) return true;

            var (remChannelId, timerChannelId) = GetActiveChannelIds();
            var remChannel = manager.GetNotificationChannel(remChannelId);
            if (remChannel != null && remChannel.Importance == NotificationImportance.None)
                return false;

            var timerChannel = manager.GetNotificationChannel(timerChannelId);
            if (timerChannel != null && timerChannel.Importance == NotificationImportance.None)
                return false;

            var ringChannel = manager.GetNotificationChannel(GetRingingChannelId());
            if (ringChannel != null && ringChannel.Importance == NotificationImportance.None)
                return false;

            return true;
        }
        catch
        {
            return true;
        }
    }

    public bool CanScheduleExactAlarms()
    {
        try
        {
            var context = AndroidApplication.Context;
            if (context == null) return true;
#pragma warning disable CA1416
            if (Build.VERSION.SdkInt >= BuildVersionCodes.S)
            {
                var alarmManager = context.GetSystemService(Context.AlarmService) as AlarmManager;
                return alarmManager?.CanScheduleExactAlarms() ?? true;
            }
#pragma warning restore CA1416
            return true;
        }
        catch
        {
            return true;
        }
    }

    public bool CanUseFullScreenIntent()
        => CanUseFullScreenIntentStatic(AndroidApplication.Context);

    internal static bool CanUseFullScreenIntentStatic(Context? context)
    {
        try
        {
            if (context == null) return true;
#pragma warning disable CA1416
            if (OperatingSystem.IsAndroidVersionAtLeast(34))
            {
                var nm = context.GetSystemService(Context.NotificationService) as NotificationManager;
                return nm?.CanUseFullScreenIntent() ?? true;
            }
#pragma warning restore CA1416
            return true;
        }
        catch
        {
            return true;
        }
    }

    public bool IsIgnoringBatteryOptimizations()
    {
        try
        {
            var context = AndroidApplication.Context;
            if (context == null || Build.VERSION.SdkInt < BuildVersionCodes.M) return true;
            var pm = context.GetSystemService(Context.PowerService) as PowerManager;
            return pm?.IsIgnoringBatteryOptimizations(context.PackageName) ?? true;
        }
        catch
        {
            return false;
        }
    }

    public bool ShouldOpenNotificationSettings()
    {
        var context = AndroidApplication.Context;
        if (context == null) return true;

        if (Build.VERSION.SdkInt < BuildVersionCodes.Tiramisu)
            return !AreNotificationsEnabled() || !IsReminderChannelEnabled();

        if (AreNotificationsEnabled() && !IsReminderChannelEnabled())
            return true;

        bool alreadyAskedOnce = Microsoft.Maui.Storage.Preferences.Default.Get("DaySeal_NotifRuntimeAsked_v1", false);
        if (!alreadyAskedOnce)
            return false;

        var activity = Platform.CurrentActivity;
        if (activity == null) return true;

        // If runtime dialog cannot be shown again (permanently denied), user must use Android Settings
        return !activity.ShouldShowRequestPermissionRationale("android.permission.POST_NOTIFICATIONS");
    }

    public async Task<bool> RequestNotificationPermissionAsync()
    {
        if (AreNotificationsEnabled())
            return true;

        var context = AndroidApplication.Context;
        if (context == null) return false;

        if (Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu)
        {
            var activity = Platform.CurrentActivity;
            if (activity != null)
            {
                Microsoft.Maui.Storage.Preferences.Default.Set("DaySeal_NotifRuntimeAsked_v1", true);
                try
                {
                    return await MainActivity.WaitForNotificationPermissionResultAsync(activity);
                }
                catch
                {
                    return AreNotificationsEnabled();
                }
            }
        }

        OpenNotificationSettings();
        return AreNotificationsEnabled();
    }

    public async Task RequestPermissionsAsync()
    {
        if (!AreNotificationsEnabled())
        {
            if (ShouldOpenNotificationSettings())
                OpenNotificationSettings();
            else
                await RequestNotificationPermissionAsync();
        }
        else if (!IsReminderChannelEnabled())
        {
            OpenNotificationChannelSettings();
            return;
        }

        if (!CanScheduleExactAlarms())
        {
            OpenExactAlarmSettings();
        }
    }

    public void OpenNotificationSettings()
    {
        var context = AndroidApplication.Context;
        if (context == null) return;
        try
        {
            Intent intent;
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                intent = new Intent(global::Android.Provider.Settings.ActionAppNotificationSettings);
                intent.PutExtra(global::Android.Provider.Settings.ExtraAppPackage, context.PackageName);
            }
            else
            {
                intent = new Intent(global::Android.Provider.Settings.ActionApplicationDetailsSettings);
                intent.SetData(global::Android.Net.Uri.Parse("package:" + context.PackageName));
            }
            intent.AddFlags(ActivityFlags.NewTask);
            context.StartActivity(intent);
        }
        catch (Exception ex)
        {
            global::System.Diagnostics.Debug.WriteLine($"[DaySeal] OpenNotificationSettings notice: {ex.Message}");
        }
    }

    public void OpenNotificationChannelSettings()
    {
        var context = AndroidApplication.Context;
        if (context == null) return;
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                EnsureActiveChannels(context);
                var (remChannelId, _) = GetActiveChannelIds();
                var intent = new Intent(global::Android.Provider.Settings.ActionChannelNotificationSettings);
                intent.PutExtra(global::Android.Provider.Settings.ExtraAppPackage, context.PackageName);
                intent.PutExtra(global::Android.Provider.Settings.ExtraChannelId, remChannelId);
                intent.AddFlags(ActivityFlags.NewTask);
                context.StartActivity(intent);
                return;
            }
        }
        catch (Exception ex)
        {
            global::System.Diagnostics.Debug.WriteLine($"[DaySeal] OpenNotificationChannelSettings notice: {ex.Message}");
        }
        OpenNotificationSettings();
    }

    public void OpenExactAlarmSettings()
    {
        var context = AndroidApplication.Context;
        if (context == null) return;
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(31))
            {
                var intent = new Intent(global::Android.Provider.Settings.ActionRequestScheduleExactAlarm);
                intent.SetData(global::Android.Net.Uri.Parse("package:" + context.PackageName));
                intent.AddFlags(ActivityFlags.NewTask);
                context.StartActivity(intent);
                return;
            }
        }
        catch { }
        ManufacturerCompatibilityLayer.OpenAppDetailsSettings(context);
    }

    public void OpenFullScreenIntentSettings()
    {
        var context = AndroidApplication.Context;
        if (context == null) return;
        try
        {
#pragma warning disable CA1416
            if (OperatingSystem.IsAndroidVersionAtLeast(34))
            {
                var intent = new Intent(global::Android.Provider.Settings.ActionManageAppUseFullScreenIntent);
                intent.SetData(global::Android.Net.Uri.Parse("package:" + context.PackageName));
                intent.AddFlags(ActivityFlags.NewTask);
                context.StartActivity(intent);
                return;
            }
#pragma warning restore CA1416
        }
        catch { }
        OpenNotificationSettings();
    }

    public DeviceBackgroundGuidance GetDeviceBackgroundGuidance()
        => ManufacturerCompatibilityLayer.Detect(AndroidApplication.Context);

    public UniversalDiagnosticReport GetUniversalDiagnostics()
        => UniversalPermissionDiagnostics.Run(AndroidApplication.Context, this);

    public void OpenAutoStartSettings()
        => ManufacturerCompatibilityLayer.OpenAutoStartOrFallback(AndroidApplication.Context);

    public void OpenVendorBackgroundPowerSettings()
        => ManufacturerCompatibilityLayer.OpenVendorPowerOrFallback(AndroidApplication.Context);

    public void OpenAppDetailsSettings()
        => ManufacturerCompatibilityLayer.OpenAppDetailsSettings(AndroidApplication.Context);

    public void OpenBatteryOptimizationSettings()
        => OpenBatteryOptimizationSettingsStatic(AndroidApplication.Context);

    internal static void OpenBatteryOptimizationSettingsStatic(Context? context)
    {
        if (context == null) return;
        try
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
            {
                var intent = new Intent(global::Android.Provider.Settings.ActionIgnoreBatteryOptimizationSettings);
                intent.AddFlags(ActivityFlags.NewTask);
                context.StartActivity(intent);
                return;
            }
        }
        catch { }
        ManufacturerCompatibilityLayer.OpenAppDetailsSettings(context);
    }

    public long GetAppInstallOrUpdateStamp()
    {
        try
        {
            var context = AndroidApplication.Context;
            if (context == null || context.PackageManager == null || string.IsNullOrEmpty(context.PackageName))
                return 0;
#pragma warning disable CA1422, CA1416
            var info = OperatingSystem.IsAndroidVersionAtLeast(33)
                ? context.PackageManager.GetPackageInfo(context.PackageName, global::Android.Content.PM.PackageManager.PackageInfoFlags.Of(0L))
                : context.PackageManager.GetPackageInfo(context.PackageName, 0);
            return info?.LastUpdateTime ?? 0;
#pragma warning restore CA1422, CA1416
        }
        catch
        {
            return 0;
        }
    }

    public Task<AlarmScheduleStatus> ScheduleTaskReminderAsync(DaySealTask task)
    {
        if (task.Done || task.Accepted || task.Dismissed || task.IsMissed)
            return Task.FromResult(AlarmScheduleStatus.SkippedNotEligible);

        var context = AndroidApplication.Context;
        if (context == null)
            return Task.FromResult(AlarmScheduleStatus.Failed);

        var status = DaySealTaskStorage.RunSynchronized(() =>
        {
            EnsureActiveChannels(context);
            var intendedStart = task.ResolveIntendedLocalStartAt();
            return ScheduleReminder(context, task, isSecond: false, intendedStart.ToUnixTimeMilliseconds());
        });

        if (status == AlarmScheduleStatus.ExactPermissionRequired)
            return Task.FromResult(AlarmScheduleStatus.ExactPermissionRequired);

        if (!AreNotificationsEnabled() && status != AlarmScheduleStatus.Failed)
            return Task.FromResult(AlarmScheduleStatus.NotificationsDisabled);

        if (!IsReminderChannelEnabled() && status != AlarmScheduleStatus.Failed)
            return Task.FromResult(AlarmScheduleStatus.ChannelDisabled);

        return Task.FromResult(status);
    }

    public Task CancelTaskReminderAsync(int taskId)
    {
        DaySealTaskStorage.RunSynchronized(() => CancelTaskReminders(AndroidApplication.Context, taskId));
        return Task.CompletedTask;
    }

    public Task ScheduleTimerCompletionAsync(DaySealTask task)
    {
        if (task.Done || !task.IsTimerRunning || !task.TimerTargetEndTime.HasValue)
            return Task.CompletedTask;

        if (task.TimerTargetEndTime.Value <= DateTimeOffset.UtcNow)
            return Task.CompletedTask;

        var context = AndroidApplication.Context;
        DaySealTaskStorage.RunSynchronized(() =>
        {
            EnsureActiveChannels(context);
            ScheduleTimerCompleteAlarm(context, task, task.TimerTargetEndTime.Value.ToUnixTimeMilliseconds());
        });
        return Task.CompletedTask;
    }

    public Task CancelTimerCompletionAsync(int taskId)
    {
        DaySealTaskStorage.RunSynchronized(() => CancelTimerCompleteAlarm(AndroidApplication.Context, taskId));
        return Task.CompletedTask;
    }

    public Task SendImmediateCompletionNotificationAsync(DaySealTask task)
    {
        AlarmReceiver.DispatchCompletionNotification(AndroidApplication.Context, task);
        return Task.CompletedTask;
    }

    public Task<AlarmScheduleStatus> ScheduleTestReminderAsync(int seconds)
    {
        var context = AndroidApplication.Context;
        if (context == null) return Task.FromResult(AlarmScheduleStatus.Failed);
        EnsureActiveChannels(context);

        if (!AreNotificationsEnabled())
            return Task.FromResult(AlarmScheduleStatus.NotificationsDisabled);
        if (!IsReminderChannelEnabled())
            return Task.FromResult(AlarmScheduleStatus.ChannelDisabled);

        var alarmManager = context.GetSystemService(Context.AlarmService) as AlarmManager;
        if (alarmManager == null) return Task.FromResult(AlarmScheduleStatus.Failed);

        var triggerAt = DateTimeOffset.UtcNow.AddSeconds(seconds).ToUnixTimeMilliseconds();
        var intent = new Intent(context, typeof(AlarmReceiver));
        intent.SetPackage(context.PackageName);
        intent.SetAction(TestReminderAction);
        intent.PutExtra(ExtraTaskId, 999999);
        intent.PutExtra(ExtraTriggerAtMillis, triggerAt);

        var pending = PendingIntent.GetBroadcast(
            context,
            999999,
            intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        if (pending == null) return Task.FromResult(AlarmScheduleStatus.Failed);

        var (status, alarmApi) = SetAlarmCompatible(alarmManager, triggerAt, pending);
        if (status != AlarmScheduleStatus.ExactScheduled)
        {
            CancelAlarm(context, alarmManager, 999999, TestReminderAction);
        }

        LogAlarmRegistration(
            context,
            alarmManager,
            taskId: 999999,
            requestCode: 999999,
            scheduleVersion: 1,
            isRepeat: false,
            intent: intent,
            triggerAtMillis: triggerAt,
            status: status,
            alarmApi: alarmApi,
            label: "TestReminder");
        return Task.FromResult(status);
    }

    public string GetRegisteredAlarmsSummary()
    {
        var context = AndroidApplication.Context;
        if (context == null) return "Android context unavailable.";
        var tasks = DaySealTaskStorage.Load().Where(t => !t.Done && !t.Dismissed && !t.IsMissed).ToList();
        if (tasks.Count == 0)
            return "Active tracked tasks: 0 (create a scheduled task first).";

        var lines = new List<string>();
        foreach (var t in tasks)
        {
            var intent = new Intent(context, typeof(AlarmReceiver));
            intent.SetPackage(context.PackageName);
            intent.SetAction(TaskReminderAction);
            var existingRem = PendingIntent.GetBroadcast(
                context,
                ReminderRequestCode(t.Id),
                intent,
                PendingIntentFlags.NoCreate | PendingIntentFlags.Immutable);

            var timerIntent = new Intent(context, typeof(AlarmReceiver));
            timerIntent.SetPackage(context.PackageName);
            timerIntent.SetAction(TimerCompletedAction);
            var existingTimer = PendingIntent.GetBroadcast(
                context,
                TimerCompleteRequestCode(t.Id),
                timerIntent,
                PendingIntentFlags.NoCreate | PendingIntentFlags.Immutable);

            lines.Add(
                $"Task #{t.Id} '{t.Name}': reminderPI={(existingRem != null ? "REGISTERED" : "MISSING")}, timerPI={(existingTimer != null ? "REGISTERED" : "NONE")}, due={t.StartAt.ToLocalTime():HH:mm:ss}, 1stSent={t.FirstReminderSent}, acc={t.Accepted}, v{t.ScheduleVersion}");
        }

        var alarmManager = context.GetSystemService(Context.AlarmService) as AlarmManager;
        var nextClock = alarmManager?.NextAlarmClock;
        if (nextClock != null)
        {
            lines.Add($"OS NextAlarmClock: {DateTimeOffset.FromUnixTimeMilliseconds(nextClock.TriggerTime).ToLocalTime():yyyy-MM-dd HH:mm:ss}");
        }
        else
        {
            lines.Add("OS NextAlarmClock: none currently registered");
        }
        return string.Join(global::System.Environment.NewLine, lines);
    }

    public Task RescheduleAllPendingRemindersAsync()
    {
        ReschedulePendingReminders(AndroidApplication.Context, allowOverdueCatchup: false);
        return Task.CompletedTask;
    }

    internal static (string ReminderChannelId, string TimerChannelId) GetActiveChannelIds()
    {
        var (soundMode, vibration) = DaySealTaskStorage.GetNotificationAudioPreferences();
        var vibTag = vibration ? "vib" : "novib";
        var soundTag = soundMode switch
        {
            ReminderSoundMode.AlarmTone => "alarm",
            ReminderSoundMode.NotificationTone => "notif",
            _ => "silent"
        };
        return ($"{ChannelPrefix}_{soundTag}_{vibTag}", $"{TimerChannelPrefix}_{soundTag}_{vibTag}");
    }

    internal static string GetRingingChannelId()
    {
        var (_, vibration) = DaySealTaskStorage.GetNotificationAudioPreferences();
        var vibTag = vibration ? "vib" : "novib";
        return $"{RingingChannelPrefix}_{vibTag}";
    }

    internal static (bool NotifEnabled, string PostNotifStatus, string ChannelImportance) GetNotificationDiagnosticState(Context context, string channelId)
    {
        bool notifEnabled = NotificationManagerCompat.From(context)?.AreNotificationsEnabled() ?? false;
        string postNotif = Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
            ? ContextCompat.CheckSelfPermission(context, "android.permission.POST_NOTIFICATIONS").ToString()
            : "AutoGranted(API<33)";

        string chImp = "LegacyAPI<26";
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
#pragma warning disable CA1416
            var mgr = context.GetSystemService(Context.NotificationService) as NotificationManager;
            var ch = mgr?.GetNotificationChannel(channelId);
            chImp = ch != null ? ch.Importance.ToString() : "Missing";
#pragma warning restore CA1416
        }

        return (notifEnabled, postNotif, chImp);
    }

    internal static string GetExactAlarmPolicyLabel(AlarmManager? alarmManager)
    {
#pragma warning disable CA1416
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            return (alarmManager?.CanScheduleExactAlarms() ?? false) ? "Allowed(API>=31)" : "Denied(API>=31)";
        }
#pragma warning restore CA1416
        return $"AutoGranted(API={(int)Build.VERSION.SdkInt}<31)";
    }

    private static void LogAlarmRegistration(
        Context context,
        AlarmManager alarmManager,
        int taskId,
        int requestCode,
        int scheduleVersion,
        bool isRepeat,
        Intent intent,
        long triggerAtMillis,
        AlarmScheduleStatus status,
        string alarmApi,
        string label)
    {
        var verifyPending = PendingIntent.GetBroadcast(
            context,
            requestCode,
            intent,
            PendingIntentFlags.NoCreate | PendingIntentFlags.Immutable);

        var schedUtc = DateTimeOffset.FromUnixTimeMilliseconds(triggerAtMillis);
        var schedLocal = schedUtc.ToLocalTime();
        var (remChannelId, _) = GetActiveChannelIds();
        var (notifEnabled, postNotif, chImp) = GetNotificationDiagnosticState(context, remChannelId);
        var exactPolicy = GetExactAlarmPolicyLabel(alarmManager);

        var stage = status == AlarmScheduleStatus.ExactScheduled
            ? "B:ALARM_REGISTERED"
            : (status == AlarmScheduleStatus.ExactPermissionRequired ? "B:ALARM_BLOCKED" : "B:ALARM_FAILED");

        var msg =
            $"kind={label}; taskId=#{taskId}; scheduledLocal={schedLocal:yyyy-MM-dd HH:mm:ss.fff zzz}; " +
            $"scheduledUtc={schedUtc:yyyy-MM-dd HH:mm:ss.fff}Z (epochMs={triggerAtMillis}); " +
            $"apiLevel={(int)Build.VERSION.SdkInt} (Android {Build.VERSION.Release}); " +
            $"exactPerm={exactPolicy}; method={alarmApi}; status={status}; " +
            $"pendingIntentPresent={verifyPending != null}; reqCode={requestCode}; v{scheduleVersion}; repeat={isRepeat}; " +
            $"notifEnabled={notifEnabled}; postNotif={postNotif}; channelId={remChannelId}; channelImp={chImp}";

        if (status == AlarmScheduleStatus.ExactScheduled)
            ReminderDiagnosticLog.Info(stage, msg);
        else if (status == AlarmScheduleStatus.ExactPermissionRequired)
            ReminderDiagnosticLog.Warn(stage, msg);
        else
            ReminderDiagnosticLog.Error(stage, msg);
    }

    internal static AlarmScheduleStatus ScheduleReminder(Context context, DaySealTask task, bool isSecond, long triggerAtMillis)
    {
        if (task.Done || task.Accepted || task.Dismissed || task.IsMissed)
            return AlarmScheduleStatus.SkippedNotEligible;

        var alarmManager = context.GetSystemService(Context.AlarmService) as AlarmManager;
        if (alarmManager == null)
            return AlarmScheduleStatus.Failed;

        var intent = new Intent(context, typeof(AlarmReceiver));
        intent.SetPackage(context.PackageName);
        intent.SetAction(TaskReminderAction);
        intent.PutExtra(ExtraTaskId, task.Id);
        intent.PutExtra(ExtraScheduleVersion, task.ScheduleVersion);
        intent.PutExtra(ExtraSecondReminder, isSecond);
        intent.PutExtra(ExtraTriggerAtMillis, triggerAtMillis);

        var pending = PendingIntent.GetBroadcast(
            context,
            ReminderRequestCode(task.Id),
            intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        if (pending == null)
        {
            ReminderDiagnosticLog.Error("B:ALARM_FAILED", $"taskId=#{task.Id}; Failed to allocate PendingIntent.");
            return AlarmScheduleStatus.Failed;
        }

        // Preserve Dec 10 Vivo-working exact scheduling (SetExactAndAllowWhileIdle / SetExact)
        // with zero silent inexact fallback when exact alarm permission is denied on API 31+.
        var (status, alarmApi) = SetAlarmCompatible(alarmManager, triggerAtMillis, pending);
        if (status != AlarmScheduleStatus.ExactScheduled)
        {
            CancelAlarm(context, alarmManager, ReminderRequestCode(task.Id), TaskReminderAction);
        }

        LogAlarmRegistration(
            context,
            alarmManager,
            task.Id,
            ReminderRequestCode(task.Id),
            task.ScheduleVersion,
            isSecond,
            intent,
            triggerAtMillis,
            status,
            alarmApi,
            "TaskReminder");
        return status;
    }

    internal static void ScheduleExpireAlarm(Context context, DaySealTask task, long triggerAtMillis)
    {
        var alarmManager = context.GetSystemService(Context.AlarmService) as AlarmManager;
        if (alarmManager == null) return;

        var intent = new Intent(context, typeof(AlarmReceiver));
        intent.SetPackage(context.PackageName);
        intent.SetAction(ExpireTaskAction);
        intent.PutExtra(ExtraTaskId, task.Id);
        intent.PutExtra(ExtraScheduleVersion, task.ScheduleVersion);
        intent.PutExtra(ExtraTriggerAtMillis, triggerAtMillis);

        var pending = PendingIntent.GetBroadcast(
            context,
            ExpireRequestCode(task.Id),
            intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        if (pending == null) return;

        var (status, alarmApi) = SetAlarmCompatible(alarmManager, triggerAtMillis, pending);
        if (status != AlarmScheduleStatus.ExactScheduled)
        {
            CancelAlarm(context, alarmManager, ExpireRequestCode(task.Id), ExpireTaskAction);
        }
        LogAlarmRegistration(context, alarmManager, task.Id, ExpireRequestCode(task.Id), task.ScheduleVersion, false, intent, triggerAtMillis, status, alarmApi, "ExpireTask");
    }

    internal static void ScheduleTimerCompleteAlarm(Context context, DaySealTask task, long triggerAtMillis)
    {
        var alarmManager = context.GetSystemService(Context.AlarmService) as AlarmManager;
        if (alarmManager == null) return;

        var intent = new Intent(context, typeof(AlarmReceiver));
        intent.SetPackage(context.PackageName);
        intent.SetAction(TimerCompletedAction);
        intent.PutExtra(ExtraTaskId, task.Id);
        intent.PutExtra(ExtraScheduleVersion, task.ScheduleVersion);
        intent.PutExtra(ExtraTriggerAtMillis, triggerAtMillis);

        var pending = PendingIntent.GetBroadcast(
            context,
            TimerCompleteRequestCode(task.Id),
            intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        if (pending == null) return;

        var (status, alarmApi) = SetAlarmCompatible(alarmManager, triggerAtMillis, pending);
        if (status != AlarmScheduleStatus.ExactScheduled)
        {
            CancelAlarm(context, alarmManager, TimerCompleteRequestCode(task.Id), TimerCompletedAction);
        }
        LogAlarmRegistration(context, alarmManager, task.Id, TimerCompleteRequestCode(task.Id), task.ScheduleVersion, false, intent, triggerAtMillis, status, alarmApi, "TimerComplete");
    }

    internal static void CancelTimerCompleteAlarm(Context context, int taskId)
    {
        var alarmManager = context.GetSystemService(Context.AlarmService) as AlarmManager;
        if (alarmManager != null)
        {
            CancelAlarm(context, alarmManager, TimerCompleteRequestCode(taskId), TimerCompletedAction);
            CancelAlarm(context, alarmManager, taskId + 400000, TimerCompletedAction);
        }
        var mgr = NotificationManagerCompat.From(context);
        mgr?.Cancel(TimerCompleteRequestCode(taskId));
        mgr?.Cancel(taskId + 400000);
    }

    internal static void CancelAlarmIntentsOnly(Context context, int taskId)
    {
        var alarmManager = context.GetSystemService(Context.AlarmService) as AlarmManager;
        if (alarmManager == null) return;

        CancelAlarm(context, alarmManager, ReminderRequestCode(taskId), TaskReminderAction);
        CancelAlarm(context, alarmManager, taskId, FirstReminderAction);
        CancelAlarm(context, alarmManager, taskId, SecondReminderAction);
        CancelAlarm(context, alarmManager, ExpireRequestCode(taskId), ExpireTaskAction);
        CancelAlarm(context, alarmManager, TimerCompleteRequestCode(taskId), TimerCompletedAction);
        CancelAlarm(context, alarmManager, taskId + 400000, TimerCompletedAction);
    }

    internal static void CancelTaskReminders(Context context, int taskId)
    {
        ReminderAlarmService.StopRinging(context, taskId);
        CancelAlarmIntentsOnly(context, taskId);
        var manager = NotificationManagerCompat.From(context);
        manager?.Cancel(taskId);
        manager?.Cancel(TimerCompleteRequestCode(taskId));
        manager?.Cancel(taskId + 400000);
        ReminderDiagnosticLog.Info("Scheduler", $"Cancelled alarms, ringtone, and notifications for task #{taskId}.");
    }

#pragma warning disable CA1416
    private static (AlarmScheduleStatus Status, string ApiUsed) SetAlarmCompatible(AlarmManager alarmManager, long triggerAtMillis, PendingIntent pending)
    {
        try
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.S && !alarmManager.CanScheduleExactAlarms())
            {
                return (AlarmScheduleStatus.ExactPermissionRequired, "BLOCKED_NO_EXACT_PERMISSION");
            }

            if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
            {
                alarmManager.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAtMillis, pending);
                return (AlarmScheduleStatus.ExactScheduled, "SetExactAndAllowWhileIdle");
            }
            else
            {
                alarmManager.SetExact(AlarmType.RtcWakeup, triggerAtMillis, pending);
                return (AlarmScheduleStatus.ExactScheduled, "SetExact");
            }
        }
        catch (Java.Lang.SecurityException secEx)
        {
            global::Android.Util.Log.Error("DAYSEAL_ALARM", $"Exact alarm denied by OS ({secEx.Message}); refusing silent inexact fallback.");
            return (AlarmScheduleStatus.ExactPermissionRequired, "SECURITY_EX_EXACT_DENIED");
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Error("DAYSEAL_ALARM", $"Exact alarm scheduling failed ({ex.GetType().Name}: {ex.Message}).");
            return (AlarmScheduleStatus.Failed, $"FAILED_{ex.GetType().Name}");
        }
    }
#pragma warning restore CA1416

    private static void CancelAlarm(Context context, AlarmManager manager, int requestCode, string action)
    {
        var intent = new Intent(context, typeof(AlarmReceiver));
        intent.SetPackage(context.PackageName);
        intent.SetAction(action);
        var pending = PendingIntent.GetBroadcast(
            context,
            requestCode,
            intent,
            PendingIntentFlags.NoCreate | PendingIntentFlags.Immutable);
        if (pending != null)
        {
            manager.Cancel(pending);
            pending.Cancel();
        }
    }

    internal static void ReschedulePendingReminders(Context context, bool allowOverdueCatchup = true)
    {
        DaySealTaskStorage.RunSynchronized(() =>
        {
            EnsureActiveChannels(context);
            var now = DateTimeOffset.UtcNow;
            var count = 0;

            foreach (var task in DaySealTaskStorage.Load())
            {
                if (task.Done || task.Dismissed || task.IsMissed) continue;

                // 1. Active running timer recovery (wall-clock UTC epoch preserved)
                if (task.IsTimerRunning && task.TimerTargetEndTime.HasValue)
                {
                    if (task.TimerTargetEndTime.Value > now)
                    {
                        count++;
                        ScheduleTimerCompleteAlarm(context, task, task.TimerTargetEndTime.Value.ToUnixTimeMilliseconds());
                    }
                    else
                    {
                        task.IsTimerRunning = false;
                        task.IsTimerCompleted = true;
                        task.Done = true;
                        task.CompletedAt ??= task.TimerTargetEndTime.Value;
                        if (!task.CompletionNotificationSent)
                        {
                            task.CompletionNotificationSent = true;
                            DaySealTaskStorage.Update(task);
                            AlarmReceiver.DispatchCompletionNotification(context, task);
                        }
                        else
                        {
                            DaySealTaskStorage.Update(task);
                        }
                    }
                    continue;
                }

                if (task.Accepted) continue;

                // 2. Recompute intended local reminder time in current timezone/DST
                var effectiveStart = task.ResolveIntendedLocalStartAt();
                if (effectiveStart != task.StartAt)
                {
                    task.StartAt = effectiveStart;
                    task.EndAt = effectiveStart.AddMinutes(task.TotalDurationMinutes > 0 ? task.TotalDurationMinutes : 30);
                    task.ReminderRetryDeadline = task.ComputeRetryDeadline();
                    DaySealTaskStorage.Update(task);
                }

                var deadline = task.ReminderRetryDeadline ?? task.ComputeRetryDeadline() ?? effectiveStart.AddMinutes(30);
                task.ReminderRetryDeadline = deadline;

                // Clean only legacy pre-upgrade action tokens; keep ReminderRequestCode intact unless missing/overwritten below
                var alarmManager = context.GetSystemService(Context.AlarmService) as AlarmManager;
                if (alarmManager != null)
                {
                    CancelAlarm(context, alarmManager, task.Id, FirstReminderAction);
                    CancelAlarm(context, alarmManager, task.Id, SecondReminderAction);
                }

                if (effectiveStart > now)
                {
                    if (ScheduleReminder(context, task, isSecond: false, effectiveStart.ToUnixTimeMilliseconds()) == AlarmScheduleStatus.ExactScheduled)
                        count++;
                }
                else if (now <= deadline.AddMinutes(1))
                {
                    if (!task.FirstReminderSent)
                    {
                        if (allowOverdueCatchup)
                        {
                            if (ScheduleReminder(context, task, isSecond: false, now.AddSeconds(5).ToUnixTimeMilliseconds()) == AlarmScheduleStatus.ExactScheduled)
                                count++;
                        }
                        else
                        {
                            // Do NOT use Activity reopen as an overdue notification trigger; record diagnostic truth cleanly.
                            // Preserve any just-due pending token within a 15s boundary race instead of cancelling it prematurely.
                            if (now > effectiveStart.AddSeconds(15))
                            {
                                CancelAlarmIntentsOnly(context, task.Id);
                            }
                            ReminderDiagnosticLog.Warn("G:APP_RESUMED",
                                $"Task #{task.Id} scheduled for {effectiveStart.ToLocalTime():HH:mm:ss} had NOT fired in background before reopen (FirstReminderSent=False). Not triggering overdue notification from app open.");
                            ScheduleExpireAlarm(context, task, deadline.AddMinutes(1).ToUnixTimeMilliseconds());
                        }
                    }
                    else if (task.RepeatMissedEvery5Min &&
                             task.RetryPolicy != ReminderRetryPolicy.SingleAlert &&
                             task.NextReminderAt.HasValue)
                    {
                        if (task.NextReminderAt.Value > now && task.NextReminderAt.Value <= deadline.AddSeconds(30))
                        {
                            if (ScheduleReminder(context, task, isSecond: true, task.NextReminderAt.Value.ToUnixTimeMilliseconds()) == AlarmScheduleStatus.ExactScheduled)
                                count++;
                        }
                        else if (allowOverdueCatchup && now.AddSeconds(5) <= deadline.AddSeconds(30))
                        {
                            if (ScheduleReminder(context, task, isSecond: true, now.AddSeconds(5).ToUnixTimeMilliseconds()) == AlarmScheduleStatus.ExactScheduled)
                                count++;
                        }
                        else
                        {
                            CancelAlarmIntentsOnly(context, task.Id);
                            task.NextReminderAt = null;
                            DaySealTaskStorage.Update(task);
                            ScheduleExpireAlarm(context, task, deadline.AddMinutes(1).ToUnixTimeMilliseconds());
                        }
                    }
                    else
                    {
                        ScheduleExpireAlarm(context, task, deadline.AddMinutes(1).ToUnixTimeMilliseconds());
                    }
                }
                else
                {
                    task.IsMissed = true;
                    task.NextReminderAt = null;
                    DaySealTaskStorage.Update(task);
                    CancelTaskReminders(context, task.Id);
                }
            }
            ReminderDiagnosticLog.Info("Reschedule", $"Rescheduled {count} eligible pending tasks/timers (catchup={allowOverdueCatchup}).");
        });
    }

#pragma warning disable CA1416
    internal static void EnsureActiveChannels(Context context)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O) return;
        var manager = context.GetSystemService(Context.NotificationService) as NotificationManager;
        if (manager == null) return;

        var (soundMode, vibration) = DaySealTaskStorage.GetNotificationAudioPreferences();
        var (remChannelId, timerChannelId) = GetActiveChannelIds();

        CreateChannelCompat(manager, remChannelId, "DaySeal Task Reminders",
            "Scheduled task reminders and 5-minute repeat nudges", soundMode, vibration, isTimerCompletion: false);
        CreateChannelCompat(manager, timerChannelId, "DaySeal Focus Completion",
            "Task duration timer completion alerts", soundMode, vibration, isTimerCompletion: true);
        CreateChannelCompat(manager, GetRingingChannelId(), "DaySeal Active Alarm Ringtone",
            "High-priority foreground alarm display while DaySeal plays your configured ringtone",
            ReminderSoundMode.Silent, vibration, isTimerCompletion: false, forceHighImportance: true);
    }

    [SupportedOSPlatform("android26.0")]
    private static void CreateChannelCompat(
        NotificationManager manager,
        string id,
        string name,
        string description,
        ReminderSoundMode soundMode,
        bool vibration,
        bool isTimerCompletion,
        bool forceHighImportance = false)
    {
        try
        {
            if (manager.GetNotificationChannel(id) != null) return;

            var importance = (forceHighImportance || soundMode != ReminderSoundMode.Silent)
                ? NotificationImportance.High
                : NotificationImportance.Default;

            var channel = new NotificationChannel(id, name, importance)
            {
                Description = description
            };
            channel.EnableVibration(vibration);
            if (vibration)
            {
                channel.SetVibrationPattern(new long[] { 0, 500, 250, 500 });
            }
            channel.LockscreenVisibility = NotificationVisibility.Public;

            if (soundMode == ReminderSoundMode.Silent)
            {
                channel.SetSound(null, null);
            }
            else
            {
                var ringtoneType = (soundMode == ReminderSoundMode.AlarmTone || isTimerCompletion)
                    ? RingtoneType.Alarm
                    : RingtoneType.Notification;
                var soundUri = RingtoneManager.GetDefaultUri(ringtoneType)
                               ?? RingtoneManager.GetDefaultUri(RingtoneType.Notification)
                               ?? RingtoneManager.GetDefaultUri(RingtoneType.Ringtone);

                if (soundUri != null)
                {
                    var usage = (soundMode == ReminderSoundMode.AlarmTone || isTimerCompletion)
                        ? AudioUsageKind.Alarm
                        : AudioUsageKind.Notification;
                    var audioAttributes = new AudioAttributes.Builder()
                        ?.SetUsage(usage)
                        ?.SetContentType(AudioContentType.Sonification)
                        ?.Build();
                    if (audioAttributes != null)
                        channel.SetSound(soundUri, audioAttributes);
                }
            }

            manager.CreateNotificationChannel(channel);
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Error("DAYSEAL_REMINDER", $"CreateChannelCompat failure: {ex}");
        }
    }
#pragma warning restore CA1416
}
#endif
