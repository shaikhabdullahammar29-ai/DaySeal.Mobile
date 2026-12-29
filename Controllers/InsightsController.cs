using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;

namespace DaySeal.Mobile.Controllers;

public sealed class InsightsController
{
    private readonly TaskController _taskController;

    public InsightsController(TaskController taskController)
    {
        _taskController = taskController;
    }

    public async Task<InsightsSummary> GetSummaryAsync()
    {
        var all = await _taskController.ReconcileAndGetAllAsync();
        var today = DateTime.Today;
        var todayKey = TaskController.DayKey(today);

        // Build rolling last 7 days (today - 6 days .. today)
        var weekStart = today.AddDays(-6);
        var weekKeys = Enumerable.Range(0, 7)
            .Select(i => weekStart.AddDays(i))
            .ToList();

        var last7 = new List<DailyChartPoint>(7);
        foreach (var d in weekKeys)
        {
            var key = TaskController.DayKey(d);
            var dayTasks = all.Where(t => t.DayKey == key).ToList();
            last7.Add(new DailyChartPoint
            {
                DayLabel = d.ToString("ddd")[..2].ToUpperInvariant(),
                DayKey = key,
                Total = dayTasks.Count,
                Completed = dayTasks.Count(t => t.Done),
                IsToday = d == today
            });
        }

        var todayList = all.Where(t => t.DayKey == todayKey).ToList();
        var weekKeySet = weekKeys.Select(TaskController.DayKey).ToHashSet();
        var weekList = all.Where(t => weekKeySet.Contains(t.DayKey)).ToList();

        var monthPrefix = today.ToString("yyyy-MM-");
        var monthList = all.Where(t => t.DayKey.StartsWith(monthPrefix, StringComparison.Ordinal)).ToList();

        var sealedDays = DaySealTaskStorage.GetSealedDays();
        var streak = 0;
        var checkDate = sealedDays.Contains(todayKey) ? today : today.AddDays(-1);
        while (sealedDays.Contains(TaskController.DayKey(checkDate)))
        {
            streak++;
            checkDate = checkDate.AddDays(-1);
        }

        return new InsightsSummary
        {
            TodayTotal = todayList.Count,
            TodayCompleted = todayList.Count(t => t.Done),
            TodayPending = todayList.Count(t => !t.Done && t.WorkflowStatus != TaskWorkflowStatus.Skipped && t.WorkflowStatus != TaskWorkflowStatus.Missed),

            WeeklyTotal = weekList.Count,
            WeeklyCompleted = weekList.Count(t => t.Done),
            WeeklyPending = weekList.Count(t => !t.Done && t.WorkflowStatus != TaskWorkflowStatus.Skipped && t.WorkflowStatus != TaskWorkflowStatus.Missed),
            WeeklySkippedOrMissed = weekList.Count(t => t.WorkflowStatus == TaskWorkflowStatus.Skipped || t.WorkflowStatus == TaskWorkflowStatus.Missed),

            MonthlyTotal = monthList.Count,
            MonthlyCompleted = monthList.Count(t => t.Done),
            MonthlyFocusMinutes = monthList.Where(t => t.Done).Sum(t => t.TotalDurationMinutes),

            TotalAllTimeTasks = all.Count,
            TotalAllTimeCompleted = all.Count(t => t.Done),
            TotalAllTimePending = all.Count(t => !t.Done && t.WorkflowStatus != TaskWorkflowStatus.Skipped && t.WorkflowStatus != TaskWorkflowStatus.Missed),
            TotalAllTimeSkippedOrMissed = all.Count(t => t.WorkflowStatus == TaskWorkflowStatus.Skipped || t.WorkflowStatus == TaskWorkflowStatus.Missed),
            CurrentSealStreak = streak,
            Last7Days = last7
        };
    }

    public async Task<List<DaySealTask>> GetHistoryAsync(string filter = "All")
    {
        var all = await _taskController.ReconcileAndGetAllAsync();
        IEnumerable<DaySealTask> query = all.OrderByDescending(t => t.StartAt);

        query = filter switch
        {
            "Completed" => query.Where(t => t.Done),
            "Pending" => query.Where(t => !t.Done && t.WorkflowStatus != TaskWorkflowStatus.Skipped && t.WorkflowStatus != TaskWorkflowStatus.Missed),
            "Skipped" => query.Where(t => t.WorkflowStatus == TaskWorkflowStatus.Skipped || t.WorkflowStatus == TaskWorkflowStatus.Missed),
            _ => query
        };

        return query.ToList();
    }
}
