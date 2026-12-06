<div align="center">

<img src="docs/logo.png" width="96" height="96" alt="VoltDock Logo" />

<h1>VoltDock</h1>

<p><strong>Lightweight Windows Taskbar Peripheral Battery Monitor with 31 Native Wireless Protocols</strong></p>

<p>
  <a href="https://github.com/rain8908/VoltDock/releases/latest"><img src="https://img.shields.io/github/v/release/rain8908/VoltDock?label=version&color=0ea5e9" alt="Version" /></a>
  <a href="https://github.com/rain8908/VoltDock/actions/workflows/release.yml"><img src="https://img.shields.io/github/actions/workflow/status/rain8908/VoltDock/release.yml?label=build" alt="Build" /></a>
  <a href="https://dotnet.microsoft.com/download/dotnet/10.0"><img src="https://img.shields.io/badge/.NET-10%20LTS%20(RollForward%2011%2B)-512BD4" alt=".NET 10 LTS" /></a>
  <img src="https://img.shields.io/badge/protocols-31-10b981" alt="31 Protocols" />
  <img src="https://img.shields.io/badge/runtime%20deps-0-0284c7" alt="Zero Runtime Dependencies" />
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-475569" alt="Platform" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-22c55e" alt="MIT License" /></a>
</p>

<p>
  <strong>English</strong> ·
  <a href="README.zh-CN.md">简体中文</a> ·
  <a href="README.zh-TW.md">繁體中文</a> ·
  <a href="README.ja.md">日本語</a> ·
  <a href="#quick-start">Quick Start</a> ·
  <a href="#live-themes">Themes</a> ·
  <a href="#31-built-in-protocols">Protocols</a> ·
  <a href="#build-from-source">Build</a> ·
  <a href="CHANGELOG.md">Changelog</a>
</p>

</div>

**VoltDock** is a zero-dependency, hardware-accelerated WPF taskbar battery monitor for Windows 10/11 built on **.NET 10 LTS** (with `Major RollForward` for `.NET 11+`). It docks seamlessly beside your Windows system tray without stealing focus, talks directly to wireless mice, keyboards, headsets, gamepads, Bluetooth devices, and USB UPS units over native Win32 HID/PnP/XInput/Serial APIs, and switches cleanly between three live desktop skins.

| Protocol Coverage | Live Desktop Themes | External NuGet Deps | Distribution |
| :---: | :---: | :---: | :---: |
| **31 Modular Engines** (65+ brands) | **3 Instant Skins** (Dark / Telemetry / Light) | **0** (Pure Win32 + WPF) | **~51 MB** Installer / **~699 KB** Portable |

> Inspired by [thehiddenonelty/Peripheral-Battery-Monitor](https://github.com/thehiddenonelty/Peripheral-Battery-Monitor) (BatteryBar Device Edition).

![VoltDock Three Live Themes and Taskbar Strip Preview](docs/screenshots/hero-themes.png)

---

## Live Themes

Switch instantaneously between three distinct desktop themes in **Control Center → Appearance & Settings** or directly inside the **custom WPF right-click menu** — syncing the taskbar strip, quick flyout, context menu, and programmatic tray icon in real time:

- **Obsidian Fluent**: Deep smoked-glass dark surfaces with crisp radial battery rings tuned for Windows 11 dark taskbars.
- **Machined Telemetry**: Anodized graphite telemetry shell with 14/16-segment glowing LED battery meters, monospace readouts, and signal-orange low-battery alerts.
- **Studio Glass**: Clean porcelain light aesthetic with a 2×2 circular battery widget grid.

### Obsidian Fluent — Device Overview & Context Menu
![Obsidian Fluent Control Center and Context Menu](docs/screenshots/control-center-obsidian.png)

### Machined Telemetry — Live Theme Switcher & Settings
![Machined Telemetry Settings](docs/screenshots/control-center-telemetry-settings.png)

### Studio Glass — Light Mode Overview & Context Menu
![Studio Glass Control Center and Context Menu](docs/screenshots/control-center-studio.png)

---

## Core Capabilities

- **Seamless Taskbar Docking & Multi-Monitor**: Automatically locates open space left of the Windows system tray (including secondary taskbars via `Shell_SecondaryTrayWnd`), offers **Compact Mode**, **`-200px` to `+200px` horizontal offset**, **free-drag floating positioning**, Per-Monitor high DPI alignment, and auto-hides for fullscreen games/videos.
- **Rich Control Center, 14-Day Trends & Built-In Help**: **Single-click** (or optional **350ms hover**) opens the quick flyout; **double-click** opens the Control Center with **Device Overview** (inline rename, icon cycling, reorder, hide/restore, 24h sleep cache & Xbox BT/XInput dedup), **Battery Trends** (24h/7d charts & conservative runtime estimation), **31 Protocols**, **Settings** (live 4-language switching & safe GitHub Release update checker), and a visual **Help & Guide** tab.
- **Theme-Synced & Native Windows Alerts**: Reacts to `WM_DEVICECHANGE` and sleep/resume automatically, supports selectable **Theme Card / Windows System Notification / Both** delivery (with one-click **Test Alert**) for **Low Battery** and **Fully Charged (100%)** events, includes **Fullscreen Do Not Disturb**, and strictly avoids blind undocumented hardware writes.

---

## 31 Built-In Protocols

### Wireless Mice & Keyboards (Domestic & Enthusiast Ecosystems)

| # | Protocol Module | Covered Brands & Models |
| :-: | :--- | :--- |
| 1 | **ATK / VXE / VGN / Pulsar / CompX** | ATK ZERO / F1 / X1 / A9 / NearLink / Holtek / Hechi / Duckbill, VXE R1 / MAD R, VGN F1 / MasterGT, Pulsar X2H / Fusion2, Redragon / XM2we & generic CompX |
| 2 | **MCHOSE Full Ecosystem** | M7 / L7 / A7 / K7 / A5 V3 / G3 mice, V9 Turbo+ / V9 Pro 2 / X9 headsets, G75 / G87 / K87 / K99 2.4G keyboards |
| 3 | **WLmouse / LAMZU / Glorious** | WLmouse Beast X series, LAMZU Maya / Atlantis / Thorn / Paro / Inca, Attack Shark R5 Ultra, Glorious Model O / D Wireless, MCHOSE A5 legacy (Feature `0x83`) |
| 4 | **Attack Shark / Delux / Inphic (Beken)** | Attack Shark X3 Max / X6 / X11 / R1 / V3 Pro / V6, Delux M900 Pro, Inphic, IO Nova SE (pure passive broadcast, zero writes) |
| 5 | **A4Tech Bloody** | Bloody R73 Pro / SG5 Pro dual-channel wireless mice (`VID 1956`) |
| 6 | **Darmoshark / Waizowl / Delux M800** | Darmoshark M3 / M3S / N3 / N5, Waizowl OGM 8K, Delux M800 Pro (`VID 248A / 1915`) |
| 7 | **YJX Platform Mice** | VGN Dragonfly Y2 / F1 V2, MCHOSE G3 A, NACODEX (`0xFF01:0x0010`) |
| 8 | **AJAZZ / AULA / NuPhy / Lofree / GANSS / VGN** | AJAZZ AK820 Pro / MAX & AJ200, AULA F108 / F87 / MINI60 HE, EWEADN, GANSS GS3075T, NuPhy IO, Lofree Flow Lite84, VGN V98Pro V4 |
| 9 | **CompX / AULA / Leobog 2.4G Keyboards** | AULA F75 / F87 Pro / F99, Leobog Hi75C Pro (`3554:FA09` 20-byte HID) |
| 10 | **Keychron / SKN / Akko / Wobkey** | Keychron & SKN Ultra-Link 8K, Nape Pro, VGN Keychron platform, Akko 8K / Wobkey / Telink (`0xFF1C:0x0092`) |
| 11 | **RongYuan / AUSDOM / Akko / MonsGeek** | AUSDOM 98Pro (`3151:4021`), Akko, MonsGeek & compatible `VID 3151` tri-mode keyboards (`0xFFFF:0x0002` Feature `0xF7` / `0x82`) |
| 12 | **Rapoo** | VT9 Pro V2, VT7 / VT3 / VT9 Gen 2 (Nordic), V700DIY-98 |
| 13 | **CHERRY** | CHERRY MX 3.0S Wireless, PIXIU 75 |

### Wireless Gamepads

| # | Protocol Module | Covered Brands & Models |
| :-: | :--- | :--- |
| 14 | **Flydigi** | Vader 4 / 5 Pro, Apex 4 / 5 / 6 (read-only `GET_INFO`, does not hijack Space Station) |
| 15 | **GameSir** | Nova 2 / Nova 2 Lite (`0xFF7A`), Cyclone 2 (`0xFFF0`) |
| 16 | **Betop** | Kunpeng 20 (`BTP-KP20EB`) & compatible `VID 20BC` receivers |
| 17 | **8BitDo** | Ultimate 2 (2.4G / Bluetooth / D-Input), Ultimate 3 (no mode switching) |
| 18 | **Nintendo Switch** | Switch Pro Controller (incl. compatible clones), Joy-Con (L/R) |
| 19 | **Xbox Wireless** | Native `xinput1_4.dll` controller battery polling |

### Wireless Headsets, Global Peripherals & System Power

| # | Protocol Module | Covered Brands & Models |
| :-: | :--- | :--- |
| 20 | **Edifier HECATE** | HECATE G5 Max / Dock Edition / G5 MAX v2 (`VID 35BB`, throttled wake) |
| 21 | **Audeze / Skullcandy** | Audeze Maxwell / Maxwell 2 (PC & Xbox), Skullcandy PLYR / 720 (native Airoha RACE) |
| 22 | **Logitech HID++ 2.0** | Lightspeed / Bolt / Unifying mice, keyboards & headsets with voltage-curve fallback |
| 23 | **Razer Wireless** | 91-byte Feature Report protocol (25+ models + generic auto-probing) |
| 24 | **SteelSeries** | Arctis Nova 7 / 3 / Pro, classic Arctis 7 / 1 / 9 / Pro, Aerox, Rival, Prime |
| 25 | **ASUS ROG** | Harpe, Keris, Gladius III, Chakram X, OMNI Receiver, Azoth |
| 26 | **Corsair** | VOID / HS70, Bragi headsets (VOID v2 / HS80 / HS80 MAX / Virtuoso SE·XT·MAX), Slipstream mice & K65 PLUS |
| 27 | **HyperX** | Cloud Alpha / Alpha 2 / Flight / Flight S / II / III / III S / Stinger 2, Pulsefire Haste 2 |
| 28 | **Sony INZONE & PlayStation** | INZONE H5 / H9 / H9 II / Buds (L/R/Case), PULSE 3D / Gold, DualSense / Edge, DualShock 4 |
| 29 | **Windows Bluetooth PnP** | All Bluetooth devices reporting `DEVPKEY_Bluetooth_Battery` |
| 30 | **Standard USB HID & UPS** | USB HID Battery Strength (`0x06:0x20`), Battery System (`0x85:0x66`), APC / CyberPower / Santak USB UPS |
| 31 | **System Laptop Battery** | Optional built-in Windows laptop battery toggle |

---

## Quick Start

Download from the [Latest Release](https://github.com/rain8908/VoltDock/releases/latest) (release binaries always include the version tag `vX.Y.Z` plus `SHA256SUMS.txt`):

- **`VoltDock-v2.3.2-win-x64-setup-singlefile.exe`** (~82.6 MB, **Recommended**): Modern WPF One-Click Installer (borderless rounded Obsidian/Studio card UI, auto dark/light & 4 languages, auto-detects & migrates previous install path, clean 1-file install dir, embedded MiSans, modern Uninstall dialog).
- **`VoltDock-v2.3.2-win-x64-setup-appdir.exe`** (~90.4 MB): Modern WPF One-Click Installer with unpacked `app\` subfolder for fastest cold launch (extracts its own `.NET 10` bundle in ~0.6s with zero duplicate runtime; includes in-UI layout selector).
- **`VoltDock-v2.3.2-win-x64.msi`** (~76 MB): Native 64-bit Windows Installer (`.msi`, WiX 5, per-user zero-UAC, 1-file install dir, enterprise `msiexec /i ... /qn` silent deployment & clean major upgrades).
- **`VoltDock-v2.3.2-win-x64-portable.exe`** (~15.9 MB): Lightweight portable single-file EXE with embedded MiSans (requires [.NET 10 / 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)).
- **`VoltDock-v2.3.2-win-x64-standalone.exe`** (~82.6 MB): Zero-install self-contained single-file EXE with bundled `.NET 10` runtime and embedded MiSans.

### Command-Line Flags

```powershell
VoltDock.exe                        # Start normally in taskbar & system tray
VoltDock.exe --demo                 # Preview UI with simulated devices & trend charts
VoltDock.exe --demo --theme studio  # Launch demo in obsidian | telemetry | studio skin
VoltDock.exe --demo --lang en       # Override UI language (auto | zh-cn | zh-tw | en | ja)
VoltDock.exe --diagnose             # Scan hardware and export VoltDock-Diagnostics.txt
VoltDock.exe --self-test            # Run built-in protocol, docking, i18n, history & theme self-tests
```

---

## Build from Source

Requires [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows:

```powershell
# Optional: fetch official unmodified MiSans fonts for build-time embedding
./scripts/fetch-misans.ps1

# Release build
dotnet build -c Release --nologo

# Portable single-file EXE
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist/portable --nologo

# Standalone EXE & Modern WPF Single-File Installer (rename/copy to *-setup-singlefile.exe)
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist/standalone --nologo

# Modern WPF AppDir Installer & native WiX 5 MSI
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o dist/installer-payload --nologo
./scripts/build-appdir-overlay.ps1 -SingleFileExe dist/standalone/VoltDock.exe -AppDir dist/installer-payload -OutputZip dist/appdir-overlay/appdir-overlay.zip
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:AppDirOverlayZip=dist/appdir-overlay/appdir-overlay.zip -o dist/setup-appdir --nologo
wix build -arch x64 -ext WixToolset.UI.wixext -ext WixToolset.Util.wixext -d ProductVersion=2.3.2.0 -d SourceExe=dist\standalone\VoltDock.exe installer\VoltDock.wxs -o dist\VoltDock-v2.3.2-win-x64.msi
```

---

## Inspiration & Credits

- Core concept, taskbar-inline docking placement, and single-click flyout / double-click control center workflow inspired by **[thehiddenonelty/Peripheral-Battery-Monitor](https://github.com/thehiddenonelty/Peripheral-Battery-Monitor)** (BatteryBar Device Edition).
- **VoltDock** is an independent clean-room `.NET 10 LTS + WPF` implementation featuring three live desktop themes, a custom WPF context menu, and 31 modular wireless protocol engines.
- Special thanks to [thehiddenonelty](https://github.com/thehiddenonelty) and the open-source hardware community — including [battery-hub](https://github.com/battery-hub/battery-hub), [libsdl-org/SDL](https://github.com/libsdl-org/SDL), [oitsukiii/betop-battery](https://github.com/oitsukiii/betop-battery), [pedrosegato/gamesir-reverse-engineering](https://github.com/pedrosegato/gamesir-reverse-engineering), and [AJAY0406/Gamesir-Nova-2-Lite-Battery-Detection](https://github.com/AJAY0406/Gamesir-Nova-2-Lite-Battery-Detection) — for documenting read-only HID battery specifications under MIT / zlib licenses.
- Release builds embed official unmodified **MiSans** fonts (© Xiaomi Inc., free for commercial use under the [MiSans Font License](https://hyperos.mi.com/font)) fetched at build time and not redistributed in this MIT source repository.

## License

Released under the [MIT License](LICENSE).
