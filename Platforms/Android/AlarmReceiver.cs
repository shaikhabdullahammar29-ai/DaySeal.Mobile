#if ANDROID
#pragma warning disable CS8602
using System.Diagnostics.CodeAnalysis;
using Android.App;
using Android.Content;
using Android.Media;
using Android.OS;
using AndroidX.Core.App;
using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;
using Notification = Android.App.Notification;

namespace DaySeal.Mobile.Platforms.Android.Services;

[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class AlarmReceiver : BroadcastReceiver
{
    public static event Action<int>? ReminderFired;
    public static event Action<int>? TimerCompleted;

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null || intent == null) return;

        var incomingTaskId = intent.GetIntExtra(AndroidReminderScheduler.ExtraTaskId, 0);
        var execUtc = DateTimeOffset.UtcNow;
        var execLocal = execUtc.ToLocalTime();
        var triggerAtMillis = intent.GetLongExtra(AndroidReminderScheduler.ExtraTriggerAtMillis, 0L);
        var alarmManager = context.GetSystemService(Context.AlarmService) as AlarmManager;
        var exactPerm = AndroidReminderScheduler.GetExactAlarmPolicyLabel(alarmManager);

        string schedText = triggerAtMillis > 0
            ? $"scheduledLocal={DateTimeOffset.FromUnixTimeMilliseconds(triggerAtMillis).ToLocalTime():yyyy-MM-dd HH:mm:ss.fff zzz}; scheduledUtc={DateTimeOffset.FromUnixTimeMilliseconds(triggerAtMillis):yyyy-MM-dd HH:mm:ss.fff}Z; driftMs={(long)(execUtc - DateTimeOffset.FromUnixTimeMilliseconds(triggerAtMillis)).TotalMilliseconds}"
            : "scheduledLocal=unknown; scheduledUtc=unknown";

        ReminderDiagnosticLog.Info("C:ALARM_RECEIVER_TRIGGERED",
            $"taskId=#{incomingTaskId}; action={intent.Action ?? "null"}; execLocal={execLocal:yyyy-MM-dd HH:mm:ss.fff zzz}; execUtc={execUtc:yyyy-MM-dd HH:mm:ss.fff}Z; {schedText}; apiLevel={(int)Build.VERSION.SdkInt}; exactPerm={exactPerm}");

        var pendingResult = GoAsync();
        PowerManager.WakeLock? wakeLock = null;
        try
        {
            var powerManager = context.GetSystemService(Context.PowerService) as PowerManager;
            wakeLock = powerManager?.NewWakeLock(WakeLockFlags.Partial, "DaySeal:AlarmReceiverWakeLock");
            wakeLock?.Acquire(15000);
        }
        catch { }

        var appContext = context.ApplicationContext ?? context;
        _ = Task.Run(() =>
        {
            try
            {
                ProcessIntentInternal(appContext, intent);
            }
            catch (Exception ex)
            {
                ReminderDiagnosticLog.Error("AlarmReceiver", $"Unhandled alarm receiver error: {ex}");
            }
            finally
            {
                try
                {
                    if (wakeLock != null && wakeLock.IsHeld)
                        wakeLock.Release();
                }
                catch { }

                try
                {
                    pendingResult?.Finish();
                }
                catch { }
            }
        });
    }

    private static void ProcessIntentInternal(Context context, Intent intent)
    {
        var action = intent.Action;
        var taskId = intent.GetIntExtra(AndroidReminderScheduler.ExtraTaskId, 0);

        if (action == AndroidReminderScheduler.TestReminderAction)
        {
            HandleTestReminder(context);
            return;
        }

        if (taskId <= 0)
        {
            ReminderDiagnosticLog.Warn("D:TASK_INFO_RETRIEVED", "Ignored broadcast without valid taskId.");
            return;
        }

        if (action == AndroidReminderScheduler.TimerCompletedAction)
        {
            DaySealTaskStorage.RunSynchronized(() =>
            {
                var task = DaySealTaskStorage.Find(taskId);
                if (task == null)
                {
                    ReminderDiagnosticLog.Warn("D:TASK_INFO_RETRIEVED", $"Completion alarm task #{taskId} not found in storage; cancelling alarms.");
                    AndroidReminderScheduler.CancelTaskReminders(context, taskId);
                    return;
                }

                ReminderDiagnosticLog.Info("D:TASK_INFO_RETRIEVED",
                    $"kind=TimerComplete; taskId=#{task.Id}; name='{task.Name}'; " +
                    $"scheduledLocal={(task.TimerTargetEndTime?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff zzz") ?? "none")}; " +
                    $"scheduledUtc={(task.TimerTargetEndTime?.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss.fff") + "Z" ?? "none")}; " +
                    $"Done={task.Done}; v{task.ScheduleVersion}");

                var incomingVersion = intent.GetIntExtra(AndroidReminderScheduler.ExtraScheduleVersion, 0);
                if (incomingVersion > 0 && incomingVersion < task.ScheduleVersion)
                {
                    ReminderDiagnosticLog.Info("AlarmReceiver",
                        $"Dropped stale completion alarm for task #{taskId} (incoming v{incomingVersion} < current v{task.ScheduleVersion}).");
                    return;
                }

                HandleTimerCompleted(context, task);
            });
            return;
        }

        if (action == AndroidReminderScheduler.ExpireTaskAction)
        {
            DaySealTaskStorage.RunSynchronized(() =>
            {
                var task = DaySealTaskStorage.Find(taskId);
                if (task == null)
                {
                    AndroidReminderScheduler.CancelTaskReminders(context, taskId);
                    return;
                }

                ReminderDiagnosticLog.Info("D:TASK_INFO_RETRIEVED",
                    $"Task #{task.Id} ('{task.Name}') retrieved for expiration at {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}; Accepted={task.Accepted}; v{task.ScheduleVersion}");

                var incomingVersion = intent.GetIntExtra(AndroidReminderScheduler.ExtraScheduleVersion, 0);
                if (incomingVersion > 0 && incomingVersion < task.ScheduleVersion)
                {
                    ReminderDiagnosticLog.Info("AlarmReceiver",
                        $"Dropped stale expire alarm for task #{taskId} (incoming v{incomingVersion} < current v{task.ScheduleVersion}).");
                    return;
                }

                HandleTaskExpiration(context, task);
            });
            return;
        }

        DaySealTask? taskToPresent = null;
        bool isSecond = intent.GetBooleanExtra(AndroidReminderScheduler.ExtraSecondReminder, false);

        DaySealTaskStorage.RunSynchronized(() =>
        {
            var task = DaySealTaskStorage.Find(taskId);
            if (task == null)
            {
                ReminderDiagnosticLog.Warn("D:TASK_INFO_RETRIEVED", $"Task #{taskId} not found in persistent storage (deleted). Cancelling residual alarms.");
                AndroidReminderScheduler.CancelTaskReminders(context, taskId);
                return;
            }

            ReminderDiagnosticLog.Info("D:TASK_INFO_RETRIEVED",
                $"kind=TaskReminder; taskId=#{task.Id}; name='{task.Name}'; " +
                $"scheduledLocal={task.StartAt.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff zzz}; " +
                $"scheduledUtc={task.StartAt.ToUniversalTime():yyyy-MM-dd HH:mm:ss.fff}Z; " +
                $"Done={task.Done}; Accepted={task.Accepted}; Dismissed={task.Dismissed}; IsMissed={task.IsMissed}; v{task.ScheduleVersion}");

            var incomingVersion = intent.GetIntExtra(AndroidReminderScheduler.ExtraScheduleVersion, 0);
            if (incomingVersion > 0 && incomingVersion < task.ScheduleVersion)
            {
                ReminderDiagnosticLog.Info("AlarmReceiver",
                    $"Dropped stale alarm for task #{taskId} (incoming v{incomingVersion} < current v{task.ScheduleVersion}).");
                return;
            }

            // Ignore already accepted, completed, skipped, or expired tasks
            if (task.Done || task.Accepted || task.Dismissed || task.IsMissed)
            {
                ReminderDiagnosticLog.Info("AlarmReceiver",
                    $"Skipped task #{taskId} (Done={task.Done}, Accepted={task.Accepted}, Dismissed={task.Dismissed}, IsMissed={task.IsMissed}).");
                AndroidReminderScheduler.CancelTaskReminders(context, taskId);
                return;
            }

            var effectiveStart = task.ResolveIntendedLocalStartAt();
            var deadline = task.ReminderRetryDeadline ?? task.ComputeRetryDeadline() ?? effectiveStart.AddMinutes(30);
            task.ReminderRetryDeadline = deadline;

            // Guard against duplicate early firing of repeat nudges
            if (isSecond && task.NextReminderAt.HasValue && DateTimeOffset.UtcNow < task.NextReminderAt.Value.AddSeconds(-30))
            {
                ReminderDiagnosticLog.Info("AlarmReceiver", $"Prevented duplicate early trigger for task #{taskId}.");
                return;
            }

            // Check expiration cutoff before displaying repeat nudge
            if (DateTimeOffset.UtcNow > deadline.AddMinutes(1))
            {
                HandleTaskExpiration(context, task);
                return;
            }

            task.FirstReminderSent = true;

            // Schedule next one-shot reminder based on persisted interval (default 5 minutes), or schedule cleanup expiration
            var intervalMinutes = task.ReminderIntervalMinutes > 0 ? task.ReminderIntervalMinutes : 5;
            var nextRepeatAt = DateTimeOffset.UtcNow.AddMinutes(intervalMinutes);
            if (task.RepeatMissedEvery5Min &&
                task.RetryPolicy != ReminderRetryPolicy.SingleAlert &&
                nextRepeatAt <= deadline.AddSeconds(30))
            {
                task.NextReminderAt = nextRepeatAt;
                DaySealTaskStorage.Update(task);

                AndroidReminderScheduler.ScheduleReminder(
                    context,
                    task,
                    isSecond: true,
                    nextRepeatAt.ToUnixTimeMilliseconds());
            }
            else
            {
                task.NextReminderAt = null;
                DaySealTaskStorage.Update(task);

                var expireAt = deadline > DateTimeOffset.UtcNow
                    ? deadline.AddMinutes(1)
                    : DateTimeOffset.UtcNow.AddMinutes(5);
                AndroidReminderScheduler.ScheduleExpireAlarm(context, task, expireAt.ToUnixTimeMilliseconds());
            }

            taskToPresent = task;
        });

        if (taskToPresent == null) return;

        PresentReminderAlert(context, taskToPresent, isSecond);
        ReminderFired?.Invoke(taskToPresent.Id);
    }

    private static void PresentReminderAlert(Context context, DaySealTask task, bool isSecond)
    {
        AndroidReminderScheduler.EnsureActiveChannels(context);
        var (soundMode, _) = DaySealTaskStorage.GetNotificationAudioPreferences();
        var (remChannelId, _) = AndroidReminderScheduler.GetActiveChannelIds();
        var (notifEnabled, postNotif, chImp) = AndroidReminderScheduler.GetNotificationDiagnosticState(context, remChannelId);
        var fullScreenAllowed = AndroidReminderScheduler.CanUseFullScreenIntentStatic(context);

        ReminderDiagnosticLog.Info("E:NOTIFICATION_GEN_STARTED",
            $"kind=TaskReminder; taskId=#{task.Id}; name='{task.Name}'; execLocal={DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}; " +
            $"soundMode={soundMode}; repeat={isSecond}; apiLevel={(int)Build.VERSION.SdkInt}; " +
            $"notifEnabled={notifEnabled}; postNotif={postNotif}; fullScreenPerm={fullScreenAllowed}; channelId={remChannelId}; channelImp={chImp}");

        if (soundMode == ReminderSoundMode.AlarmTone &&
            ReminderAlarmService.TryStartRingingAndWaitConfirmation(context, task, isSecond))
        {
            // Service confirmed foreground notification is active via StartForegroundCompat(task.Id).
            // Skip concurrent Notify/Cancel on the same ID so FGS ringtone/notification is never torn down or overwritten silently.
            return;
        }

        // Direct native NotificationManager delivery on the audible reminder channel (used for NotificationTone, Silent,
        // or whenever ForegroundService promotion could not be confirmed within the receiver window).
        PostTaskNotification(context, task, isSecond, useSilentRingingChannel: false, quietUpdate: false);
    }

    internal static void PostSilentReminderBanner(Context context, DaySealTask task, bool isSecond)
    {
        DaySealTaskStorage.RunSynchronized(() =>
        {
            var latest = DaySealTaskStorage.Find(task.Id);
            if (latest == null || latest.Done || latest.Accepted || latest.Dismissed || latest.IsMissed)
                return;

            PostTaskNotification(context, latest, isSecond, useSilentRingingChannel: true, quietUpdate: true);
        });
    }

    private static void PostTaskNotification(Context context, DaySealTask task, bool isSecond, bool useSilentRingingChannel, bool quietUpdate)
    {
        var (remChannelId, _) = AndroidReminderScheduler.GetActiveChannelIds();
        var channelId = useSilentRingingChannel
            ? AndroidReminderScheduler.GetRingingChannelId()
            : remChannelId;

        try
        {
            AndroidReminderScheduler.EnsureActiveChannels(context);
            var (notifEnabled, postNotif, chImp) = AndroidReminderScheduler.GetNotificationDiagnosticState(context, channelId);
            var alarmManager = context.GetSystemService(Context.AlarmService) as AlarmManager;
            var exactPerm = AndroidReminderScheduler.GetExactAlarmPolicyLabel(alarmManager);
            var execUtc = DateTimeOffset.UtcNow;
            var execLocal = execUtc.ToLocalTime();

            var title = isSecond ? $"DaySeal Reminder (Pending): {task.Name}" : $"DaySeal: {task.Name}";
            var body = $"Scheduled {task.ReminderDisplay} · {task.TotalDurationMinutes}m duration · Press ACCEPT to begin";

            var notification = BuildTaskReminderNotification(
                context,
                task.Id,
                title,
                body,
                useSilentRingingChannel: useSilentRingingChannel,
                ongoingWhileRinging: false,
                quietUpdate: quietUpdate,
                isSecond: isSecond);

            var notifManager = NotificationManagerCompat.From(context);
            if (notifManager == null || !notifEnabled || chImp == "None")
            {
                var reason = notifManager == null
                    ? "Failed_ManagerUnavailable"
                    : (!notifEnabled ? "Blocked_NotificationsDisabled" : "Blocked_ChannelImportanceNone");

                ReminderDiagnosticLog.Warn("F:NOTIFICATION_FAILED",
                    $"kind=TaskReminder; taskId=#{task.Id}; execLocal={execLocal:yyyy-MM-dd HH:mm:ss.fff zzz}; execUtc={execUtc:yyyy-MM-dd HH:mm:ss.fff}Z; " +
                    $"scheduledLocal={task.StartAt.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff zzz}; scheduledUtc={task.StartAt.ToUniversalTime():yyyy-MM-dd HH:mm:ss.fff}Z; " +
                    $"apiLevel={(int)Build.VERSION.SdkInt}; exactPerm={exactPerm}; notifEnabled={notifEnabled}; postNotif={postNotif}; " +
                    $"channelId={channelId}; channelImp={chImp}; notificationManagerResult={reason}");
                return;
            }

            if (!quietUpdate)
                notifManager.Cancel(task.Id);
            notifManager.Notify(task.Id, notification);

            ReminderDiagnosticLog.Info("F:NOTIFICATION_DISPLAYED",
                $"kind=TaskReminder; taskId=#{task.Id}; execLocal={execLocal:yyyy-MM-dd HH:mm:ss.fff zzz}; execUtc={execUtc:yyyy-MM-dd HH:mm:ss.fff}Z; " +
                $"scheduledLocal={task.StartAt.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff zzz}; scheduledUtc={task.StartAt.ToUniversalTime():yyyy-MM-dd HH:mm:ss.fff}Z; " +
                $"apiLevel={(int)Build.VERSION.SdkInt}; exactPerm={exactPerm}; notifEnabled={notifEnabled}; postNotif={postNotif}; " +
                $"channelId={channelId}; channelImp={chImp}; notificationManagerResult=Posted_NotifyCalled; silentChannel={useSilentRingingChannel}; quietUpdate={quietUpdate}; repeat={isSecond}");
        }
        catch (Exception ex)
        {
            ReminderDiagnosticLog.Error("F:NOTIFICATION_FAILED",
                $"kind=TaskReminder; taskId=#{task.Id}; execLocal={DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}; channelId={channelId}; notificationManagerResult=Exception_{ex.GetType().Name}: {ex.Message}");
        }
    }

    internal static Notification BuildTaskReminderNotification(
        Context context,
        int taskId,
        string title,
        string body,
        bool useSilentRingingChannel,
        bool ongoingWhileRinging,
        bool quietUpdate = false,
        bool isSecond = false)
    {
        var (remChannelId, _) = AndroidReminderScheduler.GetActiveChannelIds();
        var channelId = useSilentRingingChannel
            ? AndroidReminderScheduler.GetRingingChannelId()
            : remChannelId;

        var (soundMode, vibration) = DaySealTaskStorage.GetNotificationAudioPreferences();

        var fullScreenPending = CreateReminderAlertPendingIntent(context, taskId, isSecond);
        var openPending = fullScreenPending ?? CreateOpenPendingIntent(context, taskId);
        var acceptPending = CreateActionPendingIntent(context, taskId, AndroidReminderScheduler.AcceptAction, AndroidReminderScheduler.AcceptRequestCode(taskId));
        var snoozePending = CreateActionPendingIntent(context, taskId, AndroidReminderScheduler.SnoozeAction, AndroidReminderScheduler.SnoozeRequestCode(taskId));
        var skipPending = CreateActionPendingIntent(context, taskId, AndroidReminderScheduler.DismissAction, AndroidReminderScheduler.DismissRequestCode(taskId));
        var stopRingPending = CreateActionPendingIntent(context, taskId, AndroidReminderScheduler.StopRingtoneAction, AndroidReminderScheduler.StopRingtoneRequestCode(taskId));

        var builder = new NotificationCompat.Builder(context, channelId)
            .SetContentTitle(title)
            .SetContentText(body)
            .SetStyle(new NotificationCompat.BigTextStyle().BigText(body))
            .SetSmallIcon(GetNotificationIcon(context))
            .SetPriority(ongoingWhileRinging || soundMode != ReminderSoundMode.Silent
                ? NotificationCompat.PriorityMax
                : NotificationCompat.PriorityDefault)
            .SetCategory(NotificationCompat.CategoryAlarm)
            .SetOngoing(ongoingWhileRinging)
            .SetAutoCancel(!ongoingWhileRinging);

        if (useSilentRingingChannel)
        {
            builder.SetOnlyAlertOnce(quietUpdate);
            builder.SetSilent(quietUpdate);
        }
        else
        {
            ApplyBuilderAudioSettings(builder, soundMode, vibration, isTimer: false);
        }

        if (openPending != null)
            builder.SetContentIntent(openPending);
        if (!quietUpdate &&
            (ongoingWhileRinging || soundMode != ReminderSoundMode.Silent) &&
            fullScreenPending != null &&
            AndroidReminderScheduler.CanUseFullScreenIntentStatic(context))
        {
            builder.SetFullScreenIntent(fullScreenPending, true);
        }
        if (acceptPending != null)
            builder.AddAction(global::Android.Resource.Drawable.IcMediaPlay, "ACCEPT", acceptPending);
        if (snoozePending != null)
            builder.AddAction(global::Android.Resource.Drawable.IcMenuRecentHistory, "SNOOZE 5m", snoozePending);
        if (skipPending != null)
            builder.AddAction(global::Android.Resource.Drawable.IcMenuCloseClearCancel, "SKIP", skipPending);
        if (stopRingPending != null && !ongoingWhileRinging)
            builder.SetDeleteIntent(stopRingPending);

        if (Build.VERSION.SdkInt >= BuildVersionCodes.Lollipop)
            builder.SetVisibility(NotificationCompat.VisibilityPublic);

        return builder.Build()!;
    }

    internal static Notification BuildTestNotification(Context context, string body, bool ringingChannel)
    {
        var (remChannelId, _) = AndroidReminderScheduler.GetActiveChannelIds();
        var channelId = ringingChannel
            ? AndroidReminderScheduler.GetRingingChannelId()
            : remChannelId;

        var (soundMode, vibration) = DaySealTaskStorage.GetNotificationAudioPreferences();
        var openPending = CreateOpenPendingIntent(context, 0);
        var dismissPending = CreateActionPendingIntent(
            context,
            999999,
            AndroidReminderScheduler.StopRingtoneAction,
            AndroidReminderScheduler.StopRingtoneRequestCode(999999));

        var builder = new NotificationCompat.Builder(context, channelId)
            .SetContentTitle("DaySeal Alarm Test")
            .SetContentText(body)
            .SetStyle(new NotificationCompat.BigTextStyle().BigText(body))
            .SetSmallIcon(GetNotificationIcon(context))
            .SetPriority(NotificationCompat.PriorityMax)
            .SetCategory(NotificationCompat.CategoryAlarm)
            .SetOngoing(ringingChannel)
            .SetAutoCancel(!ringingChannel);

        if (!ringingChannel)
        {
            ApplyBuilderAudioSettings(builder, soundMode, vibration, isTimer: false);
        }

        if (openPending != null)
            builder.SetContentIntent(openPending);
        if (dismissPending != null)
        {
            builder.AddAction(global::Android.Resource.Drawable.IcMenuCloseClearCancel, "DISMISS", dismissPending);
            builder.SetDeleteIntent(dismissPending);
        }
        if (Build.VERSION.SdkInt >= BuildVersionCodes.Lollipop)
            builder.SetVisibility(NotificationCompat.VisibilityPublic);

        return builder.Build()!;
    }

    private static void HandleTaskExpiration(Context context, DaySealTask task)
    {
        if (task.Done || task.Accepted || task.Dismissed) return;

        task.IsMissed = true;
        task.NextReminderAt = null;
        DaySealTaskStorage.Update(task);
        AndroidReminderScheduler.CancelTaskReminders(context, task.Id);
        ReminderDiagnosticLog.Info("AlarmReceiver", $"Task #{task.Id} expired without ACCEPT; marked MISSED and cleared reminders.");
        ReminderFired?.Invoke(task.Id);
    }

    private static void HandleTimerCompleted(Context context, DaySealTask task)
    {
        if (task.Done && task.CompletionNotificationSent) return;

        ReminderAlarmService.StopRinging(context, task.Id);
        task.Done = true;
        task.Accepted = false;
        task.IsTimerRunning = false;
        task.IsTimerCompleted = true;
        task.CompletedAt ??= DateTimeOffset.Now;
        task.CompletionNotificationSent = true;
        DaySealTaskStorage.Update(task);

        DispatchCompletionNotification(context, task);
        ReminderDiagnosticLog.Info("AlarmReceiver", $"Task #{task.Id} focus duration completed; dispatched completion notification.");
        TimerCompleted?.Invoke(task.Id);
    }

    internal static void DispatchCompletionNotification(Context context, DaySealTask task)
    {
        try
        {
            AndroidReminderScheduler.EnsureActiveChannels(context);
            var (_, timerChannelId) = AndroidReminderScheduler.GetActiveChannelIds();
            var (soundMode, vibration) = DaySealTaskStorage.GetNotificationAudioPreferences();
            var (notifEnabled, postNotif, chImp) = AndroidReminderScheduler.GetNotificationDiagnosticState(context, timerChannelId);

            ReminderDiagnosticLog.Info("E:NOTIFICATION_GEN_STARTED",
                $"kind=TimerComplete; taskId=#{task.Id}; execLocal={DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}; " +
                $"apiLevel={(int)Build.VERSION.SdkInt}; notifEnabled={notifEnabled}; postNotif={postNotif}; channelId={timerChannelId}; channelImp={chImp}");

            var notifManager = NotificationManagerCompat.From(context);
            if (notifManager == null || !notifEnabled || chImp == "None")
            {
                var reason = notifManager == null
                    ? "Failed_ManagerUnavailable"
                    : (!notifEnabled ? "Blocked_NotificationsDisabled" : "Blocked_ChannelImportanceNone");
                ReminderDiagnosticLog.Warn("F:NOTIFICATION_FAILED",
                    $"kind=TimerComplete; taskId=#{task.Id}; apiLevel={(int)Build.VERSION.SdkInt}; notifEnabled={notifEnabled}; postNotif={postNotif}; channelId={timerChannelId}; channelImp={chImp}; notificationManagerResult={reason}");
                return;
            }

            var openPending = CreateOpenPendingIntent(context, task.Id);
            var body = $"'{task.Name}' ({task.TotalDurationMinutes}m) is complete! Progress saved.";
            var builder = new NotificationCompat.Builder(context, timerChannelId)
                .SetContentTitle("DaySeal: TASK COMPLETED!")
                .SetContentText(body)
                .SetStyle(new NotificationCompat.BigTextStyle().BigText(body))
                .SetSmallIcon(GetNotificationIcon(context))
                .SetPriority(soundMode == ReminderSoundMode.Silent ? NotificationCompat.PriorityDefault : NotificationCompat.PriorityMax)
                .SetCategory(NotificationCompat.CategoryAlarm)
                .SetAutoCancel(true);

            ApplyBuilderAudioSettings(builder, soundMode, vibration, isTimer: true);

            if (openPending != null)
                builder.SetContentIntent(openPending);
            if (Build.VERSION.SdkInt >= BuildVersionCodes.Lollipop)
                builder.SetVisibility(NotificationCompat.VisibilityPublic);

            notifManager.Notify(AndroidReminderScheduler.TimerCompleteRequestCode(task.Id), builder.Build());
            ReminderDiagnosticLog.Info("F:NOTIFICATION_DISPLAYED",
                $"kind=TimerComplete; taskId=#{task.Id}; execLocal={DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}; apiLevel={(int)Build.VERSION.SdkInt}; notifEnabled={notifEnabled}; postNotif={postNotif}; channelId={timerChannelId}; channelImp={chImp}; notificationManagerResult=Posted_NotifyCalled");
        }
        catch (Exception ex)
        {
            ReminderDiagnosticLog.Error("F:NOTIFICATION_FAILED", $"kind=TimerComplete; taskId=#{task.Id}; notificationManagerResult=Exception_{ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void HandleTestReminder(Context context)
    {
        try
        {
            AndroidReminderScheduler.EnsureActiveChannels(context);
            var (soundMode, _) = DaySealTaskStorage.GetNotificationAudioPreferences();
            var (remChannelId, _) = AndroidReminderScheduler.GetActiveChannelIds();
            var (notifEnabled, postNotif, chImp) = AndroidReminderScheduler.GetNotificationDiagnosticState(context, remChannelId);

            ReminderDiagnosticLog.Info("E:NOTIFICATION_GEN_STARTED",
                $"kind=TestAlarm; taskId=#999999; execLocal={DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}; soundMode={soundMode}; apiLevel={(int)Build.VERSION.SdkInt}; notifEnabled={notifEnabled}; postNotif={postNotif}; channelId={remChannelId}; channelImp={chImp}");

            if (soundMode == ReminderSoundMode.AlarmTone &&
                ReminderAlarmService.TryStartTestRingingAndWaitConfirmation(context))
            {
                return;
            }

            var notifManager = NotificationManagerCompat.From(context);
            if (notifManager == null || !notifEnabled || chImp == "None")
            {
                var reason = notifManager == null
                    ? "Failed_ManagerUnavailable"
                    : (!notifEnabled ? "Blocked_NotificationsDisabled" : "Blocked_ChannelImportanceNone");
                ReminderDiagnosticLog.Warn("F:NOTIFICATION_FAILED",
                    $"kind=TestAlarm; taskId=#999999; apiLevel={(int)Build.VERSION.SdkInt}; notifEnabled={notifEnabled}; postNotif={postNotif}; channelId={remChannelId}; channelImp={chImp}; notificationManagerResult={reason}");
                return;
            }

            var notification = BuildTestNotification(
                context,
                "System-level AlarmManager woke Android cleanly. Sound and exact alarms verified.",
                ringingChannel: false);

            notifManager.Notify(999999, notification);
            ReminderDiagnosticLog.Info("F:NOTIFICATION_DISPLAYED",
                $"kind=TestAlarm; taskId=#999999; execLocal={DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}; apiLevel={(int)Build.VERSION.SdkInt}; notifEnabled={notifEnabled}; postNotif={postNotif}; channelId={remChannelId}; channelImp={chImp}; notificationManagerResult=Posted_NotifyCalled");
        }
        catch (Exception ex)
        {
            ReminderDiagnosticLog.Error("F:NOTIFICATION_FAILED",
                $"kind=TestAlarm; taskId=#999999; execLocal={DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}; notificationManagerResult=Exception_{ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void ApplyBuilderAudioSettings(NotificationCompat.Builder? builder, ReminderSoundMode soundMode, bool vibration, bool isTimer)
    {
        if (builder == null) return;
        if (soundMode != ReminderSoundMode.Silent)
        {
            var ringtoneType = (soundMode == ReminderSoundMode.AlarmTone || isTimer)
                ? RingtoneType.Alarm
                : RingtoneType.Notification;
            var soundUri = RingtoneManager.GetDefaultUri(ringtoneType)
                           ?? RingtoneManager.GetDefaultUri(RingtoneType.Notification)
                           ?? RingtoneManager.GetDefaultUri(RingtoneType.Ringtone);
            if (soundUri != null)
                builder.SetSound(soundUri);
        }

        if (vibration)
            builder.SetVibrate(new long[] { 0, 500, 250, 500 });

        int defaults = 0;
        if (soundMode != ReminderSoundMode.Silent) defaults |= NotificationCompat.DefaultSound;
        if (vibration) defaults |= NotificationCompat.DefaultVibrate;
        if (defaults != 0) builder.SetDefaults(defaults);
    }

    private static PendingIntent? CreateReminderAlertPendingIntent(Context context, int taskId, bool isSecond)
    {
        if (taskId <= 0) return null;
        var alertIntent = new Intent(context, typeof(ReminderAlertActivity));
        alertIntent.SetPackage(context.PackageName);
        alertIntent.SetAction(AndroidReminderScheduler.FullScreenReminderAction);
        alertIntent.PutExtra(AndroidReminderScheduler.ExtraTaskId, taskId);
        alertIntent.PutExtra(AndroidReminderScheduler.ExtraSecondReminder, isSecond);
        alertIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop | ActivityFlags.NoUserAction);

        return PendingIntent.GetActivity(
            context,
            AndroidReminderScheduler.FullScreenAlertRequestCode(taskId),
            alertIntent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
    }

    private static PendingIntent? CreateOpenPendingIntent(Context context, int taskId)
    {
        var openIntent = new Intent(context, typeof(global::DaySeal.Mobile.MainActivity));
        openIntent.SetPackage(context.PackageName);
        openIntent.SetAction(Intent.ActionMain);
        openIntent.AddCategory(Intent.CategoryLauncher);
        if (taskId > 0)
            openIntent.PutExtra(AndroidReminderScheduler.ExtraTaskId, taskId);
        openIntent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);

        return PendingIntent.GetActivity(
            context,
            AndroidReminderScheduler.OpenActivityRequestCode(taskId),
            openIntent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
    }

    private static PendingIntent? CreateActionPendingIntent(Context context, int taskId, string action, int requestCode)
    {
        var intent = new Intent(context, typeof(NotificationActionReceiver));
        intent.SetPackage(context.PackageName);
        intent.SetAction(action);
        intent.PutExtra(AndroidReminderScheduler.ExtraTaskId, taskId);

        return PendingIntent.GetBroadcast(
            context,
            requestCode,
            intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
    }

    private static int GetNotificationIcon(Context context)
    {
        int resId = context.Resources?.GetIdentifier("ic_dayseal_notification", "drawable", context.PackageName) ?? 0;
        if (resId == 0)
            resId = context.Resources?.GetIdentifier("appicon_foreground", "mipmap", context.PackageName) ?? 0;
        if (resId == 0)
            resId = global::Android.Resource.Drawable.IcLockIdleAlarm;
        return resId;
    }
}
#endif
