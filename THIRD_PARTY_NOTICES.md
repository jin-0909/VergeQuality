# 第三方版权与许可

VergeQuality 4.2.1 的原创部分采用 [MIT 许可证](LICENSE)。以下组件、服务和标识的权利归各自权利人所有。项目许可证不改变它们的条款。

## 随源码提供的第三方材料

- `v4/ChineseSimplified.isl` 来自 [Inno Setup Chinese Simplified Translation](https://github.com/kira-96/Inno-Setup-Chinese-Simplified-Translation)。Copyright (c) 2019 - 2020 kirakira。保留文件中的原作者信息及 [MIT 许可全文](v4/ChineseSimplified-LICENSE.txt)。
- 仓库同时保留 [YamlDotNet 的 MIT 许可全文](v4/YamlDotNet-LICENSE.txt)。库本身由 NuGet 在构建时还原。

## 构建与运行依赖

| 组件 | 用途及许可说明 |
| --- | --- |
| [YamlDotNet 18.1.2](https://www.nuget.org/packages/YamlDotNet/18.1.2) | YAML 解析。Copyright (c) 2008–2014 Antoine Aubry and contributors，MIT。 |
| [.NET 10](https://dotnet.microsoft.com/) | 编译和运行。请查看实际 SDK 和运行时所附的 `LICENSE.txt`、`ThirdPartyNotices.txt`。 |
| [Microsoft.WindowsAppSDK.WinUI 2.7.2](https://www.nuget.org/packages/Microsoft.WindowsAppSDK.WinUI/2.7.2) 及其依赖 | WinUI 3 和 Windows App SDK。适用 NuGet 包内的 Microsoft 软件许可条款及第三方声明。尤其请阅读 Windows App SDK 许可第 3 节的再分发条件。 |
| [Microsoft.Windows.SDK.BuildTools 10.0.26100.9457](https://www.nuget.org/packages/Microsoft.Windows.SDK.BuildTools/10.0.26100.9457) | Windows 构建工具。适用对应 SDK 及软件包许可。 |
| [Inno Setup 6](https://jrsoftware.org/isinfo.php) | 可选的本地打包工具。感谢 Jordan Russell、Martijn Laan 及贡献者。适用 [Inno Setup 许可](https://jrsoftware.org/files/is/license.txt)。 |
| [Python](https://docs.python.org/3/license.html)、[Pillow](https://pillow.readthedocs.io/en/stable/about.html#license) | 仅用于可选的图标生成与测试。仓库未附带这些工具。 |

本仓库不分发预编译程序。若自行分发构建产物，请按实际包含的组件核对许可和通知，保留适用的版权与授权文本，并满足相应的再分发条件。构建脚本复制的许可文件不能代替这项核对。

## 外部软件和服务

[Clash Verge Rev](https://github.com/clash-verge-rev/clash-verge-rev) 和 [Mihomo](https://github.com/MetaCubeX/mihomo) 由使用者另行安装。助手通过本机接口、托盘菜单及独立进程与它们协作，仓库不包含它们的二进制文件。若另行打包这些项目，请单独核对相应版本的许可。

IPQuery、Google、OpenAI 和 Cloudflare 提供的外部服务各自适用其服务条款和隐私政策，详见[隐私说明](PRIVACY.md)。预览截图中的第三方应用名称及图标仅用于说明界面；商标、图标等权利归各自权利人所有，不表示授权、合作或背书。
