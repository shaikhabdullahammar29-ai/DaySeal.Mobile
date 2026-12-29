using Microsoft.Maui.Graphics;

namespace DaySeal.Mobile.Models;

public sealed class CalendarDayCellModel
{
    public DateTime Date { get; set; }
    public string DayKey { get; set; } = "";
    public int DayNumber { get; set; }
    public bool IsToday { get; set; }
    public bool IsSelected { get; set; }
    public bool IsSealed { get; set; }
    public int TotalTasks { get; set; }
    public int CompletedTasks { get; set; }
    public int PendingTasks { get; set; }
    public bool HasActiveTask { get; set; }
    public bool HasMissedTask { get; set; }

    public string SummaryTag => IsSealed ? "🔒" : TotalTasks == 0 ? "" : $"{CompletedTasks}/{TotalTasks}";

    public Color IndicatorColor
    {
        get
        {
            if (TotalTasks == 0) return Colors.Transparent;
            if (IsSealed || CompletedTasks == TotalTasks) return Color.FromArgb("#49E1A3");
            if (HasActiveTask) return Color.FromArgb("#72D7FF");
            if (HasMissedTask) return Color.FromArgb("#FF7087");
            return Color.FromArgb("#F9CB4B");
        }
    }
}
