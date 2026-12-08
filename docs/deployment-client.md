# 客户端部署指南

本文把 Android 客户端从源码构建到可安装 APK，并接到自己的 FlashConnect 控制面。后端部署见 [控制面部署指南](https://github.com/lxy1234cn/flashconnect-control-plane/blob/main/FlashConnect/Docs/deployment.md)。

## 1. 环境要求

| 组件 | 要求 |
|------|------|
| .NET SDK | 8.0（项目 `global.json` 锁定 8.0.100，`rollForward: latestFeature`）|
| MAUI workload | `dotnet workload install maui-android`，或 Visual Studio「.NET MAUI 开发」工作负载 |
| Android SDK | API 34 + build-tools（`ANDROID_HOME` 指向 SDK 目录）|
| JDK | 17 |
| Android 设备 | Android 7.0（API 24）及以上 |
| 后端 | 已按控制面部署指南完成，且可通过 HTTPS 访问 |

## 2. 配置后端地址

客户端有两处硬编码地址，部署前替换为你的后端：

| 文件 | 内容 |
|------|------|
| `FlashConnect/Services/ApiClient.cs` | `private const string BaseUrl = "https://api.example.com";` |
| `FlashConnect/Views/PackagePage.xaml.cs` | 支付跳转页 `https://api.example.com/api/pay/page/{orderId}` |

把 `https://api.example.com` 换成 `https://<API_DOMAIN>`。支付页 URL 必须和控制面 `YiPayConfig.SubmitUrl` / `ReturnUrl` 的配置一致。

## 3. 应用标识

`FlashConnect/FlashConnect.csproj`：

```xml
<ApplicationTitle>FlashConnect</ApplicationTitle>
<ApplicationId>top.flashconnect.app</ApplicationId>
```

上线前改成你自己的应用名和包名（包名一经发布不要随意修改，否则会被视为新应用）。Debug 配置会追加 `.debug` 后缀。

## 4. 签名

Release 构建必须提供签名环境变量，项目里已做强制校验：

```powershell
# 生成 keystore（只做一次，文件不要提交）
keytool -genkeypair -v -keystore flashconnect.keystore `
  -alias flashconnect -keyalg RSA -keysize 2048 -validity 10000

# 当前会话设置签名参数
$env:FLASHCONNECT_KEYSTORE   = "D:\keys\flashconnect.keystore"
$env:FLASHCONNECT_KEY_ALIAS  = "flashconnect"
$env:FLASHCONNECT_KEY_PASS   = "<KEY_PASSWORD>"
$env:FLASHCONNECT_STORE_PASS = "<STORE_PASSWORD>"
```

Bash 环境用 `export` 设置同名变量。四个变量缺一不可，否则 Release 构建会直接报错：

```
Release signing is not configured. Set FLASHCONNECT_KEYSTORE, ...
```

## 5. 构建

```bash
# 单元测试（不需要 Android SDK）
dotnet test FlashConnect.Tests/FlashConnect.Tests.csproj

# Debug 构建
dotnet build FlashConnect/FlashConnect.csproj -f net8.0-android -c Debug

# Release 发布（需要第 4 节的签名变量）
dotnet publish FlashConnect/FlashConnect.csproj -f net8.0-android -c Release
```

APK 输出在：

```
FlashConnect/bin/Release/net8.0-android/publish/
```

文件名以实际输出为准（通常是 `<ApplicationId>-Signed.apk`）。

## 6. 安装

```bash
adb install -r FlashConnect/bin/Release/net8.0-android/publish/<APK_NAME>.apk
```

首次启动后按 App 内流程登录、购买套餐、选择节点并连接。

## 7. 版本更新

客户端启动时调用控制面 `GET /api/app/version`，对应 `appsettings.json` 的：

```json
"AppVersionConfig": {
  "LatestVersion": "1.1",
  "DownloadUrl": "https://<WEB_DOMAIN>/download/app.apk",
  "ForceUpdate": true
}
```

- `LatestVersion` 使用语义化版本（如 `1.1`、`1.2.0`），必须大于 `ApplicationDisplayVersion` 才会触发更新；
- `DownloadUrl` 必须是合法的 HTTPS 地址，否则强制更新会停在错误页；
- `ForceUpdate=true` 时用户不能跳过更新。

更新页不会退出 App，下载通过系统浏览器完成。

## 8. WireGuard AAR

`WireGuardTunnelBinding/Jars/tunnel.aar` 已包含在仓库中，开箱即可编译。它是 WireGuard 官方 Android 隧道库（GPLv2），来源与许可证见 [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md)。

如果替换版本，从官方 Maven 获取：

```
https://repo1.maven.org/maven2/com/wireguard/android/tunnel/
```

替换后保持文件名 `tunnel.aar`，`Metadata.xml` 中的 `GoBackend$VpnService` 映射一般不需要改。

## 9. 故障排查

| 现象 | 处理 |
|------|------|
| Debug 部署出现绑定库冲突 / 运行时找不到类 | 用 Release 构建并安装；Debug 的 Fast Deployment 与绑定库偶发冲突 |
| `No assemblies found` | 在 csproj 中设置 `<EmbedAssembliesIntoApk>true</EmbedAssembliesIntoApk>` 后重新安装 |
| 构建提示找不到 Android SDK | 设置 `ANDROID_HOME` / `ANDROID_SDK_ROOT`，或传 `-p:AndroidSdkDirectory=<SDK路径>` |
| 连接成功但无法上网 | 检查设备是否残留 HTTP 代理（设置 → 网络 → 代理）；删除后重启 App。该问题曾在真机上把 VPN 故障误判为隧道问题 |
| 接口 401 | Token 过期或后端 `Jwt.Key` 不一致；客户端会清理 Token 并回到登录页 |
| 版本检查始终失败 | 确认 `GET /api/app/version` 可公网访问、返回 `code=200`，且 `downloadUrl` 是合法 HTTPS 地址 |

## 10. 上线清单

1. 控制面已部署，`/api/app/version`、登录、套餐、节点、支付回调均可访问；
2. 控制面 CORS 白名单包含客户端实际使用的域名；
3. 客户端 `BaseUrl` 与支付页地址已替换为真实域名；
4. 应用名、包名、版本号已确定；
5. 签名 keystore 已生成并离线备份，**不要提交到仓库**；
6. Release APK 已签名并安装验证；
7. `AppVersionConfig.DownloadUrl` 指向可下载的 APK 地址；
8. 隧道连接、断开、切节点、心跳与槽位回收均已真机验证。
