#if ANDROID
using Android.Content;
using Android.Content.PM;
using Android.OS;
using DaySeal.Mobile.Services;
using AndroidSettings = Android.Provider.Settings;
using AndroidUri = Android.Net.Uri;

namespace DaySeal.Mobile.Platforms.Android.Services;

/// <summary>
/// Separate Android OEM compatibility and device capability detection layer.
/// Preserves Vivo/Funtouch OS support, detects capability availability dynamically via PackageManager,
/// avoids mandating Autostart on stock/Samsung/Pixel/Motorola devices, and falls back safely to official
/// Android Application Details or Battery Optimization settings.
/// </summary>
internal static class ManufacturerCompatibilityLayer
{
    private static readonly (string pkg, string cls)[] VivoAutoStartCandidates =
    {
        ("com.vivo.permissionmanager", "com.vivo.permissionmanager.activity.BgStartUpManagerActivity"),
        ("com.iqoo.secure", "com.iqoo.secure.ui.phoneoptimize.BgStartUpManager"),
        ("com.vivo.permissionmanager", "com.vivo.permissionmanager.activity.PurviewTabActivity"),
        ("com.iqoo.secure", "com.iqoo.secure.MainActivity")
    };

    private static readonly (string pkg, string cls)[] VivoPowerCandidates =
    {
        ("com.iqoo.secure", "com.iqoo.secure.ui.phoneoptimize.AddWhiteListActivity"),
        ("com.vivo.abe", "com.vivo.applicationbehaviorengine.ui.ExcessivePowerManagerActivity"),
        ("com.iqoo.secure", "com.iqoo.secure.ui.phoneoptimize.PowerManagerActivity")
    };

    private static readonly (string pkg, string cls)[] XiaomiAutoStartCandidates =
    {
        ("com.miui.securitycenter", "com.miui.permcenter.autostart.AutoStartManagementActivity")
    };

    private static readonly (string pkg, string cls)[] XiaomiPowerCandidates =
    {
        ("com.miui.powerkeeper", "com.miui.powerkeeper.ui.HiddenAppsConfigActivity")
    };

    private static readonly (string pkg, string cls)[] OppoRealmeOnePlusAutoStartCandidates =
    {
        ("com.coloros.safecenter", "com.coloros.safecenter.permission.startup.StartupAppListActivity"),
        ("com.oplus.safecenter", "com.oplus.safecenter.permission.startup.StartupAppListActivity"),
        ("com.coloros.safecenter", "com.coloros.safecenter.startupapp.StartupAppListActivity")
    };

    private static readonly (string pkg, string cls)[] OppoRealmeOnePlusPowerCandidates =
    {
        ("com.oplus.battery", "com.oplus.powermanager.fuelgaue.PowerUsageModelActivity")
    };

    public static DeviceBackgroundGuidance Detect(Context? context)
    {
        var manufacturerRaw = (Build.Manufacturer ?? "").Trim();
        var brandRaw = (Build.Brand ?? "").Trim();
        var modelRaw = (Build.Model ?? "").Trim();
        var release = Build.VERSION.Release ?? $"{(int)Build.VERSION.SdkInt}";
        var api = (int)Build.VERSION.SdkInt;

        var combined = $"{manufacturerRaw} {brandRaw} {modelRaw}".ToLowerInvariant();
        string displayMfg = string.IsNullOrEmpty(manufacturerRaw)
            ? "Android"
            : char.ToUpper(manufacturerRaw[0]) + manufacturerRaw[1..];
        string label = string.IsNullOrEmpty(modelRaw)
            ? $"{displayMfg} · Android {release} (API {api})"
            : $"{displayMfg} {modelRaw} · Android {release} (API {api})";

        OemFamily family = ClassifyFamily(combined);
        bool exactRequired = OperatingSystem.IsAndroidVersionAtLeast(31);

        if (family == OemFamily.VivoIqoo)
        {
            return new DeviceBackgroundGuidance
            {
                Manufacturer = displayMfg,
                Brand = brandRaw,
                Model = modelRaw,
                AndroidVersionLabel = $"Android {release} (API {api})",
                ApiLevel = api,
                OemFamily = OemFamily.VivoIqoo,
                IsVivoOrIqoo = true,
                IsRestrictiveOem = true,
                ExactAlarmPermissionRequiredByOs = exactRequired,
                HasAutoStartFeature = true,
                AutoStartIntentAvailable = HasAnyResolvableComponent(context, VivoAutoStartCandidates),
                VendorPowerIntentAvailable = HasAnyResolvableComponent(context, VivoPowerCandidates),
                Headline = $"Vivo / iQOO Funtouch OS ({label})",
                Explanation = "Vivo / Funtouch OS (including Vivo 1803 / Y81 Funtouch OS 4.0 Android 8.1) can suspend background receivers when swiping unlocked apps from Recent Apps or when Autostart and High Background Power Consumption are off.",
                StepsText =
                    "1. Lock in Recents: Open Recent Apps → pull/swipe down on DaySeal → tap the Lock padlock so clearing Recents does not Force-Stop it.\n" +
                    "2. Autostart: Open iManager → App manager → Autostart manager (or Settings → More settings → Applications → Autostart) → enable DaySeal.\n" +
                    "3. Background Power: Settings → Battery → High background power consumption → Allow DaySeal.\n" +
                    "4. Lock Screen & Full-Screen Alerts: Settings → Status bar and notification → Manage notifications → DaySeal → enable Show on Lock screen & Floating notifications.\n" +
                    "5. Note: Explicit Android Force Stop halts all alarms until reopened; powered-off phones cannot wake via normal APK."
            };
        }

        if (family == OemFamily.Samsung)
        {
            return new DeviceBackgroundGuidance
            {
                Manufacturer = displayMfg,
                Brand = brandRaw,
                Model = modelRaw,
                AndroidVersionLabel = $"Android {release} (API {api})",
                ApiLevel = api,
                OemFamily = OemFamily.Samsung,
                IsVivoOrIqoo = false,
                IsRestrictiveOem = true,
                ExactAlarmPermissionRequiredByOs = exactRequired,
                HasAutoStartFeature = false,
                AutoStartIntentAvailable = false,
                VendorPowerIntentAvailable = false,
                Headline = $"Samsung One UI ({label})",
                Explanation = "Samsung One UI has no Autostart toggle, but Sleeping / Deep Sleeping Apps can pause alarms unless DaySeal is excluded in Battery settings.",
                StepsText =
                    "1. App Battery: Open App Info → Battery → select 'Unrestricted'.\n" +
                    "2. Never Auto Sleep: Settings → Battery & device care → Battery → Background usage limits → Never auto sleeping apps → add DaySeal.\n" +
                    "3. Notifications & Exact Alarms: Ensure Notifications and Alarms & reminders (Android 12+) are allowed.\n" +
                    "4. Force Stop Note: Using 'Force stop' in App Info stops all alarms until DaySeal is opened again."
            };
        }

        if (family == OemFamily.XiaomiRedmiPoco)
        {
            return new DeviceBackgroundGuidance
            {
                Manufacturer = displayMfg,
                Brand = brandRaw,
                Model = modelRaw,
                AndroidVersionLabel = $"Android {release} (API {api})",
                ApiLevel = api,
                OemFamily = OemFamily.XiaomiRedmiPoco,
                IsVivoOrIqoo = false,
                IsRestrictiveOem = true,
                ExactAlarmPermissionRequiredByOs = exactRequired,
                HasAutoStartFeature = true,
                AutoStartIntentAvailable = HasAnyResolvableComponent(context, XiaomiAutoStartCandidates),
                VendorPowerIntentAvailable = HasAnyResolvableComponent(context, XiaomiPowerCandidates),
                Headline = $"Xiaomi / Redmi / POCO MIUI-HyperOS ({label})",
                Explanation = "MIUI & HyperOS block background receivers on reboot and battery idle unless Autostart and 'No restrictions' Battery Saver are configured.",
                StepsText =
                    "1. Autostart: App Info → Autostart → Enable for DaySeal.\n" +
                    "2. Battery Saver: App Info → Battery saver → select 'No restrictions'.\n" +
                    "3. Lock Screen / Floating: App Info → Notifications → allow Lock screen notifications & Floating notifications.\n" +
                    "4. Optional Recents Lock: Open Recents → long-press DaySeal → tap the Lock icon."
            };
        }

        if (family == OemFamily.OppoRealmeOnePlus)
        {
            return new DeviceBackgroundGuidance
            {
                Manufacturer = displayMfg,
                Brand = brandRaw,
                Model = modelRaw,
                AndroidVersionLabel = $"Android {release} (API {api})",
                ApiLevel = api,
                OemFamily = OemFamily.OppoRealmeOnePlus,
                IsVivoOrIqoo = false,
                IsRestrictiveOem = true,
                ExactAlarmPermissionRequiredByOs = exactRequired,
                HasAutoStartFeature = HasAnyResolvableComponent(context, OppoRealmeOnePlusAutoStartCandidates),
                VendorPowerIntentAvailable = HasAnyResolvableComponent(context, OppoRealmeOnePlusPowerCandidates),
                Headline = $"OPPO / Realme / OnePlus ({label})",
                Explanation = "ColorOS, Realme UI, and OxygenOS may optimize background alarms after screen-off unless Background Activity / Auto Launch is allowed in App Battery Usage.",
                StepsText =
                    "1. App Battery Usage: Open App Info → Battery usage → enable 'Allow background activity' (and 'Allow auto launch' if shown on your OS version).\n" +
                    "2. Power Modes: Disable Sleep Standby Optimization / Ultra Battery Saver for predictable 5-minute repeat timing.\n" +
                    "3. Notifications & Exact Alarms: Keep Notifications enabled and Alarms & reminders (Android 12+) granted.\n" +
                    "4. Force Stop Note: Using 'Force stop' in App Info stops all alarms until DaySeal is manually launched again."
            };
        }

        if (family == OemFamily.Motorola)
        {
            return new DeviceBackgroundGuidance
            {
                Manufacturer = displayMfg,
                Brand = brandRaw,
                Model = modelRaw,
                AndroidVersionLabel = $"Android {release} (API {api})",
                ApiLevel = api,
                OemFamily = OemFamily.Motorola,
                IsVivoOrIqoo = false,
                IsRestrictiveOem = false,
                ExactAlarmPermissionRequiredByOs = exactRequired,
                HasAutoStartFeature = false,
                AutoStartIntentAvailable = false,
                VendorPowerIntentAvailable = false,
                Headline = $"Motorola ({label})",
                Explanation = "Motorola uses near-stock Android scheduling without a proprietary Autostart switch. Keep App Battery usage Unrestricted for best timing.",
                StepsText =
                    "1. App Battery: Open App Info → App battery usage → select 'Unrestricted' (recommended if Adaptive Battery delays reminders).\n" +
                    "2. Exact Alarms & Notifications: Keep Notifications on and 'Alarms & reminders' allowed on Android 12+.\n" +
                    "3. Force Stop Note: Swiping from Recents preserves alarms on near-stock Android, whereas 'Force stop' stops all alarms until reopen."
            };
        }

        if (family == OemFamily.GooglePixel)
        {
            return new DeviceBackgroundGuidance
            {
                Manufacturer = displayMfg,
                Brand = brandRaw,
                Model = modelRaw,
                AndroidVersionLabel = $"Android {release} (API {api})",
                ApiLevel = api,
                OemFamily = OemFamily.GooglePixel,
                IsVivoOrIqoo = false,
                IsRestrictiveOem = false,
                ExactAlarmPermissionRequiredByOs = exactRequired,
                HasAutoStartFeature = false,
                AutoStartIntentAvailable = false,
                VendorPowerIntentAvailable = false,
                Headline = $"Google Pixel ({label})",
                Explanation = "Pixel runs stock Android with strict Android 12+ Exact Alarm permission, Adaptive Battery, and Doze rate limits. No Autostart setting exists.",
                StepsText =
                    "1. Exact Alarms & Notifications: Allow Notifications (Android 13+) and Alarms & reminders (Android 12+).\n" +
                    "2. App Battery Usage: Open App Info → App battery usage → Allow background usage → select 'Unrestricted' if Adaptive Battery delays 5-minute repeats.\n" +
                    "3. Doze / Force Stop: Swiping from Recents preserves alarms; pressing 'Force stop' halts all alarms until reopen."
            };
        }

        return new DeviceBackgroundGuidance
        {
            Manufacturer = displayMfg,
            Brand = brandRaw,
            Model = modelRaw,
            AndroidVersionLabel = $"Android {release} (API {api})",
            ApiLevel = api,
            OemFamily = OemFamily.OtherAndroid,
            IsVivoOrIqoo = false,
            IsRestrictiveOem = false,
            ExactAlarmPermissionRequiredByOs = exactRequired,
            HasAutoStartFeature = false,
            AutoStartIntentAvailable = false,
            VendorPowerIntentAvailable = false,
            Headline = $"Android Device ({label})",
            Explanation = "DaySeal uses standard Android AlarmManager, NotificationManager, and official Android Settings.",
            StepsText =
                "1. Grant Notifications (Android 13+) and Alarms & reminders (Android 12+).\n" +
                "2. In App Info → Battery, choose Unrestricted if your device defers background reminders.\n" +
                "3. Force Stop Note: Using Settings → 'Force stop' disables all background alarms on every Android device until DaySeal is reopened."
        };
    }

    public static void OpenAutoStartOrFallback(Context? context)
    {
        if (context == null) return;
        var guidance = Detect(context);

        (string pkg, string cls)[] candidates = guidance.OemFamily switch
        {
            OemFamily.VivoIqoo => VivoAutoStartCandidates,
            OemFamily.XiaomiRedmiPoco => XiaomiAutoStartCandidates,
            OemFamily.OppoRealmeOnePlus => OppoRealmeOnePlusAutoStartCandidates,
            _ => Array.Empty<(string, string)>()
        };

        if (TryStartResolvableComponent(context, candidates, "AutoStart"))
            return;

        OpenAppDetailsSettings(context);
    }

    public static void OpenVendorPowerOrFallback(Context? context)
    {
        if (context == null) return;
        var guidance = Detect(context);

        (string pkg, string cls)[] candidates = guidance.OemFamily switch
        {
            OemFamily.VivoIqoo => VivoPowerCandidates,
            OemFamily.XiaomiRedmiPoco => XiaomiPowerCandidates,
            OemFamily.OppoRealmeOnePlus => OppoRealmeOnePlusPowerCandidates,
            _ => Array.Empty<(string, string)>()
        };

        if (TryStartResolvableComponent(context, candidates, "VendorPower"))
            return;

        // Preserve Dec 10 Vivo behavior: fall back to system Battery Optimization screen first, then App Details
        AndroidReminderScheduler.OpenBatteryOptimizationSettingsStatic(context);
    }

    public static void OpenAppDetailsSettings(Context? context)
    {
        if (context == null) return;
        try
        {
            var intent = new Intent(AndroidSettings.ActionApplicationDetailsSettings);
            intent.SetData(AndroidUri.Parse("package:" + context.PackageName));
            intent.AddFlags(ActivityFlags.NewTask);
            context.StartActivity(intent);
        }
        catch (Exception ex)
        {
            ReminderDiagnosticLog.Warn("Compatibility", $"OpenAppDetailsSettings notice: {ex.Message}");
        }
    }

    private static OemFamily ClassifyFamily(string combinedLower)
    {
        if (combinedLower.Contains("vivo") || combinedLower.Contains("iqoo") || combinedLower.Contains("bbk"))
            return OemFamily.VivoIqoo;
        if (combinedLower.Contains("samsung"))
            return OemFamily.Samsung;
        if (combinedLower.Contains("xiaomi") || combinedLower.Contains("redmi") || combinedLower.Contains("poco"))
            return OemFamily.XiaomiRedmiPoco;
        if (combinedLower.Contains("oppo") || combinedLower.Contains("realme") || combinedLower.Contains("oneplus"))
            return OemFamily.OppoRealmeOnePlus;
        if (combinedLower.Contains("motorola") || combinedLower.Contains("moto "))
            return OemFamily.Motorola;
        if (combinedLower.Contains("google") || combinedLower.Contains("pixel"))
            return OemFamily.GooglePixel;
        return OemFamily.OtherAndroid;
    }

    private static bool HasAnyResolvableComponent(Context? context, (string pkg, string cls)[] candidates)
    {
        if (context == null || candidates.Length == 0) return false;
        var pm = context.PackageManager;
        if (pm == null) return false;

        foreach (var (pkg, cls) in candidates)
        {
            try
            {
                var intent = new Intent();
                intent.SetComponent(new ComponentName(pkg, cls));
#pragma warning disable CA1422
                var resolved = pm.ResolveActivity(intent, 0) ?? pm.ResolveActivity(intent, PackageInfoFlags.MatchDefaultOnly);
#pragma warning restore CA1422
                if (resolved != null) return true;
            }
            catch { }
        }
        return false;
    }

    private static bool TryStartResolvableComponent(Context context, (string pkg, string cls)[] candidates, string tag)
    {
        var pm = context.PackageManager;
        foreach (var (pkg, cls) in candidates)
        {
            try
            {
                var intent = new Intent();
                intent.SetComponent(new ComponentName(pkg, cls));
#pragma warning disable CA1422
                var resolved = pm?.ResolveActivity(intent, 0) ?? pm?.ResolveActivity(intent, PackageInfoFlags.MatchDefaultOnly);
#pragma warning restore CA1422
                if (resolved == null) continue;

                intent.AddFlags(ActivityFlags.NewTask);
                context.StartActivity(intent);
                ReminderDiagnosticLog.Info("Compatibility", $"Opened {tag} settings component {pkg}/{cls}.");
                return true;
            }
            catch { }
        }

        // Preserve Dec 10 direct-component launch fallback in case PackageManager omits internal OEM activities
        foreach (var (pkg, cls) in candidates)
        {
            try
            {
                var intent = new Intent();
                intent.SetComponent(new ComponentName(pkg, cls));
                intent.AddFlags(ActivityFlags.NewTask);
                context.StartActivity(intent);
                ReminderDiagnosticLog.Info("Compatibility", $"Opened {tag} settings component (direct) {pkg}/{cls}.");
                return true;
            }
            catch { }
        }
        return false;
    }
}
#endif
