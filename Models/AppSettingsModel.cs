namespace DaySeal.Mobile.Models;

public enum ReminderSoundMode
{
    AlarmTone,
    NotificationTone,
    Silent
}

public enum AppAccentTheme
{
    ElectricBlue,
    IndigoViolet,
    EmeraldCyan
}

public sealed class AppSettingsModel
{
    public ReminderSoundMode SoundMode { get; set; } = ReminderSoundMode.AlarmTone;
    public bool VibrationEnabled { get; set; } = true;
    public AppAccentTheme AccentTheme { get; set; } = AppAccentTheme.ElectricBlue;
    public bool ReducedMotion { get; set; }
    public bool OnboardingCompleted { get; set; }
    public string UserDisplayName { get; set; } = "Achiever";
}
