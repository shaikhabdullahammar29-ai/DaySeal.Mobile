using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;

namespace DaySeal.Mobile.Controllers;

public sealed class DashboardSnapshot
{
    public string Greeting { get; init; } = "";
    public string DateHeader { get; init; } = "";
    public string DayNumberBadge { get; init; } = "";
    public string MonthBadge { get; init; } = "";
    public int TotalTasks { get; init; }
    public int CompletedTasks { get; init; }
    public int PendingTasks { get; init; }
    public int CompletionPercent { get; init; }
    public double ProgressFraction { get; init; }
    public bool IsTodaySealed { get; init; }
    public int CurrentStreak { get; init; }
    public DaySealTask? ActiveTask { get; init; }
    public DaySealTask? NextUpcomingTask { get; init; }
    public List<DaySealTask> TodayTasks { get; init; } = new();
}

public sealed class DashboardController
{
    private readonly TaskController _taskController;
    private readonly DaySealTaskStore _store;

    public DashboardController(TaskController taskController, DaySealTaskStore store)
    {
        _taskController = taskController;
        _store = store;
    }

    public async Task<DashboardSnapshot> GetSnapshotAsync()
    {
        var all = await _taskController.ReconcileAndGetAllAsync();
        var today = DateTime.Today;
        var todayKey = TaskController.DayKey(today);

        var todayTasks = all
            .Where(t => t.DayKey == todayKey)
            .OrderBy(t => t.StartAt)
            .ToList();

        var completed = todayTasks.Count(t => t.Done);
        var total = todayTasks.Count;
        var pending = todayTasks.Count(t =>
            t.WorkflowStatus == TaskWorkflowStatus.Scheduled ||
            t.WorkflowStatus == TaskWorkflowStatus.Pending ||
            t.WorkflowStatus == TaskWorkflowStatus.Accepted ||
            t.WorkflowStatus == TaskWorkflowStatus.InProgress);

        var percent = total == 0 ? 0 : (int)Math.Round((double)completed / total * 100);
        var fraction = total == 0 ? 0.0 : (double)completed / total;

        var storedActiveId = await _store.GetActiveTimerTaskIdAsync();
        DaySealTask? activeTask = storedActiveId.HasValue
            ? all.FirstOrDefault(t => t.Id == storedActiveId.Value && !t.Done && (t.IsTimerRunning || t.Accepted))
            : null;

        activeTask ??= todayTasks.FirstOrDefault(t => t.IsTimerRunning)
                      ?? todayTasks.FirstOrDefault(t => t.Accepted && !t.Done);

        var nextUpcoming = todayTasks
            .Where(t => !t.Done && !t.Dismissed && !t.IsMissed && !t.IsTimerRunning && t.Id != activeTask?.Id)
            .OrderBy(t => t.WorkflowStatus == TaskWorkflowStatus.Pending ? 0 : 1)
            .ThenBy(t => t.StartAt)
            .FirstOrDefault();

        var sealedDays = DaySealTaskStorage.GetSealedDays();
        var isTodaySealed = sealedDays.Contains(todayKey);
        var streak = 0;
        var checkDate = today;
        if (!isTodaySealed && sealedDays.Contains(TaskController.DayKey(today.AddDays(-1))))
        {
            // Count consecutive prior sealed days if today isn't sealed yet
            checkDate = today.AddDays(-1);
        }
        while (sealedDays.Contains(TaskController.DayKey(checkDate)))
        {
            streak++;
            checkDate = checkDate.AddDays(-1);
        }

        var hour = DateTime.Now.Hour;
        var greeting = hour < 12 ? "Good morning" : hour < 17 ? "Good afternoon" : "Good evening";

        return new DashboardSnapshot
        {
            Greeting = greeting,
            DateHeader = today.ToString("dddd, dd MMMM"),
            DayNumberBadge = today.ToString("dd"),
            MonthBadge = today.ToString("MMM").ToUpperInvariant(),
            TotalTasks = total,
            CompletedTasks = completed,
            PendingTasks = pending,
            CompletionPercent = percent,
            ProgressFraction = fraction,
            IsTodaySealed = isTodaySealed,
            CurrentStreak = streak,
            ActiveTask = activeTask,
            NextUpcomingTask = nextUpcoming,
            TodayTasks = todayTasks
        };
    }
}
