using DaySeal.Mobile.Models;
using Microsoft.Maui.Graphics;

namespace DaySeal.Mobile.Helpers;

public static class ThemePalette
{
    public static readonly Color DeepBackground = Color.FromArgb("#050914");
    public static readonly Color SurfaceCard = Color.FromArgb("#111A2B");
    public static readonly Color ElevatedCard = Color.FromArgb("#162339");
    public static readonly Color GlassStroke = Color.FromArgb("#28FFFFFF");
    public static readonly Color TextPrimary = Color.FromArgb("#F4F8FF");
    public static readonly Color TextSecondary = Color.FromArgb("#9EB2CC");
    public static readonly Color TextMuted = Color.FromArgb("#6F85A3");
    public static readonly Color SuccessMint = Color.FromArgb("#49E1A3");
    public static readonly Color WarningAmber = Color.FromArgb("#F9CB4B");
    public static readonly Color DangerRose = Color.FromArgb("#FF7087");

    public static Color GetAccentPrimary(AppAccentTheme theme) => theme switch
    {
        AppAccentTheme.IndigoViolet => Color.FromArgb("#8B7BFF"),
        AppAccentTheme.EmeraldCyan => Color.FromArgb("#3FE0C5"),
        _ => Color.FromArgb("#72D7FF")
    };

    public static Color GetAccentSecondary(AppAccentTheme theme) => theme switch
    {
        AppAccentTheme.IndigoViolet => Color.FromArgb("#5D6DFF"),
        AppAccentTheme.EmeraldCyan => Color.FromArgb("#4E9BFF"),
        _ => Color.FromArgb("#4E9BFF")
    };

    public static Color GetAccentSoftFill(AppAccentTheme theme) => theme switch
    {
        AppAccentTheme.IndigoViolet => Color.FromArgb("#222347"),
        AppAccentTheme.EmeraldCyan => Color.FromArgb("#132F36"),
        _ => Color.FromArgb("#162D4B")
    };

    public static void ApplyToResources(AppAccentTheme theme)
    {
        try
        {
            if (Application.Current?.Resources == null) return;
            var primary = GetAccentPrimary(theme);
            var secondary = GetAccentSecondary(theme);
            var soft = GetAccentSoftFill(theme);

            Application.Current.Resources["AccentPrimary"] = primary;
            Application.Current.Resources["AccentSecondary"] = secondary;
            Application.Current.Resources["AccentSoftFill"] = soft;
            Application.Current.Resources["AccentBlue"] = primary;
        }
        catch { }
    }
}
