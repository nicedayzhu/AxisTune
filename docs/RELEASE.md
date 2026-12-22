# AxisTune 1.0.0

**Windows 10 / 11 x64** · 简体中文 · 便携版

AxisTune 根据鼠标横移轨迹计算建议校准角度，支持以 0.1° 为步长微调。测量、预览和保存方案均无需安装驱动。

| 下载 | 内容 | 大小 |
| --- | --- | ---: |
| [**Windows x64 便携版**](https://github.com/nicedayzhu/AxisTune/releases/download/v1.0.0/AxisTune-v1.0.0-win-x64.zip) | 常规启动 `AxisTune.exe`，只读体验 `Preview.cmd` | 586.7 KiB |
| [源码包](https://github.com/nicedayzhu/AxisTune/releases/download/v1.0.0/AxisTune-v1.0.0-source.zip) | 项目源码、构建脚本、测试与文档 | 928.8 KiB |
| [SHA-256 校验文件](https://github.com/nicedayzhu/AxisTune/releases/download/v1.0.0/SHA256SUMS.txt) | 校验上述两个 ZIP 文件 | 187 B |

## 版本要点

- **角度校准**　支持连续与快速测量，可在同一视图对比横移轨迹与校准预览。
- **高级调校**　提供 7 种加速曲线，支持分别调整水平和垂直方向。34 个数值参数均附调节说明与 CS2 示例，悬停或按 `F1` 查看。
- **设备状态**　离线预览会显示具体原因。悬停在不可用的「应用调校」按钮上，可查看当前限制和处理方法。

## 运行要求与限制

运行程序需要 [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) 和 [Visual C++ v14 x64 运行库](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist)。系统级校准依赖 [Raw Accel v1.7.1](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1)，首次安装驱动后需重启 Windows。

随附驱动保留微软签名，主程序与上游安装器未签名。本版通过 283 项自动检查。驱动写入与撤销使用模拟设备验证，实际驱动读写和游戏手感仍待实机验证。

[使用指南](INSTALLATION.md) · [调校图解](TUNING.md) · [验证记录](VALIDATION.md) · [完整变更](https://github.com/nicedayzhu/AxisTune/compare/v1.0.0-rc.2...v1.0.0)
