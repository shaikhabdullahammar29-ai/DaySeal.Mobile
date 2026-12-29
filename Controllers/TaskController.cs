using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;

namespace DaySeal.Mobile.Controllers;

public sealed class TaskOperationResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = "";
    public DaySealTask? Task { get; init; }
    public int AdditionalOccurrencesCreated { get; init; }
    public AlarmScheduleStatus AlarmStatus { get; init; } = AlarmScheduleStatus.ExactScheduled;
}

public sealed class TaskController
{
    private readonly DaySealTaskStore _store;
    private readonly IReminderScheduler _reminders;
    private readonly AppStateCoordinator _coordinator;

    public TaskController(DaySealTaskStore store, IReminderScheduler reminders, AppStateCoordinator coordinator)
    {
        _store = store;
        _reminders = reminders;
        _coordinator = coordinator;
    }

    public static string DayKey(DateTime date) => date.ToString("yyyy-MM-dd");

    public async Task<string?> ValidateTaskInputAsync(
        string? name,
        string dayKey,
        DateTimeOffset startAt,
        int durationMinutes,
        int? editingTaskId = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Please enter a task title.";

        if (name.Trim().Length > 100)
            return "Task title must be 100 characters or fewer.";

        if (durationMinutes < 1 || durationMinutes > 480)
            return "Duration must be between 1 and 480 minutes.";

        if (await _store.IsDaySealedAsync(dayKey))
            return "This day is sealed and its progress is protected. Unseal the day first to make changes.";

        var allTasks = await _store.GetAllAsync();
        var dayTasks = allTasks.Where(t => t.DayKey == dayKey).ToList();

        if (!editingTaskId.HasValue && dayTasks.Count >= 5)
            return "DaySeal allows up to 5 focused tasks per day. Complete or remove a task before adding another.";

        // Prevent exact duplicate schedule conflict (same title & same minute on same day)
        var trimmed = name.Trim();
        var duplicate = dayTasks.Any(t =>
            (!editingTaskId.HasValue || t.Id != editingTaskId.Value) &&
            string.Equals(t.Name.Trim(), trimmed, StringComparison.OrdinalIgnoreCase) &&
            Math.Abs((t.StartAt - startAt).TotalMinutes) < 1);

        if (duplicate)
            return $"A task named '{trimmed}' is already scheduled at {startAt.ToLocalTime():h:mm tt} on this date.";

        return null;
    }

    public async Task<TaskOperationResult> CreateTaskAsync(DaySealTask draft)
    {
        var validationError = await ValidateTaskInputAsync(draft.Name, draft.DayKey, draft.StartAt, draft.TotalDurationMinutes);
        if (validationError != null)
            return new TaskOperationResult { Success = false, Message = validationError };

        draft.ScheduleVersion = 1;
        draft.CreatedAt = DateTimeOffset.Now;
        draft.UpdatedAt = DateTimeOffset.Now;
        draft.PausedRemainingSeconds = draft.TotalDurationMinutes * 60;
        draft.CaptureLocalScheduleFromStartAt();
        draft.StartAt = draft.ResolveIntendedLocalStartAt();
        draft.EndAt = draft.StartAt.AddMinutes(draft.TotalDurationMinutes);
        draft.ReminderRetryDeadline = draft.ComputeRetryDeadline();
        if (draft.RepeatPattern != TaskRepeatPattern.None && string.IsNullOrWhiteSpace(draft.RecurrenceGroupId))
            draft.RecurrenceGroupId = Guid.NewGuid().ToString("N");

        var saved = await _store.AddAsync(draft);
        ReminderDiagnosticLog.Info("A:TASK_SAVED",
            $"Task #{saved.Id} ('{saved.Name}') saved at {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}; scheduled={saved.StartAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}; dur={saved.TotalDurationMinutes}m; v{saved.ScheduleVersion}");

        AlarmScheduleStatus alarmStatus = AlarmScheduleStatus.ExactScheduled;
        try
        {
            alarmStatus = await _reminders.ScheduleTaskReminderAsync(saved);
        }
        catch (Exception ex)
        {
            alarmStatus = AlarmScheduleStatus.Failed;
            System.Diagnostics.Debug.WriteLine($"[DaySeal] Alarm schedule notice: {ex.Message}");
        }

        // Schedule up to 7 upcoming repeat occurrences if repeat pattern is selected
        int extraCount = 0;
        if (saved.RepeatPattern != TaskRepeatPattern.None)
        {
            extraCount = await CreateFutureRepeatOccurrencesAsync(saved);
        }

        _coordinator.NotifyTasksChanged();

        var summary = extraCount > 0
            ? $"Scheduled '{saved.Name}' + {extraCount} upcoming repeat occurrences."
            : $"Reminder set for {saved.ReminderDisplay} ({saved.TotalDurationMinutes}m duration).";

        summary = DescribeAlarmScheduleOutcome(summary, alarmStatus, isUpdate: false);

        return new TaskOperationResult
        {
            Success = true,
            Message = summary,
            Task = saved,
            AdditionalOccurrencesCreated = extraCount,
            AlarmStatus = alarmStatus
        };
    }

    public void OpenExactAlarmSettings() => _reminders.OpenExactAlarmSettings();
    public void OpenNotificationSettings() => _reminders.OpenNotificationSettings();
    public void OpenNotificationChannelSettings() => _reminders.OpenNotificationChannelSettings();

    private static string DescribeAlarmScheduleOutcome(string baseSummary, AlarmScheduleStatus alarmStatus, bool isUpdate)
    {
        var verb = isUpdate ? "Task updated" : "Task saved";
        return alarmStatus switch
        {
            AlarmScheduleStatus.ExactScheduled => baseSummary,
            AlarmScheduleStatus.ExactPermissionRequired =>
                $"{verb}, but NO exact alarm was scheduled because 'Alarms & reminders' permission is disabled in Android Settings.",
            AlarmScheduleStatus.NotificationsDisabled =>
                $"{verb}, but reminders cannot alert because Notifications are disabled in Android Settings.",
            AlarmScheduleStatus.ChannelDisabled =>
                $"{verb}, but DaySeal's notification channel is disabled in Android Settings.",
            AlarmScheduleStatus.Failed =>
                $"{verb}, but Android did not accept the exact alarm request.",
            _ => baseSummary
        };
    }

    private async Task<int> CreateFutureRepeatOccurrencesAsync(DaySealTask template)
    {
        if (!DateTime.TryParse(template.DayKey, out var baseDate))
            return 0;

        var created = 0;
        var daysAhead = 1;
        var localTime = template.StartAt.ToLocalTime().TimeOfDay;

        while (created < 7 && daysAhead <= 49)
        {
            var candidateDate = baseDate.AddDays(daysAhead);
            daysAhead++;

            bool matches = template.RepeatPattern switch
            {
                TaskRepeatPattern.Daily => true,
                TaskRepeatPattern.Weekdays => candidateDate.DayOfWeek != DayOfWeek.Saturday && candidateDate.DayOfWeek != DayOfWeek.Sunday,
                TaskRepeatPattern.Weekly => (candidateDate - baseDate).Days % 7 == 0,
                _ => false
            };

            if (!matches) continue;

            var dayKey = DayKey(candidateDate);
            if (await _store.IsDaySealedAsync(dayKey)) continue;

            var all = await _store.GetAllAsync();
            var existingOnDay = all.Where(t => t.DayKey == dayKey).ToList();
            if (existingOnDay.Count >= 5) continue;

            var candidateStart = new DateTimeOffset(DateTime.SpecifyKind(candidateDate.Date.Add(localTime), DateTimeKind.Local));
            var duplicate = existingOnDay.Any(t =>
                string.Equals(t.Name.Trim(), template.Name.Trim(), StringComparison.OrdinalIgnoreCase) &&
                Math.Abs((t.StartAt - candidateStart).TotalMinutes) < 1);
            if (duplicate) continue;

            var clone = new DaySealTask
            {
                DayKey = dayKey,
                Name = template.Name,
                Notes = template.Notes,
                Priority = template.Priority,
                StartAt = candidateStart,
                EndAt = candidateStart.AddMinutes(template.TotalDurationMinutes),
                TotalDurationMinutes = template.TotalDurationMinutes,
                PausedRemainingSeconds = template.TotalDurationMinutes * 60,
                RepeatMissedEvery5Min = template.RepeatMissedEvery5Min,
                RetryPolicy = template.RetryPolicy,
                RepeatPattern = template.RepeatPattern,
                RecurrenceGroupId = template.RecurrenceGroupId,
                ScheduleVersion = 1
            };
            clone.CaptureLocalScheduleFromStartAt();
            clone.ReminderRetryDeadline = clone.ComputeRetryDeadline();

            var savedClone = await _store.AddAsync(clone);
            try
            {
                await _reminders.ScheduleTaskReminderAsync(savedClone);
            }
            catch { }

            created++;
        }

        return created;
    }

    public async Task<TaskOperationResult> UpdateTaskAsync(DaySealTask updated)
    {
        var validationError = await ValidateTaskInputAsync(updated.Name, updated.DayKey, updated.StartAt, updated.TotalDurationMinutes, updated.Id);
        if (validationError != null)
            return new TaskOperationResult { Success = false, Message = validationError };

        await _reminders.CancelTaskReminderAsync(updated.Id);
        await _reminders.CancelTimerCompletionAsync(updated.Id);

        updated.ScheduleVersion++;
        updated.CaptureLocalScheduleFromStartAt();
        updated.StartAt = updated.ResolveIntendedLocalStartAt();
        updated.EndAt = updated.StartAt.AddMinutes(updated.TotalDurationMinutes);
        updated.ReminderRetryDeadline = updated.ComputeRetryDeadline();
        updated.FirstReminderSent = false;
        updated.Dismissed = false;
        updated.IsMissed = false;
        updated.NextReminderAt = null;
        updated.CompletionNotificationSent = false;
        updated.UpdatedAt = DateTimeOffset.Now;

        if (!updated.IsTimerRunning)
        {
            updated.PausedRemainingSeconds = updated.TotalDurationMinutes * 60;
        }
        else if (updated.TimerStartedAt.HasValue)
        {
            updated.TimerTargetEndTime = updated.TimerStartedAt.Value.AddMinutes(updated.TotalDurationMinutes);
        }

        await _store.UpdateAsync(updated);
        ReminderDiagnosticLog.Info("A:TASK_SAVED",
            $"Task #{updated.Id} ('{updated.Name}') updated at {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}; scheduled={updated.StartAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}; dur={updated.TotalDurationMinutes}m; v{updated.ScheduleVersion}");

        AlarmScheduleStatus alarmStatus = AlarmScheduleStatus.ExactScheduled;
        try
        {
            if (updated.IsTimerRunning)
                await _reminders.ScheduleTimerCompletionAsync(updated);
            else if (!updated.Done && !updated.Accepted)
                alarmStatus = await _reminders.ScheduleTaskReminderAsync(updated);
        }
        catch (Exception ex)
        {
            alarmStatus = AlarmScheduleStatus.Failed;
            System.Diagnostics.Debug.WriteLine($"[DaySeal] Reschedule warning: {ex.Message}");
        }

        _coordinator.NotifyTasksChanged();
        var msg = DescribeAlarmScheduleOutcome("Task updated and alarms synced.", alarmStatus, isUpdate: true);
        return new TaskOperationResult { Success = true, Message = msg, Task = updated, AlarmStatus = alarmStatus };
    }

    public async Task<DaySealTask?> AcceptAndStartTaskAsync(DaySealTask task)
    {
        var latest = await _store.GetByIdAsync(task.Id) ?? task;
        if (latest.Done) return latest;
        if (latest.Dismissed)
            throw new InvalidOperationException("This task was already skipped and cannot start a focus countdown.");

        var now = DateTimeOffset.Now;
        var durationMins = latest.TotalDurationMinutes > 0 ? latest.TotalDurationMinutes : 30;
        double seconds = (!latest.Accepted || latest.PausedRemainingSeconds <= 0 || latest.IsTimerCompleted)
            ? durationMins * 60
            : latest.PausedRemainingSeconds;

        latest.Accepted = true;
        latest.Dismissed = false;
        latest.IsMissed = false;
        latest.NextReminderAt = null;
        latest.IsTimerRunning = true;
        latest.IsTimerCompleted = false;
        latest.CompletionNotificationSent = false;
        latest.TotalDurationMinutes = durationMins;
        latest.TimerStartedAt ??= now;
        latest.TimerTargetEndTime = now.AddSeconds(seconds);
        latest.PausedRemainingSeconds = seconds;
        latest.UpdatedAt = now;

        if (!await _store.UpdateAsync(latest))
            throw new InvalidOperationException("Failed to persist accepted task state.");

        await _store.SetActiveTimerTaskIdAsync(latest.Id);
        await _reminders.CancelTaskReminderAsync(latest.Id);
        await _reminders.ScheduleTimerCompletionAsync(latest);

        _coordinator.NotifyTasksChanged();
        return latest;
    }

    public async Task<DaySealTask?> PauseTaskTimerAsync(DaySealTask task)
    {
        if (!task.IsTimerRunning) return task;

        var remaining = task.GetRemainingTime();
        task.PausedRemainingSeconds = Math.Max(1, remaining.TotalSeconds);
        task.IsTimerRunning = false;
        task.UpdatedAt = DateTimeOffset.Now;

        await _reminders.CancelTimerCompletionAsync(task.Id);
        await _store.UpdateAsync(task);
        _coordinator.NotifyTasksChanged();
        return task;
    }

    public async Task<DaySealTask?> ResetTaskTimerAsync(DaySealTask task)
    {
        var mins = task.TotalDurationMinutes > 0 ? task.TotalDurationMinutes : 30;
        task.IsTimerRunning = false;
        task.TimerTargetEndTime = null;
        task.TimerStartedAt = null;
        task.IsTimerCompleted = false;
        task.PausedRemainingSeconds = mins * 60;
        task.UpdatedAt = DateTimeOffset.Now;

        await _reminders.CancelTimerCompletionAsync(task.Id);
        await _store.UpdateAsync(task);
        _coordinator.NotifyTasksChanged();
        return task;
    }

    public async Task<DaySealTask?> CompleteTaskAsync(DaySealTask task, bool sendCompletionNotification = false)
    {
        task.Done = true;
        task.Accepted = false;
        task.Dismissed = false;
        task.IsMissed = false;
        task.IsTimerRunning = false;
        task.IsTimerCompleted = true;
        task.NextReminderAt = null;
        task.CompletedAt ??= DateTimeOffset.Now;
        task.UpdatedAt = DateTimeOffset.Now;

        await _reminders.CancelTaskReminderAsync(task.Id);
        await _reminders.CancelTimerCompletionAsync(task.Id);

        if (sendCompletionNotification && !task.CompletionNotificationSent)
        {
            task.CompletionNotificationSent = true;
            await _store.UpdateAsync(task);
            await _reminders.SendImmediateCompletionNotificationAsync(task);
        }
        else
        {
            await _store.UpdateAsync(task);
        }

        var activeId = await _store.GetActiveTimerTaskIdAsync();
        if (activeId == task.Id)
            await _store.SetActiveTimerTaskIdAsync(null);

        _coordinator.NotifyTasksChanged();
        return task;
    }

    public async Task<DaySealTask?> SkipTaskAsync(DaySealTask task, bool fromReminderAlert = false)
    {
        var latest = await _store.GetByIdAsync(task.Id) ?? task;
        if (latest.Done) return latest;
        if (fromReminderAlert && (latest.Accepted || latest.IsTimerRunning))
            throw new InvalidOperationException("This task was already accepted and cannot be skipped from the reminder.");

        var now = DateTimeOffset.Now;
        latest.Dismissed = true;
        latest.Accepted = false;
        latest.IsTimerRunning = false;
        latest.NextReminderAt = null;
        latest.SkippedAt = now;
        latest.UpdatedAt = now;

        if (!await _store.UpdateAsync(latest))
            throw new InvalidOperationException("Failed to persist skipped task state.");

        var activeId = await _store.GetActiveTimerTaskIdAsync();
        if (activeId == latest.Id)
            await _store.SetActiveTimerTaskIdAsync(null);

        await _reminders.CancelTaskReminderAsync(latest.Id);
        await _reminders.CancelTimerCompletionAsync(latest.Id);

        _coordinator.NotifyTasksChanged();
        return latest;
    }

    public async Task<bool> DeleteTaskAsync(int taskId)
    {
        await _reminders.CancelTaskReminderAsync(taskId);
        await _reminders.CancelTimerCompletionAsync(taskId);
        var deleted = await _store.DeleteAsync(taskId);
        if (deleted)
            _coordinator.NotifyTasksChanged();
        return deleted;
    }

    public async Task<List<DaySealTask>> ReconcileAndGetAllAsync()
    {
        var all = await _store.GetAllAsync();
        var now = DateTimeOffset.Now;
        bool changed = false;

        foreach (var t in all)
        {
            if (t.IsTimerRunning && t.TimerTargetEndTime.HasValue && now >= t.TimerTargetEndTime.Value)
            {
                t.Done = true;
                t.Accepted = false;
                t.IsTimerRunning = false;
                t.IsTimerCompleted = true;
                t.CompletedAt ??= t.TimerTargetEndTime.Value;
                if (!t.CompletionNotificationSent)
                {
                    t.CompletionNotificationSent = true;
                    await _reminders.SendImmediateCompletionNotificationAsync(t);
                }
                await _reminders.CancelTaskReminderAsync(t.Id);
                await _store.UpdateAsync(t);
                changed = true;
            }
            else if (!t.Done && !t.Accepted && !t.Dismissed && !t.IsMissed &&
                     t.ReminderRetryDeadline.HasValue && now > t.ReminderRetryDeadline.Value.AddMinutes(1))
            {
                t.IsMissed = true;
                t.NextReminderAt = null;
                await _reminders.CancelTaskReminderAsync(t.Id);
                await _store.UpdateAsync(t);
                changed = true;
            }
        }

        if (changed)
            all = await _store.GetAllAsync();

        return all;
    }
}
