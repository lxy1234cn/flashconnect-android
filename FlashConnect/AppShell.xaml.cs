using FlashConnect.Views;

namespace FlashConnect;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute(nameof(PackagePage), typeof(PackagePage));
        Routing.RegisterRoute(nameof(ProfilePage), typeof(ProfilePage));
    }
}
