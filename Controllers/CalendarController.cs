using DaySeal.Mobile.Models;
using DaySeal.Mobile.Services;

namespace DaySeal.Mobile.Controllers;

public sealed class CalendarMonthSnapshot
{
    public DateTime MonthFirst { get; init; }
    public int LeadingEmptyCells { get; init; }
    public List<CalendarDayCellModel> Days { get; init; } = new();
    public List<DaySealTask> SelectedDayTasks { get; init; } = new();
    public bool IsSelectedDaySealed { get; init; }
}

public sealed class CalendarController
{
    private readonly TaskController _taskController;
    private readonly DaySealTaskStore _store;
    private readonly AppStateCoordinator _coordinator;

    public CalendarController(TaskController taskController, DaySealTaskStore store, AppStateCoordinator coordinator)
    {
        _taskController = taskController;
        _store = store;
        _coordinator = coordinator;
    }

    public async Task<CalendarMonthSnapshot> GetMonthSnapshotAsync(DateTime monthFirst, DateTime selectedDate)
    {
        var all = await _taskController.ReconcileAndGetAllAsync();
        var sealedDays = DaySealTaskStorage.GetSealedDays();

        var first = new DateTime(monthFirst.Year, monthFirst.Month, 1);
        var offset = ((int)first.DayOfWeek + 6) % 7; // Monday = 0
        var daysInMonth = DateTime.DaysInMonth(first.Year, first.Month);

        var cells = new List<CalendarDayCellModel>(daysInMonth);
        for (int day = 1; day <= daysInMonth; day++)
        {
            var date = new DateTime(first.Year, first.Month, day);
            var key = TaskController.DayKey(date);
            var dayTasks = all.Where(t => t.DayKey == key).ToList();

            cells.Add(new CalendarDayCellModel
            {
                Date = date,
                DayKey = key,
                DayNumber = day,
                IsToday = date.Date == DateTime.Today,
                IsSelected = date.Date == selectedDate.Date,
                IsSealed = sealedDays.Contains(key),
                TotalTasks = dayTasks.Count,
                CompletedTasks = dayTasks.Count(t => t.Done),
                PendingTasks = dayTasks.Count(t => !t.Done && !t.Dismissed && !t.IsMissed),
                HasActiveTask = dayTasks.Any(t => t.IsTimerRunning),
                HasMissedTask = dayTasks.Any(t => t.WorkflowStatus == TaskWorkflowStatus.Missed)
            });
        }

        var selectedKey = TaskController.DayKey(selectedDate);
        var selectedTasks = all
            .Where(t => t.DayKey == selectedKey)
            .OrderBy(t => t.StartAt)
            .ToList();

        return new CalendarMonthSnapshot
        {
            MonthFirst = first,
            LeadingEmptyCells = offset,
            Days = cells,
            SelectedDayTasks = selectedTasks,
            IsSelectedDaySealed = sealedDays.Contains(selectedKey)
        };
    }

    public async Task<(bool Sealed, string Message)> ToggleSealDayAsync(DateTime date)
    {
        var key = TaskController.DayKey(date);
        var isSealed = await _store.IsDaySealedAsync(key);
        if (!isSealed)
        {
            var all = await _store.GetAllAsync();
            if (!all.Any(t => t.DayKey == key))
                return (false, "Add at least one task before sealing this day.");

            await _store.SetDaySealedAsync(key, true);
            _coordinator.NotifyTasksChanged();
            return (true, "Day sealed! Tasks and progress for this date are protected.");
        }

        await _store.SetDaySealedAsync(key, false);
        _coordinator.NotifyTasksChanged();
        return (false, "Day unsealed. You can modify tasks for this date again.");
    }
}
