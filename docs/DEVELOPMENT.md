# 开发与构建

[项目首页](../README.md) · [安装与使用](INSTALLATION.md) · [技术原理](ARCHITECTURE.md) · [验证记录](VALIDATION.md)

AxisTune 是面向 Windows x64 的 WPF 桌面应用。界面和测量逻辑使用 C# 实现。角度应用与响应预览通过 Raw Accel 官方接口完成。仓库不包含第三方预编译驱动，构建时由准备脚本提取固定版本的依赖。

## 构建环境

| 组件 | 用途 |
| --- | --- |
| Windows 10 / 11 x64 | 构建、签名检查与 WPF 窗口测试 |
| [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) | 构建 SDK 风格的解决方案 |
| [.NET Framework 4.8 Developer Pack](https://dotnet.microsoft.com/download/dotnet-framework/net48) | 提供 `net48` 引用程序集 |
| [Visual C++ v14 x64 运行库](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist) | 加载上游 C++/CLI 接口 |
| PowerShell 7 | 运行依赖准备和打包脚本 |

版本号、目标框架和平台来自 [Directory.Build.props](../Directory.Build.props)。复现已发布的 1.0.0 时，请从 [v1.0.0 标签](https://github.com/nicedayzhu/AxisTune/tree/v1.0.0) 或[对应的源码包](https://github.com/nicedayzhu/AxisTune/releases/download/v1.0.0/AxisTune-v1.0.0-source.zip)开始。`main` 分支还包含发布后的文档更新。

## 构建与测试

以下命令均在仓库根目录执行。

```powershell
.\tools\Prepare.ps1
dotnet build AxisTune.sln -c Release -warnaserror
.\tests\AxisTune.Tests\bin\Release\net48\AxisTune.Tests.exe .build\qa
```

[Prepare.ps1](../tools/Prepare.ps1) 获取 [Raw Accel v1.7.1](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1)，校验官方 ZIP 和驱动文件的 SHA-256，并检查驱动签名。它将所需二进制文件提取到 `vendor`。已有原版 ZIP 时，可用以下命令替代第一步。

```powershell
.\tools\Prepare.ps1 -Archive .\RawAccel_v1.7.1.zip
```

生成的程序位于 `src\AxisTune\bin\Release\net48`。本地检查界面可使用 `.\src\AxisTune\bin\Release\net48\AxisTune.exe --preview`。只读实例的设置和方案保存在 `%LOCALAPPDATA%\AxisTune\Preview`。

完整测试需要交互式 Windows 桌面会话。只运行逻辑用例时，在测试命令末尾追加 `--logic-only`。可用 `--ui-only` 检查界面，或用 `--guide-only` 单独检查参数说明。测试使用模拟设备接受写入请求，不运行安装器。详见[自动回归与实机测试范围](VALIDATION.md)。

## 代码结构

| 入口 | 职责 |
| --- | --- |
| [Program.cs](../src/AxisTune/Program.cs) | 普通启动、只读体验、可选登录恢复 |
| [MouseInput.cs](../src/AxisTune/Core/MouseInput.cs) · [Calibration.cs](../src/AxisTune/Core/Calibration.cs) | 读取相对位移、横移分段、估计偏角与稳定性 |
| [Driver.cs](../src/AxisTune/Core/Driver.cs) · [Models.cs](../src/AxisTune/Core/Models.cs) | 设备选择、配置备份、回读与撤销 |
| [DriverInstallation.cs](../src/AxisTune/Core/DriverInstallation.cs) | 驱动文件、服务和鼠标过滤项的只读检测，安装与卸载前的检查 |
| [UpdateChecker.cs](../src/AxisTune/Core/UpdateChecker.cs) · [Updates.cs](../src/AxisTune/Updates.cs) | 正式版检查、偏好存储、非阻塞提示和手动检查 |
| [About.cs](../src/AxisTune/About.cs) | 开发者信息、项目链接与自愿赞助入口 |
| [Tuning.cs](../src/AxisTune/Core/Tuning.cs) · [NativeTune.cs](../src/AxisTune/Core/NativeTune.cs) | 参数校验、方案存储、原生接口与响应采样 |
| [TuningPage.cs](../src/AxisTune/TuningPage.cs) · [TuneGuide.cs](../src/AxisTune/TuneGuide.cs) · [TuningHints.cs](../src/AxisTune/TuningHints.cs) | 动态表单、参数文案、悬停和键盘帮助 |

[技术原理](ARCHITECTURE.md)记录了角度符号、建议值算法、接口调用、配置文件与备份路径，以及各版本依赖的摘要。

## 构建发行包

```powershell
.\tools\Release.ps1
```

[Release.ps1](../tools/Release.ps1) 支持与准备脚本相同的 `-Archive` 参数。脚本重新构建、执行回归测试、检查界面截图，按文件清单打包并逐项校验。产物写入 `dist\AxisTune-v<版本号>`。脚本只生成本地文件，不安装驱动，也不上传到 GitHub。

| 产物 | 内容 |
| --- | --- |
| `AxisTune\` | 解压后的便携目录，包括程序、只读启动入口、上游组件、随包指南、许可和文件摘要 |
| `AxisTune-v<版本号>-win-x64.zip` | 面向用户的完整便携包 |
| `AxisTune-v<版本号>-source.zip` | 源码、测试、脚本、文档及资源，不含第三方二进制文件 |
| `SHA256SUMS.txt` | 两个压缩包的 SHA-256 摘要 |

同一版本会复用同一输出目录。核对已发布版本时，请在独立的源码目录构建，避免覆盖留存的发行文件。新增文档或图片时，同步维护脚本的 `$sourceFiles` 清单。图标已随源码提交，只有重绘应用图标时才需要运行 [Icon.ps1](../tools/Icon.ps1)。

发布新版本时，检查首页和[使用指南](INSTALLATION.md)的直链、[发行说明](RELEASE.md)的附件名与大小。首页版本徽章读取 GitHub 的最新正式版。历史版本的说明应链接到对应版本的标签或文档提交。

## 许可与来源

AxisTune 按 [MIT 许可证](../LICENSE) 分发。重新分发上游组件时，保留 [Raw Accel](../licenses/RawAccel.txt) 和 [Newtonsoft.Json](../licenses/Newtonsoft.Json.txt) 的许可与版权声明。连续横移和右键暂停的交互参考了 [Mouse Tester Pro](https://mouse-tester-pro.netlify.app/)，测量与绘图在本项目中独立实现。
