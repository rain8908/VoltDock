<div align="center">

<img src="docs/logo.png" width="96" height="96" alt="VoltDock Logo" />

<h1>VoltDock</h1>

<p><strong>轻量级 Windows 任务栏无线外设电量坞 · 内置 31 套原生协议引擎</strong></p>

<p>
  <a href="https://github.com/rain8908/VoltDock/releases/latest"><img src="https://img.shields.io/github/v/release/rain8908/VoltDock?label=version&color=0ea5e9" alt="版本" /></a>
  <a href="https://github.com/rain8908/VoltDock/actions/workflows/release.yml"><img src="https://img.shields.io/github/actions/workflow/status/rain8908/VoltDock/release.yml?label=build" alt="构建状态" /></a>
  <a href="https://dotnet.microsoft.com/download/dotnet/10.0"><img src="https://img.shields.io/badge/.NET-10%20LTS%20(RollForward%2011%2B)-512BD4" alt=".NET 10 LTS" /></a>
  <img src="https://img.shields.io/badge/protocols-31-10b981" alt="31 套协议" />
  <img src="https://img.shields.io/badge/runtime%20deps-0-0284c7" alt="零外部依赖" />
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-475569" alt="平台支持" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-22c55e" alt="MIT 许可" /></a>
</p>

<p>
  <a href="README.md">English</a> ·
  <strong>简体中文</strong> ·
  <a href="README.zh-TW.md">繁體中文</a> ·
  <a href="README.ja.md">日本語</a> ·
  <a href="#快速开始">快速开始</a> ·
  <a href="#三套实时桌面皮肤">界面皮肤</a> ·
  <a href="#内置-31-套无线外设协议引擎">31 套协议</a> ·
  <a href="#本地构建与发布">本地构建</a> ·
  <a href="CHANGELOG.md">更新日志</a>
</p>

</div>

**VoltDock（外设电量坞）** 是一款基于 **.NET 10 LTS + WPF** 打造的零外部依赖 Windows 10/11 任务栏无线外设电量监测工具（已开启 `Major RollForward`，前向兼容 `.NET 11+`）。它无感嵌入系统托盘左侧且绝不抢占游戏焦点，通过原生 Win32 HID / PnP / XInput / 串口直连读取无线鼠标、键盘、耳机、手柄、蓝牙设备与 USB UPS 电量，并内置三套可一键实时切换的桌面皮肤。

| 协议覆盖能力 | 实时桌面皮肤 | 第三方 NuGet 依赖 | 发布形态 |
| :---: | :---: | :---: | :---: |
| **31 套模块化引擎**（65+ 品牌） | **3 套实时皮肤**（暗夜 / 仪表 / 白瓷） | **0**（纯原生 Win32 + WPF） | **约 51 MB** 安装包 / **约 699 KB** 便携版 |

> 灵感来源于 [thehiddenonelty/Peripheral-Battery-Monitor](https://github.com/thehiddenonelty/Peripheral-Battery-Monitor)（BatteryBar Device Edition）。

![VoltDock 三套桌面皮肤与任务栏浮条预览](docs/screenshots/hero-themes.png)

---

## 三套实时桌面皮肤

支持在 **控制中心 → 外观与设置** 或 **自定义 WPF 右键悬浮菜单** 中一键切换皮肤，实时联动任务栏浮条、快捷弹窗、右键菜单与系统托盘图标：

- **Obsidian Fluent（暗夜玻璃）**：深空磨砂质感 + 环形电量微表盘，贴合 Windows 11 深色任务栏。
- **Machined Telemetry（工业仪表）**：阳极氧化石墨灰 + 14/16 格发光 LED 电池柱 + 等宽遥测数字 + 信号橙低电预警。
- **Studio Glass（极简白瓷）**：清透白瓷浅色质感 + 2×2 环形电池小组件，视觉清爽克制。

### Obsidian Fluent（暗夜玻璃）— 设备总览与右键菜单
![Obsidian Fluent 控制中心与右键菜单](docs/screenshots/control-center-obsidian.png)

### Machined Telemetry（工业仪表）— 实时换肤与设置中心
![Machined Telemetry 工业仪表皮肤与设置中心](docs/screenshots/control-center-telemetry-settings.png)

### Studio Glass（极简白瓷）— 设备总览与右键菜单
![Studio Glass 极简白瓷皮肤与右键菜单](docs/screenshots/control-center-studio.png)

---

## 核心特性

- **任务栏无感嵌入与多屏微调**：自动避让 Win10/11 托盘左侧图标与小组件（支持副屏任务栏 `Shell_SecondaryTrayWnd`），提供**紧凑模式**、**`-200px ~ +200px` 水平微调**、**悬浮模式自由拖动记忆**、Per-Monitor 高 DPI 像素对齐与全屏游戏自动隐藏。
- **全能控制中心、14 天趋势图与内置帮助页**：**单击**（或可选**悬停 350ms**）展开快捷电量浮层；**双击**打开控制中心——涵盖**设备总览**（原位改名、改图标、左右调序、隐藏恢复、24h 休眠缓存、Xbox 蓝牙/XInput 自动去重）、**电量趋势**（24h/7d 折线图与保守续航估算）、**31 套协议**、**外观与设置**（4 语实时热切换、安全检查更新）及图文并茂的**使用帮助页**。
- **双通道提醒与安全只读查询**：监听热插拔与系统休眠唤醒自动同步；支持自由切换**主题浮层 / Windows 系统通知 / 两者同时**（配一键「测试提醒」），覆盖**低电量**与**充满电（100%）**提醒并内置**全屏免打扰**；坚持只读查询、绝不盲写硬件寄存器。

---

## 内置 31 套无线外设协议引擎

### 国产与新锐无线键鼠协议

| 序号 | 协议模块 | 覆盖品牌与典型型号 |
| :-: | :--- | :--- |
| 1 | **ATK / VXE / VGN / Pulsar / CompX** | ATK ZERO / F1 / X1 / A9 / 星闪 NearLink / Holtek / Hechi / Duckbill、VXE R1 / MAD R、VGN F1 / MasterGT、Pulsar X2H / Fusion2、红龙 / XM2we 及通用 CompX |
| 2 | **MCHOSE 迈从全系外设** | M7 / L7 / A7 / K7 / A5 V3 / G3 鼠标、V9 Turbo+ / V9 Pro 2 / X9 耳机、G75 / G87 / K87 / K99 2.4G 键盘 |
| 3 | **万灵 / LAMZU / Glorious** | 万灵 WLmouse Beast X 全系、LAMZU Maya / Atlantis / Thorn / Paro / Inca、攻击鲨 R5 Ultra、Glorious Model O/D、迈从 A5 旧款（Feature `0x83`） |
| 4 | **攻击鲨 / 多彩 / 英菲克（博通 2.4G）** | 攻击鲨 X3 Max / X6 / X11 / R1 / V3 Pro / V6、多彩 M900 Pro、英菲克、IO Nova SE（纯被动广播监听，零写包） |
| 5 | **双飞燕血手幽灵 Bloody** | 血手幽灵 R73 Pro / SG5 Pro 双通道无线鼠标（`VID 1956`） |
| 6 | **达摩鲨 / 唯佐 / 多彩 M800** | Darmoshark M3 / M3S / N3 / N5、唯佐 Waizowl OGM 8K、多彩 Delux M800 Pro（`VID 248A / 1915`） |
| 7 | **永嘉鑫 YJX 方案鼠标** | VGN 蜻蜓 Y2 / F1 V2、迈从 G3 A、NACODEX（`0xFF01:0x0010`） |
| 8 | **黑爵 / 狼蛛 / NuPhy / 洛斐 / 高斯 / VGN** | 黑爵 AK820 Pro/MAX & AJ200、狼蛛 F108 / F87 / MINI60 HE、前行者 EWEADN、高斯 GS3075T、NuPhy IO、洛斐 Flow Lite84、VGN V98Pro V4 |
| 9 | **CompX / 狼蛛 / Leobog 2.4G 键盘** | 狼蛛 AULA F75 / F87 Pro / F99、Leobog Hi75C Pro（`3554:FA09` 20 字节协议） |
| 10 | **Keychron 渴创 / SKN / Akko / Wobkey** | Keychron / SKN Ultra-Link 8K、Nape Pro、VGN 渴创平台、Akko 阿考 8K / Wobkey / Telink（`0xFF1C:0x0092`） |
| 11 | **融源 RongYuan / 阿斯盾 / Akko / 魔极客** | 阿斯盾 AUSDOM 98Pro（`3151:4021`）、Akko、魔极客 MonsGeek 等 `VID 3151` 三模键盘（`0xFFFF:0x0002` Feature `0xF7` / `0x82`） |
| 12 | **Rapoo 雷柏** | VT9 Pro V2、VT7 / VT3 / VT9 Gen 2（Nordic）、V700DIY-98 |
| 13 | **CHERRY 樱桃** | CHERRY MX 3.0S Wireless、PIXIU 75 |

### 国产与主机无线手柄协议

| 序号 | 协议模块 | 覆盖品牌与典型型号 |
| :-: | :--- | :--- |
| 14 | **Flydigi 飞智** | 黑武士 Vader 4 / 5 Pro、八爪鱼 Apex 4 / 5 / 6（纯只读 `GET_INFO`，不抢占飞智空间站） |
| 15 | **GameSir 盖世小鸡** | 启明星 2 / Nova 2 Lite（`0xFF7A`）、飓风 Cyclone 2（`0xFFF0`） |
| 16 | **Betop 北通** | 北通鲲鹏 20（`BTP-KP20EB`）及同协议家族 |
| 17 | **8BitDo 八位堂** | 猎户座 Ultimate 2（2.4G / 蓝牙 / D-Input）、Ultimate 3（免切模式读取） |
| 18 | **Nintendo Switch / Joy-Con** | Switch Pro Controller（含兼容副厂）、Joy-Con (L/R) |
| 19 | **Xbox 无线手柄** | 原生 `xinput1_4.dll` 无线手柄电量读取 |

### 无线耳机、国际大厂与通用电源协议

| 序号 | 协议模块 | 覆盖品牌与典型型号 |
| :-: | :--- | :--- |
| 20 | **EDIFIER 漫步者电竞 HECATE** | HECATE G5 Max / 底座版 / G5 MAX v2（`VID 35BB`，带节流唤醒防爆音） |
| 21 | **Audeze / Skullcandy** | Audeze Maxwell / Maxwell 2（PC & Xbox）、Skullcandy PLYR / 720（原生 Airoha RACE） |
| 22 | **Logitech 罗技 HID++ 2.0** | Lightspeed / Bolt / Unifying 键鼠与耳机（含电压曲线估算） |
| 23 | **Razer 雷蛇** | 91B 增强协议（25+ 已知型号 + 通用自动探测） |
| 24 | **SteelSeries 赛睿** | Arctis Nova 7 / 3 / Pro、经典 Arctis 7 / 1 / 9 / Pro、Aerox、Rival、Prime |
| 25 | **ASUS ROG 玩家国度** | Harpe、Keris、Gladius III、Chakram X、OMNI 接收器、Azoth |
| 26 | **Corsair 海盗船** | VOID / HS70、Bragi 耳机（VOID v2 / HS80 / HS80 MAX / Virtuoso SE·XT·MAX）、Slipstream 键鼠与 K65 PLUS |
| 27 | **HyperX 极度未知** | Cloud Alpha / Alpha 2 / Flight / Flight S / II / III / III S / Stinger 2、Pulsefire Haste 2 |
| 28 | **Sony INZONE & PlayStation** | INZONE H5 / H9 / H9 II / Buds（左/右/盒）、PULSE 3D / Gold、DualSense / Edge、DualShock 4 |
| 29 | **Windows 蓝牙 PnP** | 所有向系统上报 `DEVPKEY_Bluetooth_Battery` 的蓝牙外设（内置国产品牌图标识别） |
| 30 | **标准 USB HID / USB UPS** | 标准 HID 电池规范（`0x06:0x20` / `0x85:0x66`）与 APC / CyberPower / 山特 USB UPS |
| 31 | **本机笔记本电池** | 可选开关显示本机电池电量 |

---

## 快速开始

前往 [Releases 页面](https://github.com/rain8908/VoltDock/releases/latest) 按需下载（文件名自动携带版本号 `vX.Y.Z` 并附 `SHA256SUMS.txt`）：

- **`VoltDock-v2.3.2-win-x64-setup-singlefile.exe`**（约 82.6 MB，**推荐**）：自研现代 WPF 一键安装器（无边框圆角 Obsidian/Studio 双主题自适应、4 语界面、自动读取并预填老版本路径、平滑迁移旧安装、极简 1 文件安装目录、内置 MiSans 字体及同款现代卸载弹窗）。
- **`VoltDock-v2.3.2-win-x64-setup-appdir.exe`**（约 90.4 MB）：自研现代 WPF `AppDir` 一键安装器，将运行库解压至 `app\` 子目录获得最快冷启动，根目录仅保留启动快捷方式，并支持在自定义选项中自由切换布局。
- **`VoltDock-v2.3.2-win-x64.msi`**（约 76 MB）：原生 64 位 Windows Installer `.msi` 安装包（WiX 5，免 UAC 单文件安装目录，支持 `msiexec /i ... /qn` 企业静默部署与标准升级卸载）。
- **`VoltDock-v2.3.2-win-x64-portable.exe`**（约 15.9 MB）：轻量便携单文件版（内置 MiSans 字体），需系统已安装 [.NET 10 / 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)。
- **`VoltDock-v2.3.2-win-x64-standalone.exe`**（约 82.6 MB）：免安装独立单文件版，内置完整 `.NET 10` 运行时与 MiSans 字体，双击即用。

### 常用命令行参数

```powershell
VoltDock.exe                           # 正常后台运行并驻留任务栏与系统托盘
VoltDock.exe --demo                    # 演示模式（虚拟多设备数据与历史趋势图）
VoltDock.exe --demo --theme telemetry  # 指定皮肤启动演示（obsidian / telemetry / studio）
VoltDock.exe --demo --lang en          # 指定界面语言（auto / zh-cn / zh-tw / en / ja）
VoltDock.exe --diagnose                # 扫描本机外设并导出 VoltDock-Diagnostics.txt
VoltDock.exe --self-test               # 运行内置 31 套协议、停靠、多语言、历史与皮肤自检
```

---

## 本地构建与发布

需在 Windows 安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)：

```powershell
# 可选：构建前自动拉取官方未修改 MiSans 字体用于内嵌
./scripts/fetch-misans.ps1

# 编译 Release
dotnet build -c Release --nologo

# 打包轻量便携单文件版
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist/portable --nologo

# 打包免装运行时独立单文件版与现代 WPF 单文件安装器（复制为 *-setup-singlefile.exe）
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist/standalone --nologo

# 打包现代 WPF AppDir 安装器与原生 MSI（WiX 5）
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o dist/installer-payload --nologo
./scripts/build-appdir-overlay.ps1 -SingleFileExe dist/standalone/VoltDock.exe -AppDir dist/installer-payload -OutputZip dist/appdir-overlay/appdir-overlay.zip
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:AppDirOverlayZip=dist/appdir-overlay/appdir-overlay.zip -o dist/setup-appdir --nologo
wix build -arch x64 -ext WixToolset.UI.wixext -ext WixToolset.Util.wixext -d ProductVersion=2.3.2.0 -d SourceExe=dist\standalone\VoltDock.exe installer\VoltDock.wxs -o dist\VoltDock-v2.3.2-win-x64.msi
```

---

## 灵感来源与致谢

- 本项目的核心创意、任务栏托盘左侧同排嵌入形态以及单击弹窗 / 双击控制中心的轻量化交互思路，灵感来源于 **[thehiddenonelty/Peripheral-Battery-Monitor](https://github.com/thehiddenonelty/Peripheral-Battery-Monitor)**（BatteryBar Device Edition）。
- **VoltDock** 在此灵感基础上采用 `.NET 10 LTS + WPF` 独立重写了全部界面与底层架构：全新设计了三套可实时切换的桌面皮肤与 WPF 悬浮右键菜单，并将无线外设支持扩展至 31 套模块化协议引擎。
- 感谢原作者 [thehiddenonelty](https://github.com/thehiddenonelty) 以及开源硬件社区（包括 [battery-hub](https://github.com/battery-hub/battery-hub)、[libsdl-org/SDL](https://github.com/libsdl-org/SDL)、[oitsukiii/betop-battery](https://github.com/oitsukiii/betop-battery)、[pedrosegato/gamesir-reverse-engineering](https://github.com/pedrosegato/gamesir-reverse-engineering)、[AJAY0406/Gamesir-Nova-2-Lite-Battery-Detection](https://github.com/AJAY0406/Gamesir-Nova-2-Lite-Battery-Detection) 等 MIT / zlib 开源协议规范贡献者）对各品牌只读 HID 电量报告格式的公开整理与分享。
- 正式发行包在构建期自动内嵌官方未修改的 **MiSans** 字体（© 小米公司，依据 [MiSans 字体知识产权许可协议](https://hyperos.mi.com/font) 免费商用，原始字体文件不包含于本 MIT 开源源码仓库中）。

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
