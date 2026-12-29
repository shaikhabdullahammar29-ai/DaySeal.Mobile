using DaySeal.Mobile.Controllers;
using DaySeal.Mobile.Helpers;
using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;
using DaySeal.Mobile.Views.Controls;

namespace DaySeal.Mobile.Views;

public partial class ReminderAlertPage : ContentPage
{
    private readonly int _taskId;
    private readonly DaySealTaskStore _store;
    private readonly TaskController _taskController;
    private readonly AnimatedActionSymbolDrawable _acceptDrawable = new();
    private readonly AnimatedActionSymbolDrawable _skipDrawable = new();

    private DaySealTask? _task;
    private bool _transitionActive;
    private bool _isClosing;
    private IDispatcherTimer? _ticker;

    public ReminderAlertPage(int taskId, DaySealTaskStore store, TaskController taskController)
    {
        InitializeComponent();
        _taskId = taskId;
        _store = store;
        _taskController = taskController;

        AcceptSymbolView.Drawable = _acceptDrawable;
        SkipSymbolView.Drawable = _skipDrawable;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAndRenderAsync();
        _ = AnimationHelper.AnimateEntranceAsync(AlertStack);
    }

    protected override void OnDisappearing()
    {
        _isClosing = true;
        _ticker?.Stop();
        base.OnDisappearing();
    }

    protected override bool OnBackButtonPressed()
    {
        if (_transitionActive)
            return true;

        return base.OnBackButtonPressed();
    }

    private async Task LoadAndRenderAsync()
    {
        _task = await _store.GetByIdAsync(_taskId);
        if (_task == null)
        {
            TaskTitleLabel.Text = "Task Not Found";
            PromptLabel.Text = "This reminder has been removed.";
            ButtonsContainer.IsVisible = false;
            return;
        }

        BadgeLabel.Text = _task.FirstReminderSent ? "● REMINDER DUE · AWAITING ACCEPT" : "● SCHEDULED TASK REMINDER";
        TaskTitleLabel.Text = _task.Name;
        ScheduleChipLabel.Text = $"Scheduled {_task.ReminderDisplay}";
        var mins = _task.TotalDurationMinutes > 0 ? _task.TotalDurationMinutes : 30;
        DurationChipLabel.Text = $"{mins} min focus";

        NotesLabel.IsVisible = !string.IsNullOrWhiteSpace(_task.Notes);
        NotesLabel.Text = _task.Notes;

        if (_task.Done)
        {
            ShowTerminal("● TASK COMPLETED", "This task is already completed.");
            return;
        }

        if (_task.Dismissed)
        {
            ApplySkippedState(_task.SkippedAt);
            return;
        }

        if (_task.Accepted || _task.IsTimerRunning)
        {
            ApplyAcceptedState(_task);
            return;
        }

        PromptLabel.Text = $"Configured duration: {mins}m · Tap ACCEPT to begin your countdown now, or SKIP.";
        ButtonsContainer.IsVisible = true;
        ActiveCountdownCard.IsVisible = false;
        SkippedBanner.IsVisible = false;
        SetButtonsEnabled(true);
    }

    private void ShowTerminal(string badge, string message)
    {
        BadgeLabel.Text = badge;
        PromptLabel.Text = message;
        ButtonsContainer.IsVisible = false;
        ActiveCountdownCard.IsVisible = false;
        SkippedBanner.IsVisible = true;
        SkippedDetailLabel.Text = message;
    }

    private void SetButtonsEnabled(bool enabled)
    {
        AcceptButtonBorder.InputTransparent = !enabled;
        SkipButtonBorder.InputTransparent = !enabled;
    }

    private async void OnAcceptTapped(object? sender, TappedEventArgs e)
    {
        if (_transitionActive || _task == null) return;
        _transitionActive = true;
        SetButtonsEnabled(false);

        try
        {
            _ = SkipContainer.FadeToAsync(0.45, 150, Easing.CubicOut);

            bool committed = false;
            string? errorMessage = null;

            await ReminderButtonAnimator.RunAcceptTransitionAsync(
                AcceptButtonBorder,
                AcceptGlowHalo,
                AcceptButtonLabel,
                _acceptDrawable,
                AcceptSymbolView,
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
                        else
                        {
                            errorMessage = "Could not find task to start.";
                        }
                    }
                    catch (Exception ex)
                    {
                        errorMessage = ex.Message;
                    }
                });

            if (committed && _task != null)
            {
                RevealActiveCountdown(_task);
            }
            else
            {
                ResetButtons();
                await DisplayAlertAsync("Could Not Accept Task", errorMessage ?? "Unable to start this task.", "OK");
                await LoadAndRenderAsync();
            }
        }
        finally
        {
            _transitionActive = false;
        }
    }

    private async void OnSkipTapped(object? sender, TappedEventArgs e)
    {
        if (_transitionActive || _task == null) return;
        _transitionActive = true;
        SetButtonsEnabled(false);

        try
        {
            _ = AcceptContainer.FadeToAsync(0.45, 150, Easing.CubicOut);

            bool committed = false;
            string? errorMessage = null;

            await ReminderButtonAnimator.RunSkipTransitionAsync(
                SkipButtonBorder,
                SkipGlowHalo,
                SkipButtonLabel,
                _skipDrawable,
                SkipSymbolView,
                async () =>
                {
                    try
                    {
                        var updated = await _taskController.SkipTaskAsync(_task, fromReminderAlert: true);
                        if (updated != null)
                        {
                            _task = updated;
                            committed = true;
                        }
                        else
                        {
                            errorMessage = "Could not find task to skip.";
                        }
                    }
                    catch (Exception ex)
                    {
                        errorMessage = ex.Message;
                    }
                },
                holdFinalRedState: true);

            if (committed && _task != null)
            {
                ApplySkippedState(_task.SkippedAt);
                if (!_isClosing && Navigation.ModalStack.Contains(this))
                {
                    await Navigation.PopModalAsync(animated: !AnimationHelper.IsReducedMotionEnabled);
                }
            }
            else
            {
                ResetButtons();
                await DisplayAlertAsync("Could Not Skip Task", errorMessage ?? "Unable to skip this task.", "OK");
                await LoadAndRenderAsync();
            }
        }
        finally
        {
            _transitionActive = false;
        }
    }

    private void ApplyAcceptedState(DaySealTask task)
    {
        VisualStateManager.GoToState(AcceptButtonBorder, "AcceptConfirmedBlack");
        AcceptButtonBorder.BackgroundColor = ReminderButtonAnimator.AcceptBlack;
        AcceptButtonLabel.Text = "ACCEPTED";
        AcceptButtonLabel.TextColor = Colors.White;
        _acceptDrawable.Symbol = ActionSymbolType.Checkmark;
        _acceptDrawable.StrokeColor = Colors.White;
        _acceptDrawable.Progress = 1f;
        AcceptSymbolView.IsVisible = true;
        AcceptSymbolView.Invalidate();

        SkipContainer.IsVisible = false;
        SetButtonsEnabled(false);
        RevealActiveCountdown(task);
    }

    private void RevealActiveCountdown(DaySealTask task)
    {
        BadgeLabel.Text = "● ACCEPTED · IN PROGRESS";
        PromptLabel.Text = "Focus timer started automatically and persists even if you close this screen.";
        SkipContainer.IsVisible = false;

        CountdownValueLabel.Text = task.FormattedRemainingTime;
        ExpectedEndLabel.Text = task.TimerTargetEndTime.HasValue
            ? $"Ends at {task.TimerTargetEndTime.Value.ToLocalTime():h:mm:ss tt}"
            : $"{task.TotalDurationMinutes}m duration";

        ActiveCountdownCard.IsVisible = true;
        _ = AnimationHelper.AnimateEntranceAsync(ActiveCountdownCard);
        StartCountdownTicker();
    }

    private void ApplySkippedState(DateTimeOffset? skippedAt)
    {
        VisualStateManager.GoToState(SkipButtonBorder, "SkipConfirmedRed");
        SkipButtonBorder.BackgroundColor = ReminderButtonAnimator.SkipRed;
        SkipButtonLabel.Text = "SKIPPED";
        SkipButtonLabel.TextColor = Colors.White;
        _skipDrawable.Symbol = ActionSymbolType.Cross;
        _skipDrawable.StrokeColor = Colors.White;
        _skipDrawable.Progress = 1f;
        SkipSymbolView.IsVisible = true;
        SkipSymbolView.Invalidate();

        AcceptContainer.IsVisible = false;
        SetButtonsEnabled(false);
        BadgeLabel.Text = "● TASK SKIPPED";
        ActiveCountdownCard.IsVisible = false;
        SkippedDetailLabel.Text = skippedAt.HasValue
            ? $"Skipped at {skippedAt.Value.ToLocalTime():h:mm tt} · All future reminders cancelled."
            : "Skipped · All future reminders cancelled.";
        SkippedBanner.IsVisible = true;
    }

    private void StartCountdownTicker()
    {
        if (_ticker == null)
        {
            _ticker = Dispatcher.CreateTimer();
            _ticker.Interval = TimeSpan.FromMilliseconds(250);
            _ticker.Tick += async (_, _) =>
            {
                if (_isClosing) return;
                var latest = await _store.GetByIdAsync(_taskId);
                if (latest == null) return;
                _task = latest;
                CountdownValueLabel.Text = latest.FormattedRemainingTime;
                if (latest.Done)
                {
                    _ticker?.Stop();
                    ShowTerminal("● TASK COMPLETED", $"'{latest.Name}' focus duration completed!");
                }
            };
        }
        _ticker.Start();
    }

    private void ResetButtons()
    {
        AcceptContainer.Opacity = 1;
        SkipContainer.Opacity = 1;
        AcceptGlowHalo.Opacity = 0;
        SkipGlowHalo.Opacity = 0;
        AcceptSymbolView.IsVisible = false;
        SkipSymbolView.IsVisible = false;
        VisualStateManager.GoToState(AcceptButtonBorder, "Normal");
        VisualStateManager.GoToState(SkipButtonBorder, "Normal");
        AcceptButtonBorder.BackgroundColor = Color.FromArgb("#132640");
        AcceptButtonLabel.Text = "ACCEPT";
        AcceptButtonLabel.TextColor = Colors.White;
        SkipButtonBorder.BackgroundColor = Color.FromArgb("#172233");
        SkipButtonLabel.Text = "SKIP";
        SkipButtonLabel.TextColor = Color.FromArgb("#DCE8F7");
        SetButtonsEnabled(true);
    }

    private async void OnOpenFocusClicked(object? sender, EventArgs e)
    {
        if (_task == null) return;
        if (Navigation.ModalStack.Contains(this))
            await Navigation.PopModalAsync(animated: false);
        await Navigation.PushAsync(new FocusModePage(_task.Id, _store, _taskController), !AnimationHelper.IsReducedMotionEnabled);
    }

    private async void OnCloseAlertClicked(object? sender, EventArgs e)
    {
        if (Navigation.ModalStack.Contains(this))
            await Navigation.PopModalAsync(animated: !AnimationHelper.IsReducedMotionEnabled);
    }
}
