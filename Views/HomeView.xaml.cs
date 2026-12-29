using DaySeal.Mobile.Controllers;
using DaySeal.Mobile.Helpers;
using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;
using DaySeal.Mobile.Views.Controls;
using Microsoft.Maui.Controls.Shapes;

namespace DaySeal.Mobile.Views;

public partial class HomeView : ContentView
{
    private DashboardController? _dashboardController;
    private TaskController? _taskController;
    private SettingsController? _settingsController;
    private AppStateCoordinator? _coordinator;
    private DaySealTaskStore? _store;
    private readonly FocusRingDrawable _dailyRingDrawable = new() { StrokeWidth = 8f };

    private DaySealTask? _activeTask;
    private DaySealTask? _nextTask;
    private bool _hasAnimatedInitial;

    public HomeView()
    {
        InitializeComponent();
        DailyRingView.Drawable = _dailyRingDrawable;
    }

    public void Initialize(
        DashboardController dashboardController,
        TaskController taskController,
        SettingsController settingsController,
        AppStateCoordinator coordinator,
        DaySealTaskStore store)
    {
        _dashboardController = dashboardController;
        _taskController = taskController;
        _settingsController = settingsController;
        _coordinator = coordinator;
        _store = store;
    }

    public async Task RefreshAsync()
    {
        if (_dashboardController == null || _settingsController == null) return;

        var snap = await _dashboardController.GetSnapshotAsync();
        var perm = _settingsController.GetPermissionHealth();
        var accent = ThemePalette.GetAccentPrimary(_settingsController.GetSettings().AccentTheme);

        GreetingLabel.Text = snap.Greeting;
        DateLabel.Text = snap.DateHeader;
        UpdateClockTick();
        DayNumLabel.Text = snap.DayNumberBadge;
        MonthShortLabel.Text = snap.MonthBadge;

        // Permissions Banner (evaluates Notification permission, Channel, Exact Alarms, and Android Background Restriction)
        var diag = _settingsController.GetUniversalDiagnostics();
        bool needsPerms = !perm.NotificationsEnabled || !perm.ReminderChannelEnabled || !perm.ExactAlarmsEnabled || diag.IsBackgroundRestricted;
        PermissionWarningCard.IsVisible = needsPerms;
        if (needsPerms)
        {
            if (diag.IsBackgroundRestricted)
                PermissionWarningDetail.Text = "Background battery is set to 'Restricted' in App Info. Tap to allow.";
            else if (!perm.NotificationsEnabled && !perm.ExactAlarmsEnabled)
                PermissionWarningDetail.Text = "Notifications & Exact Alarms are disabled. Tap to configure.";
            else if (!perm.NotificationsEnabled)
                PermissionWarningDetail.Text = "Notifications permission is off. Tap to enable in Settings.";
            else if (!perm.ReminderChannelEnabled)
                PermissionWarningDetail.Text = "Reminder notification channel is muted/off. Tap to enable.";
            else
                PermissionWarningDetail.Text = "Alarms & reminders access is off. Tap to enable exact timing.";
        }

        // Daily Ring Progress
        TotalStatLabel.Text = snap.TotalTasks.ToString();
        CompletedStatLabel.Text = snap.CompletedTasks.ToString();
        PendingStatLabel.Text = snap.PendingTasks.ToString();
        DailyPercentLabel.Text = $"{snap.CompletionPercent}%";

        _dailyRingDrawable.Progress = snap.ProgressFraction;
        _dailyRingDrawable.ActiveColor = snap.CompletionPercent >= 100 ? ThemePalette.SuccessMint : accent;
        _dailyRingDrawable.GlowColor = _dailyRingDrawable.ActiveColor.WithAlpha(0.18f);
        DailyRingView.Invalidate();

        StreakLabel.Text = snap.CurrentStreak > 0
            ? $"🔥 {snap.CurrentStreak}-day seal streak"
            : "Start today's routine";

        SealedPillLabel.Text = snap.IsTodaySealed ? "🔒 Day Sealed" : "Active Day";
        SealedPillLabel.TextColor = snap.IsTodaySealed ? ThemePalette.SuccessMint : ThemePalette.TextSecondary;
        SealedPill.Background = snap.IsTodaySealed ? Color.FromArgb("#173C32") : Color.FromArgb("#162339");

        // Active Focus Task Banner
        _activeTask = snap.ActiveTask;
        ActiveTaskBanner.IsVisible = _activeTask != null && !_activeTask.Done;
        if (_activeTask != null && !_activeTask.Done)
        {
            ActiveBannerBadge.Text = _activeTask.IsTimerRunning ? "🔥 IN PROGRESS · LIVE" : "▶ ACCEPTED · PAUSED";
            ActiveBannerTitle.Text = _activeTask.Name;
            ActiveBannerSub.Text = $"Remaining: {_activeTask.FormattedRemainingTime} · Tap for Focus Mode";
        }

        // Next Upcoming Card
        _nextTask = snap.NextUpcomingTask;
        NextUpcomingCard.IsVisible = _nextTask != null;
        if (_nextTask != null)
        {
            NextUpcomingEyebrow.Text = _nextTask.WorkflowStatus == TaskWorkflowStatus.Pending
                ? "🔔 REMINDER AWAITING ACCEPT"
                : "NEXT SCHEDULED";
            NextUpcomingTimeLabel.Text = $"{_nextTask.ReminderDisplay} · {_nextTask.TotalDurationMinutes}m";
            NextUpcomingTitle.Text = _nextTask.Name;
        }

        TodayCountSubtitle.Text = $"{snap.TotalTasks} of 5 daily tasks planned";

        RenderTaskList(snap.TodayTasks);

        if (!_hasAnimatedInitial)
        {
            _hasAnimatedInitial = true;
            await AnimationHelper.AnimateStaggeredChildrenAsync(TodayTasksContainer);
        }
    }

    public void UpdateClockTick()
    {
        LiveClockLabel.Text = $"{DateTime.Now:h:mm tt} · Focus first, scroll later";
        if (_activeTask != null && _activeTask.IsTimerRunning && !_activeTask.Done)
        {
            var rem = _activeTask.GetRemainingTime();
            ActiveBannerSub.Text = $"Remaining: {_activeTask.FormattedRemainingTime} · Tap for Focus Mode";
            if (rem <= TimeSpan.Zero)
            {
                _ = RefreshAsync();
            }
        }
    }

    private void RenderTaskList(List<DaySealTask> tasks)
    {
        TodayTasksContainer.Children.Clear();

        if (tasks.Count == 0)
        {
            var emptyBorder = new Border
            {
                BackgroundColor = Color.FromArgb("#111A2B"),
                Stroke = Color.FromArgb("#28FFFFFF"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 20 },
                Padding = 22
            };
            var emptyStack = new VerticalStackLayout { Spacing = 10 };
            emptyStack.Children.Add(new Label
            {
                Text = "Plan Today's First Routine",
                FontSize = 17,
                FontAttributes = FontAttributes.Bold,
                TextColor = Color.FromArgb("#F4F8FF"),
                HorizontalTextAlignment = TextAlignment.Center
            });
            emptyStack.Children.Add(new Label
            {
                Text = "Schedule up to 5 focused tasks for today. DaySeal alerts you even when closed and starts counting down once you press ACCEPT.",
                FontSize = 12,
                TextColor = Color.FromArgb("#9EB2CC"),
                HorizontalTextAlignment = TextAlignment.Center
            });

            var ctaBtn = new Button
            {
                Text = "+ Create First Task",
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                BackgroundColor = ThemePalette.GetAccentPrimary(_settingsController?.GetSettings().AccentTheme ?? AppAccentTheme.ElectricBlue),
                TextColor = Color.FromArgb("#050914"),
                CornerRadius = 12,
                Padding = new Thickness(16, 11),
                HorizontalOptions = LayoutOptions.Center
            };
            ctaBtn.Clicked += OnAddTaskClicked;
            emptyStack.Children.Add(ctaBtn);
            emptyBorder.Content = emptyStack;
            TodayTasksContainer.Children.Add(emptyBorder);
            return;
        }

        foreach (var task in tasks)
        {
            TodayTasksContainer.Children.Add(BuildTaskCard(task));
        }
    }

    private View BuildTaskCard(DaySealTask task)
    {
        var stripe = new BoxView
        {
            Color = task.PriorityColor,
            WidthRequest = 4,
            HeightRequest = 44,
            CornerRadius = 2,
            VerticalOptions = LayoutOptions.Center
        };

        string subtitle = task.IsTimerRunning
            ? $"🔥 Running · {task.FormattedRemainingTime} remaining"
            : $"{task.ReminderDisplay} · {task.TotalDurationMinutes}m duration";

        var infoStack = new VerticalStackLayout
        {
            Spacing = 3,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label
                {
                    Text = task.Name,
                    FontSize = 15,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = task.Done ? Color.FromArgb("#6F85A3") : Color.FromArgb("#F4F8FF"),
                    TextDecorations = task.Done ? TextDecorations.Strikethrough : TextDecorations.None,
                    LineBreakMode = LineBreakMode.TailTruncation
                },
                new Label
                {
                    Text = subtitle,
                    FontSize = 12,
                    TextColor = Color.FromArgb("#9EB2CC")
                }
            }
        };

        var statusBadge = new Border
        {
            Background = task.StatusBadgeBackground,
            Padding = new Thickness(9, 4),
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            VerticalOptions = LayoutOptions.Center,
            Content = new Label
            {
                Text = task.StatusText,
                FontSize = 9,
                CharacterSpacing = 0.9,
                FontAttributes = FontAttributes.Bold,
                TextColor = task.StatusColor
            }
        };

        var rowGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(4) },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            ColumnSpacing = 12
        };

        rowGrid.Add(stripe, 0, 0);
        rowGrid.Add(infoStack, 1, 0);
        rowGrid.Add(statusBadge, 2, 0);

        var card = new Border
        {
            BackgroundColor = Color.FromArgb("#111A2B"),
            Stroke = task.IsTimerRunning ? Color.FromArgb("#5572D7FF") : Color.FromArgb("#24FFFFFF"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            Padding = new Thickness(14, 13),
            Content = rowGrid
        };

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            await AnimationHelper.PulsePressAsync(card);
            _coordinator?.RequestOpenTask(task.Id);
        };
        card.GestureRecognizers.Add(tap);
        return card;
    }

    private async void OnAddTaskClicked(object? sender, EventArgs e)
    {
        if (_taskController == null) return;
        await AnimationHelper.PulsePressAsync(AddTaskButton);
        await Navigation.PushAsync(new TaskEditorPage(_taskController, DateTime.Today), !AnimationHelper.IsReducedMotionEnabled);
    }

    private async void OnQuickTestTaskClicked(object? sender, EventArgs e)
    {
        if (_taskController == null) return;
        await AnimationHelper.PulsePressAsync(QuickTestTaskBtn);

        var draft = new DaySealTask
        {
            DayKey = TaskController.DayKey(DateTime.Today),
            Name = $"Quick Focus Test ({DateTime.Now:h:mm tt})",
            Notes = "Created via 1-Minute Quick Test to verify background AlarmManager & Focus Mode.",
            StartAt = DateTimeOffset.Now.AddMinutes(1),
            TotalDurationMinutes = 1,
            Priority = "High",
            RepeatMissedEvery5Min = true,
            RetryPolicy = ReminderRetryPolicy.SmartWindow
        };

        var res = await _taskController.CreateTaskAsync(draft);
        var hostPage = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (hostPage != null)
        {
            if (!res.Success)
            {
                await hostPage.DisplayAlertAsync("Could Not Schedule", res.Message, "OK");
            }
            else if (res.AlarmStatus == AlarmScheduleStatus.ExactScheduled)
            {
                await hostPage.DisplayAlertAsync("1-Min Test Alarm Set", "Exact alarm scheduled in ~1 minute. You can lock your phone or swipe DaySeal closed to test background delivery.", "Got It");
            }
            else
            {
                await AlarmStatusUiHelper.ShowTaskScheduleWarningIfNeededAsync(hostPage, res, _taskController);
            }
        }
    }

    private async void OnQuickAcceptNextClicked(object? sender, EventArgs e)
    {
        if (_nextTask == null || _taskController == null || _store == null) return;
        await _taskController.AcceptAndStartTaskAsync(_nextTask);
        _coordinator?.RequestOpenFocusMode(_nextTask.Id);
    }

    private void OnNextUpcomingDetailsClicked(object? sender, TappedEventArgs e)
    {
        if (_nextTask != null)
            _coordinator?.RequestOpenTask(_nextTask.Id);
    }

    private void OnOpenActiveFocusClicked(object? sender, EventArgs e)
    {
        if (_activeTask != null)
            _coordinator?.RequestOpenFocusMode(_activeTask.Id);
    }

    private void OnOpenPermissionsClicked(object? sender, TappedEventArgs e)
    {
        _coordinator?.RequestSwitchTab(3); // Switch to Settings tab
    }
}
