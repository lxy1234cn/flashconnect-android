using FlashConnect.Services;

namespace FlashConnect.Views;

public partial class PackagePage : ContentPage
{
    private readonly ApiClient _api;

    public PackagePage(ApiClient api)
    {
        InitializeComponent();
        _api = api;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadPackagesAsync();
    }

    private async Task LoadPackagesAsync()
    {
        LoadingIndicator.IsVisible = true;
        PackageList.Children.Clear();

        try
        {
            var result = await _api.GetPackagesAsync();
            if (result?.Code != 200 || result.Data == null || result.Data.Count == 0)
            {
                EmptyLabel.IsVisible = true;
                return;
            }

            foreach (var pkg in result.Data)
            {
                var frame = new Frame
                {
                    CornerRadius = 12,
                    Padding = new Thickness(16),
                    BackgroundColor = Colors.White,
                    BorderColor = Color.FromArgb("#e0e0e0"),
                    HasShadow = false
                };

                var stack = new VerticalStackLayout { Spacing = 6 };

                stack.Children.Add(new Label
                {
                    Text = pkg.PackageName ?? "套餐",
                    FontSize = 18,
                    FontAttributes = FontAttributes.Bold
                });

                var typeTag = new Label
                {
                    Text = pkg.PackageType ?? "",
                    FontSize = 12,
                    TextColor = Color.FromArgb("#4361ee"),
                    BackgroundColor = Color.FromArgb("#eef0ff")
                };
                typeTag.Padding = new Thickness(6, 2);
                stack.Children.Add(typeTag);

                if (!string.IsNullOrEmpty(pkg.PackageDescription))
                {
                    stack.Children.Add(new Label
                    {
                        Text = pkg.PackageDescription,
                        FontSize = 13,
                        TextColor = Color.FromArgb("#666")
                    });
                }

                var row = new HorizontalStackLayout
                {
                    Spacing = 8,
                    VerticalOptions = LayoutOptions.Center,
                    Margin = new Thickness(0, 6, 0, 0)
                };

                var price = new Label
                {
                    Text = $"¥{pkg.PackagePrice}",
                    FontSize = 22,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Color.FromArgb("#4361ee"),
                    VerticalOptions = LayoutOptions.Center
                };

                var buyBtn = new Button
                {
                    Text = "购买",
                    BackgroundColor = Color.FromArgb("#4361ee"),
                    TextColor = Colors.White,
                    CornerRadius = 20,
                    HeightRequest = 40,
                    FontSize = 14,
                    FontAttributes = FontAttributes.Bold,
                    VerticalOptions = LayoutOptions.Center
                };

                var pkgId = pkg.Id;
                buyBtn.Clicked += async (s, e) => await OnBuyClicked(pkgId, pkg.PackageName ?? "套餐", pkg.PackagePrice ?? "0");

                row.Children.Add(price);
                row.Children.Add(buyBtn);
                stack.Children.Add(row);

                frame.Content = stack;
                PackageList.Children.Add(frame);
            }
        }
        catch
        {
            EmptyLabel.Text = "无法获取套餐列表，请检查网络";
            EmptyLabel.IsVisible = true;
        }
        finally
        {
            LoadingIndicator.IsVisible = false;
        }
    }

    private async Task OnBuyClicked(string packageId, string packageName, string price)
    {
        try
        {
            var result = await _api.CreateOrderAsync(packageId);
            if (result?.Code != 200 || result.Data == null)
            {
                await DisplayAlert("下单失败", result?.Msg ?? "请稍后重试", "确定");
                return;
            }

            var orderId = result.Data;
            var payUrl = $"https://api.example.com/api/pay/page/{orderId}";

            var confirmed = await DisplayAlert("确认支付", $"购买 {packageName} ¥{price}，将跳转到浏览器支付", "去支付", "取消");
            if (confirmed)
            {
                await Launcher.OpenAsync(new Uri(payUrl));
            }
        }
        catch (Exception ex)
        {
            await DisplayAlert("错误", "网络错误，请检查连接", "确定");
        }
    }
}
