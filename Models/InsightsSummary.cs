using Microsoft.Maui.Graphics;

namespace DaySeal.Mobile.Models;

public sealed class DailyChartPoint
{
    public string DayLabel { get; set; } = "";
    public string DayKey { get; set; } = "";
    public int Completed { get; set; }
    public int Total { get; set; }
    public double Ratio => Total == 0 ? 0 : (double)Completed / Total;
    public bool IsToday { get; set; }
}

public sealed class InsightsSummary
{
    public int TodayCompleted { get; set; }
    public int TodayTotal { get; set; }
    public int TodayPending { get; set; }
    public int TodayPercent => TodayTotal == 0 ? 0 : (int)Math.Round((double)TodayCompleted / TodayTotal * 100);

    public int WeeklyCompleted { get; set; }
    public int WeeklyTotal { get; set; }
    public int WeeklyPending { get; set; }
    public int WeeklySkippedOrMissed { get; set; }
    public int WeeklyPercent => WeeklyTotal == 0 ? 0 : (int)Math.Round((double)WeeklyCompleted / WeeklyTotal * 100);

    public int MonthlyCompleted { get; set; }
    public int MonthlyTotal { get; set; }
    public int MonthlyPercent => MonthlyTotal == 0 ? 0 : (int)Math.Round((double)MonthlyCompleted / MonthlyTotal * 100);
    public int MonthlyFocusMinutes { get; set; }

    public int TotalAllTimeTasks { get; set; }
    public int TotalAllTimeCompleted { get; set; }
    public int TotalAllTimePending { get; set; }
    public int TotalAllTimeSkippedOrMissed { get; set; }
    public int CurrentSealStreak { get; set; }

    public List<DailyChartPoint> Last7Days { get; set; } = new();
}
