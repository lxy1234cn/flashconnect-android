using Android.Content;
using Android.Net;
using Com.Wireguard.Android.Backend;
using Com.Wireguard.Config;
using FlashConnect.Models;
using FlashConnect.Services;
using Config = Com.Wireguard.Config.Config;

namespace FlashConnect.Platforms.Android.Services;

public class WireGuardProxyService : IProxyService
{
    private readonly GoBackend _backend;
    private TunnelImpl? _tunnel;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private ProxyStatus _status = ProxyStatus.Stopped;

    public WireGuardProxyService()
    {
        var context = global::Android.App.Application.Context;
        _backend = new GoBackend(context);
    }

    public ProxyStatus Status
    {
        get => _status;
        private set
        {
            _status = value;
            StatusChanged?.Invoke(value);
        }
    }

    public string? CurrentConfigPath => null;

    public event Action<ProxyStatus>? StatusChanged;

    public Intent? GetVpnPermissionIntent()
    {
        var context = global::Android.App.Application.Context;
        return VpnService.Prepare(context);
    }

    public async Task StartAsync(WireGuardConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        await _lock.WaitAsync();
        try
        {
            if (Status == ProxyStatus.Running)
                await StopInternalAsync();

            Status = ProxyStatus.Starting;
            var host = config.Endpoint.Split(':')[0];
            FileLogger.Write("WG", $"正在连接 {config.Name} ({host}:{config.EndpointPort})");

            var wgConfig = BuildConfig(config);
            _tunnel = new TunnelImpl(config.Name);

            ITunnel.State? result = TrySetStateUp(wgConfig, config.Name, retryOnTimeout: true);

            FileLogger.Write("WG", $"GoBackend.SetState 返回: {result}");

            Status = ProxyStatus.Running;
            FileLogger.Write("WG", $"========== {config.Name} 已连接 ==========");
        }
        catch (Exception ex)
        {
            FileLogger.Write("WG", $"启动失败: {ex}", LogLevel.Error);
            Status = ProxyStatus.Error;
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    private ITunnel.State? TrySetStateUp(Config wgConfig, string name, bool retryOnTimeout)
    {
        var attempt = 0;
        while (true)
        {
            attempt++;
            try
            {
                FileLogger.Write("WG", $"准备调用 GoBackend.SetState(UP)...（第{attempt}次）");
                return _backend.SetState(_tunnel, ITunnel.State.Up, wgConfig);
            }
            catch (Exception ex)
            {
                FileLogger.Write("WG", $"SetState 第{attempt}次抛出异常: {ex}", LogLevel.Error);
                if (ex.InnerException != null)
                    FileLogger.Write("WG", $"内部异常: {ex.InnerException}", LogLevel.Error);

                // 首次失败不论什么异常都重试一次（倒计时 3 秒兜底，用户无感知）
                if (attempt == 1)
                {
                    FileLogger.Write("WG", "首次失败，自动重试一次...");
                    continue;
                }
                throw;
            }
        }
    }

    private static bool IsTimeoutException(Exception ex)
    {
        var trace = ex.ToString();
        return trace.Contains("TimeoutException", StringComparison.Ordinal);
    }

    public async Task StopAsync()
    {
        await _lock.WaitAsync();
        try
        {
            await StopInternalAsync();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task RestartAsync(WireGuardConfig config)
    {
        await _lock.WaitAsync();
        try
        {
            await StopInternalAsync();
        }
        finally
        {
            _lock.Release();
        }
        await StartAsync(config);
    }

    private Task StopInternalAsync()
    {
        Status = ProxyStatus.Stopping;
        FileLogger.Write("WG", "========== 断开中 ==========");

        try
        {
            if (_tunnel != null)
            {
                var result = _backend.SetState(_tunnel, ITunnel.State.Down, null);
                FileLogger.Write("WG", $"GoBackend.SetState(DOWN) 返回: {result}");
            }
        }
        catch (Exception ex)
        {
            FileLogger.Write("WG", $"断开时异常: {ex.Message}", LogLevel.Warn);
        }

        Status = ProxyStatus.Stopped;
        FileLogger.Write("WG", "========== 已断开 ==========");
        return Task.CompletedTask;
    }

    private static Config BuildConfig(WireGuardConfig cfg)
    {
        var @interface = new Interface.Builder()
            .ParsePrivateKey(cfg.PrivateKey)!
            .ParseAddresses(cfg.Address)!
            .ParseDnsServers(cfg.Dns)!
            .Build()!;

        var peer = new Peer.Builder()
            .ParsePublicKey(cfg.PublicKey)!
            .ParseEndpoint($"{cfg.Endpoint.Split(':')[0]}:{cfg.EndpointPort}")!
            .ParseAllowedIPs(cfg.AllowedIPs)!
            .Build();

        return new Config.Builder()
            .SetInterface(@interface)!
            .AddPeer(peer)!
            .Build();
    }

    private sealed class TunnelImpl(string name) : Java.Lang.Object, ITunnel
    {
        public string Name => name;

        public void OnStateChange(ITunnel.State? state)
        {
            FileLogger.Write("WG", $"Tunnel 状态变更: {state}");
        }
    }
}
