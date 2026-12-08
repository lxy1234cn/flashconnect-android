using Microsoft.Extensions.Logging;
using FlashConnect.Services;
using FlashConnect.Services.Auth;
using FlashConnect.Services.Navigation;
using FlashConnect.Services.Startup;
using FlashConnect.Services.Version;
using FlashConnect.ViewModels;
using FlashConnect.Views;

namespace FlashConnect;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        FileLogger.Init();
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            })
            .ConfigureMauiHandlers(handlers =>
            {
#if ANDROID
                // 去掉 Entry 底部紫色下划线
                Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("NoUnderline", (handler, view) =>
                {
                    handler.PlatformView.BackgroundTintList =
                        Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
                });
#endif
            });

        // Services
        builder.Services.AddSingleton<WireGuardConfigStore>();
        builder.Services.AddSingleton<SettingsService>();

        builder.Services.AddSingleton<ITokenStore, SecureTokenStore>();
        builder.Services.AddSingleton<IJwtTokenParser, JwtTokenParser>();
        builder.Services.AddSingleton<IAuthStateService>(sp =>
            new AuthStateService(
                sp.GetRequiredService<ITokenStore>(),
                sp.GetRequiredService<IJwtTokenParser>(),
                TimeProvider.System,
                (message, ex) =>
                    FileLogger.Write("AUTH", $"{message}: {ex}",
                        FlashConnect.Services.LogLevel.Error)));

        builder.Services.AddSingleton(sp =>
            new ApiClient(sp.GetRequiredService<IAuthStateService>()));
        builder.Services.AddSingleton<IVersionService>(sp =>
            new VersionService(
                sp.GetRequiredService<ApiClient>(),
                () => Microsoft.Maui.ApplicationModel.AppInfo.Current.VersionString,
                message => FileLogger.Write("VERSION", message),
                TimeSpan.FromSeconds(4)));
        builder.Services.AddSingleton<IUpdatePagePresenter, UpdatePagePresenter>();
        builder.Services.AddSingleton<IAppNavigationCoordinator, AppNavigationCoordinator>();
        builder.Services.AddSingleton<IStartupHost, MauiStartupHost>();
        builder.Services.AddSingleton<IStartupCoordinator>(sp =>
            new StartupCoordinator(
                sp.GetRequiredService<IVersionService>(),
                sp.GetRequiredService<IAuthStateService>(),
                sp.GetRequiredService<IAppNavigationCoordinator>(),
                sp.GetRequiredService<IUpdatePagePresenter>(),
                sp.GetRequiredService<IStartupHost>(),
                message => FileLogger.Write("STARTUP", message)));

        // 平台代理服务（Android）
#if ANDROID
        builder.Services.AddSingleton<IProxyService, Platforms.Android.Services.WireGuardProxyService>();
#endif

        // ViewModels
        builder.Services.AddTransient<VpnControlViewModel>();
        builder.Services.AddTransient<WireGuardConfigsViewModel>();
        builder.Services.AddTransient<WireGuardConfigEditViewModel>();
        builder.Services.AddTransient<SettingsViewModel>();
        builder.Services.AddTransient<ProfileViewModel>();

        // Pages
        builder.Services.AddTransient<VpnControlPage>();
        builder.Services.AddTransient<WireGuardConfigsPage>();
        builder.Services.AddTransient<WireGuardConfigEditPage>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<PackagePage>();
        builder.Services.AddTransient<ProfilePage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
