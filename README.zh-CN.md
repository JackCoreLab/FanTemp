<p align="center"><img src="src/FanTemp/resources/assets/app.png" width="64" alt=""></p>
<h1 align="center">FanTemp</h1>
<p align="center"><strong>Windows 桌面与任务栏硬件监控 · 自定义风扇曲线</strong></p>
<p align="center">简体中文　·　<a href="README.md">English</a></p>

FanTemp 是一款 Windows 硬件监控与风扇调速工具。你可以在桌面面板查看完整读数，在任务栏只显示最关心的几项，例如 CPU 温度、显卡温度和风扇转速。

<p align="center">
  <img src="docs/images/panel-zh.png" width="30%" alt="桌面面板显示 CPU、GPU 的使用率、温度和转速">
  <img src="docs/images/fans-zh.png" width="58%" alt="风扇控制按主板和显卡型号分组，显示每个可调接口的转速和控制方式">
</p>
<p align="center"><em>桌面面板与风扇控制列表。图中读数为模拟数据，接口名称和接线仅作示例。</em></p>

## 硬件监控

- 分别设置桌面和任务栏的显示项目、名称、单位与顺序。
- 查看 CPU 和 GPU 的温度、负载与功耗，以及内存、显存、磁盘读写、网速和帧率。
- 选择要监控的显卡、磁盘、网卡和温度传感器，设置温度告警。

## 风扇控制

默认由硬件调速。需要自定义散热时，可以为支持的风扇设置固定输出，或绘制随温度变化的调速曲线。支持标准、静音、性能和游戏四种模式，也可以在应用前预览曲线。

![温控曲线编辑器，横轴为温度，纵轴为输出百分比](docs/images/curve-zh.png)

> [!WARNING]
> 调速前请对照主板说明和 BIOS 核实接线、最低稳定输出及散热保护，并关闭其他控制同一接口的软件。可用接口取决于硬件与驱动，部分主板需要 PawnIO。异常时选择 **风扇控制 → 停止控制** 并检查实际转速。程序崩溃或驱动故障后无法保证恢复硬件控制。

本地监控和调速无需启用联网插件或网页版。部分插件请求与网速测试跳过 HTTPS 证书校验，建议暂不使用。网页版使用 HTTP，默认未设密码，请勿直接暴露到公网。

## 使用与开发

适用于 Windows x64，需要 .NET 10 桌面运行时和管理员权限。支持简体中文、繁体中文、英语等九种语言。

[使用说明](PORTABLE.md) · [开发与维护指南](DEVELOPMENT.md)

## 开源许可与致谢

FanTemp 基于 [LiteMonitor](https://github.com/Diorser/LiteMonitor) 和 [FanCtrl](https://github.com/lich426/FanCtrl) 独立改编，使用 [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 与 [PresentMon](https://github.com/GameTechDev/PresentMon)。应用图标和托盘动画素材来自 FanCtrl。项目采用 [GNU GPL v3](LICENSE)，各组件的许可及作者信息见[第三方声明](THIRD-PARTY-NOTICES.md)。
