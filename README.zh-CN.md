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
- 在「硬件参数校准」中查看和调整功耗、频率、转速进度条的上限。每项都会标明数值来自自动识别、默认值还是手动设置。

## 风扇控制

默认由硬件调速。需要自定义散热时，可以为支持的风扇设置固定输出，或绘制随温度变化的调速曲线。支持标准、静音、性能和游戏四种模式，也可以在应用前预览曲线。

看板与风扇曲线共用温度读数。首次设置曲线时，FanTemp 会为能识别的 CPU 风扇、CPU 水泵和显卡风扇预选温度源，你可以手动更改。机箱风扇和用途不明的接口由你指定跟随哪个温度。

![温控曲线编辑器，横轴为温度，纵轴为输出百分比](docs/images/curve-zh.png)

> [!WARNING]
> 调速前请对照主板说明和 BIOS 核实接线、最低稳定输出及散热保护，并关闭其他控制同一接口的软件。可用接口取决于硬件与驱动，部分主板需要 PawnIO。异常时选择 **风扇控制 → 停止控制** 并检查实际转速。程序崩溃或驱动故障后无法保证恢复硬件控制。

## 运行 FanTemp

FanTemp 适用于 Windows x64，使用 .NET Framework 4.8 或 4.8.1，需以管理员身份运行。系统已自带相应版本时，无需另装运行时。界面支持简体中文、繁体中文、英语等九种语言。

**`FanTemp.exe` 可直接运行。** 语言、主题、插件模板和依赖库均已内置。同一 Windows 账户同时只能运行一个实例。设置和历史记录保存在运行账户的 `%LOCALAPPDATA%\FanTemp` 中。选择「关于 → 打开数据目录」即可查看文件。只有需要监控帧率时，程序才会在该目录中释放 PresentMon。

本地监控和调速无需启用插件或网页版。插件和网速测试发送 HTTPS 请求时，由 Windows 校验证书。网页版使用 HTTP，默认未设密码，请勿直接暴露到公网。

[使用说明](PORTABLE.md) · [开发与维护指南](DEVELOPMENT.md)

## 开源许可与致谢

FanTemp 基于 [LiteMonitor](https://github.com/Diorser/LiteMonitor) 和 [FanCtrl](https://github.com/lich426/FanCtrl) 独立改编，使用 [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 与 [PresentMon](https://github.com/GameTechDev/PresentMon)。应用图标和托盘动画素材来自 FanCtrl。项目采用 [GNU GPL v3](LICENSE)，各组件的许可及作者信息见[第三方声明](THIRD-PARTY-NOTICES.md)。
