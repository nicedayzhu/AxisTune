# AxisTune 1.0.1

**Windows 10 / 11 x64** · 简体中文 · 便携版

本版修复 Raw Accel 卸载后仍显示「驱动已连接」的问题，增加正式版更新提示，并将开发者信息和反馈渠道集中到设置中。

## 本次更新

- **驱动管理**　运行官方卸载器后重新读取系统状态。等待 Windows 重启时显示「卸载待重启」，隐藏重复安装与卸载入口，暂停写入和登录恢复。
- **更新提示**　发现新正式版时，标题栏显示一个可关闭的版本提示。测量时自动隐藏，点击 × 可忽略该版。支持手动检查和关闭自动检查，不自动下载安装。
- **开发者与赞助**　在「设置与关于」中查看开发者主页、项目版本和问题反馈入口。可通过爱发电或 Ko-fi 自愿赞助，所有功能均可免费使用。

## 下载与校验

| 文件 | 用途 |
| --- | --- |
| **`AxisTune-v1.0.1-win-x64.zip`** | Windows 便携版。完整解压后运行 `AxisTune.exe`，只读体验可运行 `Preview.cmd` |
| `AxisTune-v1.0.1-source.zip` | 源码、测试、构建脚本及文档 |
| `SHA256SUMS.txt` | 核对上述两个压缩包的 SHA-256 摘要 |

## 从 1.0.0 升级

退出旧版，将便携包解压到新目录。普通模式沿用本地方案与偏好，无需为升级 AxisTune 重装驱动。启用过「登录时恢复角度」的用户，请先在原目录关闭该选项，确认新版本可用后再重新启用。

如果已运行卸载器，请先保存工作并选择 Windows「重新启动」。重启后再打开驱动管理确认状态。

## 运行环境

需要 [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) 和 [Visual C++ v14 x64 运行库](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist)。测量、预览和保存方案无需安装驱动。系统级校准依赖 [Raw Accel v1.7.1](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1)。

随附驱动保留微软签名，主程序与上游安装器未签名。驱动写入、撤销和重启后的状态转换以模拟设备验证，实际游戏手感仍需实机确认。

[使用指南](INSTALLATION.md) · [高级调校](TUNING.md) · [验证记录](VALIDATION.md) · [反馈问题](https://github.com/nicedayzhu/AxisTune/issues)
