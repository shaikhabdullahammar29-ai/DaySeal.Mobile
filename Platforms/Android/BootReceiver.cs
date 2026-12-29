#if ANDROID
using System.Diagnostics.CodeAnalysis;
using Android.App;
using Android.Content;
using Android.OS;
using DaySeal.Mobile.Services;

namespace DaySeal.Mobile.Platforms.Android.Services;

[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter(new[] {
    Intent.ActionBootCompleted,
    Intent.ActionTimeChanged,
    Intent.ActionTimezoneChanged,
    Intent.ActionDateChanged,
    Intent.ActionMyPackageReplaced,
    "android.app.action.SCHEDULE_EXACT_ALARM_PERMISSION_STATE_CHANGED",
    "android.app.action.APP_BLOCK_STATE_CHANGED",
    "android.app.action.NOTIFICATION_CHANNEL_BLOCK_STATE_CHANGED",
    "android.intent.action.QUICKBOOT_POWERON",
    "com.htc.intent.action.QUICKBOOT_POWERON"
})]
public sealed class BootReceiver : BroadcastReceiver
{
    private const string ActionExactAlarmStateChanged = "android.app.action.SCHEDULE_EXACT_ALARM_PERMISSION_STATE_CHANGED";
    private const string ActionAppBlockStateChanged = "android.app.action.APP_BLOCK_STATE_CHANGED";
    private const string ActionChannelBlockStateChanged = "android.app.action.NOTIFICATION_CHANNEL_BLOCK_STATE_CHANGED";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null || intent == null) return;

        var action = intent.Action ?? "UNKNOWN";
        bool isRecoveryEvent =
            action == Intent.ActionBootCompleted ||
            action == Intent.ActionTimeChanged ||
            action == Intent.ActionTimezoneChanged ||
            action == Intent.ActionDateChanged ||
            action == Intent.ActionMyPackageReplaced ||
            action == "android.intent.action.QUICKBOOT_POWERON" ||
            action == "com.htc.intent.action.QUICKBOOT_POWERON";

        bool isPermissionStateEvent =
            action == ActionExactAlarmStateChanged ||
            action == ActionAppBlockStateChanged ||
            action == ActionChannelBlockStateChanged;

        if (!isRecoveryEvent && !isPermissionStateEvent)
            return;

        // Delegate persistence I/O and alarm restoration via GoAsync() so broadcast main thread never blocks
        var pendingResult = GoAsync();
        PowerManager.WakeLock? wakeLock = null;
        try
        {
            var powerManager = context.GetSystemService(Context.PowerService) as PowerManager;
            wakeLock = powerManager?.NewWakeLock(WakeLockFlags.Partial, "DaySeal:BootReceiverWakeLock");
            wakeLock?.Acquire(15000);
        }
        catch { }

        var appContext = context.ApplicationContext ?? context;
        _ = Task.Run(() =>
        {
            try
            {
                ReminderDiagnosticLog.Info("E:RECEIVER_EXECUTE",
                    $"BootReceiver triggered for action={action} at {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}");

                // System time/boot/update recovery restores overdue missed alerts within deadline;
                // permission state broadcasts upgrade exact/inexact alarms without firing stale alerts.
                AndroidReminderScheduler.ReschedulePendingReminders(appContext, allowOverdueCatchup: isRecoveryEvent);
            }
            catch (Exception ex)
            {
                ReminderDiagnosticLog.Error("BootReceiver", $"Recovery failed for action={action}: {ex.Message}");
            }
            finally
            {
                try
                {
                    if (wakeLock != null && wakeLock.IsHeld)
                        wakeLock.Release();
                }
                catch { }

                try
                {
                    pendingResult?.Finish();
                }
                catch { }
            }
        });
    }
}
#endif
