namespace DaySeal.Mobile.Controllers;

public sealed class AppStateCoordinator
{
    public event Action? TasksChanged;
    public event Action? SettingsChanged;
    public event Action<int>? OpenTaskRequested;
    public event Action<int>? OpenFocusModeRequested;
    public event Action<int>? SwitchTabRequested;
    public event Action? ReplayOnboardingRequested;

    public void NotifyTasksChanged() => TasksChanged?.Invoke();
    public void NotifySettingsChanged() => SettingsChanged?.Invoke();
    public void RequestOpenTask(int taskId) => OpenTaskRequested?.Invoke(taskId);
    public void RequestOpenFocusMode(int taskId) => OpenFocusModeRequested?.Invoke(taskId);
    public void RequestSwitchTab(int tabIndex) => SwitchTabRequested?.Invoke(tabIndex);
    public void RequestReplayOnboarding() => ReplayOnboardingRequested?.Invoke();
}
