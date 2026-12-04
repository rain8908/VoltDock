# VoltDock — 外设电量坞 v2.0

轻量级 Windows 任务栏无线外设电量监测工具（.NET 8 + WPF 硬件加速界面，零外部依赖，单文件便携运行）。

> 灵感来源于 [thehiddenonelty/Peripheral-Battery-Monitor](https://github.com/thehiddenonelty/Peripheral-Battery-Monitor)（BatteryBar Device Edition）。

## 核心特性

### 1. 全新 WPF 三套桌面皮肤（实时一键切换）
内置 3 套风格迥异的桌面 UI，支持在 **控制中心 → 外观与设置** 或 **右键托盘菜单 → 切换界面皮肤** 实时切换并同步更新任务栏浮条、快捷弹窗与系统托盘图标：
- **Obsidian Fluent（暗夜玻璃）**：深空磨砂质感 + 环形电量微表盘，贴合 Windows 11 深色任务栏。
- **Machined Telemetry（工业仪表）**：阳极氧化石墨灰 + 14/16 格发光 LED 电池柱 + 等宽遥测数字 + 信号橙低电预警。
- **Studio Glass（极简白瓷）**：清透白瓷质感 + 2×2 环形电池小组件，视觉清爽克制。

### 2. 任务栏无感融合与交互
- **任务栏同排嵌入**：基于 Win32 + UIAutomation 自动寻找右下角托盘左侧空闲槽位，不抢占游戏/应用焦点（`WS_EX_NOACTIVATE`），全屏自动隐藏。
- **单击 / 双击分工**：单击任务栏浮条或托盘图标弹出紧凑快捷弹窗；双击直接打开完整控制中心（设备置顶管理、16 套协议目录、外观与轮询设置）。
- **零侵入热插拔**：监听 `WM_DEVICECHANGE` 与系统休眠唤醒，外设插拔或唤醒后自动刷新，低电量时弹出一次托盘提醒。

### 3. 内置 16 套无线外设协议引擎
1. **ATK / VXE / VGN / Pulsar / CompX 无线鼠标**（BitMouse 64B 校验+旧版、CompX 17B、Pulsar 握手及 VID `373B/3554/3710` 自动发现）
2. **CompX / 狼蛛（AULA）/ Leobog 2.4G 无线键盘**（`3554:FA09` 20B 协议）
3. **MCHOSE 迈从无线鼠标**（A7 V2 Ultra、M7 Ultra、L7 Pro、K7 Ultra 等 Realtek 方案）
4. **Logitech 罗技 HID++ 2.0**（Lightspeed / Bolt / Unifying 与电压估算）
5. **Razer 雷蛇 91B 增强协议**（25+ 型号 + 通用自动探测）
6. **SteelSeries 赛睿**（Nova 7/3/Pro、经典 Arctis 7/1/9/Pro、Aerox、Rival、Prime）
7. **ASUS ROG**（Harpe、Keris、Gladius III、Chakram X、OMNI、Azoth）
8. **Corsair 海盗船**（VOID PRO/ELITE、HS70）
9. **Rapoo 雷柏**（VT9 Pro V2、VT7/VT3/VT9 Gen 2、V700DIY-98）
10. **HyperX 极度未知**（Cloud II/Core/III/III S/Alpha 2、Pulsefire Haste 2）
11. **Sony INZONE & PlayStation**（INZONE H5 HID、INZONE H9 Win32 串口、DualSense / Edge、DualShock 4）
12. **CHERRY 樱桃**（MX 3.0S Wireless、PIXIU 75）
13. **Xbox 无线手柄**（原生 `xinput1_4.dll`）
14. **Windows 蓝牙 PnP 电量**（`DEVPKEY_Bluetooth_Battery`）
15. **标准 HID 电池规范**（`0x06:0x20` / `0x85:0x66`）
16. **本机笔记本电池**（可选开关）

## 命令行参数

- `VoltDock.exe`：正常后台运行并驻留任务栏/托盘。
- `VoltDock.exe --demo`：演示模式（使用虚拟多设备数据，不改写用户注册表），方便预览三套皮肤。
- `VoltDock.exe --demo --theme telemetry`：以指定皮肤启动演示模式（可选 `obsidian` / `telemetry` / `studio`）。
- `VoltDock.exe --diagnose`：扫描并导出本机外设与协议诊断报告。
- `VoltDock.exe --self-test`：运行内置协议解析、任务栏停靠、皮肤与托盘图标自检。

## 构建与发布

```powershell
dotnet build -c Release --nologo
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist --nologo
```

## 灵感来源与致谢

- 本项目的核心创意、任务栏托盘左侧同排嵌入形态以及单击弹窗 / 双击控制中心的轻量化交互思路，灵感来源于 **[thehiddenonelty/Peripheral-Battery-Monitor](https://github.com/thehiddenonelty/Peripheral-Battery-Monitor)**（BatteryBar Device Edition）。
- **VoltDock** 在此灵感基础上采用 `.NET 8 + WPF` 独立重写了全部界面与底层架构：全新设计了三套可实时切换的桌面皮肤与 WPF 悬浮右键菜单，并将无线外设支持扩展至 16 套模块化协议引擎（涵盖 ATK / VXE / VGN / CompX 键鼠、MCHOSE、Logitech、Razer、SteelSeries、ASUS ROG、Corsair、Rapoo、HyperX、Sony INZONE & DualSense/DS4、CHERRY、Xbox、Windows 蓝牙与标准 HID 电池等）。
- 感谢原作者 [thehiddenonelty](https://github.com/thehiddenonelty) 以及开源硬件社区对各品牌只读 HID 电量报告格式的公开探索与分享。

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。

