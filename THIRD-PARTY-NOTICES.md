# Third-Party Notices

本仓库包含或依赖以下第三方组件。它们分别遵循各自的许可证，不改变本仓库自有代码的许可。

## WireGuard for Android tunnel library (`tunnel.aar`)

| 项 | 内容 |
|----|------|
| 文件 | `WireGuardTunnelBinding/Jars/tunnel.aar` |
| 来源 | WireGuard for Android 官方隧道库（`com.wireguard.android:tunnel`）|
| 上游 | https://git.zx2c4.com/wireguard-android/ |
| Maven | https://repo1.maven.org/maven2/com/wireguard/android/tunnel/ |
| 许可证 | GNU General Public License v2.0（GPLv2）|
| 许可证全文 | [LICENSE-GPL-2.0.txt](LICENSE-GPL-2.0.txt) |

说明：

- 该 AAR 为第三方预编译产物，包含 `classes.jar` 与 `jni/*/libwg*.so`，仓库内置它是为了让 `WireGuardTunnelBinding` 开箱可编译。
- AAR 内未附带许可证文件；GPLv2 全文已放在仓库根目录，上游源码可通过上面的地址获取。
- 如果你分发基于本仓库构建的 APK，需要按 GPLv2 履行相应义务（提供许可证、源码获取方式并保留声明）。
- 本项目自有代码与上述第三方组件相互独立。

## 其他依赖

| 组件 | 许可证 |
|------|--------|
| .NET / .NET MAUI | MIT |
| xUnit | Apache-2.0 |
| coverlet | MIT |

具体版本与许可证以各自 NuGet 包内的声明为准。
