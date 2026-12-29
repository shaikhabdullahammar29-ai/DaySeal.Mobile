using System.Text.Json.Serialization;
using Microsoft.Maui.Graphics;

namespace DaySeal.Mobile.Models;

public enum TaskWorkflowStatus
{
    Scheduled,
    Pending,
    Accepted,
    InProgress,
    Completed,
    Skipped,
    Missed
}

public enum TaskRepeatPattern
{
    None,
    Daily,
    Weekdays,
    Weekly
}

public enum ReminderRetryPolicy
{
    SmartWindow,    // Repeats every 5m for max(Duration, 30m) so short tasks still repeat
    StrictDuration, // Repeats every 5m strictly within Duration window
    ExtendedTwoHour,// Repeats every 5m up to 120m until Accepted
    SingleAlert     // Fires once at scheduled time with no 5m auto-repeat
}

public sealed class DaySealTask
{
    public int Id { get; set; }
    public string DayKey { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>
    /// Scheduled reminder time (when DaySeal triggers the alarm).
    /// </summary>
    public DateTimeOffset StartAt { get; set; }

    /// <summary>
    /// Legacy EndAt preserved for backward compatibility with existing JSON data.
    /// </summary>
    public DateTimeOffset EndAt { get; set; }

    [JsonIgnore]
    public DateTimeOffset ReminderTime
    {
        get => StartAt;
        set => StartAt = value;
    }

    /// <summary>
    /// Configured work duration in minutes. Countdown begins ONLY upon ACCEPT.
    /// </summary>
    public int TotalDurationMinutes { get; set; } = 30;

    public string Priority { get; set; } = "Medium";
    public string Notes { get; set; } = "";
    public bool Done { get; set; }

    /// <summary>
    /// True once user pressed ACCEPT (from notification or in-app).
    /// </summary>
    public bool Accepted { get; set; }

    /// <summary>
    /// True when the user explicitly skipped or dismissed the task reminder.
    /// </summary>
    public bool Dismissed { get; set; }

    /// <summary>
    /// True once the initial alarm has fired and awaits user ACCEPT.
    /// </summary>
    public bool FirstReminderSent { get; set; }

    /// <summary>
    /// Next scheduled 5-minute repeat reminder timestamp.
    /// </summary>
    public DateTimeOffset? NextReminderAt { get; set; }

    /// <summary>
    /// Cutoff deadline for 5-minute repeating reminders.
    /// </summary>
    public DateTimeOffset? ReminderRetryDeadline { get; set; }

    /// <summary>
    /// Monotonically incremented whenever task schedule changes to drop stale alarms.
    /// </summary>
    public int ScheduleVersion { get; set; } = 1;

    /// <summary>
    /// True when reminder retry window expired without user accepting.
    /// </summary>
    public bool IsMissed { get; set; }

    /// <summary>
    /// Guards against duplicate task completion notifications.
    /// </summary>
    public bool CompletionNotificationSent { get; set; }

    // Reminder & Recurrence Options
    public bool RepeatMissedEvery5Min { get; set; } = true;
    public int ReminderIntervalMinutes { get; set; } = 5;
    public ReminderRetryPolicy RetryPolicy { get; set; } = ReminderRetryPolicy.SmartWindow;
    public TaskRepeatPattern RepeatPattern { get; set; } = TaskRepeatPattern.None;
    public string RecurrenceGroupId { get; set; } = "";

    // Intended wall-clock local schedule so timezone/DST changes preserve the user's chosen clock time
    public string ScheduledLocalDate { get; set; } = "";
    public string ScheduledLocalTime { get; set; } = "";

    // Lifecycle Timestamps
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? SkippedAt { get; set; }

    // Real-Time Focus Timer State
    public bool IsTimerRunning { get; set; }
    public DateTimeOffset? TimerStartedAt { get; set; }

    public DateTimeOffset? AcceptedAt
    {
        get => TimerStartedAt;
        set => TimerStartedAt = value;
    }

    public DateTimeOffset? TimerTargetEndTime { get; set; }

    [JsonIgnore]
    public DateTimeOffset? ActiveStartTime
    {
        get => TimerStartedAt;
        set => TimerStartedAt = value;
    }

    [JsonIgnore]
    public DateTimeOffset? ActiveEndTime
    {
        get => TimerTargetEndTime;
        set => TimerTargetEndTime = value;
    }

    public double PausedRemainingSeconds { get; set; }
    public bool IsTimerCompleted { get; set; }

    [JsonIgnore]
    public TaskWorkflowStatus WorkflowStatus
    {
        get
        {
            if (Done)
                return TaskWorkflowStatus.Completed;
            if (IsTimerRunning)
                return TaskWorkflowStatus.InProgress;
            if (Dismissed)
                return TaskWorkflowStatus.Skipped;
            if (IsMissed || (!Accepted && ReminderRetryDeadline.HasValue && DateTimeOffset.UtcNow > ReminderRetryDeadline.Value.AddMinutes(1)))
                return TaskWorkflowStatus.Missed;
            if (Accepted)
                return TaskWorkflowStatus.Accepted;
            if (FirstReminderSent || StartAt <= DateTimeOffset.Now)
                return TaskWorkflowStatus.Pending;
            return TaskWorkflowStatus.Scheduled;
        }
    }

    [JsonIgnore]
    public string StatusText => WorkflowStatus switch
    {
        TaskWorkflowStatus.Completed => "COMPLETED",
        TaskWorkflowStatus.InProgress => "IN PROGRESS",
        TaskWorkflowStatus.Accepted => "ACCEPTED",
        TaskWorkflowStatus.Pending => "PENDING",
        TaskWorkflowStatus.Skipped => "SKIPPED",
        TaskWorkflowStatus.Missed => "MISSED",
        _ => "SCHEDULED"
    };

    [JsonIgnore]
    public Color StatusColor => WorkflowStatus switch
    {
        TaskWorkflowStatus.Completed => Color.FromArgb("#49E1A3"),
        TaskWorkflowStatus.InProgress => Color.FromArgb("#72D7FF"),
        TaskWorkflowStatus.Accepted => Color.FromArgb("#75C9FF"),
        TaskWorkflowStatus.Pending => Color.FromArgb("#F9CB4B"),
        TaskWorkflowStatus.Skipped => Color.FromArgb("#8FA3BD"),
        TaskWorkflowStatus.Missed => Color.FromArgb("#FF7087"),
        _ => Color.FromArgb("#9CB4D4")
    };

    [JsonIgnore]
    public Color StatusBadgeBackground => WorkflowStatus switch
    {
        TaskWorkflowStatus.Completed => Color.FromArgb("#173C32"),
        TaskWorkflowStatus.InProgress => Color.FromArgb("#173B59"),
        TaskWorkflowStatus.Accepted => Color.FromArgb("#1C3454"),
        TaskWorkflowStatus.Pending => Color.FromArgb("#3B311B"),
        TaskWorkflowStatus.Skipped => Color.FromArgb("#1E2836"),
        TaskWorkflowStatus.Missed => Color.FromArgb("#3D1E28"),
        _ => Color.FromArgb("#1A283D")
    };

    [JsonIgnore]
    public Color PriorityColor => Priority.Equals("High", StringComparison.OrdinalIgnoreCase)
        ? Color.FromArgb("#FF7087")
        : Priority.Equals("Low", StringComparison.OrdinalIgnoreCase)
            ? Color.FromArgb("#75C9FF")
            : Color.FromArgb("#F9CB4B");

    [JsonIgnore]
    public string ReminderDisplay => $"{StartAt.ToLocalTime():h:mm tt}";

    [JsonIgnore]
    public string DateDisplay => DateTime.TryParse(DayKey, out var d)
        ? d.ToString("ddd, dd MMM yyyy")
        : StartAt.ToLocalTime().ToString("ddd, dd MMM yyyy");

    [JsonIgnore]
    public string RepeatDisplay => RepeatPattern switch
    {
        TaskRepeatPattern.Daily => "Repeats Daily",
        TaskRepeatPattern.Weekdays => "Weekdays (Mon–Fri)",
        TaskRepeatPattern.Weekly => "Repeats Weekly",
        _ => "One-time"
    };

    /// <summary>
    /// Populates intended local wall-clock date/time strings from StartAt.
    /// </summary>
    public void CaptureLocalScheduleFromStartAt()
    {
        var local = StartAt.ToLocalTime();
        ScheduledLocalDate = local.Date.ToString("yyyy-MM-dd");
        ScheduledLocalTime = local.TimeOfDay.ToString(@"hh\:mm\:ss");
    }

    /// <summary>
    /// Resolves the scheduled start timestamp according to the user's current local timezone and DST rules.
    /// Guarantees tasks trigger at their intended local clock time across timezone or DST shifts.
    /// </summary>
    public DateTimeOffset ResolveIntendedLocalStartAt()
    {
        if (DateTime.TryParseExact(ScheduledLocalDate, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var localDate) &&
            TimeSpan.TryParse(ScheduledLocalTime, out var localTime))
        {
            var wallLocal = DateTime.SpecifyKind(localDate.Date.Add(localTime), DateTimeKind.Unspecified);
            var tz = TimeZoneInfo.Local;

            // Advance cleanly past spring-forward DST gaps where an hour does not exist locally
            while (tz.IsInvalidTime(wallLocal))
            {
                wallLocal = wallLocal.AddMinutes(1);
            }

            var offset = tz.GetUtcOffset(wallLocal);
            return new DateTimeOffset(wallLocal, offset);
        }

        return StartAt;
    }

    /// <summary>
    /// Computes the cutoff deadline for 5-minute repeat reminders based on configured RetryPolicy.
    /// Returns null if RetryPolicy is SingleAlert or RepeatMissedEvery5Min is false.
    /// </summary>
    public DateTimeOffset? ComputeRetryDeadline()
    {
        var effectiveStart = ResolveIntendedLocalStartAt();
        if (!RepeatMissedEvery5Min || RetryPolicy == ReminderRetryPolicy.SingleAlert)
            return effectiveStart.AddMinutes(5); // Safe delivery grace window for single-shot alert

        var mins = TotalDurationMinutes > 0 ? TotalDurationMinutes : 30;
        var windowMinutes = RetryPolicy switch
        {
            ReminderRetryPolicy.StrictDuration => mins,
            ReminderRetryPolicy.ExtendedTwoHour => Math.Max(mins, 120),
            _ => Math.Max(mins, 30) // SmartWindow ensures short tasks (1m-15m) still support 5m repeat
        };

        return effectiveStart.AddMinutes(windowMinutes);
    }

    /// <summary>
    /// Wall-clock accurate remaining time calculation. Never relies solely on in-memory counters.
    /// </summary>
    public TimeSpan GetRemainingTime()
    {
        if (IsTimerCompleted || Done)
            return TimeSpan.Zero;

        if (IsTimerRunning && TimerTargetEndTime.HasValue)
        {
            var remaining = TimerTargetEndTime.Value - DateTimeOffset.Now;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }

        if (PausedRemainingSeconds > 0)
        {
            return TimeSpan.FromSeconds(PausedRemainingSeconds);
        }

        var minutes = TotalDurationMinutes > 0 ? TotalDurationMinutes : 30;
        return TimeSpan.FromMinutes(minutes);
    }

    public double GetProgressFraction()
    {
        var totalSecs = (TotalDurationMinutes > 0 ? TotalDurationMinutes : 30) * 60.0;
        if (totalSecs <= 0) return 0;

        var remSecs = GetRemainingTime().TotalSeconds;
        var fraction = 1.0 - (remSecs / totalSecs);
        return Math.Clamp(fraction, 0.0, 1.0);
    }

    [JsonIgnore]
    public string FormattedRemainingTime
    {
        get
        {
            var rem = GetRemainingTime();
            return rem.TotalHours >= 1
                ? $"{(int)rem.TotalHours:D2}:{rem.Minutes:D2}:{rem.Seconds:D2}"
                : $"{rem.Minutes:D2}:{rem.Seconds:D2}";
        }
    }
}
