# 第三方版权与许可

VergeQuality 4.4.0 的原创部分采用 [MIT 许可证](LICENSE)。以下组件、服务和标识的权利归各自权利人所有。项目许可证不改变它们的条款。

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

## 界面图标

`v4/Artwork` 仅包含离线图形资源。转换脚本为 `checks/artwork.cjs`，常规构建无需 Node.js。

- 地区图标：[flag-icons](https://github.com/lipis/flag-icons)，npm `flag-icons@7.10.0`，MIT，Copyright (c) 2013 Panayiotis Lipiridis。
- AI 图标：[Lobe Icons](https://github.com/lobehub/lobe-icons)，npm `@lobehub/icons-static-svg@1.107.0`，MIT，Copyright (c) 2023 LobeHub。
- 其他平台图标：[Simple Icons](https://github.com/simple-icons/simple-icons)，npm `simple-icons@13.21.0`，[CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)。品牌标识仅供辨识对应服务，商标权归各自权利人。

以下许可适用于上列两套 MIT 图标：

> MIT License
>
> Copyright (c) 2013 Panayiotis Lipiridis
>
> Copyright (c) 2023 LobeHub
>
> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## 外部软件和服务

[Clash Verge Rev](https://github.com/clash-verge-rev/clash-verge-rev) 和 [Mihomo](https://github.com/MetaCubeX/mihomo) 由使用者另行安装。助手通过本机接口、托盘菜单及独立进程与它们协作，仓库不包含它们的二进制文件。若另行打包这些项目，请单独核对相应版本的许可。

IPQuery、Google、OpenAI、Cloudflare 和[内置平台](docs/4.3.md)提供的外部服务各自适用其服务条款和隐私政策，详见[隐私说明](PRIVACY.md)。预览截图中的第三方应用名称及图标仅用于说明界面；商标、图标等权利归各自权利人所有，不表示授权、合作或背书。
