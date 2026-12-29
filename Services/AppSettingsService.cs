using DaySeal.Mobile.Models;
using Microsoft.Maui.Storage;

namespace DaySeal.Mobile.Services;

public sealed class AppSettingsService
{
    private const string KeySoundMode = "DaySeal_SoundMode";
    private const string KeyVibration = "DaySeal_VibrationEnabled";
    private const string KeyAccentTheme = "DaySeal_AccentTheme";
    private const string KeyReducedMotion = "DaySeal_ReducedMotion";
    private const string KeyOnboardingDone = "DaySeal_OnboardingCompleted_v2";
    private const string KeyDisplayName = "DaySeal_DisplayName";

    public event Action? SettingsChanged;

    public AppSettingsModel Load()
    {
        var model = new AppSettingsModel
        {
            SoundMode = Enum.TryParse<ReminderSoundMode>(Preferences.Default.Get(KeySoundMode, ReminderSoundMode.AlarmTone.ToString()), out var sm)
                ? sm
                : ReminderSoundMode.AlarmTone,
            VibrationEnabled = Preferences.Default.Get(KeyVibration, true),
            AccentTheme = Enum.TryParse<AppAccentTheme>(Preferences.Default.Get(KeyAccentTheme, AppAccentTheme.ElectricBlue.ToString()), out var at)
                ? at
                : AppAccentTheme.ElectricBlue,
            ReducedMotion = Preferences.Default.Get(KeyReducedMotion, false),
            OnboardingCompleted = Preferences.Default.Get(KeyOnboardingDone, false),
            UserDisplayName = Preferences.Default.Get(KeyDisplayName, "Achiever")
        };

        return model;
    }

    public void Save(AppSettingsModel settings)
    {
        Preferences.Default.Set(KeySoundMode, settings.SoundMode.ToString());
        Preferences.Default.Set(KeyVibration, settings.VibrationEnabled);
        Preferences.Default.Set(KeyAccentTheme, settings.AccentTheme.ToString());
        Preferences.Default.Set(KeyReducedMotion, settings.ReducedMotion);
        Preferences.Default.Set(KeyOnboardingDone, settings.OnboardingCompleted);
        Preferences.Default.Set(KeyDisplayName, string.IsNullOrWhiteSpace(settings.UserDisplayName) ? "Achiever" : settings.UserDisplayName.Trim());

        DaySealTaskStorage.SetNotificationAudioPreferences(settings.SoundMode, settings.VibrationEnabled);
        SettingsChanged?.Invoke();
    }

    public bool IsOnboardingCompleted() => Preferences.Default.Get(KeyOnboardingDone, false);

    public void SetOnboardingCompleted(bool value)
    {
        Preferences.Default.Set(KeyOnboardingDone, value);
        SettingsChanged?.Invoke();
    }
}
