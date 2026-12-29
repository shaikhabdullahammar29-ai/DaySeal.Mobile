namespace DaySeal.Mobile.Services;

/// <summary>
/// Thread-safe diagnostic logger tracking the full DaySeal background alarm lifecycle (Points A-G).
/// Writes to Android Logcat ("DAYSEAL_ALARM") and a persistent local rolling file.
/// </summary>
public static class ReminderDiagnosticLog
{
    private static readonly object Gate = new();
    private const int MaxLines = 200;

    public static string TraceFilePath
    {
        get
        {
            try
            {
#if ANDROID
                var root = global::Android.App.Application.Context?.FilesDir?.AbsolutePath
                           ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#else
                var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#endif
                Directory.CreateDirectory(root);
                return Path.Combine(root, "dayseal_alarm_trace.log");
            }
            catch
            {
                return Path.Combine(Path.GetTempPath(), "dayseal_alarm_trace.log");
            }
        }
    }

    public static void Info(string stage, string message) => Write("INFO", stage, message);
    public static void Warn(string stage, string message) => Write("WARN", stage, message);
    public static void Error(string stage, string message) => Write("ERR", stage, message);

    public static string ReadRecentLogs(int maxLines = 80)
    {
        try
        {
            lock (Gate)
            {
                var path = TraceFilePath;
                if (!File.Exists(path))
                    return "No diagnostic alarm logs recorded yet.";

                var lines = File.ReadAllLines(path);
                if (lines.Length == 0)
                    return "Diagnostic log file is empty.";

                return string.Join(Environment.NewLine, lines.TakeLast(Math.Max(1, maxLines)));
            }
        }
        catch (Exception ex)
        {
            return $"Unable to read diagnostic logs: {ex.Message}";
        }
    }

    public static void Clear()
    {
        try
        {
            lock (Gate)
            {
                var path = TraceFilePath;
                if (File.Exists(path))
                    File.Delete(path);
            }
        }
        catch { }
    }

    private static void Write(string level, string stage, string message)
    {
        var formatted = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level}] [{stage}] {message}";
#if ANDROID
        if (level == "ERR")
            global::Android.Util.Log.Error("DAYSEAL_ALARM", formatted);
        else if (level == "WARN")
            global::Android.Util.Log.Warn("DAYSEAL_ALARM", formatted);
        else
            global::Android.Util.Log.Info("DAYSEAL_ALARM", formatted);
#else
        System.Diagnostics.Debug.WriteLine($"[DAYSEAL_ALARM] {formatted}");
#endif
        try
        {
            lock (Gate)
            {
                var path = TraceFilePath;
                var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
                lines.Add(formatted);
                if (lines.Count > MaxLines)
                    lines = lines.Skip(lines.Count - MaxLines).ToList();
                File.WriteAllLines(path, lines);
            }
        }
        catch { }
    }
}
