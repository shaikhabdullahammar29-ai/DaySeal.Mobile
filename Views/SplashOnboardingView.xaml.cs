using DaySeal.Mobile.Controllers;
using DaySeal.Mobile.Helpers;

namespace DaySeal.Mobile.Views;

public partial class SplashOnboardingView : ContentView
{
    private SettingsController? _settingsController;
    private int _step = 1;

    public event Action? Finished;

    public SplashOnboardingView()
    {
        InitializeComponent();
    }

    public void Configure(SettingsController settingsController)
    {
        _settingsController = settingsController;
    }

    public async Task PlaySplashAndProceedAsync(bool showOnboarding)
    {
        IsVisible = true;
        Opacity = 1;
        SplashStage.IsVisible = true;
        OnboardingStage.IsVisible = false;

        if (AnimationHelper.IsReducedMotionEnabled)
        {
            SplashHalo.Opacity = 1;
            SplashHalo.Scale = 1;
            SplashLogoBox.Opacity = 1;
            SplashLogoBox.Scale = 1;
            SplashTextStack.Opacity = 1;
            SplashTextStack.TranslationY = 0;
            SplashFooter.Opacity = 1;
            await Task.Delay(220);
        }
        else
        {
            await Task.WhenAll(
                SplashLogoBox.FadeToAsync(1, 320, Easing.CubicOut),
                SplashLogoBox.ScaleToAsync(1.0, 380, Easing.CubicOut),
                SplashHalo.FadeToAsync(1, 360, Easing.CubicOut),
                SplashHalo.ScaleToAsync(1.0, 420, Easing.CubicOut)
            );

            await Task.WhenAll(
                SplashTextStack.FadeToAsync(1, 260, Easing.CubicOut),
                SplashTextStack.TranslateToAsync(0, 0, 260, Easing.CubicOut),
                SplashFooter.FadeToAsync(1, 260, Easing.CubicOut)
            );

            await Task.Delay(350);
        }

        if (showOnboarding)
        {
            TransitionToOnboarding(1);
        }
        else
        {
            await DismissSelfAsync();
        }
    }

    public void ShowOnboardingOnly(int startStep = 1)
    {
        IsVisible = true;
        Opacity = 1;
        SplashStage.IsVisible = false;
        OnboardingStage.IsVisible = true;
        OnboardingStage.Opacity = 1;
        _step = Math.Clamp(startStep, 1, 5);
        UpdateStepUI();
    }

    private async void TransitionToOnboarding(int startStep)
    {
        _step = startStep;
        UpdateStepUI();
        OnboardingStage.Opacity = 0;
        OnboardingStage.IsVisible = true;

        if (!AnimationHelper.IsReducedMotionEnabled)
        {
            await Task.WhenAll(
                SplashStage.FadeToAsync(0, 220, Easing.CubicIn),
                OnboardingStage.FadeToAsync(1, 280, Easing.CubicOut)
            );
        }
        else
        {
            OnboardingStage.Opacity = 1;
        }

        SplashStage.IsVisible = false;
    }

    private async Task DismissSelfAsync()
    {
        if (!AnimationHelper.IsReducedMotionEnabled)
        {
            await this.FadeToAsync(0, 220, Easing.CubicOut);
        }
        IsVisible = false;
        Opacity = 1;
        Finished?.Invoke();
    }

    private void UpdateStepUI()
    {
        StepCounterLabel.Text = $"STEP {_step} OF 5";
        Step1.IsVisible = _step == 1;
        Step2.IsVisible = _step == 2;
        Step3.IsVisible = _step == 3;
        Step4.IsVisible = _step == 4;
        Step5.IsVisible = _step == 5;

        BackButton.IsVisible = _step > 1;
        NextButton.Text = _step == 5 ? "Enter DaySeal →" : "Continue →";

        UpdateDot(Dot1, _step == 1);
        UpdateDot(Dot2, _step == 2);
        UpdateDot(Dot3, _step == 3);
        UpdateDot(Dot4, _step == 4);
        UpdateDot(Dot5, _step == 5);

        if (_step == 5)
            RefreshPermissionBadge();

        _ = AnimationHelper.AnimateTabSwitchAsync(StepContentHost);
    }

    private void UpdateDot(BoxView dot, bool active)
    {
        dot.WidthRequest = active ? 24 : 8;
        dot.Color = active
            ? ThemePalette.GetAccentPrimary(_settingsController?.GetSettings().AccentTheme ?? Models.AppAccentTheme.ElectricBlue)
            : Color.FromArgb("#2C3E57");
    }

    private void RefreshPermissionBadge()
    {
        if (_settingsController == null) return;
        var health = _settingsController.GetPermissionHealth();
        if (health.AllCriticalReady)
        {
            OnboardingPermStatusLabel.Text = "● Notifications, Channel & Exact Alarms enabled!";
            OnboardingPermStatusLabel.TextColor = ThemePalette.SuccessMint;
            OnboardingPermissionButton.Text = "✓ Permissions Ready";
        }
        else if (!health.NotificationsEnabled)
        {
            OnboardingPermStatusLabel.Text = "Step 1: Allow Notifications so DaySeal can alert you.";
            OnboardingPermStatusLabel.TextColor = ThemePalette.WarningAmber;
            OnboardingPermissionButton.Text = "🔔 Enable Notifications";
        }
        else if (!health.ReminderChannelEnabled)
        {
            OnboardingPermStatusLabel.Text = "DaySeal notification channel is off in Android Settings.";
            OnboardingPermStatusLabel.TextColor = ThemePalette.WarningAmber;
            OnboardingPermissionButton.Text = "🔔 Enable Channel";
        }
        else
        {
            OnboardingPermStatusLabel.Text = "Step 2: Allow 'Alarms & reminders' for exact timing.";
            OnboardingPermStatusLabel.TextColor = ThemePalette.WarningAmber;
            OnboardingPermissionButton.Text = "⏰ Allow Exact Alarms";
        }
    }

    private async void OnEnablePermissionsClicked(object? sender, EventArgs e)
    {
        await AnimationHelper.PulsePressAsync(OnboardingPermissionButton);
        if (_settingsController == null) return;

        var health = _settingsController.GetPermissionHealth();
        if (!health.NotificationsEnabled)
        {
            if (_settingsController.ShouldOpenNotificationSettings())
                _settingsController.OpenNotificationSettings();
            else
                await _settingsController.RequestNotificationPermissionOnlyAsync();
        }
        else if (!health.ReminderChannelEnabled)
        {
            _settingsController.OpenNotificationChannelSettings();
        }

        RefreshPermissionBadge();
        health = _settingsController.GetPermissionHealth();
        if (health.NotificationsEnabled && !health.ExactAlarmsEnabled)
        {
            var page = Application.Current?.Windows.FirstOrDefault()?.Page;
            if (page != null)
            {
                bool go = await page.DisplayAlertAsync(
                    "Allow Alarms & Reminders",
                    "Now allow DaySeal to schedule exact alarms so your tasks notify precisely on time even when DaySeal is closed.",
                    "Open Settings",
                    "Later");
                if (go)
                    _settingsController.OpenExactAlarmSettings();
            }
        }
    }

    private void OnNextClicked(object? sender, EventArgs e)
    {
        _ = AnimationHelper.PulsePressAsync(NextButton);
        if (_step < 5)
        {
            _step++;
            UpdateStepUI();
        }
        else
        {
            CompleteAndExit();
        }
    }

    private void OnBackClicked(object? sender, EventArgs e)
    {
        if (_step > 1)
        {
            _step--;
            UpdateStepUI();
        }
    }

    private void OnSkipClicked(object? sender, EventArgs e) => CompleteAndExit();

    private void CompleteAndExit()
    {
        _settingsController?.CompleteOnboarding();
        _ = DismissSelfAsync();
    }
}
