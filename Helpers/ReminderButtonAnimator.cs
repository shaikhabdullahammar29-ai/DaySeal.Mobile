using DaySeal.Mobile.Views.Controls;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace DaySeal.Mobile.Helpers;

/// <summary>
/// Reusable MAUI motion helper driving the Accept (Green -> Black) and Skip (Yellow -> Red)
/// transitions using VisualStateManager states alongside smooth GPU-friendly Color, Scale, Glow,
/// and stroke-trim Checkmark/Cross animations.
/// </summary>
public static class ReminderButtonAnimator
{
    public const int StageHoldMs = 700;
    public const int SkippedNoticeHoldMs = 1050;

    public static readonly Color AcceptGreen = Color.FromArgb("#16A34A");
    public static readonly Color AcceptBlack = Color.FromArgb("#000000");
    public static readonly Color SkipYellow = Color.FromArgb("#FACC15");
    public static readonly Color SkipYellowDarkText = Color.FromArgb("#111111");
    public static readonly Color SkipRed = Color.FromArgb("#DC2626");

    public static async Task RunAcceptTransitionAsync(
        Border buttonBorder,
        VisualElement? glowHalo,
        Label label,
        AnimatedActionSymbolDrawable? symbolDrawable,
        GraphicsView? symbolView,
        Func<Task> commitAsync)
    {
        try
        {
            if (AnimationHelper.IsReducedMotionEnabled)
            {
                VisualStateManager.GoToState(buttonBorder, "AcceptStagingGreen");
                buttonBorder.BackgroundColor = AcceptGreen;
                label.TextColor = Colors.White;
                await Task.Delay(StageHoldMs);

                VisualStateManager.GoToState(buttonBorder, "AcceptConfirmedBlack");
                buttonBorder.BackgroundColor = AcceptBlack;
                label.Text = "ACCEPTED";
                label.TextColor = Colors.White;
                ShowSymbolImmediate(symbolDrawable, symbolView, ActionSymbolType.Checkmark, Colors.White);
            }
            else
            {
                // Stage 1: Press-down + smooth transition into Green (#16A34A) + glow, held 700ms
                VisualStateManager.GoToState(buttonBorder, "AcceptStagingGreen");
                var startColor = buttonBorder.BackgroundColor ?? Color.FromArgb("#132640");
                var pressTask = RunPressReboundAsync(buttonBorder);
                var greenColorTask = AnimateBackgroundAsync(buttonBorder, "AcceptGreenAnim", startColor, AcceptGreen, 140);
                var glowTask = glowHalo != null ? glowHalo.FadeToAsync(1.0, 150, Easing.CubicOut) : Task.CompletedTask;
                label.TextColor = Colors.White;
                await Task.WhenAll(pressTask, greenColorTask, glowTask);

                await Task.Delay(StageHoldMs);

                // Stage 2: Smooth transition Green (#16A34A) -> Black (#000000) + animated Checkmark + "ACCEPTED"
                VisualStateManager.GoToState(buttonBorder, "AcceptConfirmedBlack");
                label.Text = "ACCEPTED";
                label.TextColor = Colors.White;
                var blackColorTask = AnimateBackgroundAsync(buttonBorder, "AcceptBlackAnim", AcceptGreen, AcceptBlack, 260);
                var glowSettleTask = glowHalo != null ? glowHalo.FadeToAsync(0.28, 260, Easing.CubicInOut) : Task.CompletedTask;
                var scaleBackTask = buttonBorder.ScaleToAsync(1.0, 180, Easing.CubicOut);
                var symTask = RevealSymbolAsync(symbolDrawable, symbolView, ActionSymbolType.Checkmark, Colors.White, 280);
                await Task.WhenAll(blackColorTask, glowSettleTask, scaleBackTask, symTask);
            }
        }
        catch
        {
            // Animation failure must never prevent underlying Accept state commit
        }

        await commitAsync();
    }

    public static async Task RunSkipTransitionAsync(
        Border buttonBorder,
        VisualElement? glowHalo,
        Label label,
        AnimatedActionSymbolDrawable? symbolDrawable,
        GraphicsView? symbolView,
        Func<Task> commitAsync,
        bool holdFinalRedState = true)
    {
        try
        {
            if (AnimationHelper.IsReducedMotionEnabled)
            {
                VisualStateManager.GoToState(buttonBorder, "SkipStagingYellow");
                buttonBorder.BackgroundColor = SkipYellow;
                label.TextColor = SkipYellowDarkText;
                await Task.Delay(StageHoldMs);

                VisualStateManager.GoToState(buttonBorder, "SkipConfirmedRed");
                buttonBorder.BackgroundColor = SkipRed;
                label.Text = "SKIPPED";
                label.TextColor = Colors.White;
                ShowSymbolImmediate(symbolDrawable, symbolView, ActionSymbolType.Cross, Colors.White);
            }
            else
            {
                // Stage 1: Press-down + smooth transition into Yellow (#FACC15), dark text (#111111), held 700ms
                VisualStateManager.GoToState(buttonBorder, "SkipStagingYellow");
                var startColor = buttonBorder.BackgroundColor ?? Color.FromArgb("#172233");
                var startTextColor = label.TextColor ?? Color.FromArgb("#DCE8F7");
                var pressTask = RunPressReboundAsync(buttonBorder);
                var yellowBgTask = AnimateBackgroundAsync(buttonBorder, "SkipYellowBgAnim", startColor, SkipYellow, 140);
                var yellowTxtTask = AnimateLabelColorAsync(label, "SkipYellowTxtAnim", startTextColor, SkipYellowDarkText, 140);
                var glowTask = glowHalo != null ? glowHalo.FadeToAsync(1.0, 150, Easing.CubicOut) : Task.CompletedTask;
                await Task.WhenAll(pressTask, yellowBgTask, yellowTxtTask, glowTask);

                await Task.Delay(StageHoldMs);

                // Stage 2: Smooth transition Yellow (#FACC15) -> Red (#DC2626), white text (#FFFFFF) + Cross + "SKIPPED"
                VisualStateManager.GoToState(buttonBorder, "SkipConfirmedRed");
                label.Text = "SKIPPED";
                var redBgTask = AnimateBackgroundAsync(buttonBorder, "SkipRedBgAnim", SkipYellow, SkipRed, 260);
                var redTxtTask = AnimateLabelColorAsync(label, "SkipRedTxtAnim", SkipYellowDarkText, Colors.White, 240);
                var glowSettleTask = glowHalo != null ? glowHalo.FadeToAsync(0.35, 260, Easing.CubicInOut) : Task.CompletedTask;
                var scaleBackTask = buttonBorder.ScaleToAsync(1.0, 180, Easing.CubicOut);
                var symTask = RevealSymbolAsync(symbolDrawable, symbolView, ActionSymbolType.Cross, Colors.White, 280);
                await Task.WhenAll(redBgTask, redTxtTask, glowSettleTask, scaleBackTask, symTask);
            }
        }
        catch
        {
            // Animation failure must never prevent underlying Skip state commit
        }

        await commitAsync();

        if (holdFinalRedState)
        {
            try { await Task.Delay(SkippedNoticeHoldMs); } catch { }
        }
    }

    private static async Task RunPressReboundAsync(VisualElement target)
    {
        await target.ScaleToAsync(0.95, 85, Easing.CubicOut);
        await target.ScaleToAsync(0.985, 105, Easing.CubicInOut);
    }

    private static Task AnimateBackgroundAsync(Border target, string handle, Color from, Color to, uint durationMs)
    {
        var tcs = new TaskCompletionSource<bool>();
        target.AbortAnimation(handle);
        new Animation(v =>
        {
            target.BackgroundColor = LerpColor(from, to, v);
        }, 0, 1, Easing.CubicInOut).Commit(target, handle, 16, durationMs, finished: (_, _) =>
        {
            target.BackgroundColor = to;
            tcs.TrySetResult(true);
        });
        return tcs.Task;
    }

    private static Task AnimateLabelColorAsync(Label target, string handle, Color from, Color to, uint durationMs)
    {
        var tcs = new TaskCompletionSource<bool>();
        target.AbortAnimation(handle);
        new Animation(v =>
        {
            target.TextColor = LerpColor(from, to, v);
        }, 0, 1, Easing.CubicInOut).Commit(target, handle, 16, durationMs, finished: (_, _) =>
        {
            target.TextColor = to;
            tcs.TrySetResult(true);
        });
        return tcs.Task;
    }

    private static async Task RevealSymbolAsync(
        AnimatedActionSymbolDrawable? drawable,
        GraphicsView? view,
        ActionSymbolType symbol,
        Color color,
        uint durationMs)
    {
        if (drawable == null || view == null) return;
        drawable.Symbol = symbol;
        drawable.StrokeColor = color;
        drawable.Progress = 0f;
        view.IsVisible = true;
        view.Opacity = 0;
        view.Scale = 0.72;

        var fadeScale = Task.WhenAll(
            view.FadeToAsync(1, 180, Easing.CubicOut),
            view.ScaleToAsync(1.0, 200, Easing.CubicOut));

        var drawTcs = new TaskCompletionSource<bool>();
        view.AbortAnimation("SymbolDraw");
        new Animation(v =>
        {
            drawable.Progress = (float)v;
            view.Invalidate();
        }, 0, 1, Easing.CubicInOut).Commit(view, "SymbolDraw", 16, durationMs, finished: (_, _) =>
        {
            drawable.Progress = 1f;
            view.Invalidate();
            drawTcs.TrySetResult(true);
        });

        await Task.WhenAll(fadeScale, drawTcs.Task);
    }

    private static void ShowSymbolImmediate(AnimatedActionSymbolDrawable? drawable, GraphicsView? view, ActionSymbolType symbol, Color color)
    {
        if (drawable == null || view == null) return;
        drawable.Symbol = symbol;
        drawable.StrokeColor = color;
        drawable.Progress = 1f;
        view.IsVisible = true;
        view.Opacity = 1;
        view.Scale = 1;
        view.Invalidate();
    }

    private static Color LerpColor(Color from, Color to, double t)
    {
        double clamped = Math.Clamp(t, 0, 1);
        return Color.FromRgba(
            from.Red + (to.Red - from.Red) * clamped,
            from.Green + (to.Green - from.Green) * clamped,
            from.Blue + (to.Blue - from.Blue) * clamped,
            from.Alpha + (to.Alpha - from.Alpha) * clamped);
    }
}
