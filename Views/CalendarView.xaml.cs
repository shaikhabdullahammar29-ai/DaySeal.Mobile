using DaySeal.Mobile.Controllers;
using DaySeal.Mobile.Helpers;
using DaySeal.Mobile.Models;
using Microsoft.Maui.Controls.Shapes;

namespace DaySeal.Mobile.Views;

public partial class CalendarView : ContentView
{
    private CalendarController? _calendarController;
    private TaskController? _taskController;
    private SettingsController? _settingsController;
    private AppStateCoordinator? _coordinator;

    private DateTime _shownMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateTime _selectedDate = DateTime.Today;

    public CalendarView()
    {
        InitializeComponent();
    }

    public void Initialize(
        CalendarController calendarController,
        TaskController taskController,
        SettingsController settingsController,
        AppStateCoordinator coordinator)
    {
        _calendarController = calendarController;
        _taskController = taskController;
        _settingsController = settingsController;
        _coordinator = coordinator;
    }

    public async Task RefreshAsync()
    {
        if (_calendarController == null) return;

        var snap = await _calendarController.GetMonthSnapshotAsync(_shownMonth, _selectedDate);
        var accent = ThemePalette.GetAccentPrimary(_settingsController?.GetSettings().AccentTheme ?? AppAccentTheme.ElectricBlue);

        MonthTitleLabel.Text = snap.MonthFirst.ToString("MMMM yyyy");
        SelectedDateLabel.Text = _selectedDate.ToString("dddd, dd MMM yyyy");

        int done = snap.SelectedDayTasks.Count(t => t.Done);
        SelectedSummaryLabel.Text = snap.SelectedDayTasks.Count == 0
            ? "No tasks scheduled on this date"
            : $"{snap.SelectedDayTasks.Count} of 5 tasks · {done} completed";

        if (snap.IsSelectedDaySealed)
        {
            SealDayBtn.Text = "🔓 Unseal";
            SealDayBtn.BackgroundColor = Color.FromArgb("#173C32");
            SealDayBtn.TextColor = ThemePalette.SuccessMint;
        }
        else
        {
            SealDayBtn.Text = "🔒 Seal Day";
            SealDayBtn.BackgroundColor = Color.FromArgb("#162D4B");
            SealDayBtn.TextColor = accent;
        }

        RenderGrid(snap, accent);
        RenderSelectedTasks(snap.SelectedDayTasks);
    }

    private void RenderGrid(CalendarMonthSnapshot snap, Color accent)
    {
        DaysGrid.Children.Clear();
        DaysGrid.RowDefinitions.Clear();

        int totalCells = snap.LeadingEmptyCells + snap.Days.Count;
        int rows = (int)Math.Ceiling(totalCells / 7.0);
        for (int r = 0; r < rows; r++)
            DaysGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (int i = 0; i < snap.Days.Count; i++)
        {
            var cell = snap.Days[i];
            int idx = snap.LeadingEmptyCells + i;
            int col = idx % 7;
            int row = idx / 7;

            var numLabel = new Label
            {
                Text = cell.DayNumber.ToString(),
                FontSize = 13,
                FontAttributes = cell.IsSelected || cell.IsToday ? FontAttributes.Bold : FontAttributes.None,
                TextColor = cell.IsSelected ? Color.FromArgb("#050914") : Color.FromArgb("#F4F8FF"),
                HorizontalTextAlignment = TextAlignment.Center
            };

            var stack = new VerticalStackLayout
            {
                Spacing = 3,
                Padding = new Thickness(2, 6),
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Children = { numLabel }
            };

            if (cell.TotalTasks > 0 || cell.IsSealed)
            {
                var dotRow = new HorizontalStackLayout
                {
                    Spacing = 3,
                    HorizontalOptions = LayoutOptions.Center,
                    Children =
                    {
                        new BoxView
                        {
                            WidthRequest = 6,
                            HeightRequest = 6,
                            CornerRadius = 3,
                            Color = cell.IsSelected ? Color.FromArgb("#091A2E") : cell.IndicatorColor,
                            VerticalOptions = LayoutOptions.Center
                        },
                        new Label
                        {
                            Text = cell.SummaryTag,
                            FontSize = 8,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = cell.IsSelected ? Color.FromArgb("#091A2E") : Color.FromArgb("#9EB2CC"),
                            VerticalOptions = LayoutOptions.Center
                        }
                    }
                };
                stack.Children.Add(dotRow);
            }
            else
            {
                stack.Children.Add(new BoxView { HeightRequest = 10, Color = Colors.Transparent });
            }

            var border = new Border
            {
                MinimumHeightRequest = 50,
                Padding = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                StrokeThickness = cell.IsSelected ? 2 : (cell.IsToday ? 1.5 : 1),
                Stroke = cell.IsSelected
                    ? accent
                    : cell.IsToday
                        ? accent.WithAlpha(0.75f)
                        : Color.FromArgb("#1EFFFFFF"),
                BackgroundColor = cell.IsSelected
                    ? accent
                    : cell.IsSealed
                        ? Color.FromArgb("#122B29")
                        : cell.TotalTasks > 0
                            ? Color.FromArgb("#17243A")
                            : Color.FromArgb("#0C1524"),
                Content = stack
            };

            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) =>
            {
                _selectedDate = cell.Date;
                await AnimationHelper.PulsePressAsync(border);
                await RefreshAsync();
                await AnimationHelper.AnimateStaggeredChildrenAsync(SelectedDayTasksContainer);
            };
            border.GestureRecognizers.Add(tap);
            DaysGrid.Add(border, col, row);
        }
    }

    private void RenderSelectedTasks(List<DaySealTask> tasks)
    {
        SelectedDayTasksContainer.Children.Clear();

        if (tasks.Count == 0)
        {
            SelectedDayTasksContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#111A2B"),
                Stroke = Color.FromArgb("#22FFFFFF"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 18 },
                Padding = 18,
                Content = new Label
                {
                    Text = "No tasks scheduled for this date. Tap '+ Schedule Task on This Date' above to plan ahead.",
                    FontSize = 12,
                    TextColor = Color.FromArgb("#9EB2CC"),
                    HorizontalTextAlignment = TextAlignment.Center
                }
            });
            return;
        }

        foreach (var task in tasks)
        {
            var grid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = new GridLength(4) },
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 12
            };

            grid.Add(new BoxView { Color = task.PriorityColor, WidthRequest = 4, HeightRequest = 38, CornerRadius = 2, VerticalOptions = LayoutOptions.Center }, 0, 0);
            grid.Add(new VerticalStackLayout
            {
                Spacing = 2,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label
                    {
                        Text = task.Name,
                        FontSize = 14,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = task.Done ? Color.FromArgb("#6F85A3") : Color.FromArgb("#F4F8FF"),
                        TextDecorations = task.Done ? TextDecorations.Strikethrough : TextDecorations.None,
                        LineBreakMode = LineBreakMode.TailTruncation
                    },
                    new Label
                    {
                        Text = $"{task.ReminderDisplay} · {task.TotalDurationMinutes}m duration",
                        FontSize = 11,
                        TextColor = Color.FromArgb("#9EB2CC")
                    }
                }
            }, 1, 0);

            grid.Add(new Border
            {
                Background = task.StatusBadgeBackground,
                Padding = new Thickness(8, 4),
                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                VerticalOptions = LayoutOptions.Center,
                Content = new Label
                {
                    Text = task.StatusText,
                    FontSize = 9,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = task.StatusColor
                }
            }, 2, 0);

            var card = new Border
            {
                BackgroundColor = Color.FromArgb("#111A2B"),
                Stroke = Color.FromArgb("#24FFFFFF"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(14, 12),
                Content = grid
            };

            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) =>
            {
                await AnimationHelper.PulsePressAsync(card);
                _coordinator?.RequestOpenTask(task.Id);
            };
            card.GestureRecognizers.Add(tap);
            SelectedDayTasksContainer.Children.Add(card);
        }
    }

    private async void OnPrevMonthClicked(object? sender, EventArgs e)
    {
        _shownMonth = _shownMonth.AddMonths(-1);
        await RefreshAsync();
        await AnimationHelper.AnimateTabSwitchAsync(DaysGrid);
    }

    private async void OnNextMonthClicked(object? sender, EventArgs e)
    {
        _shownMonth = _shownMonth.AddMonths(1);
        await RefreshAsync();
        await AnimationHelper.AnimateTabSwitchAsync(DaysGrid);
    }

    private async void OnJumpTodayClicked(object? sender, EventArgs e)
    {
        _shownMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        _selectedDate = DateTime.Today;
        await RefreshAsync();
        await AnimationHelper.AnimateTabSwitchAsync(DaysGrid);
    }

    private async void OnToggleSealClicked(object? sender, EventArgs e)
    {
        if (_calendarController == null) return;
        var res = await _calendarController.ToggleSealDayAsync(_selectedDate);
        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page != null && res.Message.Contains("Add at least one"))
            await page.DisplayAlertAsync("DaySeal", res.Message, "OK");
        await RefreshAsync();
    }

    private async void OnAddOnSelectedDateClicked(object? sender, EventArgs e)
    {
        if (_taskController == null) return;
        await Navigation.PushAsync(new TaskEditorPage(_taskController, _selectedDate), !AnimationHelper.IsReducedMotionEnabled);
    }
}
