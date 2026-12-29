using DaySeal.Mobile.Models;

namespace DaySeal.Mobile.Services;

public sealed class DaySealTaskStore
{
    public Task<List<DaySealTask>> GetAllAsync()
        => Task.FromResult(DaySealTaskStorage.Load().OrderBy(t => t.StartAt).ToList());

    public Task<DaySealTask?> GetByIdAsync(int id)
        => Task.FromResult(DaySealTaskStorage.Find(id));

    public Task<DaySealTask> AddAsync(DaySealTask task)
    {
        if (string.IsNullOrWhiteSpace(task.Name))
            throw new ArgumentException("Task name is required.");

        var all = DaySealTaskStorage.Load();
        var dayTasks = all.Where(t => t.DayKey == task.DayKey).ToList();
        if (dayTasks.Count >= 5)
            throw new InvalidOperationException("DaySeal supports up to 5 tasks per day.");

        task.Id = all.Count == 0 ? 1 : all.Max(t => t.Id) + 1;
        task.Name = task.Name.Trim();
        task.CreatedAt = DateTimeOffset.Now;
        task.UpdatedAt = DateTimeOffset.Now;
        all.Add(task);
        DaySealTaskStorage.Save(all);
        return Task.FromResult(task);
    }

    public Task<bool> UpdateAsync(DaySealTask task)
    {
        if (string.IsNullOrWhiteSpace(task.Name))
            throw new ArgumentException("Task name is required.");

        task.Name = task.Name.Trim();
        task.UpdatedAt = DateTimeOffset.Now;
        return Task.FromResult(DaySealTaskStorage.Update(task));
    }

    public Task<bool> CompleteAsync(int id)
    {
        var task = DaySealTaskStorage.Find(id);
        if (task == null) return Task.FromResult(false);
        task.Done = true;
        task.Accepted = false;
        task.IsTimerRunning = false;
        task.IsTimerCompleted = true;
        task.CompletedAt ??= DateTimeOffset.Now;
        return Task.FromResult(DaySealTaskStorage.Update(task));
    }

    public Task<bool> AcceptAsync(int id)
    {
        var task = DaySealTaskStorage.Find(id);
        if (task == null || task.Done) return Task.FromResult(false);
        task.Accepted = true;
        return Task.FromResult(DaySealTaskStorage.Update(task));
    }

    public Task<bool> DeleteAsync(int id)
        => Task.FromResult(DaySealTaskStorage.Delete(id));

    public Task<bool> IsDaySealedAsync(string dayKey)
        => Task.FromResult(DaySealTaskStorage.IsDaySealed(dayKey));

    public Task SetDaySealedAsync(string dayKey, bool sealedStatus)
    {
        DaySealTaskStorage.SetDaySealed(dayKey, sealedStatus);
        return Task.CompletedTask;
    }

    public Task<int?> GetActiveTimerTaskIdAsync()
        => Task.FromResult(DaySealTaskStorage.GetActiveTimerTaskId());

    public Task SetActiveTimerTaskIdAsync(int? taskId)
    {
        DaySealTaskStorage.SetActiveTimerTaskId(taskId);
        return Task.CompletedTask;
    }
}
