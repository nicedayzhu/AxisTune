# 实现与边界

## 输入与测量

`Core/MouseInput.cs` 注册当前进程的鼠标 Raw Input。只在测量期间接收前台 `WM_INPUT` 位移，忽略键盘、空设备、绝对坐标和无位移报告。64 位 `RAWINPUTHEADER` 占 24 字节，鼠标包占 48 字节。设备变化通过 `WM_INPUT_DEVICE_CHANGE` 触发重新枚举。参考微软的 [RAWINPUT](https://learn.microsoft.com/windows/win32/api/winuser/ns-winuser-rawinput) 和 [RAWMOUSE](https://learn.microsoft.com/windows/win32/api/winuser/ns-winuser-rawmouse)。

`Core/Calibration.cs` 在一次测量中锁定首个匹配的设备句柄。开头 140 毫秒留给点击后的稳定动作。横向反转或静止 280 毫秒会分割单程。每次至少积累 120 个横向计数，并检查回折、陡度与弯曲程度。长轨迹在内存中降采样。单次会话最长 45 秒，最多取 12 次有效横移。

每条轨迹按水平位移均匀重采样成 65 点，去掉首尾各 5 点后进行最小二乘拟合。保留斜率与角度，按中位数和绝对中位差剔除离群值。分别取向左、向右的角度中位数，再等权平均。稳定条件如下。

- 至少 6 次有效横移，至少 5 条轨迹参与估计，且参与比例不低于 75%。
- 每个方向至少 2 条参与估计，双向中位数相差不超过 3°。
- 相对估计角度的均方根偏差不超过 1.8°。

这些阈值是产品经验值。相同环境下多次测量能帮助区分握姿变化与持续的偏移。屏幕坐标 X 向右、Y 向下，正角度顺时针。设驱动当前角度为 θ，测到的剩余偏移为 α，建议值为 `round(θ − α, 1)`。绘图预览仅旋转 `草稿值 − θ`。测量包含已生效的驱动变换，不能把建议值再与旧值相加。角度吸附或非等比设置可能破坏这个几何假设，因此这类配置会暂停自动建议。

## 官方接口

固定版本 [v1.7.1](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1)，对应代码提交 `53a721345617a1e29f3a16750cbdf807040cf44e`。软件使用 .NET Framework 4.8、WPF 和官方 x64 C++/CLI 接口。没有编写新的内核模块，也不依赖原版图形界面或 writer.exe。

| 步骤 | 调用与处理 |
| --- | --- |
| 枚举 | [MultiHandleDevice.GetList](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/wrapper/input.cpp) 按设备 ID 合并句柄。硬件 ID 相同的设备无法进一步隔离。 |
| 读取 | [VersionHelper.ValidOrThrow、DriverConfig.GetActive](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/wrapper/wrapper.cpp) 取得当前状态。上游 [read](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/common/rawaccel-io.hpp#L42-L68) 在空状态下合成默认配置。 |
| 选择 | 遵循 [DeviceSetup](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/driver/driver.cpp#L368-L432) 的设备和配置名规则。未指定时使用第一个配置。 |
| 修改 | 从 `ManagedAccel.Settings` 独立复制已有参数，只改变 `rotation`。默认或共享配置另建专用副本并仅修改目标关联。独立配置通过 `SetProfileAt` 同步到官方对象。 |
| 写入 | `DriverConfig.Errors` 校验后，`Activate` 走上游接口。保留驱动的[写入延时](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/driver/driver.cpp#L445-L451)。界面在后台任务中等待，再读取配置并核对。 |

向量变换见上游[旋转设置及应用](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/common/rawaccel.hpp#L284-L340)。自动化用例也用官方 `ManagedAccel.Accelerate` 核对方向。测试使用内存接收写入请求，实际系统只执行只读枚举与状态检查。

## 写入、失败与撤销

1. 选择鼠标时保存当前驱动配置的 SHA-256 指纹。输入包括官方 JSON 以及接口未写入 JSON 的 `minimumSpeed` 数值。该指纹用于发现配置变化，不提供授权。
2. 用户确认后，重新检查接口版本、设备连接、配置名、绑定、禁用状态和指纹。失败时不发送写入。
3. 先将当前配置的官方 JSON 放入 `Backups`，将预期结果与反向操作记录写入 `pending.json`。写文件采用同目录临时文件及替换操作。无法备份则停止。
4. 写入前再次读取并比较。调用官方接口成功后，核对目标角度与整份新配置指纹。读回失败时不自动重试，避免覆盖其他配置工具的操作。上游没有跨进程原子比较并写入接口，因此仍应避免并发操作。
5. 成功后把撤销链保存至 `undo.json`。若进程被打断，只在驱动当前指纹匹配时使用未完成记录。每次撤销都会先重建配置、核对旧指纹，再按同样的步骤备份和写入。只保留连续 12 次可撤销操作。备份 JSON 供检查和手工比对，不能代替原始二进制驱动快照。

设置与方案保存在 `%LOCALAPPDATA%\AxisTune\preferences.json`。可选登录恢复由当前用户显式启用，在 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 创建 `AxisTune` 值。登录进程会核对偏好、注册路径和当前设备，只在驱动配置与 `DriverConfig.GetDefault()` 完全一致时恢复一个角度。最多检查 5 次，之后退出。该功能默认关闭。

## 发行依赖

`tools/Prepare.ps1` 使用上游 ZIP 的 SHA-256 固定下载内容，保留上游二进制并核对驱动签名。应用在加载与安装前核对对应组件的固定哈希。发行包的 `SHA256SUMS.txt` 可用来自行复核。请通过可信渠道获取外层压缩包的校验值。

| 官方文件 | SHA-256 |
| --- | --- |
| RawAccel_v1.7.1.zip | `770FE3AE0919CA3C4D412F58C985EB27F5434DECAD809F7E8206DE4E8852EEC4` |
| wrapper.dll | `E17D540FB0BB5E47BA7C8E01AFF39F1570BFB7EF673A1DDC0BCCD2A26F9EFB78` |
| Newtonsoft.Json.dll | `B624949DF8B0E3A6153FDFB730A7C6F4990B6592EE0D922E1788433D276610F3` |
| installer.exe | `B3B4948DE9470A5727390ED016507B59D2C628463E42AAF1B75E906EE04F58A9` |
| uninstaller.exe | `62090DA1ECD73AA18C2119650A4384D80691FCBABB90716CF5F731ED084A51CA` |
| rawaccel.sys | `8A62C4DEEF2774B43A7363B352EDA79897533A1080C9C26FFEFF0559E43358D7` |
