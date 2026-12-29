using DaySeal.Mobile.Controllers;
using DaySeal.Mobile.Helpers;
using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;
using DaySeal.Mobile.Views;

namespace DaySeal.Mobile;

public partial class MainPage : ContentPage
{
    private readonly DaySealTaskStore _store;
    private readonly IReminderScheduler _reminders;
    private readonly AppStateCoordinator _coordinator;
    private readonly TaskController _taskController;
    private readonly DashboardController _dashboardController;
    private readonly CalendarController _calendarController;
    private readonly InsightsController _insightsController;
    private readonly SettingsController _settingsController;

    private IDispatcherTimer? _clockTimer;
    private bool _startupSequenceStarted;
    private bool _permissionFlowCheckedThisSession;
    private bool _lastNotifGranted;
    private bool _lastChannelEnabled;
    private bool _lastExactAlarmGranted;
    private bool _lastFullScreenIntentGranted;
    private int _activeReminderModalTaskId;
    private int _currentTab;

    public MainPage(
        DaySealTaskStore store,
        IReminderScheduler reminders,
        AppStateCoordinator coordinator,
        TaskController taskController,
        DashboardController dashboardController,
        CalendarController calendarController,
        InsightsController insightsController,
        SettingsController settingsController)
    {
        InitializeComponent();

        _store = store;
        _reminders = reminders;
        _coordinator = coordinator;
        _taskController = taskController;
        _dashboardController = dashboardController;
        _calendarController = calendarController;
        _insightsController = insightsController;
        _settingsController = settingsController;

        // Apply saved theme & motion preferences immediately
        var savedSettings = _settingsController.GetSettings();
        AnimationHelper.IsReducedMotionEnabled = savedSettings.ReducedMotion;
        ThemePalette.ApplyToResources(savedSettings.AccentTheme);

        // Initialize sub-views
        SplashOnboardingOverlay.Configure(_settingsController);
        SplashOnboardingOverlay.Finished += OnSplashOnboardingFinished;

        HomeViewHost.Initialize(_dashboardController, _taskController, _settingsController, _coordinator, _store);
        CalendarViewHost.Initialize(_calendarController, _taskController, _settingsController, _coordinator);
        InsightsViewHost.Initialize(_insightsController, _settingsController, _coordinator);
        SettingsViewHost.Initialize(_settingsController, _coordinator);

        // Subscribe to MVC coordinator events
        _coordinator.TasksChanged += () => MainThread.BeginInvokeOnMainThread(async () => await RefreshActiveTabAsync());
        _coordinator.SettingsChanged += () => MainThread.BeginInvokeOnMainThread(async () =>
        {
            ApplyTabStyling();
            await RefreshActiveTabAsync();
        });
        _coordinator.SwitchTabRequested += tabIdx => MainThread.BeginInvokeOnMainThread(async () => await SwitchToTabAsync(tabIdx));
        _coordinator.OpenTaskRequested += taskId => MainThread.BeginInvokeOnMainThread(async () => await OpenTaskAsync(taskId, preferFocusIfActive: false));
        _coordinator.OpenFocusModeRequested += taskId => MainThread.BeginInvokeOnMainThread(async () => await OpenTaskAsync(taskId, preferFocusIfActive: true));
        _coordinator.ReplayOnboardingRequested += () => MainThread.BeginInvokeOnMainThread(() => SplashOnboardingOverlay.ShowOnboardingOnly(1));

#if ANDROID
        MainActivity.TaskNotificationTapped += taskId =>
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                MainActivity.PendingLaunchTaskId = null;
                await OpenTaskAsync(taskId, preferFocusIfActive: true);
            });
        MainActivity.PermissionsUpdated += () =>
            MainThread.BeginInvokeOnMainThread(async () => await HandleForegroundResumeAsync(fromSystemSettings: false));
        MainActivity.ResumedFromBackground += () =>
            MainThread.BeginInvokeOnMainThread(async () => await HandleForegroundResumeAsync(fromSystemSettings: true));
        Platforms.Android.Services.NotificationActionReceiver.TaskAccepted += taskId =>
            MainThread.BeginInvokeOnMainThread(async () => await RefreshActiveTabAsync());
        Platforms.Android.Services.NotificationActionReceiver.TaskUpdatedInBackground += _ =>
            MainThread.BeginInvokeOnMainThread(async () => await RefreshActiveTabAsync());
        Platforms.Android.Services.AlarmReceiver.ReminderFired += taskId =>
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                await RefreshActiveTabAsync();
                if (MainActivity.IsForegroundResumed)
                    await PresentInAppReminderModalAsync(taskId);
            });
        Platforms.Android.Services.AlarmReceiver.TimerCompleted += _ =>
            MainThread.BeginInvokeOnMainThread(async () => await RefreshActiveTabAsync());
#endif
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        // Yield first so Android clears native splash window on initial layout pass without delay
        await Task.Yield();

        EnsureClockTimer();
        _clockTimer?.Start();

        if (!_startupSequenceStarted)
        {
            _startupSequenceStarted = true;
            _lastNotifGranted = _reminders.AreNotificationsEnabled();
            _lastChannelEnabled = _reminders.IsReminderChannelEnabled();
            _lastExactAlarmGranted = _reminders.CanScheduleExactAlarms();
            _lastFullScreenIntentGranted = _reminders.CanUseFullScreenIntent();

            long installStamp = _reminders.GetAppInstallOrUpdateStamp();
            long prevStamp = Preferences.Default.Get("DaySeal_LastKnownInstallStamp_v1", 0L);
            if (installStamp > 0 && installStamp != prevStamp)
            {
                Preferences.Default.Set("DaySeal_LastKnownInstallStamp_v1", installStamp);
                Preferences.Default.Set("DaySeal_InitialPermissionPromptDone_v1", false);
                Preferences.Default.Set("DaySeal_VivoGuidanceShown_v1", false);
            }

            bool needsOnboarding = !_settingsController.IsOnboardingCompleted();
            _ = SplashOnboardingOverlay.PlaySplashAndProceedAsync(needsOnboarding);

            // Load UI data & restore OS alarms off critical startup path
            await RefreshActiveTabAsync();

            _ = Task.Run(async () =>
            {
                try
                {
                    _reminders.InitializeChannels();
                    await _reminders.RescheduleAllPendingRemindersAsync();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DaySeal] Background alarm sync warning: {ex.Message}");
                }
            });

#if ANDROID
            if (MainActivity.PendingLaunchTaskId.HasValue)
            {
                var pendingId = MainActivity.PendingLaunchTaskId.Value;
                MainActivity.PendingLaunchTaskId = null;
                await OpenTaskAsync(pendingId, preferFocusIfActive: true);
            }
#endif
        }
        else
        {
            await HandleForegroundResumeAsync(fromSystemSettings: false);
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _clockTimer?.Stop();
    }

    protected override bool OnBackButtonPressed()
    {
        if (SplashOnboardingOverlay.IsVisible)
            return true;

        if (_currentTab != 0)
        {
            _ = SwitchToTabAsync(0);
            return true;
        }

        return base.OnBackButtonPressed();
    }

    private void EnsureClockTimer()
    {
        if (_clockTimer != null) return;
        _clockTimer = Dispatcher.CreateTimer();
        _clockTimer.Interval = TimeSpan.FromMilliseconds(500);
        _clockTimer.Tick += (_, _) =>
        {
            if (_currentTab == 0)
                HomeViewHost.UpdateClockTick();
        };
    }

    private async void OnSplashOnboardingFinished()
    {
        await HomeViewHost.RefreshAsync();
        await AnimationHelper.AnimateEntranceAsync(HomeViewHost);
        await RunPermissionSetupFlowOnceAsync();
    }

    private async Task RunPermissionSetupFlowOnceAsync()
    {
        if (_permissionFlowCheckedThisSession) return;
        _permissionFlowCheckedThisSession = true;

        if (Preferences.Default.Get("DaySeal_InitialPermissionPromptDone_v1", false))
            return;

        Preferences.Default.Set("DaySeal_InitialPermissionPromptDone_v1", true);

        if (!_reminders.AreNotificationsEnabled() && !_reminders.ShouldOpenNotificationSettings())
        {
            await _reminders.RequestNotificationPermissionAsync();
        }

        if (!_reminders.CanScheduleExactAlarms())
        {
            bool open = await DisplayAlertAsync(
                "Allow Alarms & Reminders",
                "DaySeal needs permission to schedule exact alarms so task reminders and 5-minute repeats fire right on time even when the app is closed or locked.",
                "Open Android Settings",
                "Not Now");
            if (open)
                _reminders.OpenExactAlarmSettings();
        }

        if (!_reminders.CanUseFullScreenIntent())
        {
            bool openFull = await DisplayAlertAsync(
                "Allow Full-Screen Reminders",
                "Allow DaySeal to display time-sensitive full-screen task alerts on your lock screen so ACCEPT and SKIP appear right away.",
                "Open Android Settings",
                "Later");
            if (openFull)
                _reminders.OpenFullScreenIntentSettings();
        }

        var guidance = _reminders.GetDeviceBackgroundGuidance();
        if (guidance.IsVivoOrIqoo && !Preferences.Default.Get("DaySeal_VivoGuidanceShown_v1", false))
        {
            Preferences.Default.Set("DaySeal_VivoGuidanceShown_v1", true);
            bool openVivo = await DisplayAlertAsync(
                "Vivo Background Alarm Setup",
                $"{guidance.Headline}\n\n{guidance.Explanation}\n\nReinstalling or updating DaySeal resets Funtouch OS background locks. Please verify Autostart, High Background Power Consumption, and Lock in Recent Apps so reminders fire when closed or locked.",
                "Open Autostart",
                "Later");
            if (openVivo)
                _reminders.OpenAutoStartSettings();
        }

        await HandleForegroundResumeAsync(fromSystemSettings: false);
    }

    private async Task HandleForegroundResumeAsync(bool fromSystemSettings)
    {
        var nowNotif = _reminders.AreNotificationsEnabled();
        var nowChannel = _reminders.IsReminderChannelEnabled();
        var nowExact = _reminders.CanScheduleExactAlarms();
        var nowFullScreen = _reminders.CanUseFullScreenIntent();

        bool newlyGranted =
            (!_lastNotifGranted && nowNotif) ||
            (!_lastChannelEnabled && nowChannel) ||
            (!_lastExactAlarmGranted && nowExact) ||
            (!_lastFullScreenIntentGranted && nowFullScreen);

        bool exactChanged = _lastExactAlarmGranted != nowExact;
        bool becameAllReady =
            nowNotif && nowChannel && nowExact && nowFullScreen &&
            !(_lastNotifGranted && _lastChannelEnabled && _lastExactAlarmGranted && _lastFullScreenIntentGranted);

        _lastNotifGranted = nowNotif;
        _lastChannelEnabled = nowChannel;
        _lastExactAlarmGranted = nowExact;
        _lastFullScreenIntentGranted = nowFullScreen;

        if (newlyGranted || exactChanged)
        {
            await Task.Run(async () =>
            {
                try
                {
                    _reminders.InitializeChannels();
                    await _reminders.RescheduleAllPendingRemindersAsync();
                }
                catch { }
            });
        }

        SettingsViewHost.RefreshPermissionsOnly();
        await RefreshActiveTabAsync();

        if (fromSystemSettings && becameAllReady)
        {
            await DisplayAlertAsync(
                "DaySeal Reminders Ready",
                "Notifications and Exact Alarms are enabled. Scheduled reminders are armed to trigger accurately in the background.",
                "OK");
        }
    }

    private async Task SwitchToTabAsync(int tabIndex)
    {
        _currentTab = Math.Clamp(tabIndex, 0, 3);

        HomeViewHost.IsVisible = _currentTab == 0;
        CalendarViewHost.IsVisible = _currentTab == 1;
        InsightsViewHost.IsVisible = _currentTab == 2;
        SettingsViewHost.IsVisible = _currentTab == 3;

        ApplyTabStyling();
        await RefreshActiveTabAsync();

        VisualElement target = _currentTab switch
        {
            1 => CalendarViewHost,
            2 => InsightsViewHost,
            3 => SettingsViewHost,
            _ => HomeViewHost
        };
        await AnimationHelper.AnimateTabSwitchAsync(target);
    }

    private void ApplyTabStyling()
    {
        var accent = ThemePalette.GetAccentPrimary(_settingsController.GetSettings().AccentTheme);
        var activeBg = ThemePalette.GetAccentSoftFill(_settingsController.GetSettings().AccentTheme);
        var muted = Color.FromArgb("#8AA3C0");

        UpdateNavChip(NavHomeBorder, NavHomeText, _currentTab == 0, accent, activeBg, muted);
        UpdateNavChip(NavCalendarBorder, NavCalendarText, _currentTab == 1, accent, activeBg, muted);
        UpdateNavChip(NavInsightsBorder, NavInsightsText, _currentTab == 2, accent, activeBg, muted);
        UpdateNavChip(NavSettingsBorder, NavSettingsText, _currentTab == 3, accent, activeBg, muted);
    }

    private static void UpdateNavChip(Border border, Label text, bool active, Color accent, Color activeBg, Color muted)
    {
        border.BackgroundColor = active ? activeBg : Colors.Transparent;
        text.TextColor = active ? accent : muted;
        text.FontAttributes = active ? FontAttributes.Bold : FontAttributes.None;
    }

    private async Task RefreshActiveTabAsync()
    {
        switch (_currentTab)
        {
            case 0:
                await HomeViewHost.RefreshAsync();
                break;
            case 1:
                await CalendarViewHost.RefreshAsync();
                break;
            case 2:
                await InsightsViewHost.RefreshAsync();
                break;
            case 3:
                SettingsViewHost.Refresh();
                break;
        }
    }

    private async Task OpenTaskAsync(int taskId, bool preferFocusIfActive)
    {
        var task = await _store.GetByIdAsync(taskId);
        if (task == null) return;

        if (preferFocusIfActive && (task.IsTimerRunning || task.Accepted) && !task.Done)
        {
            await Navigation.PushAsync(new FocusModePage(task.Id, _store, _taskController), !AnimationHelper.IsReducedMotionEnabled);
        }
        else if (!task.Done && !task.Dismissed && !task.Accepted && !task.IsMissed && task.FirstReminderSent)
        {
            await PresentInAppReminderModalAsync(task.Id);
        }
        else
        {
            await Navigation.PushAsync(new TaskDetailsPage(task.Id, _store, _taskController), !AnimationHelper.IsReducedMotionEnabled);
        }
    }

    private async Task PresentInAppReminderModalAsync(int taskId)
    {
        if (taskId <= 0 || _activeReminderModalTaskId == taskId) return;
        var task = await _store.GetByIdAsync(taskId);
        if (task == null || task.Done || task.Dismissed || task.Accepted || task.IsTimerRunning || task.IsMissed)
            return;

        if (Navigation.ModalStack.OfType<ReminderAlertPage>().Any())
            return;

        _activeReminderModalTaskId = taskId;
        var modal = new ReminderAlertPage(taskId, _store, _taskController);
        modal.Disappearing += (_, _) =>
        {
            if (_activeReminderModalTaskId == taskId)
                _activeReminderModalTaskId = 0;
        };
        await Navigation.PushModalAsync(modal, animated: !AnimationHelper.IsReducedMotionEnabled);
    }

    private async void OnSelectHomeTab(object? sender, TappedEventArgs e)
    {
        await AnimationHelper.PulsePressAsync(NavHomeBorder);
        await SwitchToTabAsync(0);
    }

    private async void OnSelectCalendarTab(object? sender, TappedEventArgs e)
    {
        await AnimationHelper.PulsePressAsync(NavCalendarBorder);
        await SwitchToTabAsync(1);
    }

    private async void OnSelectInsightsTab(object? sender, TappedEventArgs e)
    {
        await AnimationHelper.PulsePressAsync(NavInsightsBorder);
        await SwitchToTabAsync(2);
    }

    private async void OnSelectSettingsTab(object? sender, TappedEventArgs e)
    {
        await AnimationHelper.PulsePressAsync(NavSettingsBorder);
        await SwitchToTabAsync(3);
    }
}
