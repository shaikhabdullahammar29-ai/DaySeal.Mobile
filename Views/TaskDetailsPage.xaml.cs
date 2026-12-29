using DaySeal.Mobile.Controllers;
using DaySeal.Mobile.Helpers;
using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;
using DaySeal.Mobile.Views.Controls;

namespace DaySeal.Mobile.Views;

public partial class TaskDetailsPage : ContentPage
{
    private readonly int _taskId;
    private readonly DaySealTaskStore _store;
    private readonly TaskController _taskController;
    private readonly AnimatedActionSymbolDrawable _primaryDrawable = new();
    private readonly AnimatedActionSymbolDrawable _skipDrawable = new();
    private DaySealTask? _task;
    private IDispatcherTimer? _ticker;
    private bool _actionInProgress;

    public TaskDetailsPage(int taskId, DaySealTaskStore store, TaskController taskController)
    {
        InitializeComponent();
        _taskId = taskId;
        _store = store;
        _taskController = taskController;
        PrimarySymbolView.Drawable = _primaryDrawable;
        SkipSymbolView.Drawable = _skipDrawable;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAndRenderAsync();
        StartTickerIfNeeded();
        _ = AnimationHelper.AnimateEntranceAsync(ContentStack);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _ticker?.Stop();
    }

    private void StartTickerIfNeeded()
    {
        if (_ticker == null)
        {
            _ticker = Dispatcher.CreateTimer();
            _ticker.Interval = TimeSpan.FromMilliseconds(500);
            _ticker.Tick += OnTick;
        }
        _ticker.Start();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_task == null || !_task.IsTimerRunning) return;

        var remaining = _task.GetRemainingTime();
        RemainingCountdownLabel.Text = _task.FormattedRemainingTime;
        if (remaining <= TimeSpan.Zero)
        {
            _ = LoadAndRenderAsync();
        }
    }

    private async Task LoadAndRenderAsync()
    {
        await _taskController.ReconcileAndGetAllAsync();
        _task = await _store.GetByIdAsync(_taskId);

        if (_task == null)
        {
            await Navigation.PopAsync(animated: false);
            return;
        }

        TaskTitleLabel.Text = _task.Name;
        TaskDescriptionLabel.Text = string.IsNullOrWhiteSpace(_task.Notes)
            ? "No notes added for this routine."
            : _task.Notes;

        StatusBadgeLabel.Text = _task.StatusText;
        StatusBadgeLabel.TextColor = _task.StatusColor;
        StatusBadgeBorder.Background = _task.StatusBadgeBackground;

        PriorityBadgeLabel.Text = $"{_task.Priority} Priority";
        PriorityBadgeLabel.TextColor = _task.PriorityColor;

        DateValueLabel.Text = _task.DateDisplay;
        ReminderTimeValueLabel.Text = _task.ReminderDisplay;
        DurationValueLabel.Text = $"{_task.TotalDurationMinutes} minutes";
        RepeatPolicyLabel.Text = !_task.RepeatMissedEvery5Min || _task.RetryPolicy == ReminderRetryPolicy.SingleAlert
            ? "Single alert"
            : "Every 5 minutes";
        RecurrenceLabel.Text = _task.RepeatDisplay;

        if (_task.Done && _task.CompletedAt.HasValue)
        {
            LifecycleTimeCaption.Text = "COMPLETED AT";
            LifecycleTimeValue.Text = _task.CompletedAt.Value.ToLocalTime().ToString("h:mm tt · dd MMM");
        }
        else if (_task.Dismissed && _task.SkippedAt.HasValue)
        {
            LifecycleTimeCaption.Text = "SKIPPED AT";
            LifecycleTimeValue.Text = _task.SkippedAt.Value.ToLocalTime().ToString("h:mm tt · dd MMM");
        }
        else if (_task.AcceptedAt.HasValue)
        {
            LifecycleTimeCaption.Text = "ACCEPTED AT";
            LifecycleTimeValue.Text = _task.AcceptedAt.Value.ToLocalTime().ToString("h:mm tt · dd MMM");
        }
        else
        {
            LifecycleTimeCaption.Text = "CREATED";
            LifecycleTimeValue.Text = _task.CreatedAt.ToLocalTime().ToString("h:mm tt · dd MMM");
        }

        bool showRemaining = !_task.Done && (_task.IsTimerRunning || _task.PausedRemainingSeconds > 0 && _task.Accepted);
        RemainingCard.IsVisible = showRemaining;
        if (showRemaining)
        {
            RemainingCountdownLabel.Text = _task.FormattedRemainingTime;
            ExpectedEndLabel.Text = _task.IsTimerRunning && _task.TimerTargetEndTime.HasValue
                ? $"Expected completion at {_task.TimerTargetEndTime.Value.ToLocalTime():h:mm tt}"
                : "Timer paused — ready to resume";
        }

        ResetActionVisuals();

        if (_task.Done)
        {
            PrimaryActionContainer.IsVisible = false;
            CompleteButton.IsVisible = false;
            SkipContainer.IsVisible = false;
        }
        else if (_task.IsTimerRunning || _task.Accepted)
        {
            PrimaryActionContainer.IsVisible = true;
            PrimaryActionLabel.Text = _task.IsTimerRunning ? "⏱ Open Live Focus Mode" : "▶ Resume Focus Mode";
            CompleteButton.IsVisible = true;
            SkipContainer.IsVisible = true;
        }
        else if (_task.Dismissed)
        {
            PrimaryActionContainer.IsVisible = false;
            CompleteButton.IsVisible = true;
            SkipContainer.IsVisible = false;
        }
        else
        {
            PrimaryActionContainer.IsVisible = true;
            PrimaryActionLabel.Text = "▶ ACCEPT & START FOCUS";
            CompleteButton.IsVisible = true;
            SkipContainer.IsVisible = true;
        }
    }

    private void ResetActionVisuals()
    {
        var accent = Application.Current?.Resources.TryGetValue("AccentPrimary", out var val) == true && val is Color c
            ? c
            : Color.FromArgb("#72D7FF");
        PrimaryActionContainer.Opacity = 1;
        SkipContainer.Opacity = 1;
        PrimaryGlowHalo.Opacity = 0;
        SkipGlowHalo.Opacity = 0;
        PrimarySymbolView.IsVisible = false;
        SkipSymbolView.IsVisible = false;
        VisualStateManager.GoToState(PrimaryActionBorder, "Normal");
        VisualStateManager.GoToState(SkipActionBorder, "Normal");
        PrimaryActionBorder.BackgroundColor = accent;
        PrimaryActionLabel.TextColor = Color.FromArgb("#050914");
        SkipActionBorder.BackgroundColor = Color.FromArgb("#1E2836");
        SkipActionLabel.Text = "⏭ Skip Task";
        SkipActionLabel.TextColor = Color.FromArgb("#9EB2CC");
        SetButtonsEnabled(true);
    }

    private void SetButtonsEnabled(bool enabled)
    {
        PrimaryActionBorder.InputTransparent = !enabled;
        SkipActionBorder.InputTransparent = !enabled;
        CompleteButton.IsEnabled = enabled;
    }

    private async void OnPrimaryActionClicked(object? sender, TappedEventArgs e)
    {
        if (_task == null || _actionInProgress) return;

        if (_task.Accepted || _task.IsTimerRunning)
        {
            await AnimationHelper.PulsePressAsync(PrimaryActionBorder);
            if (!_task.IsTimerRunning)
            {
                await _taskController.AcceptAndStartTaskAsync(_task);
            }
            await Navigation.PushAsync(new FocusModePage(_task.Id, _store, _taskController), !AnimationHelper.IsReducedMotionEnabled);
            return;
        }

        _actionInProgress = true;
        SetButtonsEnabled(false);

        try
        {
            _ = SkipContainer.FadeToAsync(0.45, 150, Easing.CubicOut);
            bool committed = false;
            string? errorMessage = null;

            await ReminderButtonAnimator.RunAcceptTransitionAsync(
                PrimaryActionBorder,
                PrimaryGlowHalo,
                PrimaryActionLabel,
                _primaryDrawable,
                PrimarySymbolView,
                async () =>
                {
                    try
                    {
                        var updated = await _taskController.AcceptAndStartTaskAsync(_task);
                        if (updated != null)
                        {
                            _task = updated;
                            committed = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        errorMessage = ex.Message;
                    }
                });

            if (committed)
            {
                await Navigation.PushAsync(new FocusModePage(_task.Id, _store, _taskController), !AnimationHelper.IsReducedMotionEnabled);
            }
            else
            {
                await DisplayAlertAsync("Could Not Accept Task", errorMessage ?? "Unable to start task.", "OK");
                await LoadAndRenderAsync();
            }
        }
        finally
        {
            _actionInProgress = false;
            SetButtonsEnabled(true);
        }
    }

    private async void OnOpenFocusClicked(object? sender, EventArgs e)
    {
        if (_task == null) return;
        await Navigation.PushAsync(new FocusModePage(_task.Id, _store, _taskController), !AnimationHelper.IsReducedMotionEnabled);
    }

    private async void OnCompleteClicked(object? sender, EventArgs e)
    {
        if (_task == null) return;
        await AnimationHelper.PulsePressAsync(CompleteButton);
        await _taskController.CompleteTaskAsync(_task, sendCompletionNotification: false);
        await LoadAndRenderAsync();
    }

    private async void OnSkipClicked(object? sender, TappedEventArgs e)
    {
        if (_task == null || _actionInProgress) return;
        _actionInProgress = true;
        SetButtonsEnabled(false);

        try
        {
            _ = PrimaryActionContainer.FadeToAsync(0.45, 150, Easing.CubicOut);
            bool committed = false;
            string? errorMessage = null;

            await ReminderButtonAnimator.RunSkipTransitionAsync(
                SkipActionBorder,
                SkipGlowHalo,
                SkipActionLabel,
                _skipDrawable,
                SkipSymbolView,
                async () =>
                {
                    try
                    {
                        var updated = await _taskController.SkipTaskAsync(_task, fromReminderAlert: !_task.Accepted && !_task.IsTimerRunning);
                        if (updated != null)
                        {
                            _task = updated;
                            committed = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        errorMessage = ex.Message;
                    }
                },
                holdFinalRedState: true);

            if (!committed)
            {
                await DisplayAlertAsync("Could Not Skip Task", errorMessage ?? "Unable to skip task.", "OK");
            }
            await LoadAndRenderAsync();
        }
        finally
        {
            _actionInProgress = false;
            SetButtonsEnabled(true);
        }
    }

    private async void OnEditClicked(object? sender, EventArgs e)
    {
        if (_task == null) return;
        await Navigation.PushAsync(new TaskEditorPage(_taskController, null, _task), !AnimationHelper.IsReducedMotionEnabled);
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (_task == null) return;
        bool confirm = await DisplayAlertAsync("Delete Task", $"Remove '{_task.Name}' and cancel all associated alarms?", "Delete", "Cancel");
        if (!confirm) return;

        await _taskController.DeleteTaskAsync(_task.Id);
        await Navigation.PopAsync(animated: !AnimationHelper.IsReducedMotionEnabled);
    }

    private async void OnBackClicked(object? sender, EventArgs e)
    {
        await Navigation.PopAsync(animated: !AnimationHelper.IsReducedMotionEnabled);
    }
}
