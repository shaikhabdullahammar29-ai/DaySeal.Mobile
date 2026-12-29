using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;

namespace DaySeal.Mobile.Controllers;

public sealed class PermissionHealthSnapshot
{
    public bool NotificationsEnabled { get; init; }
    public bool ReminderChannelEnabled { get; init; }
    public bool ExactAlarmsEnabled { get; init; }
    public bool FullScreenIntentEnabled { get; init; } = true;
    public bool BatteryUnrestricted { get; init; }
    public bool AllCriticalReady => NotificationsEnabled && ReminderChannelEnabled && ExactAlarmsEnabled && FullScreenIntentEnabled;
}

public sealed class SettingsController
{
    private readonly AppSettingsService _settingsService;
    private readonly IReminderScheduler _reminders;
    private readonly AppStateCoordinator _coordinator;

    public SettingsController(AppSettingsService settingsService, IReminderScheduler reminders, AppStateCoordinator coordinator)
    {
        _settingsService = settingsService;
        _reminders = reminders;
        _coordinator = coordinator;
    }

    public AppSettingsModel GetSettings() => _settingsService.Load();

    public void SaveSettings(AppSettingsModel settings)
    {
        _settingsService.Save(settings);
        _reminders.InitializeChannels();
        _coordinator.NotifySettingsChanged();
    }

    public PermissionHealthSnapshot GetPermissionHealth() => new()
    {
        NotificationsEnabled = _reminders.AreNotificationsEnabled(),
        ReminderChannelEnabled = _reminders.IsReminderChannelEnabled(),
        ExactAlarmsEnabled = _reminders.CanScheduleExactAlarms(),
        FullScreenIntentEnabled = _reminders.CanUseFullScreenIntent(),
        BatteryUnrestricted = _reminders.IsIgnoringBatteryOptimizations()
    };

    public DeviceBackgroundGuidance GetDeviceBackgroundGuidance() => _reminders.GetDeviceBackgroundGuidance();
    public UniversalDiagnosticReport GetUniversalDiagnostics() => _reminders.GetUniversalDiagnostics();
    public string GetRegisteredAlarmsSummary() => _reminders.GetRegisteredAlarmsSummary();
    public Task RequestNotificationsAndExactAlarmsAsync() => _reminders.RequestPermissionsAsync();
    public Task<bool> RequestNotificationPermissionOnlyAsync() => _reminders.RequestNotificationPermissionAsync();
    public bool ShouldOpenNotificationSettings() => _reminders.ShouldOpenNotificationSettings();
    public void OpenNotificationSettings() => _reminders.OpenNotificationSettings();
    public void OpenNotificationChannelSettings() => _reminders.OpenNotificationChannelSettings();
    public void OpenExactAlarmSettings() => _reminders.OpenExactAlarmSettings();
    public void OpenFullScreenIntentSettings() => _reminders.OpenFullScreenIntentSettings();
    public void OpenBatteryOptimizationSettings() => _reminders.OpenBatteryOptimizationSettings();
    public void OpenAutoStartSettings() => _reminders.OpenAutoStartSettings();
    public void OpenVendorBackgroundPowerSettings() => _reminders.OpenVendorBackgroundPowerSettings();
    public void OpenAppDetailsSettings() => _reminders.OpenAppDetailsSettings();
    public Task RescheduleAllPendingAlarmsAsync() => _reminders.RescheduleAllPendingRemindersAsync();
    public Task<AlarmScheduleStatus> ScheduleTestAlarmAsync(int seconds = 10) => _reminders.ScheduleTestReminderAsync(seconds);

    public bool IsOnboardingCompleted() => _settingsService.IsOnboardingCompleted();
    public void CompleteOnboarding() => _settingsService.SetOnboardingCompleted(true);
}
