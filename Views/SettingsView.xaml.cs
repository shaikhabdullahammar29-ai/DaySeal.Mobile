using DaySeal.Mobile.Controllers;
using DaySeal.Mobile.Helpers;
using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;

namespace DaySeal.Mobile.Views;

public partial class SettingsView : ContentView
{
    private SettingsController? _settingsController;
    private AppStateCoordinator? _coordinator;
    private bool _loading;

    public SettingsView()
    {
        InitializeComponent();
    }

    public void Initialize(SettingsController settingsController, AppStateCoordinator coordinator)
    {
        _settingsController = settingsController;
        _coordinator = coordinator;
    }

    public void Refresh()
    {
        if (_settingsController == null) return;
        _loading = true;
        try
        {
            var settings = _settingsController.GetSettings();
            SoundModePicker.SelectedIndex = settings.SoundMode switch
            {
                ReminderSoundMode.NotificationTone => 1,
                ReminderSoundMode.Silent => 2,
                _ => 0
            };
            VibrationSwitch.IsToggled = settings.VibrationEnabled;
            ThemePicker.SelectedIndex = settings.AccentTheme switch
            {
                AppAccentTheme.IndigoViolet => 1,
                AppAccentTheme.EmeraldCyan => 2,
                _ => 0
            };
            ReducedMotionSwitch.IsToggled = settings.ReducedMotion;

            RefreshPermissionsOnly();
        }
        finally
        {
            _loading = false;
        }
    }

    public void RefreshPermissionsOnly()
    {
        if (_settingsController == null) return;
        var health = _settingsController.GetPermissionHealth();

        if (!health.NotificationsEnabled)
        {
            NotifStatusLabel.Text = "● Disabled";
            NotifStatusLabel.TextColor = ThemePalette.DangerRose;
        }
        else if (!health.ReminderChannelEnabled)
        {
            NotifStatusLabel.Text = "● Channel Off";
            NotifStatusLabel.TextColor = ThemePalette.WarningAmber;
        }
        else
        {
            NotifStatusLabel.Text = "● Enabled";
            NotifStatusLabel.TextColor = ThemePalette.SuccessMint;
        }

        ExactAlarmStatusLabel.Text = health.ExactAlarmsEnabled ? "● Enabled" : "● Disabled";
        ExactAlarmStatusLabel.TextColor = health.ExactAlarmsEnabled ? ThemePalette.SuccessMint : ThemePalette.WarningAmber;

        var diag = _settingsController.GetUniversalDiagnostics();
        FullScreenStatusLabel.Text = diag.ApiLevel >= 34
            ? (health.FullScreenIntentEnabled ? "● Enabled" : "● Disabled")
            : "● Supported";
        FullScreenStatusLabel.TextColor = health.FullScreenIntentEnabled ? ThemePalette.SuccessMint : ThemePalette.WarningAmber;

        BatteryStatusLabel.Text = health.BatteryUnrestricted ? "● Unrestricted" : "● Optimized";
        BatteryStatusLabel.TextColor = health.BatteryUnrestricted ? ThemePalette.SuccessMint : ThemePalette.WarningAmber;

        if (diag.IsBackgroundRestricted)
        {
            BgRestrictionStatusLabel.Text = "● RESTRICTED";
            BgRestrictionStatusLabel.TextColor = ThemePalette.DangerRose;
        }
        else if (diag.PowerSaveModeActive)
        {
            BgRestrictionStatusLabel.Text = "● Power Saver On";
            BgRestrictionStatusLabel.TextColor = ThemePalette.WarningAmber;
        }
        else
        {
            BgRestrictionStatusLabel.Text = "● Allowed";
            BgRestrictionStatusLabel.TextColor = ThemePalette.SuccessMint;
        }

        StandbyAndReceiversDetailLabel.Text =
            $"Standby: {diag.StandbyBucketLabel} · Receivers: {(diag.ReceiversRegistered ? "Verified" : "Issue")}";

        UniversalStatusLabel.Text = $"● {diag.OverallStatus}";
        UniversalStatusLabel.TextColor = diag.OverallStatus == "Ready"
            ? ThemePalette.SuccessMint
            : (diag.OverallStatus == "Action Needed" ? ThemePalette.DangerRose : ThemePalette.WarningAmber);
        UniversalHealthSummaryLabel.Text = diag.ActionableWarnings.Count == 0
            ? $"All 8 checks passed ({diag.Manufacturer} · Android {diag.AndroidVersion})"
            : diag.ActionableWarnings[0];

        var guidance = _settingsController.GetDeviceBackgroundGuidance();
        if (!string.IsNullOrWhiteSpace(guidance.Headline))
            OemGuidanceHeaderLabel.Text = guidance.Headline.ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(guidance.Explanation))
        {
            OemGuidanceIntroLabel.Text = guidance.Explanation;
            OemGuidanceIntroLabel.IsVisible = true;
        }
        else
        {
            OemGuidanceIntroLabel.IsVisible = false;
        }
        if (!string.IsNullOrWhiteSpace(guidance.StepsText))
            OemGuidanceBodyLabel.Text = guidance.StepsText;

        // Only expose Autostart button on OEMs that actually expose Autostart features;
        // never mandate Autostart on Pixel/Samsung/Motorola/stock devices.
        AutoStartButton.IsVisible = guidance.HasAutoStartFeature;
        if (guidance.HasAutoStartFeature)
        {
            AutoStartButton.Text = guidance.AutoStartIntentAvailable ? "Autostart Settings" : "App Settings (Autostart)";
            VendorPowerButton.Text = guidance.VendorPowerIntentAvailable ? "Bg Power / Whitelist" : "App Battery Settings";
            Grid.SetColumn(VendorPowerButton, 1);
            Grid.SetColumnSpan(VendorPowerButton, 1);
        }
        else
        {
            VendorPowerButton.Text = "Open App Info → Battery Settings";
            Grid.SetColumn(VendorPowerButton, 0);
            Grid.SetColumnSpan(VendorPowerButton, 2);
        }
    }

    private void SaveCurrentPreferences()
    {
        if (_loading || _settingsController == null) return;
        var model = _settingsController.GetSettings();

        model.SoundMode = SoundModePicker.SelectedIndex switch
        {
            1 => ReminderSoundMode.NotificationTone,
            2 => ReminderSoundMode.Silent,
            _ => ReminderSoundMode.AlarmTone
        };
        model.VibrationEnabled = VibrationSwitch.IsToggled;
        model.AccentTheme = ThemePicker.SelectedIndex switch
        {
            1 => AppAccentTheme.IndigoViolet,
            2 => AppAccentTheme.EmeraldCyan,
            _ => AppAccentTheme.ElectricBlue
        };
        model.ReducedMotion = ReducedMotionSwitch.IsToggled;

        AnimationHelper.IsReducedMotionEnabled = model.ReducedMotion;
        ThemePalette.ApplyToResources(model.AccentTheme);
        _settingsController.SaveSettings(model);
    }

    private void OnPreferenceChanged(object? sender, EventArgs e) => SaveCurrentPreferences();
    private void OnVibrationToggled(object? sender, ToggledEventArgs e) => SaveCurrentPreferences();
    private void OnReducedMotionToggled(object? sender, ToggledEventArgs e) => SaveCurrentPreferences();

    private void OnRefreshPermissionsClicked(object? sender, EventArgs e) => RefreshPermissionsOnly();

    private async void OnConfigureNotifsClicked(object? sender, EventArgs e)
    {
        if (_settingsController == null) return;
        var health = _settingsController.GetPermissionHealth();

        if (health.NotificationsEnabled && !health.ReminderChannelEnabled)
        {
            _settingsController.OpenNotificationChannelSettings();
            return;
        }

        if (!health.NotificationsEnabled)
        {
            if (_settingsController.ShouldOpenNotificationSettings())
            {
                _settingsController.OpenNotificationSettings();
            }
            else
            {
                bool granted = await _settingsController.RequestNotificationPermissionOnlyAsync();
                RefreshPermissionsOnly();
                if (!granted)
                {
                    var page = Application.Current?.Windows.FirstOrDefault()?.Page;
                    if (page != null)
                    {
                        bool openSettings = await page.DisplayAlertAsync(
                            "Notifications Disabled",
                            "Notification permission is required to show scheduled reminders and task completion alerts. You can enable it anytime in DaySeal's Android Notification settings.",
                            "Open Settings",
                            "Cancel");
                        if (openSettings)
                            _settingsController.OpenNotificationSettings();
                    }
                }
            }
            return;
        }

        _settingsController.OpenNotificationSettings();
    }

    private async void OnConfigureExactAlarmsClicked(object? sender, EventArgs e)
    {
        if (_settingsController == null) return;
        var guidance = _settingsController.GetDeviceBackgroundGuidance();
        if (!guidance.ExactAlarmPermissionRequiredByOs)
        {
            var page = Application.Current?.Windows.FirstOrDefault()?.Page;
            if (page != null)
            {
                await page.DisplayAlertAsync(
                    "Exact Alarms Permitted",
                    $"{guidance.AndroidVersionLabel} permits exact alarms automatically without a special 'Alarms & reminders' permission switch. Make sure Autostart and Background Power are enabled below.",
                    "OK");
            }
            return;
        }

        var health = _settingsController.GetPermissionHealth();
        if (!health.ExactAlarmsEnabled)
        {
            var page = Application.Current?.Windows.FirstOrDefault()?.Page;
            if (page != null)
            {
                bool proceed = await page.DisplayAlertAsync(
                    "Allow Alarms & Reminders",
                    "DaySeal needs permission to schedule exact alarms so task reminders and 5-minute repeat nudges ring right on time even when the app is closed or your screen is locked.",
                    "Open Android Settings",
                    "Cancel");
                if (!proceed) return;
            }
        }
        _settingsController.OpenExactAlarmSettings();
    }

    private async void OnConfigureFullScreenClicked(object? sender, EventArgs e)
    {
        if (_settingsController == null) return;
        var diag = _settingsController.GetUniversalDiagnostics();
        if (diag.ApiLevel < 34)
        {
            var page = Application.Current?.Windows.FirstOrDefault()?.Page;
            if (page != null)
            {
                await page.DisplayAlertAsync(
                    "Full-Screen Reminder Supported",
                    $"Android {diag.AndroidVersion} (API {diag.ApiLevel}) grants full-screen reminder alerts automatically.\n\nOn Vivo / Funtouch OS 4.0 (Android 8.1), also ensure 'Show on Lock screen' and 'Floating notifications' are enabled in Settings → Status bar and notification → Manage notifications → DaySeal.",
                    "OK");
            }
            return;
        }

        if (!diag.FullScreenIntentEnabled)
        {
            var page = Application.Current?.Windows.FirstOrDefault()?.Page;
            if (page != null)
            {
                bool proceed = await page.DisplayAlertAsync(
                    "Allow Full-Screen Reminders",
                    "Android 14+ requires explicit full-screen notification access so time-sensitive DaySeal task reminders can appear prominently over the lock screen.",
                    "Open Android Settings",
                    "Cancel");
                if (!proceed) return;
            }
        }
        _settingsController.OpenFullScreenIntentSettings();
    }

    private void OnConfigureBatteryClicked(object? sender, EventArgs e)
    {
        _settingsController?.OpenBatteryOptimizationSettings();
    }

    private void OnConfigureAutoStartClicked(object? sender, EventArgs e)
    {
        _settingsController?.OpenAutoStartSettings();
    }

    private void OnConfigureVendorPowerClicked(object? sender, EventArgs e)
    {
        _settingsController?.OpenVendorBackgroundPowerSettings();
    }

    private void OnOpenAppInfoClicked(object? sender, EventArgs e)
    {
        _settingsController?.OpenAppDetailsSettings();
    }

    private async void OnInspectUniversalDiagnosticsClicked(object? sender, EventArgs e)
    {
        if (_settingsController == null) return;
        RefreshPermissionsOnly();
        var report = _settingsController.GetUniversalDiagnostics().ToDiagnosticText();
        try { await Clipboard.Default.SetTextAsync(report); } catch { }

        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page != null)
        {
            await page.DisplayAlertAsync("Universal Compatibility Report (Copied)", report, "Close");
        }
    }

    private async void OnInspectAlarmLogsClicked(object? sender, EventArgs e)
    {
        if (_settingsController == null) return;
        var summary = _settingsController.GetRegisteredAlarmsSummary();
        var recent = DaySeal.Mobile.Services.ReminderDiagnosticLog.ReadRecentLogs(45);
        var fullReport = $"=== OS ALARM REGISTRATION ===\n{summary}\n\n=== TRACE LOG (POINTS A–F) ===\n{recent}";

        try { await Clipboard.Default.SetTextAsync(fullReport); } catch { }

        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page != null)
        {
            await page.DisplayAlertAsync(
                "Alarm Diagnostic Trace (Copied)",
                fullReport,
                "Close");
        }
    }

    private async void OnClearAlarmLogsClicked(object? sender, EventArgs e)
    {
        DaySeal.Mobile.Services.ReminderDiagnosticLog.Clear();
        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page != null)
        {
            await page.DisplayAlertAsync("Logs Cleared", "Alarm trace log cleared. Schedule a new task to record fresh A–F diagnostics.", "OK");
        }
    }

    private async void OnSendTestAlarmClicked(object? sender, EventArgs e)
    {
        if (_settingsController == null) return;
        await AnimationHelper.PulsePressAsync(TestAlarmButton);
        var status = await _settingsController.ScheduleTestAlarmAsync(10);

        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page == null) return;

        if (status == AlarmScheduleStatus.ExactScheduled)
        {
            await page.DisplayAlertAsync(
                "10-Second Alarm Scheduled",
                "Lock your screen or minimize DaySeal now. Android AlarmManager will sound an exact alarm notification in 10 seconds.",
                "OK");
            return;
        }

        var msg = status switch
        {
            AlarmScheduleStatus.ExactPermissionRequired =>
                "NO test alarm was scheduled because 'Alarms & reminders' permission is disabled in Android Settings.",
            AlarmScheduleStatus.NotificationsDisabled =>
                "NO test alarm was scheduled because Notifications are disabled in Android Settings.",
            AlarmScheduleStatus.ChannelDisabled =>
                "NO test alarm was scheduled because DaySeal's reminder notification channel is disabled in Android Settings.",
            _ => "Android did not accept the 10-second exact test alarm request."
        };

        await AlarmStatusUiHelper.ShowWarningIfNotExactAsync(
            page,
            status,
            msg,
            _settingsController.OpenExactAlarmSettings,
            _settingsController.OpenNotificationSettings,
            _settingsController.OpenNotificationChannelSettings);
    }

    private void OnReplayOnboardingClicked(object? sender, EventArgs e)
    {
        _coordinator?.RequestReplayOnboarding();
    }
}
