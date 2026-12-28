# AxisTune 1.0.4

**Windows 10 / 11 x64** · 简体中文 · 便携版

解压后可直接阅读三份许可全文，也可以在运行 AxisTune 前，将内置驱动和其他组件与 Raw Accel 官方发行包逐个比对。本版未更改校准算法和驱动版本。

## 下载与校验

| 文件 | 用途 |
| --- | --- |
| **`AxisTune-v1.0.4-win-x64.zip`** | Windows 便携版，仅含 `AxisTune.exe` 和 `README.txt` |
| `AxisTune-v1.0.4-source.zip` | 源码、组件清单、核验脚本、测试和文档 |
| `SHA256SUMS.txt` | 核对上述两个压缩包的 SHA-256 摘要 |

## 本次更新

- **随包许可**　`README.txt` 开头保留快速指南，末尾附上 Raw Accel、Newtonsoft.Json 和 AxisTune 的原始版权声明与许可全文。程序内仍可从「设置与关于 → 许可与来源」查看。
- **官方组件核验**　[核验工具](../vendor/README.md)支持直接读取便携 ZIP 或 EXE，逐字节比对来自官方发行包的五个文件，并检查驱动的微软签名。无需启动程序或安装驱动。

## 从 1.0.3 升级

使用 1.0.2 或 1.0.3 时，退出旧版并替换原目录中的 `AxisTune.exe` 和 `README.txt` 即可。若要更换目录且已启用「登录时恢复角度」，请先在旧版关闭此项，再到新版重新启用。

原有方案和设置会保留，无需重装兼容的 Raw Accel 驱动。从 1.0.1 或更早版本升级，请解压到新目录，避免混用旧版组件。

## 运行环境与验证范围

需要 [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) 和 [Visual C++ v14 x64 运行库](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist)。系统级校准使用 [Raw Accel v1.7.1](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1)。驱动文件保留微软签名，主程序及上游安装器未签名。

本版通过 383 项应用检查及独立的发行包核验。已在 Windows 上验证全新解压、单独运行 EXE 和覆盖升级后的只读启动与退出。驱动写入与撤销使用模拟设备验证。

[使用指南](INSTALLATION.md) · [高级调校](TUNING.md) · [验证记录](VALIDATION.md) · [问题反馈](https://github.com/nicedayzhu/AxisTune/issues)
