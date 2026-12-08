using Android.OS;
using Microsoft.Maui.Controls.Shapes;
using FlashConnect.Models;
using FlashConnect.Services;
using FlashConnect.Services.Navigation;
using FlashConnect.ViewModels;

namespace FlashConnect.Views;

public partial class VpnControlPage : ContentPage
{
    private readonly VpnControlViewModel _vm;
    private readonly ApiClient _api;
    private readonly IAppNavigationCoordinator _nav;
    private bool _isAnimating;
    private bool _isConnecting;
    private bool _isConnected;
    private bool _hasAnimationStarted;
    private bool _isLoadingData;

    public VpnControlPage(
        VpnControlViewModel vm,
        ApiClient api,
        IAppNavigationCoordinator nav)
    {
        InitializeComponent();
        _vm = vm;
        _api = api;
        _nav = nav;
        BindingContext = vm;

        _vm.PendingSwitchChanged += OnPendingSwitchChanged;
    }

    private void OnPendingSwitchChanged()
    {
        MainThread.BeginInvokeOnMainThread(UpdateButtonText);
    }

    private void UpdateButtonText()
    {
        if (_isConnected && _vm.IsConnected)
        {
            // 正常连接状态 → 检查是否有待切换
            BtnLabel.IsVisible = true;
            BtnLabel.Text = "切换";
            ShieldIcon.IsVisible = false;
            StatusLabel.Text = "点击切换节点";
            MainButton.Fill = new SolidColorBrush(Color.FromArgb("#FF6B7B"));
            foreach (var child in ShadowContainer.Children)
                if (child is Ellipse e)
                    e.Fill = new SolidColorBrush(Color.FromArgb("#F5B7B1"));
        }
        else
        {
            ResetToIdle();
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        // 状态栏
#if ANDROID
        if (Platform.CurrentActivity?.Window != null && Build.VERSION.SdkInt >= BuildVersionCodes.Lollipop)
        {
            var win = Platform.CurrentActivity.Window;
            win.AddFlags(Android.Views.WindowManagerFlags.DrawsSystemBarBackgrounds);
            win.SetStatusBarColor(Android.Graphics.Color.ParseColor("#FF5252"));
            win.DecorView.SystemUiVisibility = (Android.Views.StatusBarVisibility)(
                Android.Views.SystemUiFlags.LayoutStable);
        }
#endif

        // 启动流程已经完成版本检查和认证初始化，这里只加载页面数据。
        if (!_isLoadingData)
        {
            _isLoadingData = true;
            try
            {
                await _vm.LoadFromApiAsync();
            }
            catch (Exception ex)
            {
                FileLogger.Write(
                    "CORE", $"首页数据加载异常: {ex}",
                    LogLevel.Error);
            }
            finally
            {
                _isLoadingData = false;
            }
        }

        // 动画只启动一次，不重复开
        if (!_hasAnimationStarted)
        {
            _hasAnimationStarted = true;
            StartShadowAnimation();
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        // 不取消事件订阅（构造函数做的）
        // 不设 _isAnimating = false（动画持续运行）
    }

    protected override bool OnBackButtonPressed()
    {
        if (_vm.IsMenuOpen)
        {
            _ = CloseMenuAnimation();
            return true;
        }
        Application.Current?.Quit();
        return true;
    }

    // ===== 影子旋转动画 =====
    private async void StartShadowAnimation()
    {
        _isAnimating = true;
        ShadowContainer.Rotation = 0;
        while (_isAnimating)
        {
            await ShadowContainer.RotateTo(360, 3500, Easing.Linear);
            ShadowContainer.Rotation = 0;
        }
    }

    // ===== 连接/断开 =====
    private async void OnConnectClicked(object? sender, TappedEventArgs e)
    {
        if (_isConnecting) return;

        // 已连接 + 待切换 → 走切换流程
        if (_isConnected)
        {
            // 检查是否为待切换状态
            if (_vm != null && _vm.IsConnected)
            {
                // 切换到倒计时 UI
                ShowConnectingUI();
                _isConnecting = true;

                var switchTask = Task.Run(() => _vm.ToggleConnectionAsync());

                // 倒计时 3 秒
                for (int i = 3; i >= 1; i--)
                {
                    CountdownLabel.Text = i.ToString();
                    if (i > 1) await Task.Delay(1000);
                }

                try { await switchTask.WaitAsync(TimeSpan.FromSeconds(10)); }
                catch (TimeoutException) { }
                catch { }

                if (_vm.IsConnected)
                {
                    _isConnected = true;
                    ShowConnectedUI();
                }
                else if (_vm.IsManualDisconnect)
                {
                    _isConnected = false;
                    ResetToIdle();
                }
                else
                {
                    _isConnected = false;
                    ShowErrorUI();
                }
                _isConnecting = false;
                return;
            }

            // 普通断开
            await _vm.ReleaseCurrentSlotAsync();
            try { await _vm.StopConnectAsync(); }
            catch { }
            _isConnected = false;
            ResetToIdle();
            return;
        }

        // 检查订阅和节点
        if (!_vm.HasSubscription || _vm.IsExpired)
        {
            await DisplayAlert("提示", "请先购买套餐", "确定");
            return;
        }
        if (_vm.SelectedConfig == null)
        {
            // 无已有槽位，调 API 分配选定 VPS 的槽位
            _isConnecting = true;
            try
            {
                var nodes = await _api.GetNodesAsync(_vm.SelectedVpsId);
                if (nodes?.Code != 200 || nodes.Data == null || nodes.Data.Count == 0)
                {
                    await DisplayAlert("提示", "暂无可用节点，请稍后重试", "确定");
                    _isConnecting = false;
                    return;
                }

                var config = nodes.Data.First().ToWireGuardConfig();
                _vm.SelectedConfig = config;
                _vm.SelectedVpsName = config.Name;
                _vm.NetworkText = $"网络：{config.Name}";
            }
            catch
            {
                await DisplayAlert("提示", "获取节点失败，请检查网络", "确定");
                _isConnecting = false;
                return;
            }
        }

        _isConnecting = true;

        // 检查 VPN 权限（Android）
#if ANDROID
        var intentObj = _vm.GetVpnPermissionIntent?.Invoke();
        if (intentObj is Android.Content.Intent vpnIntent)
        {
            var activity = Platform.CurrentActivity;
            if (activity != null)
            {
                activity.StartActivityForResult(vpnIntent, 1000);
                await DisplayAlert("需要 VPN 权限",
                    "请在弹出的对话框中允许 VPN 连接。", "确定");
                _isConnecting = false;
                return;
            }
        }
#endif

        // 切换到倒计时 UI
        ShowConnectingUI();

        // 后台运行连接（不阻塞 UI 线程）
        var connectTask = Task.Run(() => _vm.StartConnectAsync(_vm.SelectedConfig!));

        // 倒计时 3 秒（纯 UI 效果）
        for (int i = 3; i >= 1; i--)
        {
            CountdownLabel.Text = i.ToString();
            if (i > 1) await Task.Delay(1000);
        }

        // 倒计时结束，等待连接真正完成（最多 10 秒）
        try
        {
            await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch (TimeoutException)
        {
            // 超过 10 秒没返回
        }
        catch
        {
            // 连接抛异常了
        }

        // 判断结果
        if (_vm.IsConnected)
        {
            _isConnected = true;
            ShowConnectedUI();
        }
        else
        {
            ShowErrorUI();
        }

        _isConnecting = false;
    }

    // ===== UI 状态切换 =====

    private void ShowConnectingUI()
    {
        CountdownLabel.IsVisible = true;
        BtnLabel.IsVisible = false;
        ShieldIcon.IsVisible = false;
        ErrorLabel.IsVisible = false;
        StatusLabel.Text = "连接中...";
        MainButton.Fill = new SolidColorBrush(Color.FromArgb("#FF6B7B"));
    }

    private void ShowConnectedUI()
    {
        CountdownLabel.IsVisible = false;
        BtnLabel.IsVisible = false;
        ShieldIcon.IsVisible = true;
        ErrorLabel.IsVisible = false;
        StatusLabel.Text = "已连接 · 点击断开";
        MainButton.Fill = new SolidColorBrush(Color.FromArgb("#42A5F5"));
        foreach (var child in ShadowContainer.Children)
            if (child is Ellipse e)
                e.Fill = new SolidColorBrush(Color.FromArgb("#BBDEFB"));
    }

    private void ShowErrorUI()
    {
        CountdownLabel.IsVisible = false;
        BtnLabel.IsVisible = true;
        ShieldIcon.IsVisible = false;
        ErrorLabel.IsVisible = true;
        BtnLabel.Text = "开启\n连接";
        StatusLabel.Text = "";
        MainButton.Fill = new SolidColorBrush(Color.FromArgb("#FF6B7B"));
        foreach (var child in ShadowContainer.Children)
            if (child is Ellipse e)
                e.Fill = new SolidColorBrush(Color.FromArgb("#F5B7B1"));
    }

    private void ResetToIdle()
    {
        CountdownLabel.IsVisible = false;
        BtnLabel.IsVisible = true;
        ShieldIcon.IsVisible = false;
        ErrorLabel.IsVisible = false;
        BtnLabel.Text = "开启\n连接";
        StatusLabel.Text = "轻触连接";
        MainButton.Fill = new SolidColorBrush(Color.FromArgb("#FF6B7B"));
        foreach (var child in ShadowContainer.Children)
            if (child is Ellipse e)
                e.Fill = new SolidColorBrush(Color.FromArgb("#F5B7B1"));
    }

    // ===== 菜单 =====
    private async void OnMenuClicked(object? sender, TappedEventArgs e)
    {
        MenuOverlay.IsVisible = true;
        MenuDrawer.TranslationX = -280;
        await MenuDrawer.TranslateTo(0, 0, 250, Easing.CubicOut);
        _vm.IsMenuOpen = true;
    }

    private async void OnOverlayClicked(object? sender, TappedEventArgs e)
    {
        await CloseMenuAnimation();
    }

    private async Task CloseMenuAnimation()
    {
        await MenuDrawer.TranslateTo(-280, 0, 200, Easing.CubicIn);
        MenuOverlay.IsVisible = false;
        _vm.IsMenuOpen = false;
    }

    private async void OnBottomBarClicked(object? sender, TappedEventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(PackagePage));
    }

    private async void OnProfileClicked(object? sender, TappedEventArgs e)
    {
        await CloseMenuAnimation();
        await Shell.Current.GoToAsync(nameof(ProfilePage));
    }

    private async void OnSwitchNodeClicked(object? sender, TappedEventArgs e)
    {
        await CloseMenuAnimation();

        if (!_vm.HasSubscription || _vm.IsExpired)
        {
            await DisplayAlert("提示", "请先购买套餐", "确定");
            return;
        }

        var nodes = _vm.AvailableVpsNodes;
        if (nodes.Count == 0)
        {
            await DisplayAlert("提示", "暂无可用节点", "确定");
            return;
        }

        var names = nodes.Select(n => $"{n.NodeName} ({n.Country})").ToArray();
        var selected = await DisplayActionSheet("选择节点", "取消", null, names);
        if (!string.IsNullOrEmpty(selected) && selected != "取消")
        {
            var node = nodes.FirstOrDefault(n => $"{n.NodeName} ({n.Country})" == selected);
            if (node != null)
            {
                _vm.SelectedVpsId = node.Id;
                _vm.SelectedVpsName = node.NodeName;
            }
        }
    }

    private async void OnComingSoonClicked(object? sender, TappedEventArgs e)
    {
        await CloseMenuAnimation();
        await DisplayAlert("提示", "即将开放", "确定");
    }

    private async void OnRenewClicked(object? sender, EventArgs e)
    {
        await CloseMenuAnimation();
        await Shell.Current.GoToAsync(nameof(PackagePage));
    }

    private async void OnLogoutClicked(object? sender, TappedEventArgs e)
    {
        var confirm = await DisplayAlert("退出登录", "确定要退出当前账号吗？", "确定", "取消");
        if (confirm)
        {
            await CloseMenuAnimation();
            await _vm.LogoutAsync();

            var loginResult = await _nav.ShowLoginAsync();
            if (loginResult == LoginFlowResult.Success)
                await _vm.LoadFromApiAsync();
        }
    }
}
