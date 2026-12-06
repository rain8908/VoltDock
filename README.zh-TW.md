<div align="center">

<img src="docs/logo.png" width="96" height="96" alt="VoltDock Logo" />

<h1>VoltDock</h1>

<p><strong>輕量級 Windows 工作列無線周邊電量監測工具 · 內建 31 套原生協定引擎</strong></p>

<p>
  <a href="https://github.com/rain8908/VoltDock/releases/latest"><img src="https://img.shields.io/github/v/release/rain8908/VoltDock?label=version&color=0ea5e9" alt="版本" /></a>
  <a href="https://github.com/rain8908/VoltDock/actions/workflows/release.yml"><img src="https://img.shields.io/github/actions/workflow/status/rain8908/VoltDock/release.yml?label=build" alt="建置狀態" /></a>
  <a href="https://dotnet.microsoft.com/download/dotnet/10.0"><img src="https://img.shields.io/badge/.NET-10%20LTS%20(RollForward%2011%2B)-512BD4" alt=".NET 10 LTS" /></a>
  <img src="https://img.shields.io/badge/protocols-31-10b981" alt="31 套協定" />
  <img src="https://img.shields.io/badge/runtime%20deps-0-0284c7" alt="零外部相依" />
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-475569" alt="支援平台" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-22c55e" alt="MIT 授權" /></a>
</p>

<p>
  <a href="README.md">English</a> ·
  <a href="README.zh-CN.md">简体中文</a> ·
  <strong>繁體中文</strong> ·
  <a href="README.ja.md">日本語</a> ·
  <a href="#快速開始">快速開始</a> ·
  <a href="#三套即時桌面主題">桌面主題</a> ·
  <a href="#內建-31-套無線周邊協定引擎">31 套協定</a> ·
  <a href="#從原始碼建置">建置方式</a> ·
  <a href="CHANGELOG.md">更新日誌</a>
</p>

</div>

**VoltDock** 是一款基於 **.NET 10 LTS + WPF** 打造的零外部相依 Windows 10/11 工作列無線周邊電量監測工具（已啟用 `Major RollForward`，向前相容 `.NET 11+`）。它能無感嵌入系統匣左側而不搶奪遊戲焦點，直接透過原生 Win32 HID / PnP / XInput / 序列埠介面讀取無線滑鼠、鍵盤、耳機、遊戲手把、藍牙裝置與 USB UPS 電量，並內建三套可一鍵即時切換的桌面主題。

| 協定涵蓋範圍 | 即時桌面主題 | 第三方 NuGet 相依 | 發佈版本 |
| :---: | :---: | :---: | :---: |
| **31 套模組化引擎**（65+ 品牌） | **3 套即時主題**（暗夜 / 儀表 / 白瓷） | **0**（純原生 Win32 + WPF） | **約 51 MB** 安裝檔 / **約 699 KB** 可攜版 |

> 靈感來源於 [thehiddenonelty/Peripheral-Battery-Monitor](https://github.com/thehiddenonelty/Peripheral-Battery-Monitor)（BatteryBar Device Edition）。

![VoltDock 三套桌面主題與工作列浮條預覽](docs/screenshots/hero-themes.png)

---

## 三套即時桌面主題

支援於 **控制中心 → 外觀與設定** 或 **自訂 WPF 右鍵懸浮選單** 中一鍵切換主題，即時同步更新工作列浮條、快捷彈窗、右鍵選單與系統匣圖示：

- **Obsidian Fluent（暗夜玻璃）**：深空霧面玻璃質感搭配環形電量表盤，完美融入 Windows 11 深色工作列。
- **Machined Telemetry（工業儀表）**：陽極氧化石墨灰介面搭配 14/16 格發光 LED 電池柱、等寬遙測數字與訊號橘低電量警示。
- **Studio Glass（極簡白瓷）**：清透淺色白瓷質感搭配 2×2 環形電池小工具，視覺俐落清爽。

### Obsidian Fluent（暗夜玻璃）— 裝置總覽與右鍵選單
![Obsidian Fluent 控制中心與右鍵選單](docs/screenshots/control-center-obsidian.png)

### Machined Telemetry（工業儀表）— 即時換膚與設定中心
![Machined Telemetry 工業儀表主題與設定中心](docs/screenshots/control-center-telemetry-settings.png)

### Studio Glass（極簡白瓷）— 裝置總覽與右鍵選單
![Studio Glass 極簡白瓷主題與右鍵選單](docs/screenshots/control-center-studio.png)

---

## 核心特色

- **工作列無感嵌入與多螢幕微調**：自動偵測主／副螢幕工作列可用空間（支援 `Shell_SecondaryTrayWnd`），提供**緊湊模式**、**`-200px ~ +200px` 水平微調**、**懸浮自由拖曳記憶**、Per-Monitor 高 DPI 對齊與全螢幕自動隱藏。
- **全能控制中心、14 天趨勢圖與內建說明頁**：**單擊**（或可選**懸停 350ms**）開啟快捷彈窗；**雙擊**開啟控制中心——包含**裝置總覽**（原位改名、切換圖示、左右調序、隱藏恢復、24h 休眠快取與 Xbox 藍牙／XInput 去重）、**電量趨勢**（24h／7d 折線圖與保守續航估算）、**31 套協定**、**外觀與設定**（4 語即時切換與安全檢查更新）及**使用說明頁**。
- **主題聯動提醒與安全唯讀查詢**：監聽熱插拔與系統喚醒自動同步；提供不搶焦點的**低電量**與**充滿電（100%）**自繪浮層提醒，支援**全螢幕免打擾**與柔和提示音，絕不盲寫硬體暫存器。

---

## 內建 31 套無線周邊協定引擎

### 無線滑鼠與鍵盤協定（含熱門新銳與公版方案）

| 編號 | 協定模組 | 支援品牌與代表型號 |
| :-: | :--- | :--- |
| 1 | **ATK / VXE / VGN / Pulsar / CompX** | ATK ZERO / F1 / X1 / A9 / 星閃 NearLink / Holtek / Hechi / Duckbill、VXE R1 / MAD R、VGN F1 / MasterGT、Pulsar X2H / Fusion2、Redragon / XM2we 與通用 CompX |
| 2 | **MCHOSE 邁從全系列** | M7 / L7 / A7 / K7 / A5 V3 / G3 滑鼠、V9 Turbo+ / V9 Pro 2 / X9 耳機、G75 / G87 / K87 / K99 2.4G 鍵盤 |
| 3 | **WLmouse / LAMZU / Glorious** | 萬靈 WLmouse Beast X 全系列、LAMZU Maya / Atlantis / Thorn / Paro / Inca、Attack Shark R5 Ultra、Glorious Model O/D、MCHOSE A5 舊款（Feature `0x83`） |
| 4 | **Attack Shark / Delux / Inphic（Beken 2.4G）** | Attack Shark X3 Max / X6 / X11 / R1 / V3 Pro / V6、Delux M900 Pro、Inphic、IO Nova SE（純被動廣播監聽，零寫入） |
| 5 | **A4Tech Bloody 血手幽靈** | Bloody R73 Pro / SG5 Pro 雙通道無線滑鼠（`VID 1956`） |
| 6 | **Darmoshark / Waizowl / Delux M800** | Darmoshark M3 / M3S / N3 / N5、Waizowl OGM 8K、Delux M800 Pro（`VID 248A / 1915`） |
| 7 | **YJX 方案無線滑鼠** | VGN Dragonfly Y2 / F1 V2、MCHOSE G3 A、NACODEX（`0xFF01:0x0010`） |
| 8 | **AJAZZ / AULA / NuPhy / Lofree / GANSS / VGN** | AJAZZ AK820 Pro/MAX & AJ200、AULA F108 / F87 / MINI60 HE、EWEADN、GANSS GS3075T、NuPhy IO、Lofree Flow Lite84、VGN V98Pro V4 |
| 9 | **CompX / AULA / Leobog 2.4G 鍵盤** | AULA F75 / F87 Pro / F99、Leobog Hi75C Pro（`3554:FA09` 20 位元組協定） |
| 10 | **Keychron / SKN / Akko / Wobkey** | Keychron / SKN Ultra-Link 8K、Nape Pro、VGN Keychron 平台、Akko 8K / Wobkey / Telink（`0xFF1C:0x0092`） |
| 11 | **RongYuan 融源 / AUSDOM / Akko / MonsGeek** | 阿斯盾 AUSDOM 98Pro（`3151:4021`）、Akko、MonsGeek 等 `VID 3151` 三模鍵盤（`0xFFFF:0x0002` Feature `0xF7` / `0x82`） |
| 12 | **Rapoo 雷柏** | VT9 Pro V2、VT7 / VT3 / VT9 Gen 2（Nordic）、V700DIY-98 |
| 13 | **CHERRY 櫻桃** | CHERRY MX 3.0S Wireless、PIXIU 75 |

### 無線遊戲手把協定

| 編號 | 協定模組 | 支援品牌與代表型號 |
| :-: | :--- | :--- |
| 14 | **Flydigi 飛智** | Vader 4 / 5 Pro、Apex 4 / 5 / 6（唯讀 `GET_INFO`，不干擾官方軟體） |
| 15 | **GameSir 蓋世小雞** | Nova 2 / Nova 2 Lite（`0xFF7A`）、Cyclone 2（`0xFFF0`） |
| 16 | **Betop 北通** | 鯤鵬 20（`BTP-KP20EB`）與同協定家族 |
| 17 | **8BitDo 八位堂** | Ultimate 2（2.4G / 藍牙 / D-Input）、Ultimate 3（免切換模式） |
| 18 | **Nintendo Switch / Joy-Con** | Switch Pro Controller（含相容副廠手把）、Joy-Con (L/R) |
| 19 | **Xbox 無線手把** | 原生 `xinput1_4.dll` 電量查詢 |

### 無線耳機、國際大廠與通用電源協定

| 編號 | 協定模組 | 支援品牌與代表型號 |
| :-: | :--- | :--- |
| 20 | **EDIFIER 漫步者電競 HECATE** | HECATE G5 Max / 底座版 / G5 MAX v2（`VID 35BB`，具節流喚醒機制） |
| 21 | **Audeze / Skullcandy** | Audeze Maxwell / Maxwell 2（PC & Xbox）、Skullcandy PLYR / 720（原生 Airoha RACE） |
| 22 | **Logitech 羅技 HID++ 2.0** | Lightspeed / Bolt / Unifying 鍵鼠與耳機（含電壓曲線估算） |
| 23 | **Razer 雷蛇** | 91B 增強協定（25+ 已知型號 + 通用自動偵測） |
| 24 | **SteelSeries 賽睿** | Arctis Nova 7 / 3 / Pro、經典 Arctis 7 / 1 / 9 / Pro、Aerox、Rival、Prime |
| 25 | **ASUS ROG 玩家共和國** | Harpe、Keris、Gladius III、Chakram X、OMNI 接收器、Azoth |
| 26 | **Corsair 海盜船** | VOID / HS70、Bragi 耳機（VOID v2 / HS80 / HS80 MAX / Virtuoso SE·XT·MAX）、Slipstream 鍵鼠與 K65 PLUS |
| 27 | **HyperX** | Cloud Alpha / Alpha 2 / Flight / Flight S / II / III / III S / Stinger 2、Pulsefire Haste 2 |
| 28 | **Sony INZONE & PlayStation** | INZONE H5 / H9 / H9 II / Buds（左/右/充電盒）、PULSE 3D / Gold、DualSense / Edge、DualShock 4 |
| 29 | **Windows 藍牙 PnP** | 所有向系統回報 `DEVPKEY_Bluetooth_Battery` 的藍牙周邊 |
| 30 | **標準 USB HID / USB UPS** | 標準 HID 電池規範（`0x06:0x20` / `0x85:0x66`）與 APC / CyberPower / Santak USB UPS |
| 31 | **本機筆電電池** | 可選開關顯示本機系統電池電量 |

---

## 快速開始

前往 [Releases 頁面](https://github.com/rain8908/VoltDock/releases/latest) 下載（檔名自動包含版本號 `vX.Y.Z` 並隨附 `SHA256SUMS.txt`）：

- **`VoltDock-v2.3.2-win-x64-setup-singlefile.exe`**（約 82.6 MB，**推薦**）：自研現代 WPF 一鍵安裝程式（無邊框圓角 Obsidian/Studio 雙主題自適應、4 語介面、自動讀取並預填舊版路徑、平滑遷移舊安裝、極簡 1 檔安裝目錄、內嵌 MiSans 字型與同款現代解除安裝視窗）。
- **`VoltDock-v2.3.2-win-x64-setup-appdir.exe`**（約 90.4 MB）：自研現代 WPF `AppDir` 一鍵安裝程式，將執行時期檔案解壓至 `app\` 子目錄以獲得最快冷啟動，根目錄僅留捷徑並支援於自訂選項切換版面配置。
- **`VoltDock-v2.3.2-win-x64.msi`**（約 76 MB）：原生 64 位元 Windows Installer `.msi` 安裝檔（WiX 5，免 UAC 單檔目錄部署，支援 `msiexec /i ... /qn` 靜默部署）。
- **`VoltDock-v2.3.2-win-x64-portable.exe`**（約 15.9 MB）：輕量可攜單檔版（內嵌 MiSans），需系統已安裝 [.NET 10 / 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)。
- **`VoltDock-v2.3.2-win-x64-standalone.exe`**（約 82.6 MB）：免安裝獨立單檔版，內含完整 `.NET 10` 執行時期與 MiSans 字型，點兩下即可使用。

### 常用命令列參數

```powershell
VoltDock.exe                           # 正常背景執行並常駐工作列與系統匣
VoltDock.exe --demo                    # 展示模式（虛擬多裝置資料與歷史趨勢圖）
VoltDock.exe --demo --theme telemetry  # 指定主題啟動展示（obsidian / telemetry / studio）
VoltDock.exe --demo --lang zh-tw       # 指定介面語言（auto / zh-cn / zh-tw / en / ja）
VoltDock.exe --diagnose                # 掃描本機周邊並匯出 VoltDock-Diagnostics.txt
VoltDock.exe --self-test               # 執行內建 31 套協定、停靠、多語言、歷史與主題自檢
```

---

## 從原始碼建置

需於 Windows 安裝 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)：

```powershell
# 選用：建置前自動拉取官方未修改 MiSans 字型進行內嵌
./scripts/fetch-misans.ps1

# 編譯 Release
dotnet build -c Release --nologo

# 封裝輕量可攜單檔版
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist/portable --nologo

# 封裝獨立單檔版與現代 WPF 單檔安裝程式（複製為 *-setup-singlefile.exe）
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist/standalone --nologo

# 封裝現代 WPF AppDir 安裝程式與原生 MSI（WiX 5）
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o dist/installer-payload --nologo
./scripts/build-appdir-overlay.ps1 -SingleFileExe dist/standalone/VoltDock.exe -AppDir dist/installer-payload -OutputZip dist/appdir-overlay/appdir-overlay.zip
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:AppDirOverlayZip=dist/appdir-overlay/appdir-overlay.zip -o dist/setup-appdir --nologo
wix build -arch x64 -ext WixToolset.UI.wixext -ext WixToolset.Util.wixext -d ProductVersion=2.3.2.0 -d SourceExe=dist\standalone\VoltDock.exe installer\VoltDock.wxs -o dist\VoltDock-v2.3.2-win-x64.msi
```

---

## 靈感來源與致謝

- 本專案的核心構想、工作列系統匣左側同排嵌入設計與單擊彈窗 / 雙擊控制中心的輕量化互動流程，靈感源自 **[thehiddenonelty/Peripheral-Battery-Monitor](https://github.com/thehiddenonelty/Peripheral-Battery-Monitor)**（BatteryBar Device Edition）。
- **VoltDock** 在此基礎上採用 `.NET 10 LTS + WPF` 獨立重寫全部介面與底層架構，打造三套可即時切換的桌面主題、WPF 懸浮右鍵選單與 31 套模組化協定引擎。
- 感謝原作者 [thehiddenonelty](https://github.com/thehiddenonelty) 以及開源硬體社群（包含 [battery-hub](https://github.com/battery-hub/battery-hub)、[libsdl-org/SDL](https://github.com/libsdl-org/SDL)、[oitsukiii/betop-battery](https://github.com/oitsukiii/betop-battery)、[pedrosegato/gamesir-reverse-engineering](https://github.com/pedrosegato/gamesir-reverse-engineering)、[AJAY0406/Gamesir-Nova-2-Lite-Battery-Detection](https://github.com/AJAY0406/Gamesir-Nova-2-Lite-Battery-Detection) 等 MIT / zlib 開源協定文件貢獻者）。
- 正式發行檔於建置期自動內嵌官方未修改之 **MiSans** 字型（© 小米公司，依據 [MiSans 授權協議](https://hyperos.mi.com/font) 免費商用，原始字型檔不包含於本 MIT 原始碼倉庫中）。

## 授權條款

本專案採用 [MIT License](LICENSE) 開源授權。
