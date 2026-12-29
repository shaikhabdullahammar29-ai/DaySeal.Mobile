using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.View;
using Microsoft.Maui;
using GraphicsColor = Android.Graphics.Color;

namespace DaySeal.Mobile;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    public const int NotificationPermissionRequestCode = 4810;

    public static event Action<int>? TaskNotificationTapped;
    public static event Action? PermissionsUpdated;
    public static event Action? ResumedFromBackground;
    public static int? PendingLaunchTaskId { get; set; }
    public static bool IsForegroundResumed { get; private set; }

    private static TaskCompletionSource<bool>? _notifPermissionTcs;
    private bool _hasCompletedInitialResume;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Transition from splash theme immediately so the native OS splash window disappears cleanly.
        SetTheme(Resource.Style.Maui_MainTheme_NoActionBar);
        base.OnCreate(savedInstanceState);

        ConfigureSystemBars();
        ProcessIntent(Intent);
    }

    protected override void OnResume()
    {
        base.OnResume();
        IsForegroundResumed = true;
        LogLifecyclePoint("LIFECYCLE:APP_RESUMED", "MainActivity.OnResume");

        if (_hasCompletedInitialResume)
        {
            ResumedFromBackground?.Invoke();
        }
        else
        {
            _hasCompletedInitialResume = true;
        }
    }

    protected override void OnPause()
    {
        IsForegroundResumed = false;
        base.OnPause();
    }

    protected override void OnStop()
    {
        LogLifecyclePoint("LIFECYCLE:APP_CLOSED", "MainActivity.OnStop (backgrounded/removed)");
        base.OnStop();
    }

    protected override void OnDestroy()
    {
        LogLifecyclePoint("LIFECYCLE:APP_CLOSED", "MainActivity.OnDestroy (activity destroyed)");
        base.OnDestroy();
    }

    private static void LogLifecyclePoint(string stage, string phase)
    {
        try
        {
            var tasks = DaySeal.Mobile.Services.DaySealTaskStorage.Load();
            var pendingSummary = tasks
                .Where(t => !t.Done && !t.Dismissed && !t.IsMissed)
                .Select(t => $"#{t.Id}(due={t.StartAt.ToLocalTime():HH:mm:ss},1st={t.FirstReminderSent},acc={t.Accepted},run={t.IsTimerRunning})")
                .ToList();
            var summaryText = pendingSummary.Count > 0 ? string.Join(", ", pendingSummary) : "none";
            DaySeal.Mobile.Services.ReminderDiagnosticLog.Info(stage,
                $"{phase} at {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}; trackedTasks=[{summaryText}]");
        }
        catch { }
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        Intent = intent;
        ProcessIntent(intent);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);

        if (requestCode == NotificationPermissionRequestCode && _notifPermissionTcs != null)
        {
            bool granted = grantResults.Length > 0 && grantResults[0] == Permission.Granted;
            _notifPermissionTcs.TrySetResult(granted);
            _notifPermissionTcs = null;
        }

        PermissionsUpdated?.Invoke();
    }

    internal static Task<bool> WaitForNotificationPermissionResultAsync(Activity activity)
    {
        _notifPermissionTcs?.TrySetCanceled();
        var tcs = new TaskCompletionSource<bool>();
        _notifPermissionTcs = tcs;
        activity.RequestPermissions(new[] { "android.permission.POST_NOTIFICATIONS" }, NotificationPermissionRequestCode);
        return tcs.Task;
    }

    private void ConfigureSystemBars()
    {
        try
        {
            if (Window == null) return;
            var deepNavy = GraphicsColor.Rgb(5, 9, 20);
#pragma warning disable CA1422
            Window.SetStatusBarColor(deepNavy);
            Window.SetNavigationBarColor(deepNavy);
#pragma warning restore CA1422
            var controller = WindowCompat.GetInsetsController(Window, Window.DecorView);
            if (controller != null)
            {
                controller.AppearanceLightStatusBars = false;
                controller.AppearanceLightNavigationBars = false;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[DaySeal] System bar styling notice: {ex.Message}");
        }
    }

    private static void ProcessIntent(Intent? intent)
    {
        if (intent == null) return;
        var taskId = intent.GetIntExtra("dayseal_task_id", 0);
        if (taskId > 0)
        {
            PendingLaunchTaskId = taskId;
            TaskNotificationTapped?.Invoke(taskId);
        }
    }
}
