#if ANDROID
using Android.Content;
using AndroidX.Core.App;
using DaySeal.Mobile.Services;

namespace DaySeal.Mobile.Platforms.Android.Services;

/// <summary>
/// Single atomic entry point for Accept and Skip actions triggered from either
/// notification action buttons or the dedicated full-screen reminder screen.
/// Ensures ringtone silencing, alarm cancellation, completion scheduling, and storage
/// transitions happen under DaySealTaskStorage's synchronization gate without conflicts.
/// </summary>
internal static class DaySealReminderActions
{
    internal static event Action<int, string>? TaskTransitionApplied;

    public static ReminderTransitionResult AcceptTask(Context context, int taskId, bool stopRingtone = true)
    {
        var appContext = context.ApplicationContext ?? context;
        if (stopRingtone)
        {
            ReminderAlarmService.StopRinging(appContext, taskId);
        }

        ReminderTransitionResult result = new(ReminderTransitionOutcome.NotFound, null, "Task not found.");
        DaySealTaskStorage.RunSynchronized(() =>
        {
            result = DaySealTaskStorage.TryAcceptTaskAtomically(taskId, DateTimeOffset.Now);
            var notificationManager = NotificationManagerCompat.From(appContext);

            if (result.Outcome == ReminderTransitionOutcome.Applied && result.Task != null)
            {
                AndroidReminderScheduler.CancelTaskReminders(appContext, taskId);
                AndroidReminderScheduler.ScheduleTimerCompleteAlarm(
                    appContext,
                    result.Task,
                    result.Task.TimerTargetEndTime!.Value.ToUnixTimeMilliseconds());
                notificationManager?.Cancel(taskId);

                ReminderDiagnosticLog.Info("DAYSEAL_ACTION",
                    $"ACCEPT committed atomically for task #{taskId}; focus ends at {result.Task.TimerTargetEndTime?.ToLocalTime():HH:mm:ss}.");
            }
            else if (result.Outcome == ReminderTransitionOutcome.AlreadyInState)
            {
                AndroidReminderScheduler.CancelTaskReminders(appContext, taskId);
                notificationManager?.Cancel(taskId);
                ReminderDiagnosticLog.Info("DAYSEAL_ACTION",
                    $"ACCEPT idempotent sync for already-active task #{taskId}.");
            }
            else if (result.Outcome is ReminderTransitionOutcome.NotFound or ReminderTransitionOutcome.ConflictCompleted)
            {
                AndroidReminderScheduler.CancelTaskReminders(appContext, taskId);
                notificationManager?.Cancel(taskId);
            }
        });

        if (result.Outcome is ReminderTransitionOutcome.Applied or ReminderTransitionOutcome.AlreadyInState)
        {
            NotificationActionReceiver.RaiseTaskAccepted(taskId);
            NotificationActionReceiver.RaiseTaskUpdated(taskId);
            TaskTransitionApplied?.Invoke(taskId, "ACCEPT");
        }
        else
        {
            ReminderDiagnosticLog.Warn("DAYSEAL_ACTION",
                $"ACCEPT rejected for task #{taskId}: {result.Outcome} ({result.ErrorMessage})");
        }

        return result;
    }

    public static ReminderTransitionResult SkipTask(Context context, int taskId, bool allowSkipIfActive = false, bool stopRingtone = true)
    {
        var appContext = context.ApplicationContext ?? context;
        if (stopRingtone)
        {
            ReminderAlarmService.StopRinging(appContext, taskId);
        }

        ReminderTransitionResult result = new(ReminderTransitionOutcome.NotFound, null, "Task not found.");
        DaySealTaskStorage.RunSynchronized(() =>
        {
            result = DaySealTaskStorage.TrySkipTaskAtomically(taskId, DateTimeOffset.Now, allowSkipIfActive);
            var notificationManager = NotificationManagerCompat.From(appContext);

            if (result.Outcome is ReminderTransitionOutcome.Applied or ReminderTransitionOutcome.AlreadyInState)
            {
                AndroidReminderScheduler.CancelTaskReminders(appContext, taskId);
                AndroidReminderScheduler.CancelTimerCompleteAlarm(appContext, taskId);
                notificationManager?.Cancel(taskId);

                ReminderDiagnosticLog.Info("DAYSEAL_ACTION",
                    $"SKIP committed atomically for task #{taskId} (skippedAt={result.Task?.SkippedAt?.ToLocalTime():HH:mm:ss}).");
            }
            else if (result.Outcome is ReminderTransitionOutcome.NotFound or ReminderTransitionOutcome.ConflictCompleted)
            {
                AndroidReminderScheduler.CancelTaskReminders(appContext, taskId);
                notificationManager?.Cancel(taskId);
            }
        });

        if (result.Outcome is ReminderTransitionOutcome.Applied or ReminderTransitionOutcome.AlreadyInState)
        {
            NotificationActionReceiver.RaiseTaskUpdated(taskId);
            TaskTransitionApplied?.Invoke(taskId, "SKIP");
        }
        else
        {
            ReminderDiagnosticLog.Warn("DAYSEAL_ACTION",
                $"SKIP rejected for task #{taskId}: {result.Outcome} ({result.ErrorMessage})");
        }

        return result;
    }
}
#endif
