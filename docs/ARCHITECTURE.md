# 实现与边界

## 输入与测量

`Core/MouseInput.cs` 注册当前进程的鼠标 Raw Input。只在测量期间接收前台 `WM_INPUT` 位移，忽略键盘、空设备、绝对坐标和无位移报告。64 位 `RAWINPUTHEADER` 占 24 字节，鼠标包占 48 字节。设备变化通过 `WM_INPUT_DEVICE_CHANGE` 触发重新枚举。参考微软的 [RAWINPUT](https://learn.microsoft.com/windows/win32/api/winuser/ns-winuser-rawinput) 和 [RAWMOUSE](https://learn.microsoft.com/windows/win32/api/winuser/ns-winuser-rawmouse)。

`MainWindow.xaml.cs` 在一次测量中锁定首个匹配的设备句柄，连续模式暂停后继续沿用。开头 55 毫秒留给点击后的稳定动作。`CaptureSession.cs` 在窗口处于前台时使用 WPF 鼠标捕获，在系统尚未限制光标时调用 [ClipCursor](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-clipcursor) 将指针留在图内。暂停、失焦、失去捕获或关闭都会释放本轮限制。自动化界面测试使用模拟输入，不操作实际指针。

`Core/Calibration.cs` 按横向反转或静止 280 毫秒分割单程。每次至少积累 120 个横向计数，并检查回折、陡度与弯曲程度。长轨迹在内存中降采样。连续模式用最近 36 次有效横移估计，累计数独立保留，180 秒后暂停。快速模式满足稳定条件后结束，最多 45 秒或 12 次有效横移。

`Core/MotionTrail.cs` 的环形缓冲最多容纳 512 个轨迹点，仅绘图合并 2 毫秒内的报告。原始位移逐包传给估计器。[CompositionTarget.Rendering](https://learn.microsoft.com/dotnet/desktop/wpf/graphics-multimedia/how-to-render-on-a-per-frame-interval-using-compositiontarget) 在测量期间调度绘制，按渲染时间去重。轨迹在约 760 毫秒内淡出。角度指针和视野缩放按经过的时间过渡。75 毫秒的计时器负责统计、空闲检测和超时，不决定绘图帧率。此设计参考了 [Mouse Tester Pro](https://mouse-tester-pro.netlify.app/) 的连续横移、右键暂停和结果复制交互，未使用其脚本、素材或品牌修正参数。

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
| 修改 | 从 `ManagedAccel.Settings` 独立复制已有参数。首页只改变 `rotation`，高级调校保留原始精度的旋转并更新曲线和设备配置。默认或共享配置另建专用副本并仅修改目标关联。独立配置通过 `SetProfileAt` 同步到官方对象。 |
| 写入 | `DriverConfig.Errors` 校验后，`Activate` 走上游接口。保留驱动的[写入延时](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/driver/driver.cpp#L445-L451)。界面在后台任务中等待，再读取配置并核对。 |

向量变换见上游[旋转设置及应用](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/common/rawaccel.hpp#L284-L340)。自动化用例也用官方 `ManagedAccel.Accelerate` 核对方向。测试使用内存接收写入请求，实际系统只执行只读枚举与状态检查。

## 高级调校与响应图

`Core/Tuning.cs` 表示设备和曲线参数，排除了设备标识、配置名及旋转角度。`Core/NativeTune.cs` 双向映射官方 `Profile` 和 `DeviceConfig`。线性对应指数为 2 的经典曲线，查找表存储 2 到 257 个按输入速度递增的正数对。表的第二列按 `gain` 标志解释为输出速度或灵敏度。保存前统一浮点表示，移除未启用的查找表文本。原配置的 `minimumSpeed` 和 `setExtraInfo` 等未提供调节的字段保留在官方副本中。

`ResponseSampler` 使用官方 [ManagedAccel](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/wrapper/wrapper.cpp) 计算 240 个非零速度点。图的横轴是输入 counts/ms，未填设备 DPI 时传入系数 1，否则传入 `1000 / DPI`。稳态预览将旋转和三个平滑半衰期清零。左右、上下倍率按[上游方向修正](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/common/rawaccel.hpp)处理。零点沿用第一档灵敏度，速度取输入速度与倍率的乘积，增益用输出速度的有限差分估计。曲线用于比较轴向响应，不能反映实际回报抖动、斜向轨迹和时间延迟。

参数页只操作草稿。输入数字后等待 50 毫秒合并更新，禁止未完成、非有限、超出范围的输入。设备热插拔使原草稿不能应用，仍能本地保存。确认后重新校验原配置、目标参数和预览输出。驱动更新、撤销及预览分别保留当前生效角度与尚未写入的角度草稿。

### 参数说明

`TuneGuide.cs` 按参数标识和选项索引返回说明。数值行的可见名称、默认值、调大和调小的影响、CS2 举例以及 Windows 辅助功能的 `HelpText` 使用同一份内容。曲线定义、选中的轴、查找表第二列、DPI 与回报率会影响具体说明。

`TuningHints.cs` 在调校页用 WPF 命中测试定位参数。每一行的标签、输入框和单位共享一个目标，单选项优先使用自己的说明。首次停留约 380 毫秒出现说明，读完一项后移向下一项时等待约 165 毫秒。帮助层不参与命中测试，不夺取输入焦点，也不改变图表采样。位置按窗口内可用空间及文本换行后的高度计算。切页、滚动、重建控件或打开对话框会取消延时并收起说明。`F1` 可以直接查看，`Esc` 优先关闭说明。

连接状态区分驱动缺失、等待重启、版本不匹配、读不到配置、未连接或未选定设备、设备已变化等情形。只读体验是一项独立限制。悬停或点击状态可查看原因与可用操作。禁用的应用按钮外层仍能接收悬停，以说明写入条件。

## 写入、失败与撤销

1. 选择鼠标时保存当前驱动配置的 SHA-256 指纹。输入包括官方 JSON 以及接口未写入 JSON 的 `minimumSpeed` 数值。该指纹用于发现配置变化，不提供授权。
2. 用户确认后，重新检查接口版本、设备连接、配置名、绑定、禁用状态和指纹。失败时不发送写入。
3. 先将当前配置的官方 JSON 放入 `Backups`，将预期结果与反向操作记录写入 `pending.json`。写文件采用同目录临时文件及替换操作。无法备份则停止。
4. 写入前再次读取并比较。调用官方接口成功后，核对目标角度与整份新配置指纹。读回失败时不自动重试，避免覆盖其他配置工具的操作。上游没有跨进程原子比较并写入接口，因此仍应避免并发操作。
5. 成功后把撤销链保存至 `undo.json`。若进程被打断，只在驱动当前指纹匹配时使用未完成记录。调校记录还包含旧曲线和设备参数。每次撤销都会先重建配置、核对旧指纹，再按同样的步骤备份和写入。只保留连续 12 次可撤销操作。备份 JSON 供检查和手工比对，不能代替原始二进制驱动快照。

设置和 24 个角度方案保存在 `%LOCALAPPDATA%\AxisTune\preferences.json`，16 个调校方案保存在同目录的 `tuning.json`。`--preview` 使用独立实例互斥量与 `Preview` 子目录。只读适配器仅转发检查请求，不提供调校写入接口，界面禁用安装、卸载与登录项管理。

可选登录恢复由当前用户显式启用，在 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 创建 `AxisTune` 值。登录进程会核对偏好、注册路径和当前设备，只在驱动配置与 `DriverConfig.GetDefault()` 完全一致时恢复一个角度。最多检查 5 次，之后退出。该功能默认关闭。

## 驱动安装与卸载

`DriverInstallation` 分别检查系统驱动文件、鼠标类 `UpperFilters` 和 `rawaccel` 服务。服务必须使用官方路径、内核驱动类型及按需启动方式。文件按随包版本的 SHA-256 核对。启动安装器、卸载器及写入配置前会再次检查，读取失败或状态冲突时暂停操作。

[上游卸载程序](https://github.com/RawAccelOfficial/rawaccel/blob/v1.7.1/uninstaller/uninstaller.cpp) 会先移除过滤项，再将驱动文件改名，安排在重启时删除。此时驱动仍可能应答。若原文件已消失、过滤项已移除且 `rawaccel.sys.tmp` 对应随包文件，界面优先显示「卸载待重启」，不再提供重复安装、卸载或写入。重启后若文件、临时文件和过滤项均不存在，只有已停止的标准服务登记，也按「未安装驱动」处理。AxisTune 不自行清理系统文件或注册表。

## 版本检查和外部链接

普通启动时加载 `%LOCALAPPDATA%\AxisTune\updates.json`，独立记录自动检查开关、上次尝试时间、最新标签和忽略版本。启动或窗口重新激活时按 24 小时间隔检查。手动检查不受间隔限制。关闭窗口时取消请求，预览和登录恢复不创建检查器。

请求固定的 [GitHub 最新正式版接口](https://docs.github.com/en/rest/releases/releases#get-the-latest-release)，超时 8 秒，响应上限 512 KiB，不跟随重定向。仅接受非草稿、非预发布且符合三段数字格式的版本标签。发行链接由已知项目地址和合法标签拼接。检查失败不会弹窗，也不会执行远程内容。更新检查不包含设备标识、配置或方案数据。

「开发者与赞助」中的头像、图标随程序集提供。项目、作者和赞助链接均定义在程序中，由用户点击后通过默认浏览器打开。

## 便携包与组件缓存

`AxisTune.exe` 包含原版的两个运行库、两个安装管理工具、驱动文件与三份许可。`README.txt` 只提供快速指南，应用不会读取它。程序通过同一个入口处理普通启动、Shift 或 `--preview` 只读体验以及 `--restore` 登录恢复。

首次运行时，程序从内置资源读取 `wrapper.dll` 与 `Newtonsoft.Json.dll`，写入 `%LOCALAPPDATA%\AxisTune\Components\RawAccel-1.7.1\Runtime`。再次启动时复用摘要匹配的文件，缺失或损坏的文件由内置副本修复。普通和只读模式共用组件缓存，分别存储偏好及方案。应用目录无需写入权限。

用户确认驱动操作后，程序才会将安装器、卸载器和驱动准备到同一版本目录下的 `Driver` 子目录。启动前检查系统状态、目录内容与组件摘要。准备组件不会自动安装驱动。清理缓存时应先关闭程序，仅清理 `Components`，保留个人偏好、方案和备份。

## 发行依赖

[版本清单](../vendor/rawaccel.lock.json)记录 Raw Accel 官方发行 ZIP 的地址、整包及五个组件的 SHA-256。应用在加载与安装前核对对应组件的固定哈希。发行包的 `SHA256SUMS.txt` 用于核对下载的外层压缩包。若要独立比较内置组件与官方原件，请参见[核验驱动来源](../vendor/README.md)。

| 官方文件 | SHA-256 |
| --- | --- |
| RawAccel_v1.7.1.zip | `770FE3AE0919CA3C4D412F58C985EB27F5434DECAD809F7E8206DE4E8852EEC4` |
| wrapper.dll | `E17D540FB0BB5E47BA7C8E01AFF39F1570BFB7EF673A1DDC0BCCD2A26F9EFB78` |
| Newtonsoft.Json.dll | `B624949DF8B0E3A6153FDFB730A7C6F4990B6592EE0D922E1788433D276610F3` |
| installer.exe | `B3B4948DE9470A5727390ED016507B59D2C628463E42AAF1B75E906EE04F58A9` |
| uninstaller.exe | `62090DA1ECD73AA18C2119650A4384D80691FCBABB90716CF5F731ED084A51CA` |
| rawaccel.sys | `8A62C4DEEF2774B43A7363B352EDA79897533A1080C9C26FFEFF0559E43358D7` |
