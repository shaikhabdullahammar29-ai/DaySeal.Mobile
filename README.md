# DaySeal (`com.dayseal.app`)

A native **.NET MAUI** Android daily routine, reminder-automation, and wall-clock focus execution application built with **C#**, **XAML**, and native Android background scheduling APIs (`net10.0-android`).

---

## Purpose of DaySeal

Most to-do apps show a passive notification that is easily swiped away and forgotten. **DaySeal** enforces execution discipline through a strict **Reminder → Accept → Focus Countdown** workflow:

1. You schedule a task for a specific local time and assign a dedicated focus duration.
2. When the reminder arrives, DaySeal alerts reliably from the background (with full-screen lock-screen presentation where permitted by Android).
3. **The task duration countdown does NOT begin until you tap `ACCEPT`** — waiting to start never eats into your configured focus time.
4. If ignored, reminders repeat every **5 minutes** within your configured retry deadline until you **Accept**, **Snooze**, **Skip**, or the reminder window expires (`MISSED`).

---

## Key Implemented Features

### 1. Daily Focus Command Center & Progress Ring (`HomeView`)
- Personalized greeting, live clock display, current date header, and daily completion progress ring rendered via `FocusRingDrawable`.
- Focused daily cap of **up to 5 tasks per day** (`TaskController` / `DaySealTaskStore`) with `Total`, `Completed`, and `Pending` counters.
- **Day Seal Streak** tracking, active task live-countdown banner, upcoming task quick-accept card, permission health warning banner, and a 1-minute Quick Test task button.

### 2. Interactive Monthly Calendar & Day Sealing (`CalendarView`)
- Monthly calendar grid with previous/next month navigation, today/selected highlights, and per-day task progress indicators.
- **Day Sealing (`Seal Day` / `Unseal`)**: Lock finished days (`🔒 Day Sealed`) to prevent accidental additions or edits (`IsDaySealedAsync`).

### 3. Task Scheduling & Retry Windows (`TaskEditorPage`)
- Create, edit, and delete tasks with title (up to 100 characters), optional notes, date/time pickers, and quick time offsets (`+1m`, `+5m`, `+15m`, `+1h`).
- Duration presets (`1m`, `5m`, `15m`, `25m`, `30m`, `45m`, `60m`, `90m`, `120m`) plus custom duration (`1–480` minutes).
- Priority selection (`High`, `Medium`, `Low`), 5-minute repeat toggle, configurable retry policies (`SmartWindow` ≥ 30m, `StrictDuration`, `ExtendedTwoHour` 120m, `SingleAlert`), and recurrence patterns (`One-time`, `Daily`, `Weekdays`, `Weekly` generating up to 7 upcoming occurrences).
- Duplicate same-minute title validation and monotonic `ScheduleVersion` tracking to drop stale alarms when schedules change.

### 4. Full-Screen Reminder Alert with Animated Accept & Skip (`ReminderAlertActivity` / `ReminderAlertPage`)
- **Dedicated lock-screen presentation (`ReminderAlertActivity`)**: Launched via `NotificationCompat.SetFullScreenIntent` when supported and permitted, using `SetShowWhenLocked(true)` and `SetTurnScreenOn(true)` on Android 8.1+ (API 27+) and legacy window flags on API 24–26.
- **In-app foreground modal (`ReminderAlertPage`)**: Uses `.NET MAUI` XAML `VisualStateManager` and `ReminderButtonAnimator` when the app is actively foregrounded (`MainActivity.IsForegroundResumed`).
- **Interactive `ACCEPT` Transition**:
  - Smooth press-down scale → **Green (`#16A34A`)** with white text & glow halo held for ~**700 ms** → smooth morph to **Black (`#000000`)** with animated Checkmark icon (`AnimatedSymbolView` / `AnimatedActionSymbolDrawable`) and **`ACCEPTED`** label.
  - Atomically commits `Accepted = true`, sets `AcceptedAt`/`TimerStartedAt` and `TimerTargetEndTime`, silences ringtone, cancels repeat reminders, schedules completion alarm, and transitions directly into a live wall-clock countdown.
- **Interactive `SKIP` Transition**:
  - Smooth press-down scale → **Yellow (`#FACC15`)** with dark text (`#111111`) held for ~**700 ms** → smooth morph to **Red (`#DC2626`)** with white text (`#FFFFFF`), animated Cross icon, and **`SKIPPED`** label.
  - Atomically commits `Dismissed = true` and `SkippedAt`, stops any active ringtone, cancels all alarms for that task, prevents countdown start, and prevents future repeats.
- **Atomic Conflict Guard (`DaySealTaskStorage.TryAcceptTaskAtomically` / `TrySkipTaskAtomically`)**: Prevents double-taps, simultaneous Accept/Skip execution, starting countdowns on skipped tasks, or skipping already-accepted tasks from reminders.

### 5. Real-Time Focus Timer & Task Lifecycle (`FocusModePage`, `TaskDetailsPage`)
- Wall-clock timestamp calculation (`remaining = TimerTargetEndTime - DateTimeOffset.UtcNow`) ensures accuracy across backgrounding, screen lock, or process termination.
- Supports Start, Pause, Resume, Reset, and Complete actions, plus automatic reconciliation on app resume and duplicate-safe completion notifications (`CompletionNotificationSent`).
- Supported task workflow states: `SCHEDULED`, `PENDING`, `ACCEPTED`, `IN PROGRESS`, `COMPLETED`, `SKIPPED`, `MISSED`.

### 6. Insights & History (`InsightsView`)
- Real metrics derived strictly from local stored tasks: Today %, Weekly %, Monthly focus duration & completion counts, Seal Streak, and all-time `Completed`, `Pending`, and `Skipped / Missed` totals.
- 7-day bar chart (`WeeklyChartDrawable`) and filterable task history (`All`, `Completed`, `Pending`, `Skipped`).

### 7. Settings, Diagnostics & OEM Compatibility (`SettingsView`)
- Sound profile (`AlarmTone`, `NotificationTone`, `Silent`), vibration toggle, 3 accent themes (`ElectricBlue`, `IndigoViolet`, `EmeraldCyan`), Reduced Motion mode, interactive onboarding replay, and a live 10-second alarm test.
- **Universal Permission Diagnostics (`UniversalPermissionDiagnostics`)**: Inspects Notifications permission (`POST_NOTIFICATIONS`), channel importance, Exact Alarms (`SCHEDULE_EXACT_ALARM`), Full-Screen Intents (`USE_FULL_SCREEN_INTENT`), battery optimization, Android 9+ background restriction & standby bucket, manifest receiver/activity registration, storage readiness, and pending `PendingIntent` tokens.
- **OEM Guidance (`ManufacturerCompatibilityLayer`)**: Tailored Android settings shortcuts and manual checklists for Vivo / iQOO (including Vivo 1803 / Funtouch OS 4.0 / Android 8.1), Xiaomi / Redmi / POCO, OPPO / Realme / OnePlus, Samsung One UI, Motorola, and Google Pixel, plus persisted `DAYSEAL_ALARM` A–F trace inspection.

---

## Technical Stack

- **Framework:** `.NET 10` / `.NET MAUI` (`net10.0-android`)
- **UI & Graphics:** `.NET MAUI` XAML (`VisualStateManager`, `GraphicsView` custom `IDrawable`), Native Android `AppCompatActivity` & `ValueAnimator` / `PathMeasure` for lock-screen alerts
- **Language:** C# (Nullable enabled, Implicit Usings enabled)
- **NuGet Dependencies:** `Microsoft.Maui.Controls` (`10.0.20`)
- **Persistence:** Atomic local JSON storage (`dayseal_tasks.json`) using source-generated `System.Text.Json` (`DaySealJsonContext` for Release trimming/AOT compatibility) + `Microsoft.Maui.Storage.Preferences` for UI preferences

---

## Project Architecture

`DaySeal.Mobile` is a standalone, self-contained `.NET MAUI` Android application structured along an MVC/service separation:

```text
DaySeal.Mobile/
├── App.xaml(.cs)                 # Root application resources & NavigationPage host
├── MainPage.xaml(.cs)            # Tab shell (Home, Calendar, Insights, Settings), lifecycle & permission flow
├── MauiProgram.cs                # Dependency injection setup
├── Models/
│   ├── DaySealTask.cs            # Core task entity, wall-clock remaining-time & retry-window math
│   ├── AppSettingsModel.cs       # Sound, vibration, theme, motion & onboarding state
│   ├── CalendarDayCellModel.cs   # Monthly grid cell state
│   └── InsightsSummary.cs        # Aggregated completion & focus metrics
├── Controllers/
│   ├── AppStateCoordinator.cs    # Cross-view refresh/navigation event hub
│   ├── TaskController.cs         # Task validation, CRUD, recurrence, accept/skip/pause/complete lifecycle
│   ├── DashboardController.cs    # Daily snapshot & seal streak logic
│   ├── CalendarController.cs     # Monthly grid & Day Seal management
│   ├── InsightsController.cs     # Real-data analytics & history filtering
│   └── SettingsController.cs     # Audio/theme persistence & diagnostic access
├── Services/
│   ├── DaySealTaskStorage.cs     # Thread-safe lock-guarded atomic file store + atomic Accept/Skip transitions
│   ├── DaySealTaskStore.cs       # Async repository facade
│   ├── DaySealJsonContext.cs     # System.Text.Json source generation context
│   ├── AppSettingsService.cs     # Preferences-backed settings service
│   ├── IReminderScheduler.cs     # Cross-platform alarm & permission contract (+ diagnostic models)
│   └── ReminderDiagnosticLog.cs  # Persistent & Logcat trace logger (DAYSEAL_ALARM)
├── Helpers/
│   ├── ReminderButtonAnimator.cs # Shared MAUI VisualStateManager & Green->Black / Yellow->Red animations
│   ├── AlarmStatusUiHelper.cs    # Honest exact-alarm / permission Settings prompts
│   ├── AnimationHelper.cs        # Shared view entrance, tab switch & Reduced Motion helpers
│   └── ThemePalette.cs           # Dark palette & accent theme definitions
├── Views/                        # Pages, tab ContentViews & custom GraphicsView drawables
├── Resources/                    # App icon (appicon.svg) & splash vector (splash.svg)
└── Platforms/Android/            # Native AlarmManager, Receivers, FGS audio, FullScreen Activity & OEM layer
```

---

## Android Notification and Alarm Functionality

### Manifest Permissions (`Platforms/Android/AndroidManifest.xml`)
- `POST_NOTIFICATIONS` (runtime permission flow on Android 13+ / API 33+)
- `USE_FULL_SCREEN_INTENT` (checked at runtime via `NotificationManager.CanUseFullScreenIntent()` on Android 14+ / API 34+, directing to `ACTION_MANAGE_APP_USE_FULL_SCREEN_INTENT`)
- `SCHEDULE_EXACT_ALARM` (checked via `AlarmManager.CanScheduleExactAlarms()` on Android 12+ / API 31+)
- `RECEIVE_BOOT_COMPLETED`, `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_MEDIA_PLAYBACK`, `VIBRATE`, `WAKE_LOCK`
- `<queries>` declarations for Vivo (`com.iqoo.secure`, `com.vivo.permissionmanager`, `com.vivo.abe`), MIUI, ColorOS, and OPlus background/autostart settings resolution

### Native Scheduling & Background Execution Pipeline
1. **Scheduling (`AndroidReminderScheduler`)**:
   - Registers exact `AlarmType.RtcWakeup` alarms via `SetExactAndAllowWhileIdle` (API 23+) or `SetExact` (API < 23) using explicit `BroadcastReceiver` intents (`PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable`) and unique request codes per task (`ReminderRequestCode`, `TimerCompleteRequestCode`, `ExpireRequestCode`, `FullScreenAlertRequestCode`).
   - Refuses silent inexact `SetAndAllowWhileIdle` fallback on Android 12+ if exact-alarm access is denied; instead notifies the UI and opens `Alarms & reminders` Settings.
   - Re-checks permissions and reschedules pending alarms upon returning from Android Settings and via `MainPage` install/update timestamp detection (`LastUpdateTime`).
2. **Trigger & Notification Delivery (`AlarmReceiver` & `ReminderAlarmService`)**:
   - `AlarmReceiver` acquires a bounded 15-second `Partial` `WakeLock` with `GoAsync()`, validates persisted task eligibility and `ScheduleVersion`, schedules the next 5-minute repeat if within `ReminderRetryDeadline`, and presents the reminder.
   - In `AlarmTone` mode, `ReminderAlarmService` (`foregroundServiceType="mediaPlayback"`) plays looping alarm audio via `MediaPlayer` with transient alarm focus (45-second task timeout, 15-second test timeout) and signals foreground confirmation within 800 ms; if foreground promotion is unavailable or timed out, `AlarmReceiver` falls back directly to an audible high-priority `NotificationCompat` alert (`dayseal_rem_v6_*` / `dayseal_timer_v6_*` / `dayseal_ringing_v1_*` channels).
   - Attaches `SetFullScreenIntent` cleanly only on non-quiet alarm triggers when permitted, falling back safely to a heads-up notification with `ACCEPT`, `SNOOZE 5m`, and `SKIP` actions.
3. **Action Handling & Reboot Recovery (`NotificationActionReceiver`, `DaySealReminderActions`, `BootReceiver`)**:
   - Notification shade actions (`ACCEPT`, `SNOOZE 5m`, `SKIP`, `COMPLETE`, `STOP_RINGTONE`) execute atomically in the background through `DaySealReminderActions`.
   - `BootReceiver` listens for `BOOT_COMPLETED`, `QUICKBOOT_POWERON`, `TIME_CHANGED`, `TIMEZONE_CHANGED`, `DATE_CHANGED`, `MY_PACKAGE_REPLACED`, and exact-alarm/notification state broadcasts to restore upcoming alarms and running timers.

### Platform Constraints
- Like all standard Android apps, an explicit **Settings → Force Stop** suspends receivers until the user manually reopens DaySeal, and powered-off devices cannot fire alarms.
- On restrictive OEM ROMs (such as **Vivo 1803 / Y81 Funtouch OS 4.0 Android 8.1**), background delivery after clearing Recents depends on enabling **Autostart**, **Allow high background power consumption**, **Show on Lock screen / Floating notifications**, and **Recent Apps Lock** (which OEMs may reset when updating or reinstalling an APK).

---

## Minimum Android Version

- **Minimum Supported OS:** **Android 7.0 Nougat (API Level 24)** (`<SupportedOSPlatformVersion>24.0</SupportedOSPlatformVersion>`)
- **Target Framework:** `.NET 10` Android (`net10.0-android`)

---

## Installation and Build Instructions

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/) with the `.NET MAUI` (`maui-android`) workload installed
- Android SDK & Java SDK (configured via Visual Studio `.NET Multi-platform App UI development` workload or `dotnet workload install maui-android`)

### Build & Publish from Source

Open a terminal inside the `DaySeal.Mobile` project directory:

```powershell
# Restore NuGet dependencies
dotnet restore .\DaySeal.Mobile.csproj

# Build Debug binary
dotnet build .\DaySeal.Mobile.csproj -f net10.0-android -c Debug

# Publish standalone Debug APK
dotnet publish .\DaySeal.Mobile.csproj -f net10.0-android -c Debug -p:AndroidPackageFormat=apk

# Publish standalone Release APK (or AAB for Play Store packaging)
dotnet publish .\DaySeal.Mobile.csproj -f net10.0-android -c Release -p:AndroidPackageFormat=apk
dotnet publish .\DaySeal.Mobile.csproj -f net10.0-android -c Release -p:AndroidPackageFormat=aab
```

Built packages are written under `bin\Debug\net10.0-android\` or `bin\Release\net10.0-android\` (see `publish\com.dayseal.app-Signed.apk`).

---

## Current Development Status

- **Implemented & Building Cleanly:** Complete `.NET MAUI` UI, atomic local task storage, wall-clock focus timer, full-screen reminder alert (`ReminderAlertActivity` and `ReminderAlertPage`), 700 ms Green→Black `ACCEPT` & Yellow→Red `SKIP` animations, `AlarmManager` scheduling, `BootReceiver`, `NotificationActionReceiver`, `ReminderAlarmService`, Android 12/13/14+ permission diagnostics, and OEM compatibility guidance.
- **Verification Status:** Compiles and publishes standalone (`net10.0-android`) with 0 build errors/warnings in recent verification builds, with all 13 host-side integration/conflict/persistence test scenarios verified using a mock scheduler. Real-device regression testing on physical Android hardware (such as Vivo 1803) must be performed on a connected device to verify OEM power-management configuration and end-to-end locked-screen delivery.
