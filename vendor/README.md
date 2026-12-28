# Raw Accel 组件来源与核验

AxisTune 使用 [Raw Accel v1.7.1 官方 Release](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1) 中的 Windows x64 文件。构建脚本从 [RawAccel_v1.7.1.zip](https://github.com/RawAccelOfficial/rawaccel/releases/download/v1.7.1/RawAccel_v1.7.1.zip) 提取以下 5 个原件，原样嵌入 `AxisTune.exe`。AxisTune 不编译 Raw Accel 的 C++ 源码。

| 官方 ZIP 中的文件 | 用途 |
| --- | --- |
| `RawAccel/driver/rawaccel.sys` | 鼠标输入驱动 |
| `RawAccel/wrapper.dll` | 读取、计算和应用鼠标配置 |
| `RawAccel/Newtonsoft.Json.dll` | JSON 读写 |
| `RawAccel/installer.exe` | 官方安装工具 |
| `RawAccel/uninstaller.exe` | 官方卸载工具 |

本目录只跟踪说明与[版本及 SHA-256 清单](rawaccel.lock.json)。构建时生成的 DLL、EXE 和 SYS 不提交到 Git。比对时请选择上游 Release 附件，仓库源码压缩包和 `signed/x64` 目录不能代替该附件。

## 核对下载的 AxisTune

在 Windows 上解压 [AxisTune 源码包](https://github.com/nicedayzhu/AxisTune/releases/latest)，使用 PowerShell 7 打开含有 `tools` 和 `vendor` 的目录。将下方两个路径替换为你下载的便携包和官方原包。可以直接指定解压后的 `AxisTune.exe`。

```powershell
.\tools\Verify-RawAccel.ps1 -AxisTune "D:\Downloads\AxisTune-v1.0.4-win-x64.zip" -Archive "D:\Downloads\RawAccel_v1.7.1.zip"
```

省略 `-Archive` 时，脚本会复用 `.build` 下经校验的原包。没有缓存时才从 Raw Accel 官方 Release 下载。脚本会逐项输出 `MATCH`，全部通过后显示 `5/5`。任何不一致都会报错并停止。

- [核验脚本](../tools/Verify-RawAccel.ps1) 直接读取 .NET 资源表，逐字节比较 5 个组件与 3 份内置许可。它不会启动 AxisTune，也不会运行安装或卸载工具。
- 脚本把已核对的官方 `rawaccel.sys` 临时写入系统临时目录，调用 Windows 检查微软签名后删除。此签名只属于驱动，不涵盖 AxisTune 或安装工具。
- 传入 1.0.4 起的便携 ZIP 时，还会检查 `README.txt` 是否含三份完整许可。只传入 EXE 时不检查旁边的文件。核验组件无法替代对主程序本身的审查。

## 独立核对官方原包

不运行本项目的脚本，也可以用以下命令计算原包的摘要，和 [GitHub 发布记录](https://api.github.com/repos/RawAccelOfficial/rawaccel/releases/tags/v1.7.1) 中对应附件的 `digest` 对照。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\RawAccel_v1.7.1.zip
```

```text
770fe3ae0919ca3c4d412f58c985eb27f5434decad809f7e8206de4e8852eec4  RawAccel_v1.7.1.zip
```

各文件的 SHA-256 见[发行依赖](../docs/ARCHITECTURE.md#发行依赖)。Raw Accel 的[许可原文](../licenses/RawAccel.txt)取自官方 ZIP 中的 `RawAccel/LICENSE`。另见 [Newtonsoft.Json 许可](../licenses/Newtonsoft.Json.txt)和 [AxisTune 许可](../LICENSE)。
