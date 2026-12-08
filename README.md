# FlashConnect — Android 客户端

基于 **.NET MAUI 8** 的 Android 客户端，通过 Xamarin.Android Binding Library 集成 WireGuard 官方隧道库，负责登录、订阅、节点选择、隧道建立与连接状态管理。

> 配套后端：[flashconnect-control-plane](https://github.com/lxy1234cn/flashconnect-control-plane)

## 架构

```mermaid
flowchart LR
    App[FlashConnect Android]
    API[控制面 API<br/>ASP.NET Core 8]
    VPS[数据面 VPS<br/>WireGuard]

    App -->|HTTPS + JWT| API
    API -->|分配槽位 / 心跳| VPS
    App -->|WireGuard UDP| VPS
```

## 技术要点

- **WireGuard 绑定层**：`WireGuardTunnelBinding/` 用 Android Binding Library 封装官方 `tunnel.aar`，`Transforms/Metadata.xml` 处理 `GoBackend$VpnService` 内部类命名冲突，以 C# 驱动 `GoBackend` 建立、断开隧道并读取状态。
- **启动协调**：`StartupCoordinator` 统一编排版本检查、强制/可选更新、登录态恢复与首页导航；更新页不退出 App，版本接口失败有明确的错误状态。
- **连接状态机**：`VpnControlViewModel` 负责连接、断开、切换节点、槽位释放，以及连接后的 15 秒心跳。
- **鉴权收口**：`AuthStateService` / `JwtTokenParser` / `TokenStore` 统一处理 JWT 解析、持久化与 401 失效。
- **测试**：`FlashConnect.Tests` 覆盖版本检查、启动协调、登录门禁、订阅天数、Token 解析等，`dotnet test` 共 141 项通过。

## 技术栈

.NET 8 · .NET MAUI · Android 7+（API 24）· WireGuard Android Tunnel · xUnit

## 快速开始

```bash
# 还原依赖
dotnet restore FlashConnect/FlashConnect.csproj

# 运行测试
dotnet test FlashConnect.Tests/FlashConnect.Tests.csproj

# 构建 Android（Debug）
export ANDROID_HOME=/path/to/android-sdk   # Windows PowerShell: $env:ANDROID_HOME="..."
dotnet build FlashConnect/FlashConnect.csproj -f net8.0-android -c Debug
```

Release 构建、签名、后端配置与上线步骤见 [客户端部署指南](docs/deployment-client.md)。

## 仓库结构

```
FlashConnect/                  MAUI 应用（Views / ViewModels / Services / Platforms/Android）
FlashConnect.Tests/            纯逻辑单元测试（net8.0）
WireGuardTunnelBinding/        Android Binding Library + tunnel.aar
docs/deployment-client.md      客户端部署指南
THIRD-PARTY-NOTICES.md         第三方组件与许可证
```

## 说明

- 仓库中的 API 地址为占位符 `https://api.example.com`，部署时替换为自己的后端地址。
- `WireGuardTunnelBinding/Jars/tunnel.aar` 为 WireGuard 官方 Android 隧道库（GPLv2），许可见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
- 项目用于展示客户端架构与工程实践；生产部署请自行准备域名、证书、后端、VPS 与签名密钥。

## 声明

本项目为个人技术作品，仅供学习与参考。如需实际部署，请自行评估所在国家/地区的法律与合规要求，并承担相应责任。

`WireGuardTunnelBinding/Jars/tunnel.aar` 等第三方组件遵循其各自许可证，详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
