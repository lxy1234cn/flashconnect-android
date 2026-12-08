using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using FlashConnect.Models;
using FlashConnect.Services;
using FlashConnect.Views;

namespace FlashConnect.ViewModels;

public class WireGuardConfigsViewModel : INotifyPropertyChanged
{
    private readonly WireGuardConfigStore _store;
    private readonly IProxyService _proxy;

    public ObservableCollection<WireGuardConfig> Configs { get; } = new();

    public bool HasConfigs => Configs.Count > 0;

    public ICommand SelectConfigCommand { get; }
    public ICommand AddConfigCommand { get; }
    public ICommand EditConfigCommand { get; }
    public ICommand DeleteConfigCommand { get; }

    public WireGuardConfigsViewModel(WireGuardConfigStore store, IProxyService proxy)
    {
        _store = store;
        _proxy = proxy;
        SelectConfigCommand = new Command<WireGuardConfig>(SelectConfig);
        AddConfigCommand = new Command(async () => await AddConfigAsync());
        EditConfigCommand = new Command<WireGuardConfig>(async (c) => await EditConfigAsync(c));
        DeleteConfigCommand = new Command<WireGuardConfig>(async (c) => await DeleteConfigAsync(c));
    }

    public async Task LoadAsync()
    {
        Configs.Clear();
        var list = await _store.LoadAllAsync();
        foreach (var c in list)
            Configs.Add(c);
        OnPropertyChanged(nameof(HasConfigs));
    }

    private static void SelectConfig(WireGuardConfig config)
    {
        if (config == null) return;
    }

    private static async Task AddConfigAsync()
    {
        await Shell.Current.GoToAsync(nameof(WireGuardConfigEditPage));
    }

    private static async Task EditConfigAsync(WireGuardConfig config)
    {
        if (config == null) return;
        await Shell.Current.GoToAsync($"{nameof(WireGuardConfigEditPage)}?configId={config.Id}");
    }

    private async Task DeleteConfigAsync(WireGuardConfig config)
    {
        if (config == null) return;

        var confirm = await Shell.Current.DisplayAlert("删除配置", $"确定删除「{config.Name}」？", "删除", "取消");
        if (!confirm) return;

        await _store.DeleteAsync(config.Id);
        await LoadAsync();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
