using FlashConnect.Models;

namespace FlashConnect.Services;

public enum ProxyStatus
{
    Stopped,
    Starting,
    Running,
    Stopping,
    Error
}

public interface IProxyService
{
    ProxyStatus Status { get; }

    event Action<ProxyStatus>? StatusChanged;

    Task StartAsync(WireGuardConfig config);
    Task StopAsync();
    Task RestartAsync(WireGuardConfig config);
    Android.Content.Intent? GetVpnPermissionIntent();
}
