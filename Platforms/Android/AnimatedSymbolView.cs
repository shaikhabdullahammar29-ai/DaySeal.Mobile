#if ANDROID
using Android.Animation;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Views.Animations;
using AndroidColor = Android.Graphics.Color;
using AndroidPaint = Android.Graphics.Paint;
using AndroidPath = Android.Graphics.Path;
using AndroidView = Android.Views.View;

namespace DaySeal.Mobile.Platforms.Android.Services;

internal enum ReminderSymbolKind
{
    None,
    Checkmark,
    Cross
}

/// <summary>
/// Hardware-friendly custom Android View that smoothly draws a vector checkmark or cross
/// using PathMeasure stroke trimming for 60fps feedback even on older devices (Vivo 1803 API 27).
/// </summary>
internal sealed class AnimatedSymbolView : AndroidView
{
    private readonly AndroidPaint _paint = new(PaintFlags.AntiAlias);
    private readonly AndroidPath _fullPath = new();
    private readonly AndroidPath _segmentPath = new();
    private ReminderSymbolKind _kind = ReminderSymbolKind.None;
    private float _progress;
    private ValueAnimator? _animator;

    public AnimatedSymbolView(Context context) : base(context)
    {
        _paint.Color = AndroidColor.White;
        _paint.SetStyle(AndroidPaint.Style.Stroke);
        _paint.StrokeCap = AndroidPaint.Cap.Round;
        _paint.StrokeJoin = AndroidPaint.Join.Round;
        _paint.StrokeWidth = 6f * (Resources?.DisplayMetrics?.Density ?? 2f);
    }

    public void SetStrokeColor(AndroidColor color)
    {
        _paint.Color = color;
        Invalidate();
    }

    public void Reveal(ReminderSymbolKind kind, int durationMs = 280)
    {
        _animator?.Cancel();
        _kind = kind;
        _progress = 0f;
        Visibility = ViewStates.Visible;
        ScaleX = 0.72f;
        ScaleY = 0.72f;
        Alpha = 0f;

        Animate()?
            .Alpha(1f)
            .ScaleX(1f)
            .ScaleY(1f)
            .SetDuration(Math.Min(durationMs, 220))
            .SetInterpolator(new DecelerateInterpolator(1.6f))
            .Start();

        var anim = ValueAnimator.OfFloat(0f, 1f);
        if (anim == null)
        {
            _progress = 1f;
            ScaleX = 1f;
            ScaleY = 1f;
            Alpha = 1f;
            Invalidate();
            return;
        }

        anim.SetDuration(durationMs);
        anim.SetInterpolator(new AccelerateDecelerateInterpolator());
        anim.Update += (_, e) =>
        {
            _progress = e.Animation?.AnimatedFraction ?? 1f;
            Invalidate();
        };
        _animator = anim;
        anim.Start();
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        if (_kind == ReminderSymbolKind.None || _progress <= 0.001f) return;

        float w = Width;
        float h = Height;
        if (w <= 0 || h <= 0) return;

        _paint.StrokeWidth = Math.Max(4f, Math.Min(w, h) * 0.14f);
        _fullPath.Reset();
        _segmentPath.Reset();

        if (_kind == ReminderSymbolKind.Checkmark)
        {
            _fullPath.MoveTo(w * 0.18f, h * 0.54f);
            _fullPath.LineTo(w * 0.42f, h * 0.77f);
            _fullPath.LineTo(w * 0.82f, h * 0.27f);
            DrawMeasuredTrim(canvas, _fullPath, _progress);
        }
        else if (_kind == ReminderSymbolKind.Cross)
        {
            float firstLeg = Math.Clamp(_progress * 2f, 0f, 1f);
            _fullPath.MoveTo(w * 0.24f, h * 0.24f);
            _fullPath.LineTo(w * 0.76f, h * 0.76f);
            DrawMeasuredTrim(canvas, _fullPath, firstLeg);

            if (_progress > 0.5f)
            {
                float secondLeg = Math.Clamp((_progress - 0.5f) * 2f, 0f, 1f);
                _fullPath.Reset();
                _fullPath.MoveTo(w * 0.76f, h * 0.24f);
                _fullPath.LineTo(w * 0.24f, h * 0.76f);
                DrawMeasuredTrim(canvas, _fullPath, secondLeg);
            }
        }
    }

    private void DrawMeasuredTrim(Canvas canvas, AndroidPath source, float fraction)
    {
        if (fraction <= 0.001f) return;
        using var pm = new PathMeasure(source, false);
        float len = pm.Length;
        if (len <= 0f) return;
        _segmentPath.Reset();
        pm.GetSegment(0f, len * Math.Clamp(fraction, 0f, 1f), _segmentPath, true);
        canvas.DrawPath(_segmentPath, _paint);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animator?.Cancel();
            _animator?.Dispose();
            _animator = null;
            _paint.Dispose();
            _fullPath.Dispose();
            _segmentPath.Dispose();
        }
        base.Dispose(disposing);
    }
}
#endif
