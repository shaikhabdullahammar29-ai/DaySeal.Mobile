using DaySeal.Mobile.Controllers;
using DaySeal.Mobile.Helpers;
using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;
using DaySeal.Mobile.Views.Controls;

namespace DaySeal.Mobile.Views;

public partial class FocusModePage : ContentPage
{
    private readonly int _taskId;
    private readonly DaySealTaskStore _store;
    private readonly TaskController _taskController;
    private readonly FocusRingDrawable _ringDrawable = new();
    private DaySealTask? _task;
    private IDispatcherTimer? _timer;
    private bool _completionHandled;

    public FocusModePage(int taskId, DaySealTaskStore store, TaskController taskController)
    {
        InitializeComponent();
        _taskId = taskId;
        _store = store;
        _taskController = taskController;
        ProgressRingView.Drawable = _ringDrawable;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await SyncFromStorageAsync();
        EnsureTimerRunning();
        _ = AnimationHelper.AnimateEntranceAsync(FocusStack);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _timer?.Stop();
    }

    private void EnsureTimerRunning()
    {
        if (_timer == null)
        {
            _timer = Dispatcher.CreateTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(250);
            _timer.Tick += OnTick;
        }
        _timer.Start();
    }

    private async Task SyncFromStorageAsync()
    {
        await _taskController.ReconcileAndGetAllAsync();
        _task = await _store.GetByIdAsync(_taskId);
        if (_task == null)
        {
            await Navigation.PopAsync(animated: false);
            return;
        }

        var accent = Application.Current?.Resources.TryGetValue("AccentPrimary", out var val) == true && val is Color c
            ? c
            : Color.FromArgb("#72D7FF");
        _ringDrawable.ActiveColor = accent;
        _ringDrawable.GlowColor = accent.WithAlpha(0.20f);

        RenderTaskUI();
    }

    private async void OnTick(object? sender, EventArgs e)
    {
        if (_task == null) return;

        if (_task.IsTimerRunning && !_task.Done)
        {
            var remaining = _task.GetRemainingTime();
            RenderCountdownOnly(remaining);

            if (remaining <= TimeSpan.Zero && !_completionHandled)
            {
                _completionHandled = true;
                await _taskController.CompleteTaskAsync(_task, sendCompletionNotification: true);
                RenderTaskUI();
                try { Vibration.Default.Vibrate(TimeSpan.FromMilliseconds(700)); } catch { }
                await AnimationHelper.CelebrateAsync(RingContainer);
            }
        }
    }

    private void RenderCountdownOnly(TimeSpan remaining)
    {
        if (_task == null) return;
        CountdownLabel.Text = _task.FormattedRemainingTime;
        var fraction = _task.GetProgressFraction();
        _ringDrawable.Progress = fraction;
        _ringDrawable.ActiveColor = ThemePalette.SuccessMint;
        ProgressRingView.Invalidate();
        ProgressPercentLabel.Text = $"{(int)Math.Round(fraction * 100)}% completed";
    }

    private void RenderTaskUI()
    {
        if (_task == null) return;

        TaskTitleLabel.Text = _task.Name;
        TaskDescriptionLabel.Text = string.IsNullOrWhiteSpace(_task.Notes)
            ? $"Dedicated {_task.TotalDurationMinutes}-minute focus routine"
            : _task.Notes;
        TaskDescriptionLabel.IsVisible = true;

        StartTimeLabel.Text = _task.TimerStartedAt.HasValue
            ? _task.TimerStartedAt.Value.ToLocalTime().ToString("h:mm tt")
            : "Ready";

        ExpectedEndLabel.Text = _task.TimerTargetEndTime.HasValue
            ? _task.TimerTargetEndTime.Value.ToLocalTime().ToString("h:mm:ss tt")
            : $"{_task.TotalDurationMinutes}m duration";

        if (_task.Done || _task.IsTimerCompleted)
        {
            FocusStatePill.Text = "✓ COMPLETED";
            FocusStatePill.TextColor = ThemePalette.SuccessMint;
            CountdownLabel.Text = "00:00";
            CountdownLabel.TextColor = ThemePalette.SuccessMint;
            _ringDrawable.Progress = 1.0;
            _ringDrawable.ActiveColor = ThemePalette.SuccessMint;
            ProgressRingView.Invalidate();
            ProgressPercentLabel.Text = "100% completed · Session sealed";

            PauseResumeButton.IsVisible = false;
            ResetButton.IsVisible = false;
            CompleteButton.Text = "✓ Done";
            CompleteButton.IsEnabled = false;
        }
        else if (_task.IsTimerRunning)
        {
            FocusStatePill.Text = "● IN PROGRESS";
            FocusStatePill.TextColor = Color.FromArgb("#72D7FF");
            CountdownLabel.TextColor = Color.FromArgb("#F4F8FF");
            RenderCountdownOnly(_task.GetRemainingTime());

            PauseResumeButton.IsVisible = true;
            PauseResumeButton.Text = "⏸ Pause";
            PauseResumeButton.BackgroundColor = Color.FromArgb("#362D1A");
            PauseResumeButton.TextColor = ThemePalette.WarningAmber;
            ResetButton.IsVisible = true;
            CompleteButton.IsEnabled = true;
        }
        else
        {
            FocusStatePill.Text = _task.Accepted ? "⏸ PAUSED" : "● READY";
            FocusStatePill.TextColor = ThemePalette.WarningAmber;
            CountdownLabel.Text = _task.FormattedRemainingTime;
            CountdownLabel.TextColor = ThemePalette.WarningAmber;

            var fraction = _task.GetProgressFraction();
            _ringDrawable.Progress = fraction;
            _ringDrawable.ActiveColor = ThemePalette.WarningAmber;
            ProgressRingView.Invalidate();
            ProgressPercentLabel.Text = _task.Accepted ? "Session paused" : "Tap Start to begin countdown";

            PauseResumeButton.IsVisible = true;
            PauseResumeButton.Text = _task.Accepted ? "▶ Resume" : "▶ Start";
            PauseResumeButton.BackgroundColor = Color.FromArgb("#162D4B");
            PauseResumeButton.TextColor = Color.FromArgb("#72D7FF");
            ResetButton.IsVisible = true;
            CompleteButton.IsEnabled = true;
        }
    }

    private async void OnPauseResumeClicked(object? sender, EventArgs e)
    {
        if (_task == null) return;
        await AnimationHelper.PulsePressAsync(PauseResumeButton);

        if (_task.IsTimerRunning)
            await _taskController.PauseTaskTimerAsync(_task);
        else
            await _taskController.AcceptAndStartTaskAsync(_task);

        await SyncFromStorageAsync();
    }

    private async void OnResetClicked(object? sender, EventArgs e)
    {
        if (_task == null) return;
        await AnimationHelper.PulsePressAsync(ResetButton);
        await _taskController.ResetTaskTimerAsync(_task);
        _completionHandled = false;
        await SyncFromStorageAsync();
    }

    private async void OnCompleteClicked(object? sender, EventArgs e)
    {
        if (_task == null) return;
        await AnimationHelper.PulsePressAsync(CompleteButton);
        _completionHandled = true;
        await _taskController.CompleteTaskAsync(_task, sendCompletionNotification: false);
        RenderTaskUI();
        await AnimationHelper.CelebrateAsync(RingContainer);
    }

    private async void OnBackClicked(object? sender, EventArgs e)
    {
        await Navigation.PopAsync(animated: !AnimationHelper.IsReducedMotionEnabled);
    }
}
