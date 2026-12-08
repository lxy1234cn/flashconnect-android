using FlashConnect.ViewModels;

namespace FlashConnect.Views;

public partial class WireGuardConfigsPage : ContentPage
{
    private readonly WireGuardConfigsViewModel _vm;

    public WireGuardConfigsPage(WireGuardConfigsViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        BindingContext = vm;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.LoadAsync();
    }
}
