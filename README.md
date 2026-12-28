# Verge 优选 · VergeQuality

Windows 上的 Clash Verge Rev 辅助工具。通过托盘面板查看代理流量、切换地区和控制系统代理与 TUN。使用 C#、WinUI 3 和 .NET 10 开发，当前版本 **4.1.0**。本项目独立于 Clash Verge Rev。

> **仅发布源码。** 本仓库不提供安装包、便携版或其他预编译程序。GitHub 的 “Download ZIP” 下载的是源代码。第三方构建未经本项目维护者验证。

[使用风险与免责声明](DISCLAIMER.md) · [隐私与数据说明](PRIVACY.md) · [MIT 许可证](LICENSE) · [第三方声明](THIRD_PARTY_NOTICES.md)

| 快捷面板 | 应用连接 |
| :---: | :---: |
| ![快捷面板，模拟数据](docs/quick.png) | ![应用连接，模拟数据](docs/connections.png) |

[节点评分预览](docs/scores.png) · [防误触提醒预览](docs/guard.png)

## 功能

- 按地区或跨订阅选线。全部节点提供综合、低延迟和手动入口。可搜索线路、查看未评分原因、分项得分和最近的切换记录。
- 先按健康情况初筛，再轮测下载和 UDP。默认每天共享 32 MiB 下载额度，可在设置中调整或关闭。助手固定的线路失效时，先复测，再尝试同组备用线路。
- 管理期间检测系统代理、TUN、模式及主策略的外部变化，提示接受或恢复。Clash 原有开关仍可操作。
- 单击托盘图标查看出口 IP、节点、评分和实时速率。点击外部或按 Esc 收起。
- 按应用和域名查看活动连接。在「全部」视图下，以系统强调色标出使用代理的应用。
- 正常退出时解除助手固定的节点，保留用户手动选择。可通过软件设置或 Windows「已安装的应用」卸载。

## 使用前

推荐 Windows 11 x64、Clash Verge Rev 2.6.0、Mihomo 1.19.35。请先在 Clash 中导入并选中远程订阅。系统代理和 TUN 联动依赖 Clash 2.6 的托盘菜单；变更菜单布局、语言或版本可能影响兼容性。

**正常启动可能自动备份并替换 Clash 全局脚本、切换线路。** 请先阅读[使用说明](v4/使用说明.txt)，独立备份配置并确认拥有管理权限。生成的脚本可能包含节点凭据，请勿在 Issue 中粘贴。如仅查看界面，可使用下方的模拟预览命令。

应用通过本地命名管道查询 Mihomo；测速和出口查询会访问 Cloudflare、gstatic 和 IPQuery 等外部服务，并消耗流量。界面截图使用模拟数据。仓库不包含订阅、个人配置或运行记录。

## 从源码构建

在 Windows x64 上安装 PowerShell 7 和 .NET 10 SDK。脚本使用 `%LOCALAPPDATA%\VergeDev\dotnet` 下的 SDK；若安装位置不同，请调整 `v4/dev.ps1` 和 `v4/build.ps1` 中的 `DOTNET_ROOT`。首次构建需要连接 NuGet。

在仓库根目录执行：

```powershell
pwsh -File .\v4\dev.ps1 build -c Release
pwsh -File .\v4\preview.ps1
```

图标已随源码提供，常规构建无需 Python。仓库保留用于本地构建的 Inno Setup 脚本，详见[构建与验证](v4/构建与验证.txt)。本地产物不会自动发布到 GitHub。

## 测试

`checks` 包含内核集成测试、安装测试及 UI 预览检查。部分测试要求本机安装并运行 Clash，或使用特定的旧版环境。运行前请查看[构建与验证](v4/构建与验证.txt)及对应脚本的前置条件。

## 许可

项目原创代码及随附文档采用 [MIT 许可证](LICENSE)。复制或分发软件或其实质部分时，须保留版权及许可声明。MIT 允许商业使用和再分发；本仓库仅发布源码是维护者的发布选择。第三方材料、依赖及标识见[第三方声明](THIRD_PARTY_NOTICES.md)。
