using DaySeal.Mobile.Controllers;
using DaySeal.Mobile.Helpers;
using DaySeal.Mobile.Models;

namespace DaySeal.Mobile.Views;

public partial class TaskEditorPage : ContentPage
{
    private readonly TaskController _taskController;
    private readonly DaySealTask? _editingTask;
    private string _selectedPriority = "Medium";
    private int _selectedDuration = 30;
    private bool _isSubmitting;

    public TaskEditorPage(TaskController taskController, DateTime? defaultDate = null, DaySealTask? taskToEdit = null)
    {
        InitializeComponent();
        _taskController = taskController;
        _editingTask = taskToEdit;

        if (_editingTask != null)
        {
            PopulateForEdit(_editingTask);
        }
        else
        {
            var date = defaultDate ?? DateTime.Today;
            TaskDatePicker.Date = date;
            var defaultStart = date.Date == DateTime.Today
                ? DateTime.Now.AddMinutes(5)
                : date.Date.AddHours(9);
            StartTimePicker.Time = new TimeSpan(defaultStart.Hour, defaultStart.Minute, 0);
            ApplyDurationSelection(30, updateEntry: true);
            ApplyPrioritySelection("Medium");
        }
    }

    private void PopulateForEdit(DaySealTask task)
    {
        PageEyebrowLabel.Text = "EDIT ROUTINE";
        PageTitleLabel.Text = "Update Task";
        SaveButton.Text = "UPDATE TASK & SYNC ALARM";
        HeaderDeleteButton.IsVisible = true;
        RepeatPatternSection.IsVisible = false; // Edit adjusts this single instance safely

        TitleEntry.Text = task.Name;
        DescriptionEditor.Text = task.Notes;

        var localStart = task.StartAt.ToLocalTime();
        TaskDatePicker.Date = localStart.Date;
        StartTimePicker.Time = localStart.TimeOfDay;

        ApplyDurationSelection(task.TotalDurationMinutes > 0 ? task.TotalDurationMinutes : 30, updateEntry: true);
        ApplyPrioritySelection(string.IsNullOrWhiteSpace(task.Priority) ? "Medium" : task.Priority);

        Repeat5MinSwitch.IsToggled = task.RepeatMissedEvery5Min;
        RetryPolicyPicker.SelectedIndex = task.RetryPolicy switch
        {
            ReminderRetryPolicy.StrictDuration => 1,
            ReminderRetryPolicy.ExtendedTwoHour => 2,
            ReminderRetryPolicy.SingleAlert => 3,
            _ => 0
        };
    }

    private void OnQuick1MinOffsetClicked(object? sender, EventArgs e) => SetQuickOffset(1, 1);
    private void OnQuick5MinOffsetClicked(object? sender, EventArgs e) => SetQuickOffset(5, null);
    private void OnQuick15MinOffsetClicked(object? sender, EventArgs e) => SetQuickOffset(15, null);
    private void OnQuick1HourOffsetClicked(object? sender, EventArgs e) => SetQuickOffset(60, null);

    private void SetQuickOffset(int offsetMinutes, int? optionalDuration)
    {
        var target = DateTime.Now.AddMinutes(offsetMinutes);
        TaskDatePicker.Date = target.Date;
        StartTimePicker.Time = new TimeSpan(target.Hour, target.Minute, 0);
        if (optionalDuration.HasValue)
            ApplyDurationSelection(optionalDuration.Value, updateEntry: true);
    }

    private void OnDurationChipClicked(object? sender, EventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.CommandParameter?.ToString(), out var mins))
        {
            _ = AnimationHelper.PulsePressAsync(btn);
            ApplyDurationSelection(mins, updateEntry: true);
        }
    }

    private void OnCustomDurationTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (int.TryParse(e.NewTextValue, out var mins) && mins > 0)
        {
            ApplyDurationSelection(mins, updateEntry: false);
        }
    }

    private void ApplyDurationSelection(int minutes, bool updateEntry)
    {
        _selectedDuration = Math.Clamp(minutes, 1, 480);
        SelectedDurationBadge.Text = $"{_selectedDuration} min";
        if (updateEntry && CustomDurationEntry.Text != _selectedDuration.ToString())
            CustomDurationEntry.Text = _selectedDuration.ToString();

        foreach (var child in DurationChipsContainer.Children)
        {
            if (child is not Button b || !int.TryParse(b.CommandParameter?.ToString(), out var val)) continue;
            bool match = val == _selectedDuration;
            b.BackgroundColor = match ? Color.FromArgb("#162D4B") : Color.FromArgb("#162339");
            b.TextColor = match ? Color.FromArgb("#72D7FF") : Color.FromArgb("#DCE8F7");
            b.FontAttributes = match ? FontAttributes.Bold : FontAttributes.None;
        }
    }

    private void OnPriorityClicked(object? sender, EventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is string p)
        {
            _ = AnimationHelper.PulsePressAsync(btn);
            ApplyPrioritySelection(p);
        }
    }

    private void ApplyPrioritySelection(string priority)
    {
        _selectedPriority = priority;
        HighPriorityBtn.BackgroundColor = priority.Equals("High", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb("#3D1E28") : Color.FromArgb("#162339");
        HighPriorityBtn.FontAttributes = priority.Equals("High", StringComparison.OrdinalIgnoreCase) ? FontAttributes.Bold : FontAttributes.None;

        MedPriorityBtn.BackgroundColor = priority.Equals("Medium", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb("#362D1A") : Color.FromArgb("#162339");
        MedPriorityBtn.FontAttributes = priority.Equals("Medium", StringComparison.OrdinalIgnoreCase) ? FontAttributes.Bold : FontAttributes.None;

        LowPriorityBtn.BackgroundColor = priority.Equals("Low", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb("#162D4B") : Color.FromArgb("#162339");
        LowPriorityBtn.FontAttributes = priority.Equals("Low", StringComparison.OrdinalIgnoreCase) ? FontAttributes.Bold : FontAttributes.None;
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorBanner.IsVisible = true;
        _ = AnimationHelper.AnimateEntranceAsync(ErrorBanner);
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (_isSubmitting) return;
        ErrorBanner.IsVisible = false;

        if (!int.TryParse(CustomDurationEntry.Text, out var parsedDur))
        {
            ShowError("Please enter a valid numeric duration in minutes (1–480).");
            return;
        }

        _selectedDuration = parsedDur;
        var chosenDate = TaskDatePicker.Date ?? DateTime.Today;
        var chosenTime = StartTimePicker.Time ?? TimeSpan.FromHours(9);
        var localDateTime = chosenDate.Date.Add(chosenTime);
        var startAt = new DateTimeOffset(DateTime.SpecifyKind(localDateTime, DateTimeKind.Local));
        var dayKey = TaskController.DayKey(chosenDate);

        if (startAt < DateTimeOffset.Now.AddMinutes(-1) && _editingTask == null)
        {
            bool proceedPast = await DisplayAlertAsync(
                "Scheduled Time Has Passed",
                $"The time {startAt.ToLocalTime():h:mm tt} is in the past. Do you still want to save this task?",
                "Save Anyway",
                "Adjust Time");
            if (!proceedPast) return;
        }

        var retryPolicy = RetryPolicyPicker.SelectedIndex switch
        {
            1 => ReminderRetryPolicy.StrictDuration,
            2 => ReminderRetryPolicy.ExtendedTwoHour,
            3 => ReminderRetryPolicy.SingleAlert,
            _ => ReminderRetryPolicy.SmartWindow
        };

        var repeatPattern = RepeatPatternPicker.SelectedIndex switch
        {
            1 => TaskRepeatPattern.Daily,
            2 => TaskRepeatPattern.Weekdays,
            3 => TaskRepeatPattern.Weekly,
            _ => TaskRepeatPattern.None
        };

        _isSubmitting = true;
        SaveButton.IsEnabled = false;
        try
        {
            TaskOperationResult result;
            if (_editingTask != null)
            {
                _editingTask.Name = TitleEntry.Text?.Trim() ?? "";
                _editingTask.Notes = DescriptionEditor.Text?.Trim() ?? "";
                _editingTask.DayKey = dayKey;
                _editingTask.StartAt = startAt;
                _editingTask.TotalDurationMinutes = _selectedDuration;
                _editingTask.Priority = _selectedPriority;
                _editingTask.RepeatMissedEvery5Min = Repeat5MinSwitch.IsToggled;
                _editingTask.RetryPolicy = retryPolicy;

                result = await _taskController.UpdateTaskAsync(_editingTask);
            }
            else
            {
                var draft = new DaySealTask
                {
                    DayKey = dayKey,
                    Name = TitleEntry.Text?.Trim() ?? "",
                    Notes = DescriptionEditor.Text?.Trim() ?? "",
                    StartAt = startAt,
                    TotalDurationMinutes = _selectedDuration,
                    Priority = _selectedPriority,
                    RepeatMissedEvery5Min = Repeat5MinSwitch.IsToggled,
                    RetryPolicy = retryPolicy,
                    RepeatPattern = repeatPattern
                };

                result = await _taskController.CreateTaskAsync(draft);
            }

            if (!result.Success)
            {
                ShowError(result.Message);
                return;
            }

            await AlarmStatusUiHelper.ShowTaskScheduleWarningIfNeededAsync(this, result, _taskController);
            await Navigation.PopAsync(animated: !AnimationHelper.IsReducedMotionEnabled);
        }
        finally
        {
            _isSubmitting = false;
            SaveButton.IsEnabled = true;
        }
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (_editingTask == null) return;
        bool confirm = await DisplayAlertAsync("Delete Task", $"Delete '{_editingTask.Name}' and cancel all pending alarms?", "Delete", "Cancel");
        if (!confirm) return;

        await _taskController.DeleteTaskAsync(_editingTask.Id);
        // Pop back cleanly (if Details was beneath Editor, Details checks existence on appearing)
        await Navigation.PopAsync(animated: !AnimationHelper.IsReducedMotionEnabled);
    }

    private async void OnCancelClicked(object? sender, EventArgs e)
    {
        await Navigation.PopAsync(animated: !AnimationHelper.IsReducedMotionEnabled);
    }
}
