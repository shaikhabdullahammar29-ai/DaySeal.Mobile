using DaySeal.Mobile.Models;

namespace DaySeal.Mobile.Services;

public enum AlarmScheduleStatus
{
    ExactScheduled,
    ExactPermissionRequired,
    NotificationsDisabled,
    ChannelDisabled,
    SkippedNotEligible,
    Failed
}

public enum OemFamily
{
    OtherAndroid,
    VivoIqoo,
    Samsung,
    XiaomiRedmiPoco,
    OppoRealmeOnePlus,
    Motorola,
    GooglePixel
}

public sealed class DeviceBackgroundGuidance
{
    public string Manufacturer { get; init; } = "";
    public string Brand { get; init; } = "";
    public string Model { get; init; } = "";
    public string AndroidVersionLabel { get; init; } = "";
    public int ApiLevel { get; init; }
    public OemFamily OemFamily { get; init; } = OemFamily.OtherAndroid;
    public bool IsVivoOrIqoo { get; init; }
    public bool IsRestrictiveOem { get; init; }
    public bool ExactAlarmPermissionRequiredByOs { get; init; } = true;
    public bool HasAutoStartFeature { get; init; }
    public bool AutoStartIntentAvailable { get; init; }
    public bool VendorPowerIntentAvailable { get; init; }
    public string Headline { get; init; } = "";
    public string Explanation { get; init; } = "";
    public string StepsText { get; init; } = "";
}

public sealed class UniversalDiagnosticReport
{
    public string Manufacturer { get; init; } = "";
    public string Brand { get; init; } = "";
    public string Model { get; init; } = "";
    public string AndroidVersion { get; init; } = "";
    public int ApiLevel { get; init; }

    // 8 Universal Checks
    public bool NotificationsEnabled { get; init; }
    public bool NotificationChannelAvailable { get; init; }
    public string NotificationChannelDetail { get; init; } = "";
    public bool ExactAlarmsEnabled { get; init; }
    public string ExactAlarmPolicyDetail { get; init; } = "";
    public bool FullScreenIntentEnabled { get; init; } = true;
    public string FullScreenIntentDetail { get; init; } = "";
    public bool BatteryUnrestricted { get; init; }
    public bool PowerSaveModeActive { get; init; }
    public bool IsBackgroundRestricted { get; init; }
    public string StandbyBucketLabel { get; init; } = "Unknown";
    public bool IsStandbyRestrictedState { get; init; }
    public bool ReceiversRegistered { get; init; }
    public string ReceiversDetail { get; init; } = "";
    public bool CanScheduleAndRestoreAlarms { get; init; }
    public string StorageAndAlarmDetail { get; init; } = "";

    public string OverallStatus { get; init; } = "Checking";
    public List<string> ActionableWarnings { get; init; } = new();
    public string RegisteredAlarmsSummary { get; init; } = "";

    public string ToDiagnosticText()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("=== DAYSEAL UNIVERSAL DIAGNOSTICS ===");
        sb.AppendLine($"Device: {Manufacturer} ({Brand}) {Model}");
        sb.AppendLine($"OS: Android {AndroidVersion} (API {ApiLevel})");
        sb.AppendLine($"Overall Status: {OverallStatus}");
        sb.AppendLine();
        sb.AppendLine($"1. Notifications Permission: {(NotificationsEnabled ? "GRANTED" : "DENIED")}");
        sb.AppendLine($"2. Notification Channels: {(NotificationChannelAvailable ? "ENABLED" : "BLOCKED")} ({NotificationChannelDetail})");
        sb.AppendLine($"3. Exact Alarms Access: {(ExactAlarmsEnabled ? "ALLOWED" : "DISABLED")} ({ExactAlarmPolicyDetail})");
        sb.AppendLine($"4. Full-Screen Intent: {(FullScreenIntentEnabled ? "ALLOWED" : "DISABLED")} ({FullScreenIntentDetail})");
        sb.AppendLine($"5. Battery Optimization: {(BatteryUnrestricted ? "UNRESTRICTED" : "OPTIMIZED")} | PowerSaver={(PowerSaveModeActive ? "ON" : "OFF")}");
        sb.AppendLine($"6. Background Restriction (API 28+): {(IsBackgroundRestricted ? "RESTRICTED" : "ALLOWED")}");
        sb.AppendLine($"7. Standby Execution State: Bucket={StandbyBucketLabel} (Restricted={IsStandbyRestrictedState})");
        sb.AppendLine($"8. Receivers & FGS Registered: {(ReceiversRegistered ? "VERIFIED" : "ISSUE")} ({ReceiversDetail})");
        sb.AppendLine($"9. Alarm & Storage Readiness: {(CanScheduleAndRestoreAlarms ? "READY" : "ISSUE")} ({StorageAndAlarmDetail})");

        if (ActionableWarnings.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Actionable Notes:");
            foreach (var w in ActionableWarnings)
                sb.AppendLine($"- {w}");
        }

        if (!string.IsNullOrWhiteSpace(RegisteredAlarmsSummary))
        {
            sb.AppendLine();
            sb.AppendLine("Tracked OS PendingIntents:");
            sb.AppendLine(RegisteredAlarmsSummary);
        }

        return sb.ToString();
    }
}

public interface IReminderScheduler
{
    Task RequestPermissionsAsync();
    Task<bool> RequestNotificationPermissionAsync();
    Task<AlarmScheduleStatus> ScheduleTaskReminderAsync(DaySealTask task);
    Task CancelTaskReminderAsync(int taskId);
    Task RescheduleAllPendingRemindersAsync();

    Task ScheduleTimerCompletionAsync(DaySealTask task);
    Task CancelTimerCompletionAsync(int taskId);
    Task SendImmediateCompletionNotificationAsync(DaySealTask task);

    Task<AlarmScheduleStatus> ScheduleTestReminderAsync(int seconds);
    long GetAppInstallOrUpdateStamp();
    bool AreNotificationsEnabled();
    bool IsReminderChannelEnabled();
    bool CanScheduleExactAlarms();
    bool CanUseFullScreenIntent();
    bool IsIgnoringBatteryOptimizations();
    bool ShouldOpenNotificationSettings();
    DeviceBackgroundGuidance GetDeviceBackgroundGuidance();
    UniversalDiagnosticReport GetUniversalDiagnostics();
    string GetRegisteredAlarmsSummary();

    void OpenNotificationSettings();
    void OpenNotificationChannelSettings();
    void OpenExactAlarmSettings();
    void OpenFullScreenIntentSettings();
    void OpenBatteryOptimizationSettings();
    void OpenAutoStartSettings();
    void OpenVendorBackgroundPowerSettings();
    void OpenAppDetailsSettings();
    void InitializeChannels();
}

public sealed class NullReminderScheduler : IReminderScheduler
{
    public Task RequestPermissionsAsync() => Task.CompletedTask;
    public Task<bool> RequestNotificationPermissionAsync() => Task.FromResult(true);
    public Task<AlarmScheduleStatus> ScheduleTaskReminderAsync(DaySealTask task) => Task.FromResult(AlarmScheduleStatus.ExactScheduled);
    public Task CancelTaskReminderAsync(int taskId) => Task.CompletedTask;
    public Task RescheduleAllPendingRemindersAsync() => Task.CompletedTask;
    public Task ScheduleTimerCompletionAsync(DaySealTask task) => Task.CompletedTask;
    public Task CancelTimerCompletionAsync(int taskId) => Task.CompletedTask;
    public Task SendImmediateCompletionNotificationAsync(DaySealTask task) => Task.CompletedTask;
    public Task<AlarmScheduleStatus> ScheduleTestReminderAsync(int seconds) => Task.FromResult(AlarmScheduleStatus.ExactScheduled);
    public long GetAppInstallOrUpdateStamp() => 0;
    public bool AreNotificationsEnabled() => true;
    public bool IsReminderChannelEnabled() => true;
    public bool CanScheduleExactAlarms() => true;
    public bool CanUseFullScreenIntent() => true;
    public bool IsIgnoringBatteryOptimizations() => true;
    public bool ShouldOpenNotificationSettings() => false;
    public DeviceBackgroundGuidance GetDeviceBackgroundGuidance() => new();
    public UniversalDiagnosticReport GetUniversalDiagnostics() => new();
    public string GetRegisteredAlarmsSummary() => "Mock / Non-Android scheduler";
    public void OpenNotificationSettings() { }
    public void OpenNotificationChannelSettings() { }
    public void OpenExactAlarmSettings() { }
    public void OpenFullScreenIntentSettings() { }
    public void OpenBatteryOptimizationSettings() { }
    public void OpenAutoStartSettings() { }
    public void OpenVendorBackgroundPowerSettings() { }
    public void OpenAppDetailsSettings() { }
    public void InitializeChannels() { }
}
