<p align="center"><img src="src/FanTemp/resources/assets/app.png" width="64" alt=""></p>
<h1 align="center">FanTemp</h1>
<p align="center"><strong>Windows desktop and taskbar monitoring with custom fan curves</strong></p>
<p align="center">English · <a href="README.zh-CN.md"><strong>简体中文</strong></a></p>

FanTemp monitors your PC and controls supported fans on Windows. View detailed readings on the desktop and keep just a few, such as CPU temperature, GPU temperature and fan speed, in the taskbar.

<p align="center">
  <img src="docs/images/panel-en.png" width="30%" alt="Desktop panel showing CPU and GPU usage, temperatures and fan speeds">
  <img src="docs/images/fans-en.png" width="58%" alt="Controllable fan headers grouped by motherboard and graphics card, with RPM and control modes">
</p>
<p align="center"><em>Desktop panel and fan controls. Readings are simulated. Header names and connections are examples.</em></p>

## Hardware monitoring

- Choose which readings appear on the desktop and taskbar. Customize their labels, units and order independently.
- Track CPU and GPU temperatures, load and power alongside memory and VRAM usage, disk activity, network speeds and FPS.
- Select the graphics card, drive, network adapter and temperature sensors to monitor, and set temperature alerts.
- Adjust the range of each power, clock speed or fan speed bar. FanTemp shows whether the limit came from the hardware, a default or your own setting.

## Fan control

Hardware controls the fans by default. For supported fans, you can set a fixed output or draw a curve that adjusts fan speed as temperatures change. Preview curves before applying them and switch between Normal, Quiet, Performance and Gaming profiles.

The dashboard and fan curves share temperature readings. When you create a curve, FanTemp suggests a sensor for recognized CPU fans, CPU pumps and graphics card fans. You can change it or choose a sensor yourself for case fans and unidentified headers.

![Fan curve editor showing temperature on the horizontal axis and requested output on the vertical axis](docs/images/curve-en.png)

> [!WARNING]
> Check connections, minimum stable output and cooling safeguards against your board manual and BIOS. Close other tools controlling the same outputs. Support depends on the hardware and drivers. Some boards require PawnIO. If something goes wrong, choose **Fan control → Stop control** and verify actual speeds. A crash or driver failure can prevent a return to hardware control.

## Running FanTemp

FanTemp requires Windows x64, .NET Framework 4.8 or 4.8.1, and administrator rights. If Windows already includes either version, no additional runtime is needed. The interface is available in nine languages, including English, Simplified Chinese and Traditional Chinese.

**Run `FanTemp.exe` directly.** Languages, themes, plugin templates and libraries are built in. Each Windows account can run one instance at a time. FanTemp stores settings and history in `%LOCALAPPDATA%\FanTemp` for the account running it. Choose **About → Open data folder** to see the files. PresentMon is extracted there only when needed for FPS monitoring.

Local monitoring and fan control work without plugins or the web view. Plugins and the speed test use Windows certificate validation for HTTPS requests. The optional web view uses HTTP and has no password by default. Keep it off the public internet.

[User guide](PORTABLE.md#english) · [Developer guide (Chinese)](DEVELOPMENT.md)

## License and credits

FanTemp is an independent adaptation of [LiteMonitor](https://github.com/Diorser/LiteMonitor) and [FanCtrl](https://github.com/lich426/FanCtrl). It uses [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) and [PresentMon](https://github.com/GameTechDev/PresentMon). The application icon and tray animation frames come from FanCtrl. FanTemp is released under [GNU GPL v3](LICENSE). See the [third-party notices](THIRD-PARTY-NOTICES.md) for individual licenses and credits.
