# AxisTune 1.0.0 RC 1 · 鼠标角度校准

从左往右拉枪时，准星总是慢慢向上或向下跑？可以先试试自己的握姿会带来多大的横移偏差。

AxisTune 是 Windows 的中文鼠标角度工具。用平时的握法在鼠标垫上左右往返三次，就能看到横移轨迹。灰色显示实测结果，蓝色预览校准后的方向。可以直接输入角度，精确到 0.1°，也可以把常用角度存成方案。

**先测量，满意再应用。** 程序支持浅色和深色界面，测量与预览无需安装驱动。要在系统中生效，需要安装随包的官方 Raw Accel 驱动并重启。程序会保留已有的灵敏度和加速设置，写入后核对结果，并支持逐步撤销。

- 系统需要 Windows 10 / 11 x64、.NET Framework 4.8、Visual C++ v14 x64 运行库。
- 下载 `AxisTune-v1.0.0-rc.1-win-x64.zip`，核对 SHA-256，完整解压后运行 `AxisTune.exe`。具体步骤和卸载方法见 `PLAYER-GUIDE.txt`。
- 此版本为第三方候选版。旋转会影响 Windows 桌面和其他使用该鼠标的程序，不会改写鼠标固件。相同设备 ID 的鼠标共用设置。请遵守平台、游戏与赛事规则。
- 官方驱动文件有微软签名，主程序和安装器尚未签名。请核对来源。项目没有账号、遥测或在线同步。

感谢 [Raw Accel](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1) 与 [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) 的开发者。欢迎反馈系统版本、鼠标型号、回报率、操作步骤和实际结果。截图前请遮挡个人路径和设备标识。
