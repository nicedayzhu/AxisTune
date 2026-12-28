# AxisTune 1.0.2

**Windows 10 / 11 x64** · 简体中文 · 便携版

Windows 便携包只保留 `AxisTune.exe` 和 `README.txt`。解压后双击主程序即可使用，也可以单独保留 EXE。测量、预览和保存方案无需安装驱动。

## 下载与校验

| 文件 | 用途 |
| --- | --- |
| **`AxisTune-v1.0.2-win-x64.zip`** | Windows 便携版，内含主程序和快速指南 |
| `AxisTune-v1.0.2-source.zip` | 源码、测试、构建脚本和文档 |
| `SHA256SUMS.txt` | 核对上述两个压缩包的 SHA-256 摘要 |

## 本次更新

- **简化便携包**　从 13 个文件精简为 2 个，直接放在压缩包根目录。首次启动会在本地用户目录准备运行库，不向程序旁写入文件。只有确认安装或卸载驱动后，才会展开相应工具。
- **只读体验**　按住 <kbd>Shift</kbd> 启动，或在「设置与关于」中点击「只读体验」。原有的 `--preview` 参数仍可用。体验窗口不会安装驱动或应用配置。
- **离线许可**　在「设置与关于 → 许可与来源」中查看 AxisTune、Raw Accel 和 Newtonsoft.Json 的完整许可及项目来源。

## 从 1.0.1 升级

如果已启用「登录时恢复角度」，请先在旧版关闭该选项。退出旧版，将新便携包解压到新目录，打开 `AxisTune.exe`，确认设备与方案后再按需启用登录恢复。

原有方案和设置会保留，无需重装兼容的 Raw Accel 驱动。请勿从旧目录复制 DLL、驱动文件、配置或启动脚本。

## 运行环境与验证范围

需要 [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) 和 [Visual C++ v14 x64 运行库](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist)。系统级校准使用 [Raw Accel v1.7.1](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1)。驱动文件保留微软签名，主程序及上游安装器未签名。

本版通过 383 项自动化检查。已在 Windows 上验证完整解压及仅保留 EXE 时的只读启动和退出。驱动写入与撤销使用模拟设备验证。

[使用指南](INSTALLATION.md) · [高级调校](TUNING.md) · [验证记录](VALIDATION.md) · [问题反馈](https://github.com/nicedayzhu/AxisTune/issues)
