using DaySeal.Mobile.Controllers;
using DaySeal.Mobile.Services;

namespace DaySeal.Mobile.Helpers;

public static class AlarmStatusUiHelper
{
    public static Task<bool> ShowTaskScheduleWarningIfNeededAsync(Page? page, TaskOperationResult result, TaskController controller)
        => ShowWarningIfNotExactAsync(
            page,
            result.AlarmStatus,
            result.Message,
            controller.OpenExactAlarmSettings,
            controller.OpenNotificationSettings,
            controller.OpenNotificationChannelSettings);

    public static async Task<bool> ShowWarningIfNotExactAsync(
        Page? page,
        AlarmScheduleStatus status,
        string message,
        Action openExactAlarmSettings,
        Action openNotificationSettings,
        Action openChannelSettings)
    {
        if (page == null || status == AlarmScheduleStatus.ExactScheduled || status == AlarmScheduleStatus.SkippedNotEligible)
            return false;

        if (status == AlarmScheduleStatus.ExactPermissionRequired)
        {
            bool open = await page.DisplayAlertAsync(
                "Exact Alarm Permission Needed",
                $"{message}\n\nOpen 'Alarms & reminders' in Android Settings now so DaySeal can schedule exact background reminders?",
                "Open Settings",
                "Later");
            if (open) openExactAlarmSettings();
            return true;
        }

        if (status == AlarmScheduleStatus.NotificationsDisabled || status == AlarmScheduleStatus.ChannelDisabled)
        {
            bool open = await page.DisplayAlertAsync(
                "Notification Permission Needed",
                message,
                "Open Settings",
                "Later");
            if (open)
            {
                if (status == AlarmScheduleStatus.NotificationsDisabled)
                    openNotificationSettings();
                else
                    openChannelSettings();
            }
            return true;
        }

        await page.DisplayAlertAsync("Alarm Not Scheduled", message, "OK");
        return true;
    }
}
