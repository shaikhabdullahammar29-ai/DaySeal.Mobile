using DaySeal.Mobile.Controllers;
using DaySeal.Mobile.Services;

namespace DaySeal.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        // Storage & Platform Services
        builder.Services.AddSingleton<DaySealTaskStore>();
        builder.Services.AddSingleton<AppSettingsService>();
#if ANDROID
        builder.Services.AddSingleton<IReminderScheduler, Platforms.Android.Services.AndroidReminderScheduler>();
#else
        builder.Services.AddSingleton<IReminderScheduler, NullReminderScheduler>();
#endif

        // MVC Controllers
        builder.Services.AddSingleton<AppStateCoordinator>();
        builder.Services.AddSingleton<TaskController>();
        builder.Services.AddSingleton<DashboardController>();
        builder.Services.AddSingleton<CalendarController>();
        builder.Services.AddSingleton<InsightsController>();
        builder.Services.AddSingleton<SettingsController>();

        // Root Host Page
        builder.Services.AddSingleton<MainPage>();

        return builder.Build();
    }
}
