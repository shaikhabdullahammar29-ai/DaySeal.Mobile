using Microsoft.Maui.Graphics;

namespace DaySeal.Mobile.Views.Controls;

public sealed class FocusRingDrawable : IDrawable
{
    public double Progress { get; set; }
    public Color TrackColor { get; set; } = Color.FromArgb("#1A2A42");
    public Color ActiveColor { get; set; } = Color.FromArgb("#72D7FF");
    public Color GlowColor { get; set; } = Color.FromArgb("#3372D7FF");
    public float StrokeWidth { get; set; } = 14f;

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        float size = Math.Min(dirtyRect.Width, dirtyRect.Height);
        if (size <= 0) return;

        float cx = dirtyRect.Center.X;
        float cy = dirtyRect.Center.Y;
        float radius = (size / 2f) - StrokeWidth - 6f;
        if (radius <= 0) return;

        float left = cx - radius;
        float top = cy - radius;
        float diameter = radius * 2f;

        // Ambient soft halo
        canvas.StrokeColor = GlowColor;
        canvas.StrokeSize = StrokeWidth + 6f;
        canvas.DrawCircle(cx, cy, radius);

        // Background track
        canvas.StrokeColor = TrackColor;
        canvas.StrokeSize = StrokeWidth;
        canvas.DrawCircle(cx, cy, radius);

        // Progress arc (clockwise starting from 12 o'clock)
        var clamped = Math.Clamp(Progress, 0.0, 1.0);
        if (clamped >= 0.999)
        {
            canvas.StrokeColor = ActiveColor;
            canvas.StrokeSize = StrokeWidth;
            canvas.DrawCircle(cx, cy, radius);
        }
        else if (clamped > 0.002)
        {
            float sweep = (float)(360.0 * clamped);
            canvas.StrokeColor = ActiveColor;
            canvas.StrokeSize = StrokeWidth;
            canvas.StrokeLineCap = LineCap.Round;

            float startAngle = 90f;
            float endAngle = 90f - sweep;
            canvas.DrawArc(left, top, diameter, diameter, startAngle, endAngle, clockwise: true, closed: false);
        }
    }
}
