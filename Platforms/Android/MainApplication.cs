using Android.App;
using Android.Runtime;
using Microsoft.Maui;

namespace DaySeal.Mobile;

[Application]
public class MainApplication : MauiApplication
{
    public MainApplication(IntPtr handle, JniHandleOwnership ownership)
        : base(handle, ownership)
    {
    }

    public override void OnCreate()
    {
        global::Android.Util.Log.Info("DAYSEAL_STARTUP", "STARTUP 3 — App initialization (MainApplication.OnCreate started)");
        base.OnCreate();
        global::Android.Util.Log.Info("DAYSEAL_STARTUP", "STARTUP 3 — App initialization (MainApplication.OnCreate completed)");
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
