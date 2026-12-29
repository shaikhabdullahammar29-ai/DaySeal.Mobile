using DaySeal.Mobile.Models;
using Microsoft.Maui.Graphics;

namespace DaySeal.Mobile.Views.Controls;

public sealed class WeeklyChartDrawable : IDrawable
{
    public List<DailyChartPoint> Points { get; set; } = new();
    public Color AccentColor { get; set; } = Color.FromArgb("#72D7FF");
    public Color CompleteColor { get; set; } = Color.FromArgb("#49E1A3");
    public Color TrackColor { get; set; } = Color.FromArgb("#1A2A42");
    public Color LabelColor { get; set; } = Color.FromArgb("#9EB2CC");

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        if (Points == null || Points.Count == 0) return;

        float width = dirtyRect.Width;
        float height = dirtyRect.Height;
        if (width <= 0 || height <= 40) return;

        float topPad = 24f;
        float bottomPad = 26f;
        float barAreaHeight = height - topPad - bottomPad;
        if (barAreaHeight <= 10) return;

        int count = Points.Count;
        float colWidth = width / count;
        float barWidth = Math.Clamp(colWidth * 0.42f, 12f, 30f);

        for (int i = 0; i < count; i++)
        {
            var pt = Points[i];
            float cx = (i * colWidth) + (colWidth / 2f);
            float barX = cx - (barWidth / 2f);

            // Track background bar
            canvas.FillColor = TrackColor;
            canvas.FillRoundedRectangle(barX, topPad, barWidth, barAreaHeight, 7f);

            // Filled completion bar
            double ratio = Math.Clamp(pt.Ratio, 0.0, 1.0);
            float fillHeight = pt.Total == 0 ? 0f : Math.Max(8f, (float)(barAreaHeight * ratio));
            if (fillHeight > 0)
            {
                float fillY = topPad + (barAreaHeight - fillHeight);
                canvas.FillColor = ratio >= 1.0 ? CompleteColor : AccentColor;
                canvas.FillRoundedRectangle(barX, fillY, barWidth, fillHeight, 7f);
            }

            // Count value label above bar
            canvas.FontColor = pt.Total == 0 ? Color.FromArgb("#6F85A3") : Color.FromArgb("#F4F8FF");
            canvas.FontSize = 10f;
            var countLabel = pt.Total == 0 ? "0" : $"{pt.Completed}/{pt.Total}";
            canvas.DrawString(countLabel, cx - 22f, 4f, 44f, 16f, HorizontalAlignment.Center, VerticalAlignment.Center);

            // Day label below bar
            canvas.FontColor = pt.IsToday ? AccentColor : LabelColor;
            canvas.FontSize = 11f;
            canvas.DrawString(pt.DayLabel, cx - 20f, height - 20f, 40f, 16f, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }
}
