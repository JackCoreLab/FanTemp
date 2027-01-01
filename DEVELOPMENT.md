# FanTemp 开发与维护指南

适用版本 **V1.2.0** · Windows x64 · C# / .NET Framework 4.8 / WinForms

FanTemp 在桌面面板和任务栏展示硬件状态，在设置页管理风扇。新开发者可以先运行模拟测试，再沿一条设置从编辑、保存到应用的路径阅读代码。

[构建与测试](#1-第一次接手项目) · [代码导航](#2-从任务找到代码) · [数据保存与恢复](#3-账户数据与配置生命周期) · [设置生效流程](#4-设置如何从编辑变为生效) · [转速与控制](#5-风扇控制的三个边界) · [维护与排查](#6-常见维护任务与排查) · [打包检查](#7-打包与交付检查)

本文放在项目根目录。用户操作见 [用户说明](PORTABLE.md)，项目概览见 [中文介绍](README.zh-CN.md) 和 [英文主页](README.md)，上游来源和许可见 [第三方说明](THIRD-PARTY-NOTICES.md) 与 [LICENSE](LICENSE)。

## 1. 第一次接手项目

在 Windows x64 上安装 .NET 8 SDK、.NET Framework 4.8 Developer Pack 和 PowerShell 7。构建可使用 .NET 8 SDK（已验证 8.0.423）或更高版本的 SDK。Developer Pack 提供目标框架 `net48` 的引用程序集。运行程序只需系统安装 .NET Framework 4.8 或 4.8.1。

从源码包构建时，先将 `FanTemp-V1.2.0-Source.zip` 完整解压。源码目录应包含 `FanTemp.sln`、`src/`、`tests/`、文档和许可文件。源码包不附带 SDK 或 NuGet 缓存。

在 PowerShell 7 中切换到 [FanTemp.sln](FanTemp.sln) 所在目录。首次还原需要可用的 NuGet 源或已缓存的依赖。下列命令使用 PATH 中的 `dotnet`。

```powershell
dotnet --version
dotnet restore FanTemp.sln
dotnet build FanTemp.sln -c Release --no-restore
& .\tests\FanTemp.FanControl.Tests\bin\Release\net48\FanTemp.FanControl.Tests.exe
& .\tests\FanTemp.Runtime.Tests\bin\Release\net48\FanTemp.Runtime.Tests.exe
& .\tests\FanTemp.UI.Tests\bin\Release\net48\FanTemp.UI.Tests.exe
```

三个测试项目都是控制台程序。逐条执行命令，检查 `$LASTEXITCODE` 和测试输出。UI 测试需要支持 WinForms 的 Windows 环境。它在测试程序所在目录下的 `test-profile/Local/FanTemp/` 隔离运行数据，离屏截图写到测试程序所在目录。以上命令无需启动主程序或实际接管风扇。

| 测试入口 | 主要覆盖 | 适合验证的改动 |
| --- | --- | --- |
| [FanControl.Tests](tests/FanTemp.FanControl.Tests/Program.cs) | 规则校验、曲线、回差、导入导出 | 温控计算和文件格式。可在测试程序命令末尾直接追加一个或多个 `.preset` 文件路径 |
| [Runtime.Tests](tests/FanTemp.Runtime.Tests/Program.cs) | 模拟硬件、延迟写入、停止与失败处理 | 通道生命周期和故障恢复。该项目直接编入运行时代码，见 [项目文件](tests/FanTemp.Runtime.Tests/FanTemp.Runtime.Tests.csproj) |
| [UI.Tests](tests/FanTemp.UI.Tests/Program.cs) | 语言、设置页、确认流程、测速显示、托盘帧 | 界面交互和资源。重点用例见 [FanReviewChecks](tests/FanTemp.UI.Tests/FanReviewChecks.cs) 和 [FanSpeedChecks](tests/FanTemp.UI.Tests/FanSpeedChecks.cs) |

**实机调试前**先确认运行账户、已有设置和风扇控制状态。主程序会请求管理员权限，已保存且绑定仍有效的自动控制可能在启动后恢复。同一账户下不同目录的 EXE 共用数据，换目录无法隔离配置。只读排查优先使用模拟测试。需要启动主程序时，先停止正在运行的调速工具，保持自动控制关闭，不点击「临时测试」。

## 2. 从任务找到代码

[主程序](src/FanTemp/FanTemp.csproj)、[风扇控制库](src/FanTemp.FanControl/FanTemp.FanControl.csproj) 和三个测试项目统一面向 `net48`。主程序引用 LibreHardwareMonitorLib 0.9.7-pre686 和风扇控制库。控制库只处理模型、计算和文件交换。硬件访问和 WinForms 界面都在主程序中。

| 要改的功能 | 从这里开始 | 继续跟踪 |
| --- | --- | --- |
| 启动、单实例、异常、退出 | [Program.cs](src/FanTemp/src/System/Program.cs) | [MainForm_Transparent.cs](src/FanTemp/src/UI/MainForm_Transparent.cs) 加载设置、语言、历史与插件，启动风扇状态观察，关闭时保存并释放 |
| 监控采集与面板刷新 | [HardwareMonitor.cs](src/FanTemp/src/System/HardwareMonitor.cs) | [UIController.cs](src/FanTemp/src/UI/UIController.cs)、[UILayout.cs](src/FanTemp/src/UI/UILayout.cs)、[UIRenderer.cs](src/FanTemp/src/UI/UIRenderer.cs) |
| 任务栏、右键菜单、托盘动画 | [TaskbarForm.cs](src/FanTemp/src/UI/TaskbarForm.cs)、[MenuManager.cs](src/FanTemp/src/UI/MenuManager.cs) | [TrayFanAnimation.cs](src/FanTemp/src/UI/Helpers/TrayFanAnimation.cs) 管理 8 帧。旋转表示控制状态，动画速度不代表实测转速 |
| 设置窗口与通用控件 | [SettingsForm.cs](src/FanTemp/src/UI/SettingsForm.cs) | [SettingsBase.cs](src/FanTemp/src/UI/Settings/SettingsBase.cs)、[SettingsUIBuilder.cs](src/FanTemp/src/UI/Settings/SettingsUIBuilder.cs)、[LiteUI.cs](src/FanTemp/src/UI/Controls/LiteUI.cs) |
| 风扇列表和单通道编辑 | [FanPage.cs](src/FanTemp/src/UI/Settings/FanPage.cs)、[FanPage.Editor.cs](src/FanTemp/src/UI/Settings/FanPage.Editor.cs) | 两个文件属于同一个 `FanPage` 类。曲线交互见 [FanCurveEditor.cs](src/FanTemp/src/UI/Controls/FanCurveEditor.cs)，应用前核对见 [FanReview.cs](src/FanTemp/src/UI/FanReview.cs) |
| 风扇规则与硬件输出 | [FanSettings.cs](src/FanTemp.FanControl/FanSettings.cs)、[FanEngine.cs](src/FanTemp.FanControl/FanEngine.cs) | [FanActions.cs](src/FanTemp/src/Core/Actions/FanActions.cs) 协调应用，[FanRuntime.cs](src/FanTemp/src/System/HardwareServices/FanRuntime.cs) 采样与判定，[FanRuntimeOutputs.cs](src/FanTemp/src/System/HardwareServices/FanRuntimeOutputs.cs) 写入和交还 |
| 语言、主题和插件 | [LanguageManager.cs](src/FanTemp/src/Core/LanguageManager.cs)、[ThemeManager.cs](src/FanTemp/src/Core/ThemeManager.cs)、[PluginManager.cs](src/FanTemp/src/Plugins/PluginManager.cs) | 构建时从 [resources](src/FanTemp/resources) 嵌入内置资源。自定义主题和插件模板分别放在账户数据目录下的 `themes/` 与 `plugins/`。插件实例配置保存在用户设置里 |

正常构建、基础测试和运行只使用本项目的源码与依赖。修改产品代码时从 `src/` 和 `tests/` 入手。

### 硬件读数与刷新

主程序和运行时测试使用同一版 [LibreHardwareMonitorLib 0.9.7-pre686](https://www.nuget.org/packages/LibreHardwareMonitorLib/0.9.7-pre686)。这个预览版已包含 [Panther Lake 识别](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/pull/2332)。升级时同步核对两个项目、第三方声明和便携包内的运行库。具体传感器仍取决于驱动、固件和访问权限。

- [SensorMap.cs](src/FanTemp/src/System/HardwareServices/SensorMap.cs) 只映射首选显卡。自动选择优先已识别的独显。首次更新后检查传感器，之后每 3 秒检查通道变化，每 5 秒检查硬件库已枚举的显卡。复用硬件库的 D3DKMT 与厂商数据，比较同卡 D3D 引擎、媒体引擎和核心活动率，取最大有效值。引擎可以并行运行，不能累加。[WindowsGpuEngines.cs](src/FanTemp/src/System/HardwareServices/WindowsGpuEngines.cs) 按 PnP 设备实例解析适配器 LUID，按需读取 GPU Engine 通配计数。相同物理引擎上各进程去重后汇总，不同引擎取最高值。无法精确匹配时仅保留同一张卡的硬件库读数。设备管理器报告 D1 至 D3 时跳过监控线程的驱动查询，作废旧的温度、频率、功率、电压、显存和风扇值。调速按各条曲线绑定的设备检查温度。
- GPU 时钟只选当前核心或图形时钟，内部和历史存储使用 MHz。对照 Argus 0.9.1 的 monitor_projection，CPU/GPU 在主面板、任务栏和趋势图默认显示两位小数的 GHz，面板与任务栏可指定整数 MHz。校准与硬件树保留 MHz。CPU/GPU 功耗小于 1 W 的正值保留三位，1 至不足 10 W 保留一位，10 W 以上取整。显存优先使用 WDDM 专用驻留量与对应容量，Intel 核显优先共享内存，缺少完整数据时使用同卡驱动的已用量和总量。显存控制器活动率不能代替容量比例。
- [GpuTelemetry.cs](src/FanTemp/src/System/HardwareServices/GpuTelemetry.cs) 按传感器类型区分功率、电压和百分比。独显功耗依次选板卡、封装、实时 PPT 和核心。AMD 沿用现有型号分类，无法判断为独显及 RX Vega 时仅接受图形核心功耗。参照 Argus 0.9.1 的处理，DEV_13C0、DEV_164E 的图形功耗范围未确认，留空。NVIDIA 缺少直接功耗时，[NvidiaPowerSamples.cs](src/FanTemp/src/System/HardwareServices/NvidiaPowerSamples.cs) 调用系统驱动的 [nvmlDeviceGetSamples](https://docs.nvidia.com/deploy/nvml-api/620/api/group__nvmlDeviceQueries.html)，优先按 Windows 提供的 PCI 总线地址定位显卡。没有可用地址时才按唯一同名适配器匹配。取最近一秒有效总功耗的均值并将毫瓦转为瓦。无法匹配或没有有效样本时不估算。GPU 电压默认隐藏，使用现有监控项配置机制。
- [PerformanceCounterManager.cs](src/FanTemp/src/System/HardwareServices/PerformanceCounterManager.cs) 优先使用 [WindowsCpuCounters.cs](src/FanTemp/src/System/HardwareServices/WindowsCpuCounters.cs)。CPUID 报告可靠的固定时钟基准时，用所有处理器组的空闲周期差计算忙碌比例，与 Windows 忙碌时间交叉检查。CPU 功耗复用硬件库的能量差分，封装优先，缺失时使用核心总功耗。
- `PreferredCpuClock` 默认为空，表示整颗 CPU 的速度。启用系统计数器时，取 Processor Information 的 `_Total`，用原始计数 33 的增量除以 34 的增量得到 MHz。PCW 属于非公开布局，只接受已校验的记录。不支持时依次尝试命名计数器与硬件库。关闭系统计数器后自动模式只用硬件库，逐核均值要求覆盖所有物理核心。当前硬件库缺少逐核同步的有效频率和 C0 活跃比例，未使用 Argus 的混合架构活动加权。
- [CpuClockTopology.cs](src/FanTemp/src/System/HardwareServices/CpuClockTopology.cs) 按 Windows 报告的能效等级识别异构分组，结合 Intel 的 L3 覆盖范围区分低功耗能效核。按 NUMA 节点和节点内序号匹配计数器。单一架构只查询总项。混合架构每轮一次查询同时取得总项和各逻辑处理器读数。频率框固定在左列，只有性能核和至少一种能效核均可读时才开放选择。手选 `P`、`E`、`LP` 直接使用该组 Windows 有效逻辑处理器频率的算术平均值，排除节点小计。已支持的组当轮缺样时返回空，机器不支持该组时按自动模式处理，保留配置。
- [SystemHardwarPage.cs](src/FanTemp/src/UI/Settings/SystemHardwarPage.cs) 区分温度来源列表暂不可读和扫描成功但结果为空。前者随页面刷新重试，跳过展开中的下拉框。后者才可将未找到的偏好显示为「未匹配」。更换显卡或磁盘后等待新设备的列表，不能沿用旧设备的选项。
- 物理内存用 [GlobalMemoryStatusEx](https://learn.microsoft.com/windows/win32/api/sysinfoapi/nf-sysinfoapi-globalmemorystatusex) 同次读取总量与可用量，缺失时再用硬件库。显示硬件详情时另刷新原始内存传感器。电池充放电方向由当次传感器名称决定。
- [NetworkRates.cs](src/FanTemp/src/System/HardwareServices/NetworkRates.cs) 通过 [GetIfTable2](https://learn.microsoft.com/windows/win32/api/netioapi/nf-netioapi-getiftable2) 一次读取 Windows x64 接口表。按 LUID 和 GUID 核对前后设备，对 OutOctets、InOctets 分别取非负字节差，合计后除以单调时钟实测秒数。自动仅合计系统标为在线硬件的非回环、非过滤接口，手选按 GUID 限定单卡。与 Argus 0.9.1 的概览相比，自动模式排除虚拟网卡，避免 VPN 内外两层叠加。接口表读取失败不推进计时，新接口和超过 35 秒的间隔只建立基线。
- [NetworkManager.cs](src/FanTemp/src/System/HardwareServices/NetworkManager.cs) 将显示 IP 的缓存与网速采样分开。累计值使用字节增量，不乘回舍入后的速率。切换统计范围会重建基线，不改写既有历史。可按设置从累计量中一次性扣除系统 SMB 估算值。手选单卡时，不能保证全机 SMB 流量都经过该卡。
- [HardwareValueProvider.cs](src/FanTemp/src/System/HardwareServices/HardwareValueProvider.cs) 将已启用的网络上传、下载、今日流量、磁盘读写和 FPS 与 CPU、GPU 指标放入同一轮采样结果。面板和任务栏直接读取该结果，包括真实零值和空值，避免显示时再次等待硬件锁。回归检查见 [MonitorChecks.cs](tests/FanTemp.UI.Tests/MonitorChecks.cs)。
- [CpuVoltage.cs](src/FanTemp/src/System/HardwareServices/CpuVoltage.cs) 使用 `PreferredCpuVoltage` 选择来源。空值代表自动，依次采用 VID、CPU VR VOUT、Vcore、其他核心电压。手选值为 `VID`、`VOUT`、`Vcore` 或 `Core`，指定来源缺失时返回空。面板和任务栏在同一轮复用数值，名称跟随实际来源，用户自定义标签优先。
- VID 参考 Argus 0.9.1 的逐物理核取最大值规则。每轮只检查硬件库当前激活的电压传感器，防止失活测点保留旧峰值。Intel 的逐核电压索引从 1 开始，接受 0.1～2.0 V。AMD 的 `Core #n VID` 仅在家族 17h、18h 和型号低于 60h 的 19h 上采用，范围为 0.1～1.55 V。无有效逐核值时才采用处理器报告的 VID。聚合直接使用硬件库提供的电压，不额外读取寄存器。硬件库与 Argus 的底层解码和采样时点可能不同。
- [DiskManager.cs](src/FanTemp/src/System/HardwareServices/DiskManager.cs) 在同型号磁盘的选项中附加设备标识。自动读写使用 Windows `PhysicalDisk(_Total)` 原始字节差与实际间隔。读、写分别校验，计数倒退或间隔超过 35 秒时不计算速率。单项异常不会将整机总量切换成一块盘。选定某盘后只取该物理盘。对目标盘温度采样间隔为 30 秒。启用告警且达到阈值时缩短至 5 秒。只用新样本确认持续超温，切换目标盘清除计时。手选盘优先用同盘 PhysicalDisk 原始字节计数差计算速率。温度采样前检查设备电源状态，可判断空闲的非 NVMe 盘沿用上次读数，不把缓存当作新的告警确认样本。无法取得同盘计数时才用硬件库直接更新。风扇曲线有独立采样周期。
- [SensorTemperature.cs](src/FanTemp/src/System/HardwareServices/SensorTemperature.cs) 统一读取有效摄氏温度。监控优先使用 CPU 封装、Tctl/Tdie 等处理器读数，缺少时使用有效核心最高温。GPU 自动显示仅用核心，告警缺少核心时仍可检查热点。主板优先系统和主板温度，排除有明确供电或内存标识的通道。初筛匿名主板通道的温度范围与已选通道分开，已选通道可读到 125°C。启用温度告警时即使相应面板项隐藏，CPU、首选 GPU 和主板仍按需刷新。风扇控制仍按所选温度源和独立的安全检查运行。
- [SystemHardwarPage.cs](src/FanTemp/src/UI/Settings/SystemHardwarPage.cs) 在展开温度下拉时只读最近的传感器快照。显示设置保存在 `PreferredCpuTemp`、`PreferredGpuTemp`、`PreferredMoboTemp` 和 `PreferredDiskTemp`。空值为自动，`CPU.MaxCore` 表示实时最高核心，具体测点使用传感器标识。设备变更时重置相应测点。监控、任务栏和历史共用本轮显示值，`GetAlertTemperature` 单独读取默认告警测点。首次建立温控曲线时可预选同一设备上的显示测点，后续修改显示设置不改写已绑定的曲线。
- 面板、任务栏、历史记录及风扇页复用同一轮的转速。排除 65535 RPM 未接线标记。首次读取时无转速，稍后才出现唯一可用的在转通道时，允许自动绑定到 CPU 风扇显示。仅用于监控，不能推断调速通道。
- [FpsCounter.cs](src/FanTemp/src/System/HardwareServices/FpsCounter.cs) 仅在请求 FPS 时准备 [PresentMon 2.6.1](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1)。首次使用时从内嵌资源写入账户数据目录下的 `PresentMon\PresentMon.exe`。启动采集器前核对文件长度和 SHA-256。文件损坏时尝试替换，校验未通过或替换受阻时推迟启动，等待下一次重试。[FpsChecks.cs](tests/FanTemp.UI.Tests/FpsChecks.cs) 在独立目录测试提取、复用和修复，不启动采集器。
- 按进程和交换链解析 PresentMon `--v1_metrics` 的十列输出，取前台进程最近一秒内提交最频繁的单条交换链，以相邻帧间隔数除以经过的秒数。无匹配时检查焦点子窗口和同名直接子进程。进入设置时可沿用仍有新帧的上一个前台进程。最后使用 dwm.exe 实际提交事件，禁止借用无关后台程序或屏幕刷新率。超过 1.5 秒无新帧的交换链不参与选择。无有效样本返回空值。连续 15 秒没有请求时停止采集，覆盖历史记录约 10 秒的采样间隔。更换 PresentMon 版本时要核对命令行、列顺序、许可证，更新采集器和打包脚本校验的 SHA-256。
- 面板和任务栏只在格式化时将温度和百分比取整。数值、颜色和进度条来自同一读数，零值不填充。内存容量显示到 0.1 GB，速率按 KB/s、MB/s、GB/s 分别保留零、一、两位小数。
- [HorizontalLayout.cs](src/FanTemp/src/UI/HorizontalLayout.cs) 按任务栏实际字体测量格式化后的文本。双行列宽由最宽标题、设定间距和最宽数值（含单位）相加得到。隐藏标题的行不加标题间距。只有任务栏网络上传、下载和磁盘读写按三位数字加单位（默认样本为 `999MB`）预留宽度，超过后保留各自实测最大宽度，重新创建布局时重算。独立横条仍按样本预留宽度。主面板标题由 [UIRenderer.cs](src/FanTemp/src/UI/UIRenderer.cs) 绘制应用图标及纯文本名称，托盘动画单独维护。
- [UIController.cs](src/FanTemp/src/UI/UIController.cs) 使用单调时钟按原计划时间推进，默认每 1000 ms 启动一次采样，严重延误时重设下一次时间。一次只有一个采集任务。切换焦点、拖动、隐藏主面板或只显示任务栏都不会改变用户选择的周期。仅为可见界面绘制，风扇调速和磁盘测温仍保留各自周期。
- 启动时命名计数器在后台预热。硬件库先打开 CPU、显卡、内存和网络，`OpenComputer` 复用硬件库已读取的 CPUID 信息建立 CPU 计数基线。预览只发布数值副本，随后在同一棵硬件树上继续发现主板、控制器、存储和电池。仅在扫描期间及首次完整采样后的下一次刷新将间隔上限设为 250 ms。完整映射后才开放风扇控制，正式采样后才记录历史和检查温度告警。回归检查见 [StartupChecks.cs](tests/FanTemp.UI.Tests/StartupChecks.cs) 和 [CpuReadingChecks.cs](tests/FanTemp.UI.Tests/CpuReadingChecks.cs)。
- [HardwareMonitor.cs](src/FanTemp/src/System/HardwareMonitor.cs) 分段读取网络、磁盘和各硬件设备，段间释放硬件锁供调速线程采样。硬件重新枚举后放弃未完成的旧轮次。监控和调速相邻请求可复用同一设备刚完成的更新，命中缓存不会延长温度样本的有效期。单个驱动调用仍可能阻塞。
- [TaskbarForm.cs](src/FanTemp/src/UI/TaskbarForm.cs) 在列和显示内容都未变化时跳过重复布局与重绘。仅插件颜色变化也应刷新，见 [TaskbarSizingChecks.cs](tests/FanTemp.UI.Tests/TaskbarSizingChecks.cs)。启动、重扫和定期维护不再强制回收内存或清空工作集。用户主动执行的内存清理与定期流量保存仍由 [SystemOptimizer.cs](src/FanTemp/src/System/HardwareServices/SystemOptimizer.cs) 处理。
- [CalibrationSampler.cs](src/FanTemp/src/System/HardwareServices/CalibrationSampler.cs) 低频读取硬件和驱动报告的上限。[HardwareCalibration.cs](src/FanTemp/src/Core/HardwareCalibration.cs) 按手动、自动、默认的顺序确定功耗、频率和转速的进度条上限。只有手动值写入配置，实时峰值不修改量程。

### “已开机”如何计时

[InfoService.cs](src/FanTemp/src/System/InfoService/InfoService.cs) 启动时异步校准一次。[SystemUptime.cs](src/FanTemp/src/System/InfoService/SystemUptime.cs) 读取包含睡眠和休眠的 [GetTickCount64 计时](https://learn.microsoft.com/windows/win32/sysinfo/windows-time)，逆序查看系统日志 Kernel-Boot 事件 27。跳过休眠恢复记录，完整启动沿用系统计时，快速启动扣除本次开机前的累计时间。后续按分钟显示，无需反复查询日志。日志缺失或不可读时回退到内核累计时间，快速启动后可能跨次累计。

对应回归测试见 [FanSpeedChecks.cs](tests/FanTemp.UI.Tests/FanSpeedChecks.cs)、[TemperatureChecks.cs](tests/FanTemp.UI.Tests/TemperatureChecks.cs)、[FpsChecks.cs](tests/FanTemp.UI.Tests/FpsChecks.cs)、[GpuChecks.cs](tests/FanTemp.UI.Tests/GpuChecks.cs)、[DiskChecks.cs](tests/FanTemp.UI.Tests/DiskChecks.cs)、[MonitorChecks.cs](tests/FanTemp.UI.Tests/MonitorChecks.cs) 和 [UptimeChecks.cs](tests/FanTemp.UI.Tests/UptimeChecks.cs)。实机复核重点是开机后直接运行游戏、机械盘空闲时的响应、Panther Lake 各传感器、快速启动与睡眠或休眠恢复。

## 3. 账户数据与配置生命周期

### 单文件程序与运行账户

[打包脚本](build-portable.ps1) 生成 Windows x64 用户程序 `FanTemp.exe`。下载后可直接运行，无需解压，也可自行改名。系统需安装 .NET Framework 4.8 或 4.8.1。[主项目](src/FanTemp/FanTemp.csproj) 将依赖库、语言、主题、插件模板、PresentMon、[使用说明](PORTABLE.md) 和许可文件嵌入程序。[BuiltInResources.cs](src/FanTemp/src/Core/BuiltInResources.cs) 负责加载内嵌程序集和文本资源。用户可在[「关于」页](src/FanTemp/src/UI/AboutForm.cs)查看说明和许可，或点击「打开数据目录」。

[Program.cs](src/FanTemp/src/System/Program.cs) 按 Windows 运行账户限制为单实例，并将 `Environment.SpecialFolder.LocalApplicationData` 的实际路径传给 [PortablePaths.cs](src/FanTemp/src/Core/PortablePaths.cs)，后者追加 `FanTemp` 作为数据目录。使用另一管理员账户的凭据启动时，数据归该管理员账户所有。移动、重命名和更换 EXE 均沿用同一账户的数据。已有开机启动任务不会自动改指新路径。改名或移动前应关闭「开机启动」，从新路径运行后再按需启用。

```text
%LOCALAPPDATA%\FanTemp\
├── Display.config            WinForms 显示配置
├── settings.json
├── HardwareHistory.json
├── TrafficHistory.json
├── FanTemp_Error.log         有异常记录时
├── themes/                   可选的自定义主题
├── plugins/                  可选的自定义插件模板
└── PresentMon/
    └── PresentMon.exe        首次需要采集 FPS 时
```

上图列出运行后可能出现的文件。以下路径均相对于 `%LOCALAPPDATA%\FanTemp`。程序不会在 EXE 旁创建 `data` 文件夹，也不会自动迁移或删除旧目录。

| 数据文件 | 内容 | 创建和保存时机 |
| --- | --- | --- |
| `settings.json` | 语言、主题选择、窗口和任务栏设置、监控项、插件实例、四套风扇方案和本机确认信息 | 在设置窗口完成“应用”或“确定”后保存，部分菜单操作也会保存。主窗体正常关闭时再次保存 |
| `HardwareHistory.json` | 支持且已启用的硬件指标历史 | [HardwareHistoryLogger.cs](src/FanTemp/src/Core/HardwareHistoryLogger.cs) 启动时流式读取 UTF-8 文件。采样间隔至少 10 秒，按分钟聚合，保留 7 天。有采样时按约 5 分钟的间隔安排保存，正常关闭时写入当前数据 |
| `TrafficHistory.json` | 按日记录的上传、下载统计 | [TrafficLogger.cs](src/FanTemp/src/Core/TrafficLogger.cs) 负责读写，[SystemOptimizer.cs](src/FanTemp/src/System/HardwareServices/SystemOptimizer.cs) 在定期维护时触发保存，正常关闭时也会保存 |
| `FanTemp_Error.log` | 程序异常记录和风扇故障记录 | [Program.cs](src/FanTemp/src/System/Program.cs) 记录异常堆栈。[FanActions.cs](src/FanTemp/src/Core/Actions/FanActions.cs) 对观察到的每次风扇故障追加一行，包含故障时间、原因以及可用的通道、温度源、读数和采样时间 |

### 读取、保存和恢复

1. [Settings.cs](src/FanTemp/src/Core/Settings.cs) 提供当前配置与深拷贝。[SettingsHelper.cs](src/FanTemp/src/Core/SettingsHelper.cs) 先尝试读取主文件，失败时读取同名 `.bak`，再失败则使用默认值。主设置文件未能读取时，即使备份曾启用自动控制，本次也强制停用。主文件能读取但风扇结构无效时，只重置风扇配置。
2. 三类 JSON 各自先写同目录的 `.tmp`。已有主文件时，程序尝试将上一份复制为 `.bak`，再用临时文件替换主文件。首次保存通常没有备份。备份只保留最近一份，复制失败也可能继续保存。`.tmp` 不参与启动恢复。
3. 迁移旧版 `data` 前，先停止风扇控制、核实已交还并正常退出所有版本。备份新旧两处数据。在同一台电脑上，只将缺少的 `settings.json`、历史文件和自定义主题、插件模板复制到账户数据目录，跳过已有文件。显示配置和采集器由程序生成。排错时只提供脱敏信息，设置可能含网页服务口令或插件参数，勿将真实配置、备份和日志提交到仓库。
4. 已有新设置或更换电脑时，先备份当前风扇方案，再按需用 [FanBackup.cs](src/FanTemp.FanControl/FanBackup.cs) 的 `.tfc` 格式导入原来的四套方案。载入会替换草稿中的四套方案，默认停用，不授予硬件控制权限。单条曲线用 `.preset`。手动导出这两种文件时默认定位运行账户的「文档」目录，用户可以另选位置。启用调速前需重新核对本机接线、控制通道、温度源和曲线。

### 修改风扇字段时要验证两种文件

以增加一项曲线参数为例，先检查 `FanRule` 的默认值、`DeepClone` 和 `IsValid`，再核对编辑器、预览、运行时求值以及两条保存路径。

| 路径 | 当前约定 | 最小回归用例 |
| --- | --- | --- |
| 应用设置 `settings.json` | `SettingsHelper` 读写整个 `Settings`。风扇配置在 `Fans` 下，`Profiles` 必须有四项，`Mode` 是 0～3 的索引。同一方案内控制通道不能重复，同一通道内温度源不能重复 | 用非默认值编辑，验证取消不生效、应用后重新加载仍保留该值。另测风扇结构无效时其他设置仍能读出 |
| 导出方案 `.tfc` | 文件格式版本为 `1`，独立于应用版本。文件最大 4 MiB。读取时校验产品标记、格式版本和方案，拒绝重复字段、未知字段或缺失的必填字段。导出省略 `Enabled`，导入强制停用 | 用四套不同的方案导出再读回，逐项比较数据，并验证缺字段、坏数据和启用标志的处理 |

`FanBackup.ConfigureFields` 会把嵌套模型中除 `FanSettings.Enabled` 外的可序列化属性标成必填。新增属性可能使此前导出的同格式文件无法读取。修改模型时要明确文件格式的处理方式，并补测试。单条曲线由 [FanPreset.cs](src/FanTemp.FanControl/FanPreset.cs) 的 `Read` 和 `Write` 处理，与整套方案的格式相互独立。

## 4. 设置如何从编辑变为生效

以“修改温控曲线并点应用”为例，可沿以下调用顺序设置断点。

1. `SettingsForm` 从当前 `Settings` 深拷贝出草稿。`FanPage` 和编辑器操作草稿中的 `Fans`。取消时丢弃尚未提交的改动。**临时测试会实际调速**，需要单独确认，约 5 秒后结束并尝试恢复。
2. `SettingsForm.ApplySettings` 判断风扇配置是否改变。存在改动且启用控制时，`FanActions.Confirm` 校验方案、设备、允许范围及温度源，显示核对页。返回修改保留草稿。确认时重新核对当前硬件快照。
3. [SettingsChanger.Merge](src/FanTemp/src/Core/Actions/SettingsChanger.cs) 把草稿合并到当前设置的副本，保留运行期间变化的统计值等字段。`pending.TrySave()` 失败时提示错误并返回，未提交的新方案不进入运行时。
4. 保存成功后才合并到当前配置。[AppActions.ApplyAllSettings](src/FanTemp/src/Core/Actions/AppActions.cs) 刷新应用状态，重新同步草稿中的监控项。风扇配置有变化时由 `FanActions.Apply` 决定启动、停止或拒绝接管。**文件已保存和硬件已接管是两个检查点。**

| 操作 | 行为 |
| --- | --- |
| 首次运行 | 默认停用自动控制，仍可查看支持的通道和测速读数 |
| 普通退出 | 保存设置并尝试交还本次接管的通道。原先已启用的方案保留启用意图 |
| 重新启动 | 原设置已启用时，启动观察器给尚未出现的设备约 20 秒等待时间。当前 Windows 用户、方案、设备和温源的确认信息仍匹配时才尝试恢复 |
| 托盘“停止控制” | 停止输出，清除本机确认信息，并尝试保存停用状态。若保存失败应先排查写入问题 |
| 换电脑、换账号或调整接线 | 重新核对通道和实际接线。物理接线改变可能不会改变传感器标识，软件无法据此判断风扇用途 |

## 5. 风扇控制的三个边界

### 测速和可写通道

`UIController` 创建 `HardwareMonitor`，后者向 `FanRuntime` 传入同一硬件对象与同步锁。`FanRuntime.Discover` 枚举温度输入，并筛选 Super I/O、NVIDIA 和 AMD 硬件上具有有效控制对象和范围的输出。重复标识会被排除。能显示 CPU 温度、风扇转速或泵速，并不代表存在可写通道。独立 USB 水冷控制器需要单独验证和适配。

[FanSpeed.cs](src/FanTemp/src/System/HardwareServices/FanSpeed.cs) 中的 `FanReadings` 在现有硬件锁内每轮读取各测速传感器一次。主面板、横条、任务栏、硬件详情和风扇页共用同一轮整数 RPM，网页读取同轮缓存。风扇页另有定时器负责规则预览与设备状态，转速随监控刷新同步更新。优先保留手选接口，即使停转也不改选。明确标注的接口按用途匹配，只有一个未分配的通用接口在转时可作为 CPU 显示候选。多个通用接口无法区分时由用户指定。

[FanMapper.cs](src/FanTemp/src/System/HardwareServices/FanMapper.cs) 同时构建可选测速接口和监控项绑定。仅在「硬件与系统」可见时随同一轮数据传递接口列表。下拉框使用接口和设备型号保存偏好，同名冲突时加上传感器标识。手选设备离线时保留选择。风扇控制页仍仅展示可控制的接口。

[HardwareMonitor.cs](src/FanTemp/src/System/HardwareMonitor.cs) 打开硬件库时，若已有主板但没有 Super I/O，先重新枚举一次主板组，再建立传感器映射。「重新检测设备」在控制和试转均停止时调用已有的硬件重载流程。普通刷新只采样，不重复打开硬件库。

风扇页在同一硬件内按名称配对。只有同名测速传感器与控制输出各一个时才关联 RPM。显示层按硬件型号分组，保留 `Fan #2` 这样的接口短名。不要根据序号、别名或唯一转动的风扇推断控制对象，也不要用监控页的 [FanMapper.cs](src/FanTemp/src/System/HardwareServices/FanMapper.cs) 替代控制绑定。

新建曲线与看板共用 CPU、GPU 温度筛选规则。仅当用户切换到温控曲线且接口尚无规则时，才为明确识别的 CPU 风扇、CPU 水泵或显卡风扇预选温度源。优先选同一设备上用户已指定且可用的单个测点。自动选择显卡温度时按设备标识匹配。机箱风扇、用途不明的接口、CPU 最高核心动态读数和多颗 CPU 无法明确对应时，均需用户选择。预选只改草稿，用户可手动修改。用 [FanSourceChecks.cs](tests/FanTemp.UI.Tests/FanSourceChecks.cs) 验证多卡、缺测及修改显示偏好时不会擅自更换规则的测点。

对在线接口，转速缺测或无法配对时显示 `-- RPM`，传感器明确报告零转速时显示 `0 RPM`。列表和编辑页在转速旁只显示设备报告的调速百分比。已下发调速目标的通道使用写入后的有效读数，保留 0%，缺测或等待温度时留空。硬件自动通道只在实测转速大于零时显示百分比。编辑页单独预览目标。不同接口报告的百分比含义可能不同，不能据此推断实测 RPM 或确认驱动执行了最新指令。不能因零转速就判定写入失败或改动驱动的零转速设置。

### 规则求值和时间

- `FanSettings` 有标准、静音、性能、游戏四套方案。单个通道支持硬件自动、固定输出和温控曲线。`FanEngine.Evaluate` 只计算决策。阶梯曲线保留回差状态，切换方案或替换配置时应重置，预览与运行时各用独立实例。
- 多个温度源分别计算，取最高有效输出。当前延迟取规则顺序中最后一条给出非自动输出的规则，可能与产生最高百分比的规则不同。调整规则顺序时需要回归这一点。
- `FanDecision.Percent` 为空可能表示正常交还硬件。`MissingInput` 标记输入失效，运行时按故障处理。一个必需温源失效时，不能只用剩余温源继续调速。

| 时间参数 | 作用 | 代码位置 |
| --- | --- | --- |
| `RefreshMs` | 监控界面刷新节奏 | `UIController` |
| 风扇列表定时器 | 每 1000 ms 刷新列表显示 | `FanPage` |
| `Fans.IntervalMs` | 自动控制采样间隔，默认 1000 ms，范围 100～5000 ms | `FanSettings` 和 `FanRuntime.Tick` |
| `FanRule.DelayMs` | 输出改变前等待目标持续稳定，范围 0～9999 ms | `FanEngine` 和 `FanOutputs.Apply` |

`FanRuntime` 使用独立的后台定时器。传感器预热、待执行的输出和临时测试截止时间可能提前唤醒它。界面刷新频率无法用来推算实际写入次数。

每个温源和输出分别记录最近一次有效赋值。实际读取前清除受跟踪传感器在 LibreHardwareMonitor 进程内的 `Min`，本轮有效赋值会重新填入该值。恒温时同样生效，缓存命中不续期。此操作不影响 `Max` 和 FanTemp 独立统计的趋势历史。时效按单调时钟从读取开始计算，在每次写入曲线目标前复核。升级硬件库时应验证相同值重新赋值、未赋值和空值三种情况。

### 输出和交还

`FanRuntime.ReadAndControl` 检查当前设备、范围、温源身份与数据新鲜度。`FanRuntimeOutputs.cs` 中的 `FanOutputs` 跟踪实际控制对象和已接管状态，执行限幅、延迟、写入及交还。界面绘制、列表刷新和曲线预览不应直接调用硬件写入接口。

仅采样超时时，按各通道的温源依赖暂停并尝试交还受影响的输出，固定输出和其他独立通道继续运行。保留原方案、启用状态和本次控制授权。通过现有采样循环等待该通道的全部原温源恢复有效采样，通道和授权仍匹配时才恢复调速。短暂超时不弹窗，持续超时或短时间内反复中断时合并提醒。手动停止后不自动恢复。

控制通道被占用、关键温源丢失、读数无效、接口变化或写入失败时，运行时停止并尝试交还已接管通道。交还失败需单独告警并阻止自动恢复。进程被强制终止、系统崩溃或驱动失效时，不能保证交还成功。模拟测试无法证明具体硬件能够安全恢复。

## 6. 常见维护任务与排查

| 现象或需求 | 建议检查顺序 |
| --- | --- |
| 设置看似丢失 | 先在「关于 → 打开数据目录」核对实际运行账户及其 `settings.json`，检查修改时间、目录可写性和备份。若旧数据只存在原 EXE 旁的 `data` 中，按第 3 节迁移。不要先点「全部重置」 |
| 重启后自动控制关闭 | 先区分主配置读取失败、风扇结构无效、硬件绑定变化、温源失效及控制冲突。保留原文件，在隔离副本排查。不要用手改启用标志绕过核对 |
| 有 RPM 却不能编辑 | 检查 `FanRuntime.Discover` 是否取得有效控制对象，确认范围与标识是否有效。只有测速信号的设备可以出现在监控页 |
| 有百分比却无对应转速 | 检查 `FanReadings.Collect` 的同设备唯一配对，再检查 `FanPage` 的显示条件。设备百分比不能换算成实测 RPM |
| 温度采样超时 | 对照日志中的等锁、控扇轮次硬件总耗时、最慢硬件类型及其耗时。最慢项只统计本轮调速线程实际执行的读取，无法分解其他线程持锁期间的耗时 |
| 设置保存成功但实际输出未变化 | 先核对当前模式、通道目标与硬件回读，再查 `FanDevice.Waiting`、`FanRuntime.Snapshot.Error`、温源的新鲜度和 `FanDecision`。最后看 `FanOutputs.Apply` 是否仍在等待延迟、目标与上次相同，或已交还硬件 |
| 新增一个设置项 | 修改持久化模型、默认值、草稿复制与合并、页面读写和实际使用点，验证取消、应用、重启。运行期统计字段要检查合并排除项 |
| 增加或调整文案 | 同步 [九种语言资源](src/FanTemp/resources/lang)。缺少译文时会尝试英文回退，测试时还应检查键是否齐全、长文案和窗口缩放 |
| 修改主题或插件 | 内置[主题](src/FanTemp/resources/themes)和[插件模板](src/FanTemp/resources/plugins)随程序编译。[ThemeFileService.cs](src/FanTemp/src/ThemeEditor/ThemeFileService.cs) 将主题保存到账户数据目录下的 `themes/`，插件模板可放在 `plugins/`。同名 JSON 优先于内置内容。移走自定义文件后重新启动即可恢复内置主题或模板。保留上游作者署名，避免把用户的插件实例参数写回模板 |

**联网功能**　[PluginExecutor.cs](src/FanTemp/src/Plugins/PluginExecutor.cs) 和 [NetworkSpeedTester.cs](src/FanTemp/src/Core/NetworkSpeedTester.cs) 使用系统默认的 HTTPS 证书校验。修改请求或代理设置时，应同时检查直连与代理路径，确认无效证书会被拒绝。日常本地监控和调速无需启用联网功能。

## 7. 打包与交付检查

版本统一来自 [src/Directory.Build.props](src/Directory.Build.props)。只需编译或运行模拟测试时可停在第 1 节。准备更新本地发布包时，在项目根目录运行下列命令。

```powershell
./build-portable.ps1
```

- 脚本从 PATH 查找 `dotnet`，要求 .NET 8 SDK 或更高版本，使用项目内的 `.tools/packages` 作为 NuGet 包缓存。首次执行时让脚本完成还原。只有在依赖已按该缓存路径还原后才使用 `-NoRestore`。
- `./build-portable.ps1 -BuildOnly` 在 `dist/` 的独立目录中生成 `FanTemp.exe`。使用脚本输出的实际路径。省略 `-BuildOnly` 才会在 `发布/` 中生成用户程序和源码 ZIP。
- 验证独立 EXE 时，将脚本生成的 `FanTemp.exe` 复制到独立空目录，保留文件名。再从 `tests/FanTemp.UI.Tests/bin/Release/net48/` 复制 `FanTemp.UI.Tests.exe` 和测试专用的 `System.Reflection.DispatchProxy.dll`。只运行测试程序，检查没有外置应用依赖、配置文件和资源目录时的加载行为。
- 版本号由 `src/Directory.Build.props` 维护，采用 `主版本号.次版本号.修订号`。例如 `1.2.0` 对应关于页面 `V1.2.0`、Windows 文件版本和应用清单版本 `1.2.0.0`，发布时使用 Git 标签 `v1.2.0`。发版时同步说明文档中的版本号，在 GitHub Releases 发布更新说明和下载包。英文主页 `README.md` 和中文介绍 `README.zh-CN.md` 只保留通用项目介绍，不添加产品版本号、更新记录或下载入口。
- `发布/` 中只保留用户程序 `FanTemp.exe` 和源码 `FanTemp-V1.2.0-Source.zip`。GitHub Releases 附件沿用这两个文件名。打包脚本不会上传 GitHub。
- 升级依赖时检查运行所需的 DLL 是否已嵌入 EXE。源码 ZIP 由 `$sourceEntries` 收集构建、测试所需文件，包括 `FanTemp.sln`、`src/FanTemp/App.config`、内嵌资源、许可、说明文档和截图。增加新资源类型、项目或文档时，同步核对主项目的嵌入项和源码包清单。

### 改动后的最小验证

- **配置路径**　使用独立的测试目录和模拟数据验证首次保存、修改后再次保存、重启读取和备份。模拟主文件损坏时确认恢复后自动控制停用。实机复核时使用专门的测试账户，检查换目录、改名后仍使用同一数据目录，第二份程序不能同时运行，EXE 旁的旧 `data` 保持原样。
- **控制逻辑**　先运行规则与模拟硬件测试。重点检查缺失温源、重复标识、目标变动、延迟、写入失败、停止及恢复失败。实机验证单独记录设备、接口、驱动和交还结果。
- **界面**　运行离屏测试，检查九种语言、窗口缩放、滚动、列表转速归零和恢复、核对页返回及取消。真实系统托盘、不同 DPI 和多显示器仍需实际桌面验证。
- **交付物**　核对用户程序为单个可直接运行的 EXE。在「关于」页查看双语说明与许可，检查「打开数据目录」指向运行账户的 `%LOCALAPPDATA%\FanTemp`。验证首次运行时未启用 FPS 就不会提取 PresentMon，并检查自定义主题的覆盖与恢复。将源码 ZIP 解压到独立空目录，按第 1 节编译和测试，检查是否误依赖本地参考目录。

修改配置路径、支持范围、控制行为、资源结构或构建方式后，同步修订本指南对应章节。用户操作变化还需更新 [PORTABLE.md](PORTABLE.md)，重新构建后才能在「关于」页看到新版说明。不要直接修改 `dist/` 中的生成文件来修复源码问题。
