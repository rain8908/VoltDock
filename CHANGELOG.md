# Changelog

All notable changes to **VoltDock** are documented in this file.

## [v2.2.0] — 2026-12-05

### Added
- **14 new modular wireless battery protocol engines** (bringing total built-in protocols from **16 → 30**):
  - Gamepads: **Flydigi** (Vader 4/5 Pro, Apex 4/5/6), **GameSir** (Nova 2 Lite, Cyclone 2), **Betop** (Kunpeng 20), **8BitDo** (Ultimate 2 / Ultimate 3), **Nintendo Switch** (Pro Controller & Joy-Con).
  - Headsets: **Edifier HECATE** (G5 Max / Dock / v2 with throttled wake), **Audeze / Skullcandy** (Maxwell / Maxwell 2 / PLYR via native `HidD_GetInputReport` Airoha RACE).
  - Mice & Keyboards: **WLmouse / LAMZU / Glorious / Attack Shark R5 Ultra / MCHOSE A5** (`Feature 0x83`), **Beken 2.4G passive broadcast** (Attack Shark / Delux M900 / Inphic), **A4Tech Bloody**, **Darmoshark / Waizowl / Delux M800**, **YJX platform** (VGN Y2 / MCHOSE G3 A), **AJAZZ / AULA / NuPhy / Lofree / GANSS / VGN**, and **Keychron / SKN / Akko / Wobkey**.
- **Deep expansion of 6 existing protocols**:
  - **MCHOSE**: added V9 Turbo+ / V9 Pro 2 / X9 headsets, G75 / G87 / K87 / K99 keyboards, newer `4D` mice, and extra Realtek VIDs.
  - **ATK / CompX**: added NearLink, Holtek, Hechi, Duckbill, Pulsar Fusion2, and extended CompX vendor compatibility.
  - **Corsair**: added Bragi headsets (VOID v2 / HS80 / HS80 MAX / Virtuoso SE·XT·MAX) and Slipstream mice / K65 PLUS.
  - **HyperX**: added Cloud Alpha Wireless, Cloud Flight, Cloud Flight S, and Cloud Stinger 2 Wireless.
  - **Sony**: added INZONE Buds (L/R/Case), INZONE H9 II, and PULSE 3D / Gold / Platinum.
  - **Standard HID & Bluetooth**: added USB UPS recognition (APC / CyberPower / Santak) and expanded domestic peripheral icon classification.
- **Windows Installers (`installer/VoltDock.iss`)**: Added Inno Setup 6 installers in two clean directory layouts — `VoltDock-vX.Y.Z-win-x64-setup-singlefile.exe` (~67.6 MB setup, 3-file directory, ~76.5 MB disk) and `VoltDock-vX.Y.Z-win-x64-setup-appdir.exe` (~51.4 MB setup, `app\` subfolder runtime, fastest cold start) — with Simplified Chinese / English / Japanese wizard UI, per-user non-UAC default install, Start Menu/Desktop shortcuts, synced Launch-at-Login task, exact-manifest silent upgrade cleanup, and clean Windows uninstall.
- **Versioned release binary naming & `SHA256SUMS.txt`**: release binaries automatically carry the version tag (`setup-singlefile.exe`, `setup-appdir.exe`, `portable.exe`, `standalone.exe`) with SHA-256 checksums.
- **Multilingual documentation**: added English (`README.md`), Simplified Chinese (`README.zh-CN.md`), Traditional Chinese (`README.zh-TW.md`), and Japanese (`README.ja.md`) documentation plus multilingual Release notes.

### Changed
- Right-click tray menu and Control Center now dynamically display the live registered protocol count (`ProtocolRegistry.All.Length`).
- Expanded `SelfTestRunner` with deterministic frame parsing and checksum tests across all 30 protocol engines.

---

## [v2.1.0] — 2026-12-05

### Changed
- Upgraded target framework from `.NET 8` (EOL Nov 2026) to **`.NET 10 LTS`** (`net10.0-windows`) with `<RollForward>Major</RollForward>` for `.NET 11+` forward compatibility.
- Added dual single-file distribution in GitHub Releases & Actions CI: lightweight portable EXE and self-contained standalone EXE.

---

## [v2.0.0] — 2026-12-04

### Added
- Clean-room WPF UI redesign with 3 live-switching desktop themes (**Obsidian Fluent**, **Machined Telemetry**, **Studio Glass**).
- Custom theme-synced WPF floating right-click menu (`TrayMenuWindow`) and 7-resolution embedded app icon (`Assets/VoltDock.ico`).
- Initial 16 built-in wireless peripheral battery protocol engines, taskbar-inline docking, hotplug refresh, and built-in `--self-test` / `--diagnose` / `--demo` modes.
- Fixed cross-thread WPF startup initialization via explicit `DispatcherSynchronizationContext` and `Startup` deferral.
