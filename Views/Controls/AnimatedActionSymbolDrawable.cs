using Microsoft.Maui.Graphics;

namespace DaySeal.Mobile.Views.Controls;

public enum ActionSymbolType
{
    None,
    Checkmark,
    Cross
}

/// <summary>
/// Cross-platform MAUI IDrawable that smoothly renders a progressive stroke checkmark or cross
/// for ACCEPT ("ACCEPTED") and SKIP ("SKIPPED") completion feedback.
/// </summary>
public sealed class AnimatedActionSymbolDrawable : IDrawable
{
    public ActionSymbolType Symbol { get; set; } = ActionSymbolType.None;
    public float Progress { get; set; }
    public Color StrokeColor { get; set; } = Colors.White;

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        if (Symbol == ActionSymbolType.None || Progress <= 0.01f)
            return;

        float w = dirtyRect.Width;
        float h = dirtyRect.Height;
        if (w <= 0 || h <= 0) return;

        canvas.SaveState();
        canvas.StrokeColor = StrokeColor;
        canvas.StrokeSize = MathF.Max(2.2f, MathF.Min(w, h) * 0.14f);
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeLineJoin = LineJoin.Round;

        float t = Math.Clamp(Progress, 0f, 1f);
        if (Symbol == ActionSymbolType.Checkmark)
        {
            var p1 = new PointF(w * 0.16f, h * 0.54f);
            var p2 = new PointF(w * 0.42f, h * 0.78f);
            var p3 = new PointF(w * 0.84f, h * 0.25f);

            const float split = 0.40f;
            if (t <= split)
            {
                float segT = t / split;
                canvas.DrawLine(p1.X, p1.Y, Lerp(p1.X, p2.X, segT), Lerp(p1.Y, p2.Y, segT));
            }
            else
            {
                canvas.DrawLine(p1.X, p1.Y, p2.X, p2.Y);
                float segT = (t - split) / (1f - split);
                canvas.DrawLine(p2.X, p2.Y, Lerp(p2.X, p3.X, segT), Lerp(p2.Y, p3.Y, segT));
            }
        }
        else if (Symbol == ActionSymbolType.Cross)
        {
            var a1 = new PointF(w * 0.22f, h * 0.22f);
            var a2 = new PointF(w * 0.78f, h * 0.78f);
            var b1 = new PointF(w * 0.78f, h * 0.22f);
            var b2 = new PointF(w * 0.22f, h * 0.78f);

            float firstT = MathF.Min(1f, t * 2f);
            canvas.DrawLine(a1.X, a1.Y, Lerp(a1.X, a2.X, firstT), Lerp(a1.Y, a2.Y, firstT));

            if (t > 0.5f)
            {
                float secondT = MathF.Min(1f, (t - 0.5f) * 2f);
                canvas.DrawLine(b1.X, b1.Y, Lerp(b1.X, b2.X, secondT), Lerp(b1.Y, b2.Y, secondT));
            }
        }

        canvas.RestoreState();
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
