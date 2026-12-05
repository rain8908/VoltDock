# VoltDock — 外设电量坞 v2.2

[![Release](https://img.shields.io/github/v/release/rain8908/VoltDock?color=10b981&label=Release)](https://github.com/rain8908/VoltDock/releases/latest)
[![Build](https://github.com/rain8908/VoltDock/actions/workflows/release.yml/badge.svg)](https://github.com/rain8908/VoltDock/actions/workflows/release.yml)
[![Runtime](https://img.shields.io/badge/.NET-10%20LTS%20%28RollForward%2011%2B%29-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0284c7)](https://github.com/rain8908/VoltDock/releases/latest)
[![License](https://img.shields.io/badge/License-MIT-slate)](LICENSE)

轻量级 Windows 任务栏无线外设电量监测工具（`.NET 10 LTS` + `WPF` 硬件加速界面，零外部 NuGet 依赖，单文件便携运行，已开启 `Major RollForward` 兼容 .NET 10 / 11+）。

> 灵感来源于 [thehiddenonelty/Peripheral-Battery-Monitor](https://github.com/thehiddenonelty/Peripheral-Battery-Monitor)（BatteryBar Device Edition）。

![VoltDock 三套桌面皮肤与任务栏浮条预览](docs/screenshots/hero-themes.png)

## 界面预览

### Obsidian Fluent（暗夜玻璃）— 设备总览与右键菜单
![Obsidian Fluent 控制中心与右键菜单](docs/screenshots/control-center-obsidian.png)

### Machined Telemetry（工业仪表）— 实时换肤与设置中心
![Machined Telemetry 工业仪表皮肤与设置中心](docs/screenshots/control-center-telemetry-settings.png)

### Studio Glass（极简白瓷）— 设备总览与右键菜单
![Studio Glass 极简白瓷皮肤与右键菜单](docs/screenshots/control-center-studio.png)

## 核心特性

### 1. 全新 WPF 三套桌面皮肤（实时一键切换）
内置 3 套风格迥异的桌面 UI，支持在 **控制中心 → 外观与设置** 或 **右键托盘/浮条悬浮菜单** 实时一键切换，并同步更新任务栏浮条、快捷弹窗、右键菜单与系统托盘图标：
- **Obsidian Fluent（暗夜玻璃）**：深空磨砂质感 + 环形电量微表盘，贴合 Windows 11 深色任务栏。
- **Machined Telemetry（工业仪表）**：阳极氧化石墨灰 + 14/16 格发光 LED 电池柱 + 等宽遥测数字 + 信号橙低电预警。
- **Studio Glass（极简白瓷）**：清透白瓷质感 + 2×2 环形电池小组件，视觉清爽克制。

### 2. 任务栏无感融合与交互
- **任务栏同排嵌入**：基于 Win32 + UIAutomation 自动寻找右下角托盘左侧空闲槽位，Per-Monitor 高 DPI 像素级对齐，不抢占游戏/应用焦点（`WS_EX_NOACTIVATE`），全屏自动隐藏。
- **单击 / 双击 / 右键分工**：单击任务栏浮条或托盘图标弹出紧凑快捷弹窗；双击直接打开完整控制中心（设备置顶管理、30 套协议目录、外观与轮询设置）；右键弹出与当前皮肤联动的圆角 WPF 悬浮菜单。
- **零侵入热插拔**：监听 `WM_DEVICECHANGE` 与系统休眠唤醒，外设插拔或唤醒后自动刷新，低电量时弹出一次托盘提醒。

### 3. 内置 30 套无线外设协议引擎（全面覆盖国产与国际主流外设）

#### 国产与新锐无线外设协议
1. **ATK / VXE / VGN / Pulsar / CompX 鼠标**：BitMouse 64B、CompX 17B、ATK Holtek、ATK 星闪 NearLink、Hechi、Duckbill、Pulsar Fusion2、红龙/XM2we 及通用 CompX
2. **MCHOSE 迈从全系外设**：M7/L7/A7/K7/A5 V3/G3 鼠标、V9 Turbo+/V9 Pro 2/X9 耳机、G75/G87/K87/K99 2.4G 键盘
3. **EDIFIER 漫步者电竞 HECATE**：G5 Max / 底座版 / G5 MAX v2 2.4G 与有线耳机
4. **万灵 WLmouse / LAMZU / Glorious / 攻击鲨 R5 Ultra / 迈从 A5**：Feature 0x83 无线鼠标族
5. **攻击鲨 / 多彩 / 英菲克（博通 2.4G）**：X3 Max/X6/X11/R1/V3 Pro/V6、多彩 M900 Pro 纯被动广播协议
6. **双飞燕血手幽灵 Bloody**：R73 Pro / SG5 Pro 双通道无线鼠标
7. **达摩鲨 / 唯佐 / 多彩 M800**：Darmoshark M3/M3S/N3/N5、Waizowl OGM 8K、Delux M800 Pro
8. **永嘉鑫 YJX 方案鼠标**：VGN 蜻蜓 Y2 / F1 V2、迈从 G3 A、NACODEX
9. **黑爵 / 狼蛛 / 前行者 / 高斯 / NuPhy / 洛斐 / VGN 键盘**：AK820 Pro/MAX、AJ200、AULA F108/F87/MINI60、GS3075T、NuPhy IO、Lofree Flow Lite84、VGN V98Pro V4
10. **CompX / 狼蛛 / Leobog 2.4G 无线键盘**：AULA F75 / F87 Pro / F99 20B 协议
11. **Keychron 渴创 / SKN / Akko 阿考 / Wobkey**：Ultra-Link 8K、Nape Pro、Akko 8K / Wobkey / Telink
12. **Rapoo 雷柏**：VT9 Pro V2、VT7/VT3/VT9 Gen 2、V700DIY-98
13. **Flydigi 飞智无线手柄**：黑武士 Vader 4/5 Pro、八爪鱼 Apex 4/5/6（纯只读 `GET_INFO`）
14. **GameSir 盖世小鸡手柄**：启明星 2 / Nova 2 Lite、飓风 Cyclone 2
15. **Betop 北通无线手柄**：北通鲲鹏 20 (`BTP-KP20EB`) 及同协议家族
16. **8BitDo 八位堂手柄**：猎户座 Ultimate 2 (2.4G / 蓝牙 / D-Input)、Ultimate 3

#### 国际大厂与通用协议
17. **Logitech 罗技 HID++ 2.0**（Lightspeed / Bolt / Unifying 与电压估算）
18. **Razer 雷蛇 91B 增强协议**（25+ 型号 + 通用自动探测）
19. **SteelSeries 赛睿**（Nova 7/3/Pro、经典 Arctis 7/1/9/Pro、Aerox、Rival、Prime）
20. **ASUS ROG**（Harpe、Keris、Gladius III、Chakram X、OMNI、Azoth）
21. **Corsair 海盗船**（VOID / HS70 / HS80 / Virtuoso SE·XT·MAX 耳机、Slipstream 键鼠与 K65 PLUS）
22. **HyperX 极度未知**（Cloud Alpha / Alpha 2 / Flight / Flight S / II / III / III S / Stinger 2、Pulsefire Haste 2）
23. **Sony INZONE / PULSE 3D / PlayStation**（INZONE H5/H9/H9 II/Buds、PULSE 3D/Gold、DualSense / Edge / DualShock 4）
24. **Audeze / Skullcandy 无线耳机**（Audeze Maxwell / Maxwell 2、Skullcandy PLYR / 720）
25. **CHERRY 樱桃**（MX 3.0S Wireless、PIXIU 75）
26. **Nintendo Switch / Joy-Con 手柄**（Switch Pro Controller 及兼容副厂、Joy-Con L/R）
27. **Xbox 无线手柄**（原生 `xinput1_4.dll`）
28. **Windows 蓝牙 PnP 电量**（`DEVPKEY_Bluetooth_Battery`，增强国产外设图标识别）
29. **标准 USB HID 电池 / USB UPS**（`0x06:0x20` / `0x85:0x66`，含 APC / CyberPower / 山特 UPS）
30. **本机笔记本电池**（可选开关）

## 下载与命令行参数

前往 [Releases 页面](https://github.com/rain8908/VoltDock/releases/latest) 按需下载对应单文件版本（文件名自动携带版本号 `vX.Y.Z`）：
- **`VoltDock-v2.2.0-win-x64-portable.exe`**（轻量便携版，约 692 KB）：需系统已安装 [.NET 10 / 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)。
- **`VoltDock-v2.2.0-win-x64-standalone.exe`**（免装运行时独立版，内置完整 .NET 10 运行时）：下载后在任意 Windows 10/11 电脑双击即用。

常用命令行参数：
- `VoltDock.exe`：正常后台运行并驻留任务栏/托盘。
- `VoltDock.exe --demo`：演示模式（使用虚拟多设备数据，不改写用户注册表），方便预览三套皮肤。
- `VoltDock.exe --demo --theme telemetry`：以指定皮肤启动演示模式（可选 `obsidian` / `telemetry` / `studio`）。
- `VoltDock.exe --diagnose`：扫描并导出本机外设与协议诊断报告。
- `VoltDock.exe --self-test`：运行内置协议解析、任务栏停靠、皮肤与托盘图标自检。

## 本地构建与发布

```powershell
# 编译 Release（需 .NET 10 SDK）
dotnet build -c Release --nologo

# 打包轻量便携单文件版
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist/portable --nologo

# 打包免装运行时独立单文件版
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist/standalone --nologo
```

## 灵感来源与致谢

- 本项目的核心创意、任务栏托盘左侧同排嵌入形态以及单击弹窗 / 双击控制中心的轻量化交互思路，灵感来源于 **[thehiddenonelty/Peripheral-Battery-Monitor](https://github.com/thehiddenonelty/Peripheral-Battery-Monitor)**（BatteryBar Device Edition）。
- **VoltDock** 在此灵感基础上采用 `.NET 10 LTS + WPF` 独立重写了全部界面与底层架构：全新设计了三套可实时切换的桌面皮肤与 WPF 悬浮右键菜单，并将无线外设支持扩展至 30 套模块化协议引擎（涵盖大量国产与国际主流外设）。
- 感谢原作者 [thehiddenonelty](https://github.com/thehiddenonelty) 以及开源硬件社区（包括 [battery-hub](https://github.com/battery-hub/battery-hub)、[libsdl-org/SDL](https://github.com/libsdl-org/SDL)、[oitsukiii/betop-battery](https://github.com/oitsukiii/betop-battery)、[pedrosegato/gamesir-reverse-engineering](https://github.com/pedrosegato/gamesir-reverse-engineering)、[AJAY0406/Gamesir-Nova-2-Lite-Battery-Detection](https://github.com/AJAY0406/Gamesir-Nova-2-Lite-Battery-Detection) 等 MIT/zlib 开源协议规范与文档贡献者）对各品牌只读 HID 电量报告格式的公开整理与分享。

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
