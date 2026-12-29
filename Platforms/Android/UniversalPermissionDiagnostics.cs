#if ANDROID
using Android.App;
using Android.App.Usage;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using DaySeal.Mobile.Services;

namespace DaySeal.Mobile.Platforms.Android.Services;

/// <summary>
/// Universal Android runtime compatibility and permission diagnostic inspector (API 24-36).
/// Verifies notifications, channel state, exact alarm access, battery optimization,
/// Android 9+ background restriction and standby bucket, receiver/service registration,
/// and storage/AlarmManager readiness without bypassing any OS security policies.
/// </summary>
internal static class UniversalPermissionDiagnostics
{
    public static UniversalDiagnosticReport Run(Context? context, AndroidReminderScheduler scheduler)
    {
        var guidance = ManufacturerCompatibilityLayer.Detect(context);
        bool notifsEnabled = scheduler.AreNotificationsEnabled();
        var (channelAvailable, channelDetail) = InspectChannels(context, scheduler);
        bool exactEnabled = scheduler.CanScheduleExactAlarms();
        string exactDetail = OperatingSystem.IsAndroidVersionAtLeast(31)
            ? (exactEnabled ? "SCHEDULE_EXACT_ALARM granted (SetExactAndAllowWhileIdle active)" : "SCHEDULE_EXACT_ALARM denied (exact reminders paused until Alarms & reminders granted)")
            : $"Automatic SetExactAndAllowWhileIdle & SetExact supported (API {guidance.ApiLevel} < 31)";

        bool fullScreenEnabled = scheduler.CanUseFullScreenIntent();
        string fullScreenDetail = OperatingSystem.IsAndroidVersionAtLeast(34)
            ? (fullScreenEnabled ? "USE_FULL_SCREEN_INTENT granted (full-screen reminder overlay active)" : "USE_FULL_SCREEN_INTENT denied on Android 14+ (falling back to heads-up notification)")
            : $"Supported & auto-permitted (API {guidance.ApiLevel} < 34)";

        bool batteryUnrestricted = scheduler.IsIgnoringBatteryOptimizations();
        bool powerSaveMode = IsPowerSaveModeActive(context);
        bool bgRestricted = IsBackgroundRestrictedCompat(context);
        var (bucketLabel, standbyRestricted) = InspectAppStandbyBucketCompat(context);
        var (receiversOk, receiversDetail) = InspectRegisteredComponents(context);
        var (canScheduleAndRestore, storageDetail) = InspectSchedulingReadiness(context);

        var warnings = new List<string>();
        if (!notifsEnabled)
            warnings.Add("Notifications permission is disabled; background alerts will not be visible.");
        if (!channelAvailable)
            warnings.Add($"Notification channel disabled or muted ({channelDetail}).");
        if (!exactEnabled)
            warnings.Add("Exact alarm permission ('Alarms & reminders') is disabled on Android 12+; reminders may drift in Doze.");
        if (!fullScreenEnabled)
            warnings.Add("Full-screen reminder permission is disabled on Android 14+; alerts will use heads-up notification instead of waking full-screen UI.");
        if (bgRestricted)
            warnings.Add("App Background Activity is set to RESTRICTED in Android Settings (API 28+); Android may block background alarms.");
        if (standbyRestricted)
            warnings.Add($"System Standby Bucket is '{bucketLabel}'; background execution may be deferred.");
        if (powerSaveMode)
            warnings.Add("Device Power Saver is currently ON; background wakeups may be rate-limited.");
        if (!receiversOk)
            warnings.Add($"Android manifest component issue: {receiversDetail}");
        if (!canScheduleAndRestore)
            warnings.Add($"Scheduling readiness issue: {storageDetail}");
        if (guidance.IsRestrictiveOem && !batteryUnrestricted)
            warnings.Add($"{guidance.Manufacturer} battery management may restrict background alarms unless set to Unrestricted.");

        if (guidance.HasAutoStartFeature)
            warnings.Add($"Manual check required on {guidance.Manufacturer}: verify Autostart, Background Power, and Recent Apps Lock remain enabled (reinstalling or updating resets them).");

        string overall;
        if (!notifsEnabled || !channelAvailable || bgRestricted || !receiversOk || !canScheduleAndRestore)
            overall = "Action Needed";
        else if (!exactEnabled || !fullScreenEnabled || standbyRestricted || (guidance.IsRestrictiveOem && !batteryUnrestricted))
            overall = "Limited / Degraded";
        else if (guidance.HasAutoStartFeature)
            overall = "Verify OEM Locks";
        else
            overall = "Ready";

        return new UniversalDiagnosticReport
        {
            Manufacturer = guidance.Manufacturer,
            Brand = guidance.Brand,
            Model = guidance.Model,
            AndroidVersion = Build.VERSION.Release ?? $"{guidance.ApiLevel}",
            ApiLevel = guidance.ApiLevel,
            NotificationsEnabled = notifsEnabled,
            NotificationChannelAvailable = channelAvailable,
            NotificationChannelDetail = channelDetail,
            ExactAlarmsEnabled = exactEnabled,
            ExactAlarmPolicyDetail = exactDetail,
            FullScreenIntentEnabled = fullScreenEnabled,
            FullScreenIntentDetail = fullScreenDetail,
            BatteryUnrestricted = batteryUnrestricted,
            PowerSaveModeActive = powerSaveMode,
            IsBackgroundRestricted = bgRestricted,
            StandbyBucketLabel = bucketLabel,
            IsStandbyRestrictedState = standbyRestricted,
            ReceiversRegistered = receiversOk,
            ReceiversDetail = receiversDetail,
            CanScheduleAndRestoreAlarms = canScheduleAndRestore,
            StorageAndAlarmDetail = storageDetail,
            OverallStatus = overall,
            ActionableWarnings = warnings,
            RegisteredAlarmsSummary = scheduler.GetRegisteredAlarmsSummary()
        };
    }

    private static (bool Available, string Detail) InspectChannels(Context? context, AndroidReminderScheduler scheduler)
    {
        if (context == null)
            return (false, "Context unavailable");

        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
            return (true, "Pre-Oreo API (<26): system notification controls apply");

        AndroidReminderScheduler.EnsureActiveChannels(context);
        var manager = context.GetSystemService(Context.NotificationService) as NotificationManager;
        if (manager == null)
            return (false, "NotificationManager unavailable");

        var (remChannelId, timerChannelId) = AndroidReminderScheduler.GetActiveChannelIds();
        var ringChannelId = AndroidReminderScheduler.GetRingingChannelId();

#pragma warning disable CA1416
        var remCh = manager.GetNotificationChannel(remChannelId);
        var timerCh = manager.GetNotificationChannel(timerChannelId);
        var ringCh = manager.GetNotificationChannel(ringChannelId);

        bool remOff = remCh != null && remCh.Importance == NotificationImportance.None;
        bool timerOff = timerCh != null && timerCh.Importance == NotificationImportance.None;
        bool ringOff = ringCh != null && ringCh.Importance == NotificationImportance.None;
        bool available = !remOff && !timerOff && !ringOff;

        string impText = remCh != null ? remCh.Importance.ToString() : "Missing";
        string detail = $"Reminder={impText}, Completion={(timerCh?.Importance.ToString() ?? "Missing")}, Ringing={(ringCh?.Importance.ToString() ?? "Missing")}";
#pragma warning restore CA1416
        return (available, detail);
    }

    private static bool IsPowerSaveModeActive(Context? context)
    {
        if (context == null || Build.VERSION.SdkInt < BuildVersionCodes.Lollipop) return false;
        try
        {
            var pm = context.GetSystemService(Context.PowerService) as PowerManager;
            return pm?.IsPowerSaveMode ?? false;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsBackgroundRestrictedCompat(Context? context)
    {
        if (context == null || !OperatingSystem.IsAndroidVersionAtLeast(28))
            return false;

        try
        {
            var am = context.GetSystemService(Context.ActivityService) as ActivityManager;
#pragma warning disable CA1416
            return am?.IsBackgroundRestricted ?? false;
#pragma warning restore CA1416
        }
        catch
        {
            return false;
        }
    }

    private static (string Label, bool IsRestricted) InspectAppStandbyBucketCompat(Context? context)
    {
        if (context == null || !OperatingSystem.IsAndroidVersionAtLeast(28))
            return ("N/A (API < 28)", false);

        try
        {
            var usm = context.GetSystemService(Context.UsageStatsService) as UsageStatsManager;
            if (usm == null) return ("Unavailable", false);

#pragma warning disable CA1416
            int bucket = (int)usm.AppStandbyBucket;
#pragma warning restore CA1416
            return bucket switch
            {
                <= 5 => ("Exempted", false),
                <= 10 => ("Active", false),
                <= 20 => ("WorkingSet", false),
                <= 30 => ("Frequent", false),
                <= 40 => ("Rare", true),
                _ => ("Restricted", true)
            };
        }
        catch
        {
            return ("Unknown", false);
        }
    }

    private static (bool Ok, string Detail) InspectRegisteredComponents(Context? context)
    {
        if (context == null) return (false, "Context unavailable");
        var pm = context.PackageManager;
        if (pm == null) return (false, "PackageManager unavailable");

        try
        {
            bool CheckReceiver(Type t)
            {
                var cn = new ComponentName(context, Java.Lang.Class.FromType(t));
#pragma warning disable CA1422
                var info = pm.GetReceiverInfo(cn, 0);
#pragma warning restore CA1422
                var state = pm.GetComponentEnabledSetting(cn);
                return info != null && info.Enabled && state != ComponentEnabledState.Disabled;
            }

            bool CheckService(Type t)
            {
                var cn = new ComponentName(context, Java.Lang.Class.FromType(t));
#pragma warning disable CA1422
                var info = pm.GetServiceInfo(cn, 0);
#pragma warning restore CA1422
                var state = pm.GetComponentEnabledSetting(cn);
                return info != null && info.Enabled && state != ComponentEnabledState.Disabled;
            }

            bool CheckActivity(Type t)
            {
                var cn = new ComponentName(context, Java.Lang.Class.FromType(t));
#pragma warning disable CA1422
                var info = pm.GetActivityInfo(cn, 0);
#pragma warning restore CA1422
                var state = pm.GetComponentEnabledSetting(cn);
                return info != null && info.Enabled && state != ComponentEnabledState.Disabled;
            }

            bool alarmOk = CheckReceiver(typeof(AlarmReceiver));
            bool bootOk = CheckReceiver(typeof(BootReceiver));
            bool actionOk = CheckReceiver(typeof(NotificationActionReceiver));
            bool serviceOk = CheckService(typeof(ReminderAlarmService));
            bool alertActivityOk = CheckActivity(typeof(ReminderAlertActivity));

            bool allOk = alarmOk && bootOk && actionOk && serviceOk && alertActivityOk;
            string detail = $"Alarm={alarmOk}, Boot={bootOk}, Action={actionOk}, Service={serviceOk}, FullScreenAlert={alertActivityOk}";
            return (allOk, detail);
        }
        catch (Exception ex)
        {
            return (false, $"Probe error: {ex.Message}");
        }
    }

    private static (bool Ok, string Detail) InspectSchedulingReadiness(Context? context)
    {
        if (context == null) return (false, "Context unavailable");
        try
        {
            var alarmManager = context.GetSystemService(Context.AlarmService) as AlarmManager;
            if (alarmManager == null)
                return (false, "AlarmManager service unavailable");

            var path = DaySealTaskStorage.FilePath;
            var dir = Path.GetDirectoryName(path);
            bool storageOk = !string.IsNullOrEmpty(dir) && Directory.Exists(dir);
            return (storageOk, storageOk ? $"AlarmManager + JSON store OK ({Path.GetFileName(path)})" : "Storage path unavailable");
        }
        catch (Exception ex)
        {
            return (false, $"Readiness error: {ex.Message}");
        }
    }
}
#endif
