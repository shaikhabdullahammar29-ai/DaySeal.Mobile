using System.Text.Json;
using DaySeal.Mobile.Models;
using Microsoft.Maui.Storage;

namespace DaySeal.Mobile.Services;

/// <summary>
/// Data container for persisted DaySeal state.
/// </summary>
public sealed class DaySealDatabase
{
    private List<DaySealTask> _tasks = new();
    public List<DaySealTask> Tasks { get => _tasks ??= new(); set => _tasks = value ?? new(); }

    private List<string> _sealedDays = new();
    public List<string> SealedDays { get => _sealedDays ??= new(); set => _sealedDays = value ?? new(); }

    public int? ActiveTimerTaskId { get; set; }

    public ReminderSoundMode SoundMode { get; set; } = ReminderSoundMode.AlarmTone;
    public bool VibrationEnabled { get; set; } = true;
}

public enum ReminderTransitionOutcome
{
    Applied,
    AlreadyInState,
    ConflictSkipped,
    ConflictAccepted,
    ConflictCompleted,
    NotFound,
    StorageFailed
}

public sealed record ReminderTransitionResult(
    ReminderTransitionOutcome Outcome,
    DaySealTask? Task,
    string ErrorMessage = "");

/// <summary>
/// Shared atomic file store used by the UI, controllers, background alarm receivers, and boot restoration.
/// </summary>
public static class DaySealTaskStorage
{
    private static readonly object Gate = new();

    /// <summary>
    /// Executes an atomic storage + alarm transition under the shared storage monitor.
    /// Avoid awaiting inside the callback.
    /// </summary>
    public static void RunSynchronized(Action action)
    {
        lock (Gate)
        {
            action();
        }
    }

    /// <summary>
    /// Executes an atomic storage + alarm transition under the shared storage monitor and returns a value.
    /// Avoid awaiting inside the callback.
    /// </summary>
    public static TResult RunSynchronized<TResult>(Func<TResult> func)
    {
        lock (Gate)
        {
            return func();
        }
    }

    public static string FilePath
    {
        get
        {
            try
            {
#if ANDROID
                var root = global::Android.App.Application.Context?.FilesDir?.AbsolutePath
                           ?? FileSystem.AppDataDirectory;
#else
                var root = FileSystem.AppDataDirectory;
#endif
                if (string.IsNullOrWhiteSpace(root))
                {
                    root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                }
                Directory.CreateDirectory(root);
                return Path.Combine(root, "dayseal_tasks.json");
            }
            catch
            {
                var fallback = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                Directory.CreateDirectory(fallback);
                return Path.Combine(fallback, "dayseal_tasks.json");
            }
        }
    }

    public static List<DaySealTask> Load()
    {
        lock (Gate)
        {
            return LoadDatabaseInternal().Tasks;
        }
    }

    public static void Save(List<DaySealTask> tasks)
    {
        lock (Gate)
        {
            var db = LoadDatabaseInternal();
            db.Tasks = tasks.OrderBy(t => t.StartAt).ToList();
            SaveDatabaseInternal(db);
        }
    }

    public static DaySealTask? Find(int id)
    {
        lock (Gate)
        {
            return LoadDatabaseInternal().Tasks.FirstOrDefault(t => t.Id == id);
        }
    }

    public static bool Update(DaySealTask updated)
    {
        lock (Gate)
        {
            var db = LoadDatabaseInternal();
            var index = db.Tasks.FindIndex(t => t.Id == updated.Id);
            if (index < 0) return false;
            updated.UpdatedAt = DateTimeOffset.Now;
            db.Tasks[index] = updated;
            return SaveDatabaseInternal(db);
        }
    }

    public static ReminderTransitionResult TryAcceptTaskAtomically(int taskId, DateTimeOffset? timestamp = null)
    {
        lock (Gate)
        {
            var db = LoadDatabaseInternal();
            var task = db.Tasks.FirstOrDefault(t => t.Id == taskId);
            if (task == null)
                return new ReminderTransitionResult(ReminderTransitionOutcome.NotFound, null, "Task no longer exists.");

            if (task.Dismissed)
                return new ReminderTransitionResult(ReminderTransitionOutcome.ConflictSkipped, task, "This task has already been skipped.");

            if (task.Done)
                return new ReminderTransitionResult(ReminderTransitionOutcome.ConflictCompleted, task, "This task is already completed.");

            if (task.Accepted || task.IsTimerRunning)
                return new ReminderTransitionResult(ReminderTransitionOutcome.AlreadyInState, task);

            var now = timestamp ?? DateTimeOffset.Now;
            var durationMins = task.TotalDurationMinutes > 0 ? task.TotalDurationMinutes : 30;

            task.Accepted = true;
            task.Dismissed = false;
            task.IsMissed = false;
            task.NextReminderAt = null;
            task.AcceptedAt = now;
            task.TimerStartedAt = now;
            task.TotalDurationMinutes = durationMins;
            task.IsTimerRunning = true;
            task.IsTimerCompleted = false;
            task.CompletionNotificationSent = false;
            task.TimerTargetEndTime = now.AddMinutes(durationMins);
            task.PausedRemainingSeconds = durationMins * 60;
            task.UpdatedAt = now;

            db.ActiveTimerTaskId = task.Id;
            if (!SaveDatabaseInternal(db))
                return new ReminderTransitionResult(ReminderTransitionOutcome.StorageFailed, task, "Failed to persist accepted task state.");

            return new ReminderTransitionResult(ReminderTransitionOutcome.Applied, task);
        }
    }

    public static ReminderTransitionResult TrySkipTaskAtomically(int taskId, DateTimeOffset? timestamp = null, bool allowSkipIfActive = false)
    {
        lock (Gate)
        {
            var db = LoadDatabaseInternal();
            var task = db.Tasks.FirstOrDefault(t => t.Id == taskId);
            if (task == null)
                return new ReminderTransitionResult(ReminderTransitionOutcome.NotFound, null, "Task no longer exists.");

            if (!allowSkipIfActive && (task.Accepted || task.IsTimerRunning))
                return new ReminderTransitionResult(ReminderTransitionOutcome.ConflictAccepted, task, "This task was already accepted and is in progress.");

            if (task.Done)
                return new ReminderTransitionResult(ReminderTransitionOutcome.ConflictCompleted, task, "This task is already completed.");

            if (task.Dismissed)
                return new ReminderTransitionResult(ReminderTransitionOutcome.AlreadyInState, task);

            var now = timestamp ?? DateTimeOffset.Now;
            task.Dismissed = true;
            task.Accepted = false;
            task.IsTimerRunning = false;
            task.NextReminderAt = null;
            task.SkippedAt = now;
            task.UpdatedAt = now;

            if (db.ActiveTimerTaskId == task.Id)
                db.ActiveTimerTaskId = null;

            if (!SaveDatabaseInternal(db))
                return new ReminderTransitionResult(ReminderTransitionOutcome.StorageFailed, task, "Failed to persist skipped task state.");

            return new ReminderTransitionResult(ReminderTransitionOutcome.Applied, task);
        }
    }

    public static bool Delete(int id)
    {
        lock (Gate)
        {
            var db = LoadDatabaseInternal();
            var removed = db.Tasks.RemoveAll(t => t.Id == id) > 0;
            if (db.ActiveTimerTaskId == id)
                db.ActiveTimerTaskId = null;

            if (removed)
                SaveDatabaseInternal(db);
            return removed;
        }
    }

    public static bool IsDaySealed(string dayKey)
    {
        lock (Gate)
        {
            return LoadDatabaseInternal().SealedDays.Contains(dayKey, StringComparer.OrdinalIgnoreCase);
        }
    }

    public static HashSet<string> GetSealedDays()
    {
        lock (Gate)
        {
            return new HashSet<string>(LoadDatabaseInternal().SealedDays, StringComparer.OrdinalIgnoreCase);
        }
    }

    public static void SetDaySealed(string dayKey, bool sealedStatus)
    {
        lock (Gate)
        {
            var db = LoadDatabaseInternal();
            if (sealedStatus)
            {
                if (!db.SealedDays.Contains(dayKey, StringComparer.OrdinalIgnoreCase))
                    db.SealedDays.Add(dayKey);
            }
            else
            {
                db.SealedDays.RemoveAll(k => string.Equals(k, dayKey, StringComparison.OrdinalIgnoreCase));
            }
            SaveDatabaseInternal(db);
        }
    }

    public static int? GetActiveTimerTaskId()
    {
        lock (Gate)
        {
            return LoadDatabaseInternal().ActiveTimerTaskId;
        }
    }

    public static void SetActiveTimerTaskId(int? taskId)
    {
        lock (Gate)
        {
            var db = LoadDatabaseInternal();
            db.ActiveTimerTaskId = taskId;
            SaveDatabaseInternal(db);
        }
    }

    public static (ReminderSoundMode SoundMode, bool VibrationEnabled) GetNotificationAudioPreferences()
    {
        lock (Gate)
        {
            var db = LoadDatabaseInternal();
            return (db.SoundMode, db.VibrationEnabled);
        }
    }

    public static void SetNotificationAudioPreferences(ReminderSoundMode soundMode, bool vibrationEnabled)
    {
        lock (Gate)
        {
            var db = LoadDatabaseInternal();
            db.SoundMode = soundMode;
            db.VibrationEnabled = vibrationEnabled;
            SaveDatabaseInternal(db);
        }
    }

    private static DaySealDatabase LoadDatabaseInternal()
    {
        try
        {
            var path = FilePath;
            if (!File.Exists(path)) return new DaySealDatabase();
            var content = File.ReadAllText(path).Trim();
            if (string.IsNullOrEmpty(content)) return new DaySealDatabase();

            DaySealDatabase db;
            if (content.StartsWith("["))
            {
                var tasks = JsonSerializer.Deserialize(content, DaySealJsonContext.Default.ListDaySealTask) ?? new();
                db = new DaySealDatabase { Tasks = tasks };
            }
            else
            {
                db = JsonSerializer.Deserialize(content, DaySealJsonContext.Default.DaySealDatabase) ?? new();
            }

            foreach (var task in db.Tasks)
            {
                if (task.CreatedAt == default)
                    task.CreatedAt = task.StartAt != default ? task.StartAt : DateTimeOffset.Now;
                if (task.UpdatedAt == default)
                    task.UpdatedAt = task.CreatedAt;
                if (task.TotalDurationMinutes <= 0)
                    task.TotalDurationMinutes = 30;
                if (string.IsNullOrWhiteSpace(task.ScheduledLocalDate) || string.IsNullOrWhiteSpace(task.ScheduledLocalTime))
                    task.CaptureLocalScheduleFromStartAt();
            }

            return db;
        }
        catch (Exception ex)
        {
#if ANDROID
            global::Android.Util.Log.Warn("DAYSEAL_STARTUP", $"Local storage read notice: {ex.Message}");
#endif
            System.Diagnostics.Debug.WriteLine($"[DaySeal] Storage read warning: {ex.Message}");
            return new DaySealDatabase();
        }
    }

    private static bool SaveDatabaseInternal(DaySealDatabase db)
    {
        try
        {
            var path = FilePath;
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(db, DaySealJsonContext.Default.DaySealDatabase));
            File.Move(temp, path, true);
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[DaySeal] Storage write error: {ex.Message}");
            return false;
        }
    }
}
