namespace DaySeal.Mobile.Helpers;

public static class AnimationHelper
{
    public static bool IsReducedMotionEnabled { get; set; }

    public static async Task AnimateEntranceAsync(VisualElement? element, int delayMs = 0)
    {
        if (element == null) return;

        if (IsReducedMotionEnabled)
        {
            element.Opacity = 1;
            element.TranslationY = 0;
            return;
        }

        try
        {
            element.Opacity = 0;
            element.TranslationY = 14;
            if (delayMs > 0)
                await Task.Delay(delayMs);

            await Task.WhenAll(
                element.FadeToAsync(1, 260, Easing.CubicOut),
                element.TranslateToAsync(0, 0, 260, Easing.CubicOut)
            );
        }
        catch
        {
            element.Opacity = 1;
            element.TranslationY = 0;
        }
    }

    public static async Task AnimateStaggeredChildrenAsync(Layout container, int maxAnimated = 6)
    {
        if (container?.Children == null) return;

        if (IsReducedMotionEnabled)
        {
            foreach (var child in container.Children)
            {
                if (child is VisualElement v)
                {
                    v.Opacity = 1;
                    v.TranslationY = 0;
                }
            }
            return;
        }

        int index = 0;
        foreach (var child in container.Children)
        {
            if (child is not VisualElement view) continue;
            if (index >= maxAnimated)
            {
                view.Opacity = 1;
                view.TranslationY = 0;
                continue;
            }

            view.Opacity = 0;
            view.TranslationY = 12;
            var delay = index * 45;
            _ = AnimateSingleCardAsync(view, delay);
            index++;
        }
    }

    private static async Task AnimateSingleCardAsync(VisualElement view, int delay)
    {
        try
        {
            if (delay > 0) await Task.Delay(delay);
            await Task.WhenAll(
                view.FadeToAsync(1, 240, Easing.CubicOut),
                view.TranslateToAsync(0, 0, 240, Easing.CubicOut)
            );
        }
        catch
        {
            view.Opacity = 1;
            view.TranslationY = 0;
        }
    }

    public static async Task AnimateTabSwitchAsync(VisualElement? view)
    {
        if (view == null) return;
        if (IsReducedMotionEnabled)
        {
            view.Opacity = 1;
            view.TranslationY = 0;
            return;
        }

        try
        {
            view.Opacity = 0;
            view.TranslationY = 10;
            await Task.WhenAll(
                view.FadeToAsync(1, 190, Easing.CubicOut),
                view.TranslateToAsync(0, 0, 190, Easing.CubicOut)
            );
        }
        catch
        {
            view.Opacity = 1;
            view.TranslationY = 0;
        }
    }

    public static async Task PulsePressAsync(VisualElement? view)
    {
        if (view == null || IsReducedMotionEnabled) return;
        try
        {
            await view.ScaleToAsync(0.95, 70, Easing.CubicIn);
            await view.ScaleToAsync(1.0, 110, Easing.CubicOut);
        }
        catch { }
    }

    public static async Task CelebrateAsync(VisualElement? view)
    {
        if (view == null || IsReducedMotionEnabled) return;
        try
        {
            await view.ScaleToAsync(1.06, 160, Easing.CubicOut);
            await view.ScaleToAsync(1.0, 220, Easing.SpringOut);
        }
        catch { }
    }
}
