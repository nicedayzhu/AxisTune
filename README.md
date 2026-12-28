<h1 align="center">
  <img src="docs/images/axistune.png" width="72" height="72" alt=""><br>
  AxisTune
</h1>

<p align="center">Windows 鼠标角度校准工具。测量自然横移时的偏角，对比校准前后的轨迹。</p>

<p align="center">
  <a href="https://github.com/nicedayzhu/AxisTune/releases/latest"><img src="https://img.shields.io/github/v/release/nicedayzhu/AxisTune?label=Release&amp;logo=github&amp;logoColor=white&amp;labelColor=24292F&amp;color=4055D5" alt="最新正式版"></a>
  <a href="docs/INSTALLATION.md"><img src="https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-4055D5?labelColor=24292F" alt="Windows 10 / 11 x64"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/nicedayzhu/AxisTune?label=License&amp;labelColor=24292F&amp;color=4055D5" alt="MIT 许可证"></a>
</p>

<p align="center">
  <a href="https://github.com/nicedayzhu/AxisTune/releases/download/v1.0.0/AxisTune-v1.0.0-win-x64.zip"><strong>下载 Windows 版</strong></a>
  &nbsp;·&nbsp; <a href="https://github.com/nicedayzhu/AxisTune/releases/latest">发行说明</a>
  &nbsp;·&nbsp; <a href="docs/INSTALLATION.md">使用指南</a>
  &nbsp;·&nbsp; <a href="docs/TUNING.md">高级调校</a>
</p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/dark.png">
    <img src="docs/images/light.png" width="760" alt="AxisTune 角度校准界面，灰线为横移轨迹，蓝线为校准预览">
  </picture>
  <br>
  <sub>模拟测量示例 · 横移偏角 +6.7°，校准角度 −6.7°</sub>
</p>

## 快速开始

1. 完整解压便携包，运行 `AxisTune.exe`。只读体验请运行 `Preview.cmd`。
2. 按 <kbd>空格</kbd> 开始测量，以自然握姿向左、向右各滑动三次。显示「稳定」后，右键暂停。
3. 点击「采用」预览校准效果，可按 0.1° 逐步微调并保存方案。

测量、预览和保存方案无需驱动。要使校准在系统中生效，需安装 [Raw Accel](https://github.com/RawAccelOfficial/rawaccel/releases/tag/v1.7.1) 并重启。驱动写入与撤销目前仅通过模拟设备验证。

## 开发者与赞助

[nicedayzhu](https://github.com/nicedayzhu) · [哔哩哔哩](https://space.bilibili.com/1405728)

AxisTune 免费开源。如果它帮到了你，欢迎支持后续开发与维护。

<a href="https://afdian.com/a/nicedayzhu"><img src="docs/images/support-afdian.png" height="36" alt="在爱发电支持开发"></a>
&nbsp;
<a href="https://ko-fi.com/K6C623WHCQ"><img src="docs/images/support-kofi.png" height="36" alt="在 Ko-fi 支持开发"></a>

---

[开发指南](docs/DEVELOPMENT.md) · [技术原理](docs/ARCHITECTURE.md) · [验证记录](docs/VALIDATION.md) · [问题反馈](https://github.com/nicedayzhu/AxisTune/issues)
