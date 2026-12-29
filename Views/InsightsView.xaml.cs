using DaySeal.Mobile.Controllers;
using DaySeal.Mobile.Helpers;
using DaySeal.Mobile.Models;
using DaySeal.Mobile.Views.Controls;
using Microsoft.Maui.Controls.Shapes;

namespace DaySeal.Mobile.Views;

public partial class InsightsView : ContentView
{
    private InsightsController? _insightsController;
    private SettingsController? _settingsController;
    private AppStateCoordinator? _coordinator;
    private readonly WeeklyChartDrawable _chartDrawable = new();
    private string _activeFilter = "All";

    public InsightsView()
    {
        InitializeComponent();
        WeeklyChartView.Drawable = _chartDrawable;
    }

    public void Initialize(
        InsightsController insightsController,
        SettingsController settingsController,
        AppStateCoordinator coordinator)
    {
        _insightsController = insightsController;
        _settingsController = settingsController;
        _coordinator = coordinator;
    }

    public async Task RefreshAsync()
    {
        if (_insightsController == null) return;

        var summary = await _insightsController.GetSummaryAsync();
        var accent = ThemePalette.GetAccentPrimary(_settingsController?.GetSettings().AccentTheme ?? AppAccentTheme.ElectricBlue);

        TodayRateLabel.Text = $"{summary.TodayPercent}%";
        TodayDetailLabel.Text = $"{summary.TodayCompleted} of {summary.TodayTotal} completed";

        WeeklyRateLabel.Text = $"{summary.WeeklyPercent}%";
        WeeklyDetailLabel.Text = $"{summary.WeeklyCompleted} of {summary.WeeklyTotal} completed";

        int hrs = summary.MonthlyFocusMinutes / 60;
        int remMins = summary.MonthlyFocusMinutes % 60;
        MonthFocusLabel.Text = hrs > 0 ? $"{hrs}h {remMins}m" : $"{remMins}m";
        MonthTasksLabel.Text = $"{summary.MonthlyCompleted} of {summary.MonthlyTotal} this month";

        StreakStatLabel.Text = $"{summary.CurrentSealStreak}d";
        AllTimeSummaryLabel.Text = $"{summary.TotalAllTimeTasks} total stored";

        AllCompletedCount.Text = summary.TotalAllTimeCompleted.ToString();
        AllPendingCount.Text = summary.TotalAllTimePending.ToString();
        AllSkippedCount.Text = summary.TotalAllTimeSkippedOrMissed.ToString();

        _chartDrawable.Points = summary.Last7Days;
        _chartDrawable.AccentColor = accent;
        WeeklyChartView.Invalidate();

        await RenderHistoryListAsync();
    }

    private async Task RenderHistoryListAsync()
    {
        if (_insightsController == null) return;
        var records = await _insightsController.GetHistoryAsync(_activeFilter);

        HistoryListContainer.Children.Clear();

        if (records.Count == 0)
        {
            HistoryListContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#111A2B"),
                Stroke = Color.FromArgb("#22FFFFFF"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = 18,
                Content = new Label
                {
                    Text = "No task records found for this filter.",
                    FontSize = 12,
                    TextColor = Color.FromArgb("#9EB2CC"),
                    HorizontalTextAlignment = TextAlignment.Center
                }
            });
            return;
        }

        foreach (var task in records.Take(40))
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

            grid.Add(new BoxView { Color = task.PriorityColor, WidthRequest = 4, HeightRequest = 34, CornerRadius = 2, VerticalOptions = LayoutOptions.Center }, 0, 0);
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
                        TextColor = Color.FromArgb("#F4F8FF"),
                        LineBreakMode = LineBreakMode.TailTruncation
                    },
                    new Label
                    {
                        Text = $"{task.DateDisplay} · {task.ReminderDisplay} · {task.TotalDurationMinutes}m",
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
                Stroke = Color.FromArgb("#22FFFFFF"),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 15 },
                Padding = new Thickness(14, 11),
                Content = grid
            };

            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) =>
            {
                await AnimationHelper.PulsePressAsync(card);
                _coordinator?.RequestOpenTask(task.Id);
            };
            card.GestureRecognizers.Add(tap);
            HistoryListContainer.Children.Add(card);
        }
    }

    private async void OnFilterClicked(object? sender, EventArgs e)
    {
        if (sender is not Button btn || btn.CommandParameter is not string filter) return;
        _activeFilter = filter;

        var accent = ThemePalette.GetAccentPrimary(_settingsController?.GetSettings().AccentTheme ?? AppAccentTheme.ElectricBlue);
        UpdateFilterBtn(FilterAllBtn, filter == "All", accent);
        UpdateFilterBtn(FilterCompletedBtn, filter == "Completed", accent);
        UpdateFilterBtn(FilterPendingBtn, filter == "Pending", accent);
        UpdateFilterBtn(FilterSkippedBtn, filter == "Skipped", accent);

        await RenderHistoryListAsync();
    }

    private static void UpdateFilterBtn(Button btn, bool active, Color accent)
    {
        btn.BackgroundColor = active ? Color.FromArgb("#162D4B") : Color.FromArgb("#162339");
        btn.TextColor = active ? accent : Color.FromArgb("#9EB2CC");
        btn.FontAttributes = active ? FontAttributes.Bold : FontAttributes.None;
    }
}
