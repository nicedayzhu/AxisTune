# AxisTune

**给习惯横向拉枪的玩家，一个可以先测再调的鼠标角度工具。**

在鼠标垫上自然地左右往返三次，AxisTune 会显示横移轨迹和偏移角度。采用建议后，蓝线会预览调整结果。你可以直接输入角度，也可以先存成方案，第二天再比较。

![AxisTune 浅色界面](docs/images/light.png)

上图由实际 WPF 窗口渲染，使用模拟设备和测试轨迹。[深色预览](docs/images/dark.png) · [首次启动](docs/images/start.png) · [玩家指南](PLAYER-GUIDE.txt) · [实现说明](docs/ARCHITECTURE.md) · [测试与发布](docs/VALIDATION.md)

## 下载和使用

这是 Windows 10 / 11 x64 的 **1.0.0 RC 1 候选版**。选择 `AxisTune-v1.0.0-rc.1-win-x64.zip`，完整解压，打开 `AxisTune.exe`。启动程序、测量和调整预览都不会安装驱动。

1. 选择鼠标或保持自动识别。按空格，用平时的握法左右往返三次，每次横移约 8–15 厘米。按 Esc 可取消。
2. 等待结果稳定。选择「采用」预览，或在 −45° 至 +45° 之间按 0.1° 微调。「我的方案」最多保存 24 个命名角度。
3. 想让角度生效时，再通过「驱动管理」安装随附的官方 Raw Accel 驱动。安装完成后手动重启 Windows。已装其他版本的用户请先核对后文说明。
4. 选择鼠标，载入方案，检查原角度、设备 ID 和新角度，再确认「应用到鼠标」。约一秒后，程序核对驱动回读。用同样的姿势复测，观察剩余偏移。

例如向右移动时，轨迹向下偏了 6.7°，原角度为 0°，预览值就是 −6.7°。如果已经设置了 −6.7°，又测出 +0.5°，新值是 −7.2°。

## 适用范围

- 适合需要修正自然握姿偏差、原厂软件缺少旋转功能的相对位移鼠标。程序利用 [Raw Accel 的输入旋转](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/common/rawaccel.hpp#L284-L340)，不改鼠标固件。设置作用于该设备在 Windows 中的相对输入，也会影响桌面和其他程序。
- 建议角度反映本次动作、握姿与鼠标共同造成的偏移，不能直接测出鼠标内部传感器的物理安装角。手腕动作、角度吸附、非等比缩放和其他驱动都会影响结果。
- 默认配置或共享配置会复制成设备专用配置。原有 DPI、回报率和曲线参数继续保留。Raw Accel 识别为同一个设备 ID 的鼠标会共用设置。
- 绝对定位、部分虚拟机和远程桌面输入无法测量。请遵守游戏、平台和赛事规则。项目不承诺任何反作弊系统的兼容性。
- 没有账号、遥测或后台常驻服务。只处理前台测量所需的位移，不保存原始轨迹。角度方案、偏好和配置备份保存在 `%LOCALAPPDATA%\AxisTune`。驱动工作独立于窗口。

## 恢复原状

「撤销应用」最多可以逐步恢复 12 次连续修改，包括原有配置关联。驱动被其他程序改动后，旧撤销会停止生效。想单独取消旋转，也可以「归零」并应用。

重启 Windows 后驱动默认不恢复上一次的角度。可选的「登录时恢复角度」只会在目标设备已连接、驱动为出厂默认配置时写入已记住的单个角度。它默认关闭。修改记忆角度、移动或删除便携文件夹前请先关闭此选项。要彻底移除驱动，请使用「驱动管理」里的官方卸载程序，之后重启 Windows。

## 依赖与来源

- 运行程序需要 [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) 和 [Microsoft Visual C++ v14 x64 运行库](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist)。后者可从[微软直链](https://aka.ms/vs/17/release/vc_redist.x64.exe)获取。
- 随包提供 [Raw Accel v1.7.1](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1) 中未经改动的接口、安装器、卸载器及驱动。此包驱动接口版本为 1.7.0。需要升级其他版本时，请遵循对应版本的[官方安装说明](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/doc/Guide.md#installation)。请勿同时运行会写入 Raw Accel 的其他管理工具。
- 驱动文件 `rawaccel.sys` 有微软硬件兼容性签名。AxisTune 主程序和上游安装器没有代码签名。核对文件来源及独立公布的 SHA-256 后再使用。系统策略阻止加载时，请保留系统安全设置并停止安装。

## 从源码构建

需要 Windows x64、.NET SDK 10、.NET Framework 4.8 Developer Pack、上述运行库和 PowerShell。使用发行时已验证的图标。只有重新绘制图标时才需要运行 `tools\Icon.ps1`。

```powershell
.\tools\Prepare.ps1
dotnet build AxisTune.sln -c Release -warnaserror
.\tests\AxisTune.Tests\bin\Release\net48\AxisTune.Tests.exe .build\qa
.\tools\Release.ps1
```

也可直接运行 `.\tools\Release.ps1 -Archive C:\Downloads\RawAccel_v1.7.1.zip` 指定已下载的官方包。生成物位于 `dist`。脚本核对原版压缩包和签名、构建程序、运行测试，并按固定清单分别打包。整个过程不会安装驱动或写入本机鼠标设置。

## 许可

AxisTune 是独立的第三方项目，按 [MIT](LICENSE) 发布。Raw Accel 及 Newtonsoft.Json 保留各自版权和许可。分发时请同时保留 [Raw Accel 许可](licenses/RawAccel.txt) 和 [Newtonsoft.Json 许可](licenses/Newtonsoft.Json.txt)。
