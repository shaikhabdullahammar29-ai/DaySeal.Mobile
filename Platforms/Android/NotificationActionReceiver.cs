#if ANDROID
#pragma warning disable CS8602
using System.Diagnostics.CodeAnalysis;
using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.App;
using DaySeal.Mobile.Services;

namespace DaySeal.Mobile.Platforms.Android.Services;

[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class NotificationActionReceiver : BroadcastReceiver
{
    public static event Action<int>? TaskAccepted;
    public static event Action<int>? TaskUpdatedInBackground;

    internal static void RaiseTaskAccepted(int taskId) => TaskAccepted?.Invoke(taskId);
    internal static void RaiseTaskUpdated(int taskId) => TaskUpdatedInBackground?.Invoke(taskId);

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null || intent == null) return;

        var appContext = context.ApplicationContext ?? context;
        var action = intent.Action;
        var taskId = intent.GetIntExtra(AndroidReminderScheduler.ExtraTaskId, 0);
        ReminderDiagnosticLog.Info("E:RECEIVER_EXECUTE",
            $"NotificationActionReceiver.OnReceive for task #{taskId} at {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}; action={action ?? "null"}");

        // Immediately silence any active ringtone service on action tap (0ms perceived delay)
        ReminderAlarmService.StopRinging(appContext, taskId > 0 ? taskId : null);

        if (action == AndroidReminderScheduler.StopRingtoneAction)
        {
            if (taskId == 999999)
            {
                NotificationManagerCompat.From(appContext)?.Cancel(999999);
            }
            ReminderDiagnosticLog.Info("NotificationActionReceiver", $"Stopped active ringtone for #{taskId} without cancelling scheduled repeats.");
            return;
        }

        if (taskId <= 0) return;

        var pendingResult = GoAsync();
        PowerManager.WakeLock? wakeLock = null;
        try
        {
            var powerManager = appContext.GetSystemService(Context.PowerService) as PowerManager;
            wakeLock = powerManager?.NewWakeLock(WakeLockFlags.Partial, "DaySeal:NotificationActionWakeLock");
            wakeLock?.Acquire(15000);
        }
        catch { }

        _ = Task.Run(() =>
        {
            try
            {
                ProcessActionInternal(appContext, action, taskId);
            }
            catch (Exception ex)
            {
                ReminderDiagnosticLog.Error("NotificationActionReceiver", $"Action processing failed: {ex.Message}");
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

    private static void ProcessActionInternal(Context context, string? action, int taskId)
    {
        if (action == AndroidReminderScheduler.AcceptAction)
        {
            DaySealReminderActions.AcceptTask(context, taskId);
            return;
        }

        if (action == AndroidReminderScheduler.DismissAction)
        {
            DaySealReminderActions.SkipTask(context, taskId, allowSkipIfActive: true);
            return;
        }

        bool notifyUpdated = false;

        DaySealTaskStorage.RunSynchronized(() =>
        {
            var task = DaySealTaskStorage.Find(taskId);
            var notificationManager = NotificationManagerCompat.From(context);
            if (task == null)
            {
                AndroidReminderScheduler.CancelTaskReminders(context, taskId);
                return;
            }

            if (action == AndroidReminderScheduler.SnoozeAction)
            {
                if (task.Done || task.Accepted)
                {
                    notificationManager?.Cancel(taskId);
                    return;
                }

                var snoozeAt = DateTimeOffset.UtcNow.AddMinutes(5);
                var snoozeMinDeadline = snoozeAt.AddMinutes(Math.Max(task.TotalDurationMinutes, 15));
                task.Dismissed = false;
                task.IsMissed = false;
                task.NextReminderAt = snoozeAt;
                task.ReminderRetryDeadline = task.ReminderRetryDeadline.HasValue && task.ReminderRetryDeadline.Value > snoozeMinDeadline
                    ? task.ReminderRetryDeadline.Value
                    : snoozeMinDeadline;
                DaySealTaskStorage.Update(task);

                AndroidReminderScheduler.CancelTaskReminders(context, taskId);
                AndroidReminderScheduler.ScheduleReminder(
                    context,
                    task,
                    isSecond: true,
                    snoozeAt.ToUnixTimeMilliseconds());

                notificationManager?.Cancel(taskId);
                ReminderDiagnosticLog.Info("NotificationActionReceiver", $"SNOOZE 5m handled for task #{task.Id}.");
                notifyUpdated = true;
                return;
            }

            if (action == AndroidReminderScheduler.CompleteAction)
            {
                task.Done = true;
                task.Accepted = false;
                task.IsTimerRunning = false;
                task.IsTimerCompleted = true;
                task.CompletedAt ??= DateTimeOffset.Now;
                task.NextReminderAt = null;

                DaySealTaskStorage.Update(task);
                AndroidReminderScheduler.CancelTaskReminders(context, taskId);
                notificationManager?.Cancel(taskId);
                notificationManager?.Cancel(AndroidReminderScheduler.TimerCompleteRequestCode(taskId));
                notificationManager?.Cancel(taskId + 400000);
                ReminderDiagnosticLog.Info("NotificationActionReceiver", $"COMPLETE handled for task #{task.Id}.");
                notifyUpdated = true;
            }
        });

        if (notifyUpdated)
            TaskUpdatedInBackground?.Invoke(taskId);
    }
}
#endif
