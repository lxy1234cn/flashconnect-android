using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using FlashConnect.Services;

namespace FlashConnect.ViewModels;

public class SettingsViewModel : INotifyPropertyChanged
{
    private readonly SettingsService _settingsService;

    public SettingsViewModel(SettingsService settingsService)
    {
        _settingsService = settingsService;
        SaveCommand = new Command(async () => await SaveAsync());
    }

    private string _directDns = "";
    public string DirectDns
    {
        get => _directDns;
        set { _directDns = value; OnPropertyChanged(); }
    }

    private string _statusMessage = "";
    public string StatusMessage
    {
        get => _statusMessage;
        set { _statusMessage = value; OnPropertyChanged(); }
    }

    public ICommand SaveCommand { get; }

    public async Task LoadAsync()
    {
        var s = await _settingsService.LoadAsync();
        DirectDns = s.DirectDns;
    }

    private async Task SaveAsync()
    {
        var settings = await _settingsService.LoadAsync();
        settings.DirectDns = DirectDns;
        await _settingsService.SaveAsync(settings);
        StatusMessage = "设置已保存";
        await Task.Delay(2000);
        StatusMessage = "";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
