using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using FlashConnect.Models;
using FlashConnect.Services;

namespace FlashConnect.ViewModels;

[QueryProperty(nameof(ConfigId), "configId")]
public class WireGuardConfigEditViewModel : INotifyPropertyChanged
{
    private readonly WireGuardConfigStore _store;

    private string _configId = "";
    private string _name = "";
    private string _privateKey = "";
    private string _publicKey = "";
    private string _endpoint = "";
    private string _endpointPort = "51820";
    private string _address = "";
    private string _dns = "8.8.8.8";
    private string _allowedIPs = "0.0.0.0/0";

    public string ConfigId
    {
        get => _configId;
        set
        {
            _configId = value;
            if (!string.IsNullOrEmpty(value))
                _ = LoadExistingAsync(value);
        }
    }

    public string Name { get => _name; set { _name = value; OnPropertyChanged(); } }
    public string PrivateKey { get => _privateKey; set { _privateKey = value; OnPropertyChanged(); } }
    public string PublicKey { get => _publicKey; set { _publicKey = value; OnPropertyChanged(); } }
    public string Endpoint { get => _endpoint; set { _endpoint = value; OnPropertyChanged(); } }
    public string EndpointPort { get => _endpointPort; set { _endpointPort = value; OnPropertyChanged(); } }
    public string Address { get => _address; set { _address = value; OnPropertyChanged(); } }
    public string Dns { get => _dns; set { _dns = value; OnPropertyChanged(); } }
    public string AllowedIPs { get => _allowedIPs; set { _allowedIPs = value; OnPropertyChanged(); } }

    public bool IsEditing => !string.IsNullOrEmpty(_configId);

    public ICommand SaveCommand { get; }

    public WireGuardConfigEditViewModel(WireGuardConfigStore store)
    {
        _store = store;
        SaveCommand = new Command(async () => await SaveAsync());
    }

    public async Task LoadExistingAsync(string id)
    {
        var configs = await _store.LoadAllAsync();
        var cfg = configs.FirstOrDefault(c => c.Id == id);
        if (cfg == null) return;

        Name = cfg.Name;
        PrivateKey = cfg.PrivateKey;
        PublicKey = cfg.PublicKey;
        Endpoint = cfg.Endpoint;
        EndpointPort = cfg.EndpointPort.ToString();
        Address = cfg.Address;
        Dns = cfg.Dns;
        AllowedIPs = cfg.AllowedIPs;
    }

    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(PrivateKey) ||
            string.IsNullOrWhiteSpace(PublicKey) || string.IsNullOrWhiteSpace(Endpoint))
        {
            await Shell.Current.DisplayAlert("提示", "请填写名称、私钥、公钥和端点。", "确定");
            return;
        }

        int.TryParse(EndpointPort, out var port);
        if (port <= 0) port = 51820;

        var config = new WireGuardConfig
        {
            Id = string.IsNullOrEmpty(_configId) ? Guid.NewGuid().ToString() : _configId,
            Name = Name,
            PrivateKey = PrivateKey,
            PublicKey = PublicKey,
            Endpoint = Endpoint,
            EndpointPort = port,
            Address = Address,
            Dns = Dns,
            AllowedIPs = AllowedIPs
        };

        if (string.IsNullOrEmpty(_configId))
            await _store.AddAsync(config);
        else
            await _store.UpdateAsync(config);

        await Shell.Current.GoToAsync("..");
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
