# AxisTune 1.0.3

**Windows 10 / 11 x64** · 简体中文 · 便携版

本次更新精简了「设置与关于」和快速指南。解压后双击 `AxisTune.exe` 即可测量、预览和保存方案，无需安装驱动或切换模式。

## 下载与校验

| 文件 | 用途 |
| --- | --- |
| **`AxisTune-v1.0.3-win-x64.zip`** | Windows 便携版，仅含 `AxisTune.exe` 和 `README.txt` |
| `AxisTune-v1.0.3-source.zip` | 源码、测试、构建脚本和文档 |
| `SHA256SUMS.txt` | 核对上述两个压缩包的 SHA-256 摘要 |

## 本次更新

- **设置页**　移除「只读体验」按钮，底部保留「开发者与赞助」「使用帮助」和「许可与来源」。
- **快速指南**　按测量、预览和保存方案的顺序介绍校准流程。测试专用的只读启动方式见[开发指南](DEVELOPMENT.md#构建与测试)。

## 从 1.0.2 升级

退出旧版，将便携包解压到原来的 1.0.2 目录，替换 `AxisTune.exe` 和 `README.txt` 即可。若要更换目录且已启用「登录时恢复角度」，请先在旧版关闭此项，再到新版重新启用。

原有方案和设置会保留，无需重装兼容的 Raw Accel 驱动。从 1.0.1 或更早版本升级，请解压到新目录，避免混用旧版组件。

## 运行环境与验证范围

需要 [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) 和 [Visual C++ v14 x64 运行库](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist)。系统级校准使用 [Raw Accel v1.7.1](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1)。驱动文件保留微软签名，主程序及上游安装器未签名。

本版通过 383 项自动化检查。已在 Windows 上验证完整解压及仅保留 EXE 时的只读启动和退出。驱动写入与撤销使用模拟设备验证。

[使用指南](INSTALLATION.md) · [高级调校](TUNING.md) · [验证记录](VALIDATION.md) · [问题反馈](https://github.com/nicedayzhu/AxisTune/issues)
