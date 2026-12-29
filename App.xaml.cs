using Microsoft.Maui.Controls;

namespace DaySeal.Mobile;

public partial class App : Application
{
    private readonly MainPage _mainPage;

    public App(MainPage mainPage)
    {
        InitializeComponent();
        _mainPage = mainPage;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        NavigationPage.SetHasNavigationBar(_mainPage, false);
        var nav = new NavigationPage(_mainPage)
        {
            BarBackgroundColor = Color.FromArgb("#050914"),
            BarTextColor = Color.FromArgb("#F4F8FF")
        };
        return new Window(nav);
    }
}
