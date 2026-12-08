using FlashConnect.ViewModels;

namespace FlashConnect.Views;

public partial class WireGuardConfigEditPage : ContentPage
{
    public WireGuardConfigEditPage(WireGuardConfigEditViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }
}
