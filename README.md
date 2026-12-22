# AxisTune

[下载 AxisTune 1.0.0 · Windows x64](https://github.com/nicedayzhu/AxisTune/releases/download/v1.0.0/AxisTune-v1.0.0-win-x64.zip) · [发行说明与校验值](https://github.com/nicedayzhu/AxisTune/releases/tag/v1.0.0) · [高级调校图解](docs/TUNING.md) · [玩家指南](PLAYER-GUIDE.txt)

给习惯横向拉枪的玩家用的鼠标角度校准工具。用平时的握姿左右横移，先看实测轨迹，再比较校准预览。测量、存方案、看曲线都可以在没有 Raw Accel 驱动的电脑上完成。

![实测轨迹与角度预览](docs/images/light.png)

截图来自 WPF 窗口，使用模拟设备和测试轨迹。[首次启动](docs/images/start.png) · [测量中](docs/images/live.png) · [深色预览](docs/images/dark.png) · [实现说明](docs/ARCHITECTURE.md) · [验证记录](docs/VALIDATION.md)

## 开始测量

适用于 Windows 10 / 11 x64。下载 `AxisTune-v1.0.0-win-x64.zip`，核对 [SHA-256](https://github.com/nicedayzhu/AxisTune/releases/download/v1.0.0/SHA256SUMS.txt)，完整解压到新目录。

- **只想体验**，打开 `Preview.cmd` 或运行 `AxisTune.exe --preview`。体验模式关闭安装、写入、撤销和登录恢复，使用独立的本地方案目录。
- **日常使用**，打开 `AxisTune.exe`。启动时不会安装驱动。即使没有驱动，也能保存角度和高级调校方案。

1. 选择鼠标或保持自动识别。点轨迹区或按空格，向左、向右各滑 3 次，每次约 8–15 厘米。移动时不必按住鼠标键。
2. 「连续」模式在测量区内隐藏并限制指针。看到稳定后，右键、空格或 Esc 暂停。点轨迹区继续，清空后重新测。「快速」模式会在满足稳定条件后自动停止。
3. 点「采用」看蓝色预览，或在 −45° 至 +45° 之间按 0.1° 微调。可复制结果，或在「我的方案」中保存最多 24 个命名角度。
4. 如需让角度在系统生效，在普通模式下通过「驱动管理」安装随附的官方 Raw Accel 驱动，然后手动重启 Windows。若已有其他版本，请先核对下方依赖说明。
5. 选定鼠标，检查硬件 ID、原角度和目标角度，再确认「应用到鼠标」。等约一秒，看到核对成功的提示后复测。

例如向右移动时，轨迹向下偏了 6.7°，原角度为 0°，预览值就是 −6.7°。如果已经设置了 −6.7°，又测出 +0.5°，新值是 −7.2°。

## 高级调校

**只想修正横移偏角，留在首页即可。** 如果慢速瞄准合适、快速转身不够远，可以试「自然」曲线。上下微调过快则可以试「纵横比」。[图解指南](docs/TUNING.md)里有两个可以照做的离线练习。

**把鼠标停在参数名、输入框或单位上**，就能看到它的用途、调大和调小的影响、默认值和 CS2 例子。选项也有各自的说明。键盘选中控件后按 `F1` 查看，按 `Esc` 收起。

![纵横比的说明和 CS2 示例](docs/images/help-ratio.png)

**「离线预览」和联网状态无关。** 标题旁会标明具体原因，比如未安装驱动、驱动未就绪或尚未选择鼠标。悬停或点击这行状态可以查看下一步。预览和保存都不会改变桌面或游戏里的鼠标手感。「只读体验」还会关闭安装和写入入口。

点击工具栏「高级调校」进入第二页，修改参数后先看右侧响应图。点「保存方案」可保存 16 组命名调校。调校方案不含旋转角度和设备标识，可在载入后重新核对设备参数。

[分轴调校](docs/images/tuning.png) · [深色模式下的角度吸附说明](docs/images/help-snap-dark.png) · [离线原因](docs/images/help-offline.png)

| 页面 | 可以调什么 |
| --- | --- |
| 加速曲线 | 关闭、线性、经典、自然、同步、幂函数、跳变、查找表。整体或 X / Y 分开。按模式显示阈值、上限、增益等选项。 |
| 灵敏度 | 基础倍率、纵横比、左/右和上/下倍率、角度吸附、输入速度上限。 |
| 方向与平滑 | 两轴输入和输出权重、整体速度的 Lp 范数，以及输入、倍率和输出的平滑半衰期。 |
| 设备 | DPI 归一化、回报率、采样间隔，或暂停这只鼠标的 Raw Accel 处理。 |

[响应图](docs/images/response.png)由官方计算库生成。可查看灵敏度、速度和增益，切换方向与速度范围，移动鼠标读取曲线数值。图中排除了时间平滑与旋转。设置真实 DPI 后，基础倍率会再乘以 `1000 / 设备 DPI`。回报率只参与间隔估算，不改硬件。

普通模式下确认「应用调校」会保留已生效角度，确认首页的「应用到鼠标」也会保留原有调校。暂停设备处理会临时停用旋转在内的全部修正。设备变更后请返回首页刷新。

## 适用范围

- 适合需要修正自然握姿偏差、原厂软件缺少旋转功能的相对位移鼠标。程序利用 [Raw Accel 的输入旋转](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/common/rawaccel.hpp#L284-L340)，不改鼠标固件。设置作用于该设备在 Windows 中的相对输入，也会影响桌面和其他程序。
- 建议角度反映本次动作、握姿与鼠标共同造成的偏移，不能直接测出鼠标内部传感器的物理安装角。手腕动作、角度吸附、非等比缩放和其他驱动都会影响结果。
- 默认配置或共享配置会复制成设备专用配置。原有 DPI、回报率和曲线参数继续保留。Raw Accel 识别为同一个设备 ID 的鼠标会共用设置。
- 绝对定位、部分虚拟机和远程桌面输入无法测量。请遵守游戏、平台和赛事规则。项目不承诺任何反作弊系统的兼容性。
- [1.0.0 的验证记录](docs/VALIDATION.md)包含 283 项自动检查。写入与撤销使用模拟设备，实际驱动读写和游戏中的手感仍待实机验证。
- 没有账号、遥测或后台常驻服务。只处理前台测量所需的位移，不保存原始轨迹。角度方案、调校方案、偏好和配置备份保存在 `%LOCALAPPDATA%\AxisTune`。只读体验使用该目录下的 `Preview` 子目录。驱动工作独立于窗口。

## 恢复原状

「撤销应用」最多可以逐步恢复 12 次连续修改，包括角度、调校和原有配置关联。驱动被其他程序改动后，旧撤销会停止生效。想单独取消旋转，也可以「归零」并应用。

重启 Windows 后驱动默认不恢复上一次的角度。可选的「登录时恢复角度」只会在目标设备已连接、驱动为出厂默认配置时写入已记住的单个角度。它默认关闭，高级调校需要手动载入和应用。修改记忆角度、移动或删除便携文件夹前请先关闭此选项。要彻底移除驱动，请使用「驱动管理」里的官方卸载程序，之后重启 Windows。

## 依赖与来源

- 运行程序需要 [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) 和 [Microsoft Visual C++ v14 x64 运行库](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist)。后者可从[微软直链](https://aka.ms/vs/17/release/vc_redist.x64.exe)获取。
- 随包提供 [Raw Accel v1.7.1](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1) 中未经改动的接口、安装器、卸载器及驱动。此包驱动接口版本为 1.7.0。需要升级其他版本时，请遵循对应版本的[官方安装说明](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/doc/Guide.md#installation)。请勿同时运行会写入 Raw Accel 的其他管理工具。
- 驱动文件 `rawaccel.sys` 有微软硬件兼容性签名。AxisTune 主程序和上游安装器没有代码签名。核对文件来源及独立公布的 SHA-256 后再使用。系统策略阻止加载时，请保留系统安全设置并停止安装。

## 从源码构建

复现本次发行包请使用 `v1.0.0` 标签或 [1.0.0 源码包](https://github.com/nicedayzhu/AxisTune/releases/download/v1.0.0/AxisTune-v1.0.0-source.zip)。

需要 Windows x64、.NET SDK 10、.NET Framework 4.8 Developer Pack、上述运行库和 PowerShell。使用发行时已验证的图标。只有重新绘制图标时才需要运行 `tools\Icon.ps1`。

```powershell
.\tools\Prepare.ps1
dotnet build AxisTune.sln -c Release -warnaserror
.\tests\AxisTune.Tests\bin\Release\net48\AxisTune.Tests.exe .build\qa
.\tools\Release.ps1
```

也可直接运行 `.\tools\Release.ps1 -Archive C:\Downloads\RawAccel_v1.7.1.zip` 指定已下载的官方包。本版生成物位于 `dist\AxisTune-v1.0.0`。脚本核对原版压缩包和签名、构建程序、运行测试，并按固定清单分别打包。整个过程不会安装驱动或写入本机鼠标设置。

## 许可与致谢

连续测量和右键暂停等交互参考了 [Mouse Tester Pro](https://mouse-tester-pro.netlify.app/)。采样、绘图和估计算法在 WPF 中独立实现，运行时不连接该网站。高级选项参照 [Raw Accel 官方指南](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/doc/Guide.md)。

AxisTune 是独立的第三方项目，按 [MIT](LICENSE) 发布。Raw Accel 及 Newtonsoft.Json 保留各自版权和许可。分发时请同时保留 [Raw Accel 许可](licenses/RawAccel.txt) 和 [Newtonsoft.Json 许可](licenses/Newtonsoft.Json.txt)。
