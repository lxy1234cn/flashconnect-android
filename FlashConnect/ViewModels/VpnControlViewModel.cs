using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using FlashConnect.Models;
using FlashConnect.Services;
using FlashConnect.Services.Auth;
using FlashConnect.Services.Subscription;

namespace FlashConnect.ViewModels;

public class VpnControlViewModel : INotifyPropertyChanged
{
    private readonly IProxyService _proxy;
    private readonly WireGuardConfigStore _configStore;
    private readonly ApiClient _api;
    private readonly IAuthStateService _auth;
    private CancellationTokenSource? _heartbeatCts;

    /// <summary>当前连接中的 slotId（断开后清空，切换节点时用于释放）</summary>
    private string? _currentSlotId;

    /// <summary>用户已切换节点但尚未重连</summary>
    private bool _isPendingSwitch;

    /// <summary>是否用户主动断开（true=断开，false=错误）</summary>
    private bool _isManualDisconnect;

    /// <summary>上次切换节点的时间戳，防止 3 秒内快速连点</summary>
    private DateTime _lastSwitchTime = DateTime.MinValue;

    /// <summary>外部可以订阅此事件，让页面更新按钮文字</summary>
    public event Action? PendingSwitchChanged;

    public VpnControlViewModel(
        IProxyService proxy,
        WireGuardConfigStore configStore,
        ApiClient api,
        IAuthStateService auth)
    {
        _proxy = proxy;
        _configStore = configStore;
        _api = api;
        _auth = auth;

        ToggleConnectionCommand = new Command(async () => await ToggleConnection());
        _proxy.StatusChanged += OnStatusChanged;
    }

    // ===== 属性 =====

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        set { _isBusy = value; OnPropertyChanged(); }
    }

    private string _statusText = "未连接";
    public string StatusText
    {
        get => _statusText;
        set { _statusText = value; OnPropertyChanged(); }
    }

    public bool IsConnected => _proxy.Status == ProxyStatus.Running;

    /// <summary>是否用户主动断开（供 Page 判断显示断开/错误）</summary>
    public bool IsManualDisconnect => _isManualDisconnect;

    // ===== 网络/节点 =====

    private string _networkText = "网络：无";
    public string NetworkText
    {
        get => _networkText;
        set { _networkText = value; OnPropertyChanged(); }
    }

    private List<VpsNodeInfo> _availableVpsNodes = new();
    public List<VpsNodeInfo> AvailableVpsNodes
    {
        get => _availableVpsNodes;
        set { _availableVpsNodes = value; OnPropertyChanged(); }
    }

    private string? _selectedVpsId;
    public string? SelectedVpsId
    {
        get => _selectedVpsId;
        set
        {
            _selectedVpsId = value;
            OnPropertyChanged();
        }
    }

    private string? _selectedVpsName;
    public string? SelectedVpsName
    {
        get => _selectedVpsName;
        set
        {
            _selectedVpsName = value;
            OnPropertyChanged();
            NetworkText = $"网络：{value ?? "无"}";

            // 已连接状态切节点 → 标记待切换（_currentSlotId 可能为 null，用 SelectedConfig 兜底）
            if (_proxy.Status == ProxyStatus.Running && (SelectedConfig?.Id != null || _currentSlotId != null))
            {
                // 3 秒切换限制
                if ((DateTime.UtcNow - _lastSwitchTime).TotalSeconds < 3)
                {
                    MainThread.BeginInvokeOnMainThread(async () =>
                        await Shell.Current.DisplayAlert("提示", "请勿快速连续切换节点", "确定"));
                    // 还原选择
                    _lastSwitchTime = DateTime.MinValue;
                    return;
                }

                _isPendingSwitch = true;
                _lastSwitchTime = DateTime.UtcNow;
                PendingSwitchChanged?.Invoke();
            }
        }
    }

    private List<WireGuardConfig> _availableConfigs = new();
    public List<WireGuardConfig> AvailableConfigs
    {
        get => _availableConfigs;
        set { _availableConfigs = value; OnPropertyChanged(); }
    }

    private WireGuardConfig? _selectedConfig;
    public WireGuardConfig? SelectedConfig
    {
        get => _selectedConfig;
        set
        {
            _selectedConfig = value;
            OnPropertyChanged();
        }
    }

    // ===== 会员/订阅 =====

    private bool _hasSubscription;
    public bool HasSubscription
    {
        get => _hasSubscription;
        set
        {
            _hasSubscription = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BottomLeftText));
        }
    }

    private string _subscriptionDaysText = "";
    public string SubscriptionDaysText
    {
        get => _subscriptionDaysText;
        set
        {
            _subscriptionDaysText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BottomLeftText));
        }
    }

    /// <summary>底部栏左侧文字</summary>
    public string BottomLeftText => HasSubscription && !string.IsNullOrEmpty(SubscriptionDaysText)
        ? SubscriptionDaysText : "会员已过期";

    /// <summary>是否显示续费按钮（有订阅且未过期时显示绿色文字）</summary>
    private bool _isExpired = true;
    public bool IsExpired
    {
        get => _isExpired;
        set { _isExpired = value; OnPropertyChanged(); OnPropertyChanged(nameof(BottomLeftText)); }
    }

    // ===== 菜单 =====

    private bool _isMenuOpen;
    public bool IsMenuOpen
    {
        get => _isMenuOpen;
        set { _isMenuOpen = value; OnPropertyChanged(); }
    }

    private string _accountName = "";
    public string AccountName
    {
        get => _accountName;
        set { _accountName = value; OnPropertyChanged(); }
    }

    private string _accountDetail = "";
    public string AccountDetail
    {
        get => _accountDetail;
        set { _accountDetail = value; OnPropertyChanged(); }
    }

    public string CurrentVersion => AppInfo.Current.VersionString;

    // ===== 命令 =====

    public ICommand ToggleConnectionCommand { get; }

    /// <summary>供页面调用的 VPN 权限获取（Android 平台）</summary>
    public Func<object?>? GetVpnPermissionIntent =>
        () => (object?)_proxy.GetVpnPermissionIntent();

    // ===== 连接控制（供页面倒计时流程调用） =====

    public async Task StartConnectAsync(WireGuardConfig config)
    {
        await _proxy.StartAsync(config);
    }

    public async Task StopConnectAsync()
    {
        await _proxy.StopAsync();
    }

    /// <summary>供页面 Task.Run 调用（避免 Command async void）</summary>
    public Task ToggleConnectionAsync() => ToggleConnection();

    /// <summary>释放当前槽位（断开连接或切换节点时调用）</summary>
    public async Task ReleaseCurrentSlotAsync()
    {
        var slotId = _currentSlotId ?? SelectedConfig?.Id;
        if (string.IsNullOrEmpty(slotId)) return;
        _currentSlotId = null;
        _isPendingSwitch = false;
        try
        {
            await _api.ReleaseSlotAsync(slotId);
        }
        catch { /* 释放失败不影响继续 */ }
    }

    // ===== 加载数据 =====

    public async Task LoadFromApiAsync()
    {
        try
        {
            // 获取订阅信息
            var sub = await _api.GetSubscriptionAsync();
            if (sub?.Code == 200 && sub.Data != null)
            {
                HasSubscription = sub.Data.HasSubscription;
                IsExpired = sub.Data.Expired || !sub.Data.HasSubscription;

                if (sub.Data.HasSubscription && !sub.Data.Expired)
                {
                    // 服务端返回的 ExpireDate 由 DateTime.UtcNow 生成，
                    // JSON 没有 Z/offset，反序列化为 Unspecified；契约语义是 UTC。
                    var days = SubscriptionDaysCalculator.Calculate(
                        sub.Data.ExpireDate,
                        sub.Data.Expired,
                        DateTime.Now,
                        UnspecifiedDateTimePolicy.AssumeUtc);

                    SubscriptionDaysText = days.Status switch
                    {
                        SubscriptionDaysStatus.Today => "还剩 0 天",
                        SubscriptionDaysStatus.Remaining =>
                            $"还剩 {days.Days} 天",
                        SubscriptionDaysStatus.ContractMismatch =>
                            "剩余天数未知",
                        SubscriptionDaysStatus.Unknown =>
                            "剩余天数未知",
                        _ => ""
                    };

                    if (days.Status is SubscriptionDaysStatus.Unknown
                        or SubscriptionDaysStatus.ContractMismatch)
                    {
                        FileLogger.Write(
                            "C2", $"套餐剩余天数无法计算: {days.Status}");
                    }
                }
                else
                {
                    SubscriptionDaysText = "";
                }
                OnPropertyChanged(nameof(BottomLeftText));

                // 获取可用节点列表（不占槽位）
                if (HasSubscription && !IsExpired)
                {
                    var nodes = await _api.GetAvailableNodesAsync();
                    if (nodes?.Code == 200 && nodes.Data != null && nodes.Data.Count > 0)
                    {
                        AvailableVpsNodes = nodes.Data;
                        OnPropertyChanged(nameof(AvailableVpsNodes));
                        // 默认选中第一个
                        SelectedVpsId = nodes.Data.First().Id;
                        SelectedVpsName = nodes.Data.First().NodeName;
                    }
                }
            }

            // 更新菜单账号详情
            await UpdateAccountDetailAsync();
        }
        catch
        {
            // 网络错误时回退到本地配置
            if (AvailableConfigs.Count == 0)
                await LoadConfigsAsync();
        }
    }

    private async Task UpdateAccountDetailAsync()
    {
        try
        {
            var profile = await _api.GetProfileAsync();
            if (profile?.Code == 200 && profile.Data != null)
            {
                if (string.IsNullOrEmpty(AccountName))
                    AccountName = profile.Data.AccountName ?? "";

                var sub = await _api.GetSubscriptionAsync();
                if (sub?.Code == 200 && sub.Data != null && sub.Data.HasSubscription)
                {
                    AccountDetail = $"当前套餐：{sub.Data.PackageName ?? "已订阅"}";
                    if (sub.Data.ExpireDate.HasValue)
                        AccountDetail += $" → {sub.Data.ExpireDate:yyyy-MM-dd} 到期";
                }
                else
                {
                    AccountDetail = "暂无套餐";
                }
            }
        }
        catch { }
    }

    public async Task LoadConfigsAsync()
    {
        AvailableConfigs = await _configStore.LoadAllAsync();
        OnPropertyChanged(nameof(AvailableConfigs));
    }

    // ===== 菜单操作 =====

    public void ToggleMenu()
    {
        IsMenuOpen = !IsMenuOpen;
        OnPropertyChanged(nameof(IsMenuOpen));
    }

    public void CloseMenu()
    {
        IsMenuOpen = false;
        OnPropertyChanged(nameof(IsMenuOpen));
    }

    // ===== 退出登录 =====

    public async Task LogoutAsync()
    {
        await _auth.SignOutAsync();
        CloseMenu();
    }

    // ===== 连接控制 =====

    private async Task ToggleConnection()
    {
        if (IsBusy) return;
        _isManualDisconnect = false;

        // ===== 场景 1：已连接且待切换 → 释放旧槽位 → 分配新节点 =====
        if (_proxy.Status == ProxyStatus.Running && _isPendingSwitch)
        {
            if (string.IsNullOrEmpty(SelectedVpsId))
            {
                await Shell.Current.DisplayAlert("提示", "请先选择一个节点", "确定");
                return;
            }

            IsBusy = true;
            try
            {
                // 停掉旧隧道
                await _proxy.StopAsync();

                // 释放旧槽位
                await ReleaseCurrentSlotAsync();

                // 分配新节点
                var nodes = await _api.GetNodesAsync(SelectedVpsId);
                if (nodes?.Code != 200 || nodes.Data == null || nodes.Data.Count == 0)
                {
                    await Shell.Current.DisplayAlert("提示", "该节点暂无可用槽位", "确定");
                    return;
                }

                var config = nodes.Data.First().ToWireGuardConfig();
                SelectedConfig = config;
                _currentSlotId = config.Id;
                _isPendingSwitch = false;
                PendingSwitchChanged?.Invoke();
                NetworkText = $"网络：{SelectedVpsName ?? config.Name}";

                // 启动新隧道
                await _proxy.StartAsync(config);
            }
            catch
            {
                await Shell.Current.DisplayAlert("提示", "切换节点失败，请检查网络", "确定");
            }
            finally
            {
                IsBusy = false;
            }
            return;
        }

        // ===== 场景 2：已连接（无待切换）→ 断开 =====
        if (_proxy.Status == ProxyStatus.Running)
        {
            _isManualDisconnect = true;
            // 释放槽位后断开，清空配置，下次连接重新分配
            await ReleaseCurrentSlotAsync();
            SelectedConfig = null;
            await _proxy.StopAsync();
            return;
        }

        // ===== 场景 3：空闲 → 连接 =====
        // 检查是否已有订阅和节点
        if (!HasSubscription || IsExpired)
        {
            await Shell.Current.DisplayAlert("提示", "请先购买套餐", "确定");
            return;
        }

        if (SelectedConfig == null)
        {
            // 无已有槽位，分配选定 VPS 的槽位
            if (string.IsNullOrEmpty(SelectedVpsId))
            {
                await Shell.Current.DisplayAlert("提示", "请先选择一个节点", "确定");
                return;
            }

            IsBusy = true;
            try
            {
                var nodes = await _api.GetNodesAsync(SelectedVpsId);
                if (nodes?.Code != 200 || nodes.Data == null || nodes.Data.Count == 0)
                {
                    await Shell.Current.DisplayAlert("提示", "暂无可用节点，请稍后重试", "确定");
                    return;
                }

                var config = nodes.Data.First().ToWireGuardConfig();
                SelectedConfig = config;
                _currentSlotId = config.Id;
                AvailableConfigs = new List<WireGuardConfig> { config };
                OnPropertyChanged(nameof(AvailableConfigs));

                NetworkText = $"网络：{SelectedVpsName ?? config.Name}";
            }
            catch
            {
                await Shell.Current.DisplayAlert("提示", "获取节点失败，请检查网络", "确定");
                return;
            }
            finally
            {
                IsBusy = false;
            }
        }

        // 检查 VPN 权限（Android）
#if ANDROID
        var permissionIntent = _proxy.GetVpnPermissionIntent();
        if (permissionIntent != null)
        {
            var activity = Platform.CurrentActivity;
            if (activity != null)
            {
                activity.StartActivityForResult(permissionIntent, 1000);
                await Shell.Current.DisplayAlert("需要 VPN 权限",
                    "请在弹出的对话框中允许 VPN 连接，然后再次点击连接按钮。", "确定");
            }
            return;
        }
#endif

        IsBusy = true;
        try
        {
            await _proxy.StartAsync(SelectedConfig);
        }
        catch (Exception ex)
        {
            await Shell.Current.DisplayAlert("连接失败", ex.Message, "确定");
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ===== 心跳 =====

    /// <summary>连接成功后启动心跳（每 15 秒）</summary>
    public void StartHeartbeat()
    {
        StopHeartbeat();
        _heartbeatCts = new CancellationTokenSource();
        _ = HeartbeatLoopAsync(_heartbeatCts.Token);
    }

    /// <summary>断开后停止心跳</summary>
    public void StopHeartbeat()
    {
        _heartbeatCts?.Cancel();
        _heartbeatCts?.Dispose();
        _heartbeatCts = null;
    }

    private async Task HeartbeatLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));

        while (await timer.WaitForNextTickAsync(ct))
        {
            var slotId = SelectedConfig?.Id;
            if (string.IsNullOrEmpty(slotId)) continue;

            try
            {
                var ok = await _api.HeartbeatAsync(slotId);
                if (!ok)
                {
                    System.Diagnostics.Debug.WriteLine($"[HB] 心跳失败，槽位 {slotId} 可能已释放");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[HB] 心跳异常: {ex.Message}");
                // 网络错误不影响重试
            }
        }
    }

    // ===== 状态变更 =====

    private void OnStatusChanged(ProxyStatus status)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            StatusText = status switch
            {
                ProxyStatus.Stopped => "未连接",
                ProxyStatus.Starting => "连接中...",
                ProxyStatus.Running => "已连接",
                ProxyStatus.Stopping => "断开中...",
                ProxyStatus.Error => "错误",
                _ => "未知"
            };
            OnPropertyChanged(nameof(IsConnected));

            // 断开/出错时清空待切换状态
            if (status is ProxyStatus.Stopped or ProxyStatus.Error)
            {
                _currentSlotId = null;
                _isPendingSwitch = false;
                PendingSwitchChanged?.Invoke();
            }
        });

        // 心跳与连接状态同步
        if (status == ProxyStatus.Running)
            StartHeartbeat();
        else
            StopHeartbeat();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
