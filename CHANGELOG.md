# Changelog

All notable changes to **VoltDock** are documented in this file.

## [v2.3.4] — 2026-12-07

### Added
- **Zero-Dependency Per-Session Instance IPC (`Native/InstanceSignal.cs`, `Program.cs`, `VoltDockApplication.cs`, `Services/InstallerEngine.cs`)**:
  - Launching VoltDock while it is already running now directly brings up the existing **Control Center** instead of only showing an "already running" dialog.
  - Installing or uninstalling first signals any running VoltDock instance to shut down gracefully (flushing preferences and disposing the tray icon cleanly with zero ghost icon) before falling back to `CloseMainWindow` / process termination.
- **Live Install Path Validation & Upfront Elevation Notice (`UI/SetupWindow.cs`, `Services/InstallerEngine.cs`)**:
  - Real-time validation in *Customize Options* immediately catches empty, relative, drive-root, Windows-system, invalid-character, and file-collision paths without interrupting typing.
  - Upfront notice on the welcome screen when a per-machine legacy install requires UAC elevation, cleanly aborting before modifying files if UAC is declined.
- **ETag Conditional Update Checks & Rate-Limit Backoff (`Services/UpdateChecker.cs`, `Services/AppPreferences.cs`)**:
  - Silent update checks send `If-None-Match` (`ETag`) headers (`304 Not Modified` consumes zero GitHub anonymous API quota) and apply a 6-hour backoff on HTTP 403/429 rate limits.
- **Unified CLI Argument Parser & `--help` (`Program.cs`)**:
  - Supports both `--key=value` and `--key value` across all CLI options, strictly validates boolean flags (`true/1/yes/on`, `false/0/no/off`), adds `--portable` / `--no-install`, and supports `--help`.

### Fixed
- **Transactional Stage-Then-Swap Installer with Automatic Rollback (`Services/InstallerEngine.cs`)**:
  - Both AppDir (`app.new` → `app.old` → `app`) and Single-File (`.new` → `.bak`) installs now stage and validate before replacing existing binaries, automatically rolling back on disk-full, permission, or extraction failures with actionable error guidance.
  - Added an explicit runtime file whitelist when mirroring adjacent development files so unrelated bystander files in the source folder are never copied.
  - Renamed setup executables (e.g., browser-renamed `VoltDock (1).exe`) still enter Setup mode automatically via embedded overlay detection while installed Single-File `VoltDock.exe` always boots the app cleanly.
- **Safe Uninstall Ordering & Shell-Escaped Self-Delete (`Services/InstallerEngine.cs`, `Program.cs`)**:
  - Removes files before deleting the *Apps & Features* registration (deferring registry deletion for self-locked uninstalls until cleanup launch succeeds) and replaces inline `cmd /c` string concatenation with a UTF-8 temporary `.cmd` script + `MoveFileExW` delete-on-reboot fallback.
  - Reports a clear completion notice when uninstalling an already-deleted directory.
- **Bundle Integrity & Signature Validation (`Services/SingleFileBundleExtractor.cs`)**:
  - Validates candidate bundle header offsets against header structure/bounds to reject signature collisions, bounds-checks all manifest entry offsets/sizes against executable length, and verifies extracted byte counts match `entry.Size`.
- **Fullscreen DND Alert Preservation (`VoltDockApplication.cs`)**:
  - Low-battery and full-charge alerts are no longer permanently consumed while fullscreen Do Not Disturb is active; exiting fullscreen now triggers pending alerts within ~650 ms.
- **Hardware Scan Error Visibility, 15s Timeout Guard & Async Safety (`VoltDockApplication.cs`, `UI/ControlCenterWindow.cs`)**:
  - Refactored `TriggerRefresh` and `InspectTaskbarSlotAsync` from `async void` to guarded `async Task`, added a 15-second total scan timeout, guaranteed `_refreshing` reset in `finally`, and surfaced scan failures in Control Center instead of silently showing "No devices".
- **User-Writable Crash & Diagnostics Logs (`Program.cs`, `Services/DiagnosticsLog.cs`)**:
  - Moved default crash logs and diagnostics reports from `BaseDirectory` to `%LocalAppData%\VoltDock\logs\` (with `%TEMP%` crash fallback) and added a user-visible crash dialog showing the log path.
- **Startup Entry & Persistence Hygiene (`Services/AppPreferences.cs`, `Services/BatteryHistoryStore.cs`, `Native/HidNative.cs`)**:
  - `LoadLaunchAtLoginState` only auto-repairs the Windows `Run` entry when the previously registered executable no longer exists on disk, preventing temporary portable copies from hijacking an installed startup path.
  - Logged persistence failures, surfaced a one-time non-blocking warning toast if settings fail to save, and added a `HidpValueCaps` 72-byte ABI size check plus 10 new regression tests in `SelfTestRunner`.

---

## [v2.3.3] — 2026-12-06

### Fixed
- **Installer Disk-Verified Version Detection & Stale Registry Resilience (`Services/InstallerEngine.cs`)**:
  - Fixed a bug where a leftover `HKCU\...\Uninstall\VoltDock` entry (e.g., from an earlier WPF installer test) shadowed later Inno Setup / MSI installs or uninstalls and caused the WPF installer to always report a stale version (such as `v2.3.1`).
  - `DetectExistingInstallation()` now inspects all candidates across `HKCU`, `HKLM`, `WOW6432Node`, WiX MSI, and Startup entries, ignores orphaned registry keys whose binaries no longer exist on disk, and reads the ground-truth PE version (`ProductVersion` / `FileVersion`) directly from the installed `VoltDock.exe` / `VoltDock.dll`.
  - When both `app\VoltDock.exe` and root `VoltDock.exe` exist, resolves the active binary via the Startup `Run` target and effective deployment timestamp (`Max(CreationTimeUtc, LastWriteTimeUtc)`).
- **Complete Legacy Inno Setup / MSI Migration (`Services/InstallerEngine.cs`)**:
  - Added `DetectAllLegacyInstallations()` so upgrading via the WPF installer always discovers and cleanly migrates any coexisting `HKLM` / `HKCU` Inno Setup or MSI registrations (requesting elevation via `Verb = "runas"` for per-machine entries) instead of stopping early at `HKCU\...\Uninstall\VoltDock`.
  - Switching to AppDir (`app\`) now also cleans up leftover flat root runtime manifests (`VoltDock.dll`, `VoltDock.deps.json`, `VoltDock.runtimeconfig.json`).
- **Manifest Version Sync (`app.manifest`)**: synced `<assemblyIdentity version>` to `2.3.3.0`.

---

## [v2.3.2] — 2026-12-06

### Added
- **Brand-New Modern WPF One-Click Installer & Uninstaller (`UI/SetupWindow.cs`, `Services/InstallerEngine.cs`, `Services/SingleFileBundleExtractor.cs`, `Native/ShellLinkHelper.cs`)**:
  - Borderless rounded Obsidian/Studio card UI matching VoltDock's visual language (auto dark/light tracking + quick theme toggle, 4 languages, native Win11 `OpenFolderDialog`, tactile toggle switches, silent CLI `--setup --quiet` / `--uninstall --quiet`).
  - Unified `VoltDock-v2.3.2-win-x64-setup.exe` lets users choose between **AppDir** (extracts its own `.NET 10` bundle + 7.8 MB host/CLR overlay directly to `app\` in ~0.6s for fastest cold launch with zero duplicate runtime) and **Single-File** (clean 1-file install directory) right inside Custom Options.
  - Automatically detects prior VoltDock installations across `HKCU`, `HKLM`, `WOW6432Node`, WiX MSI, and Startup entries, pre-fills the existing install path, and cleanly migrates legacy Inno Setup / MSI installations while preserving `%LocalAppData%\VoltDock` settings and 14-day history.
  - Matching modern Uninstall dialog registered in Windows *Apps & Features*, with optional settings/history purge and zero-residue self-cleanup.
- **Upgraded Polling Intervals (`10s`, `30s`, `1m`, `3m`, `5m`, and Custom `5s – 60m`)** (`Services/AppPreferences.cs`, `UI/ControlCenterWindow.cs`, `UI/QuickFlyoutWindow.cs`):
  - Replaced `10 min` and `15 min` presets with **`10s`**, **`30s`**, and an inline **Custom** interval editor (`seconds` / `minutes` unit toggle + live range clamping) while seamlessly migrating legacy `RefreshIntervalMinutes` settings.
- **Build-Time Official MiSans Typography (`scripts/fetch-misans.ps1`, `UI/ThemePalette.cs`, `VoltDock.csproj`)**:
  - Automatically fetches unmodified official Xiaomi `MiSans-Regular.ttf` (400) & `MiSans-Semibold.ttf` (600) at build/CI time (excluded from the MIT Git repo via `.gitignore`) and embeds them across all installers, portable, and standalone builds, with Xiaomi MiSans attribution in Settings.

### Fixed
- **Control Center Scroll-Jump-to-Top (`UI/ControlCenterWindow.cs`, `UI/VectorVisuals.cs`)**: reused a persistent `ScrollViewer` with `DynamicResource` scrollbar theming so clicking any option, switching theme/language, or background polling preserves exact scroll position (resetting to top only when switching navigation tabs), and background refreshes no longer interrupt typing in custom fields.
- **Transient Floating-Strip Bounce on Settings Change (`VoltDockApplication.cs`, `Native/TaskbarDockLocator.cs`)**: kept the active taskbar dock snapshot intact while rescanning in the background and applied optimistic inline positioning during width/offset/theme changes so the strip never flashes above the taskbar.

---

## [v2.3.1] — 2026-12-06

### Added
- **Selectable Notification Style (`AlertDeliveryMode`: Theme Card / Windows Notice / Both)** (`Models/BatteryReading.cs`, `Services/AppPreferences.cs`, `VoltDockApplication.cs`, `UI/ControlCenterWindow.cs`):
  - Choose between VoltDock's theme-synced floating toast card, native **Windows System Notifications** (persisted in Windows Notification Center history, clickable to open Quick Flyout or update downloads), or **Both** simultaneously (with smart anti-double-chime audio handling).
- **One-Click `🔔 Test Alert` Preview Button (`UI/ControlCenterWindow.cs`, `Services/Localizer.cs`)**: preview your currently selected alert style immediately from Settings across all 4 built-in languages.

### Fixed
- **Offline Sleep Cache Timestamp & Clock-Skew Resilience (`Services/AppPreferences.cs`, `Services/ProtocolRegistry.cs`)**: ensured `UpdateOfflineCache` respects explicit timestamps deterministically and added clock-skew tolerance (`-15 min`) so NTP backward adjustments never prematurely hide sleeping peripherals.

---

## [v2.3.0] — 2026-12-06

### Added
- **Local JSON persistence & automatic migration (`Services/AppPreferences.cs`)**: moved preferences, per-device rules, and offline snapshots to `%LocalAppData%\VoltDock\settings.json` with atomic writes and automatic one-time migration from legacy `HKCU\Software\VoltDock` registry settings.
- **14-day battery history & conservative runtime estimator (`Services/BatteryHistoryStore.cs`, `UI/ControlCenterWindow.cs`)**: records throttled battery & charging samples in `%LocalAppData%\VoltDock\history.json`, adds a dedicated **Battery Trends** tab with native WPF vector line charts (`24h` / `7d`, charging highlights, low-battery reference line, hover tooltips), and estimates remaining hours only when continuous discharge data is statistically reliable.
- **Per-device management, offline sleep cache & Xbox dedup (`Services/ProtocolRegistry.cs`, `UI/ControlCenterWindow.cs`)**:
  - Persists last-known battery for sleeping wireless devices (configurable Off / 6h / 24h / 72h, default 24h) rendered dimmed in taskbar and Control Center with one-click Forget.
  - Inline device rename, clickable icon-type cycling (Mouse / Keyboard / Headset / Gamepad / Generic), left/right display reordering, and device hiding with collapsible restore list.
  - Automatic deduplication when an Xbox controller reports over both exact Windows Bluetooth PnP and coarse 4-step XInput, keeping exact Bluetooth readings while preserving multi-controller slots.
- **Theme-synced alert toast engine (`UI/AlertToastWindow.cs`, `VoltDockApplication.cs`)**: non-focus-stealing bottom-right alert cards for **Low Battery**, **Fully Charged (100%)**, and **Updates**, with **Fullscreen Game/Video Do Not Disturb** and optional soft system sound.
- **Taskbar strip customization & multi-monitor support (`UI/DockStripWindow.cs`, `Native/TaskbarDockLocator.cs`, `Native/WindowNative.cs`)**:
  - **Compact mode** (~30% narrower strip), optional **Hover to Open Flyout** (350ms hover delay, auto-close on leave), **Target Display** selector supporting secondary taskbars (`Shell_SecondaryTrayWnd`) with automatic unplug fallback, **`-200px` to `+200px` horizontal offset**, and **free drag-and-remember positioning** in Floating mode.
- **Live 4-language UI & GitHub Release update checker (`Services/Localizer.cs`, `Services/UpdateChecker.cs`, `Program.cs`)**:
  - Zero-dependency hot-switching UI across **System Auto / Simplified Chinese / Traditional Chinese / English / Japanese** (plus `--lang` CLI flag) with instant window reload.
  - Manual & optional daily silent GitHub Release check (`rain8908/VoltDock`) showing version + highlights and opening the browser to download safely (no silent self-downloading binaries).
- **Built-in Help & Button Legend tab (`UI/ControlCenterWindow.cs`)**: added a 4-language **Help & Guide** tab documenting every card button symbol, taskbar mouse/keyboard shortcut, status color & sleep cache behavior, and quick troubleshooting actions.
- **Native Windows Installer `.msi` (`installer/VoltDock.wxs`) & Inno Setup 7 migration (`installer/VoltDock.iss`)**:
  - Upgraded EXE installers to **Inno Setup 7.1.1 (native x64)** with `WizardStyle=modern dynamic` dark/light mode tracking and official 4-language packs.
  - Added native 64-bit per-user **`.msi`** installer built with **WiX Toolset 5.0.2** (`VoltDock-vX.Y.Z-win-x64.msi`), featuring a 1-file install directory, automatic running-app close, custom path persistence, major upgrades, and `msiexec /i ... /qn` silent deployment.

### Changed
- Expanded `SelfTestRunner` with deterministic tests for 4-language completeness, SemVer comparison, Xbox Bluetooth/XInput dedup, compact strip width, taskbar horizontal offset & secondary empty slot, JSON persistence/offline expiry, and 14-day history pruning/discharge estimation.
- Updated `installer/VoltDock.iss` interactive uninstall cleanup to optionally remove `%LocalAppData%\VoltDock` when confirmed by the user (while keeping silent upgrade data intact).

---

## [v2.2.1] — 2026-12-05

### Added
- **RongYuan / YZW (`VID 3151`) wireless & wired keyboard protocol (`Protocols/RongYuanProtocol.cs`)** — brings total built-in protocol engines to **31**, verified on real hardware with **AUSDOM 98Pro (`3151:4021`)** and compatible Akko / MonsGeek `VID 3151` devices over `0xFFFF:0x0002` Feature reports (excluding `502A` / `0xFF01` DFU).
- **Enhanced read-only diagnostics (`Services/DiagnosticsLog.cs`)**: added `[Taskbar Layout]`, `[HID Inventory]` (with `UsagePage`, `in/out/feat`, and vendor/battery Report IDs), and `[Bluetooth PnP Inventory]` sections.
- **Dual clean Windows installers (`installer/VoltDock.iss`)**: unified Inno Setup 6 script producing both `setup-singlefile.exe` (3-file directory) and `setup-appdir.exe` (`app\` subfolder) with exact-manifest silent upgrade cleanup.

### Fixed
- **Windows 10 taskbar docking overlap (`Native/TaskbarDockLocator.cs`, `app.manifest`, `VoltDockApplication.cs`)**: enumerated visible non-container `Shell_TrayWnd` / `ReBarWindow32` child windows so VoltDock cleanly avoids Win10 Language Bar (`CiceroUIWndFrame`), News & Interests (`DynamicContent2`), People, and third-party DeskBands, with `PerMonitorV2` manifest alignment.
- **Virtual HID string truncation (`Native/HidNative.cs`)**: cut HID manufacturer/product strings at the first NUL byte (`IndexOf('\0')`) instead of `TrimEnd('\0')`.
- **Bluetooth icon keywords (`Protocols/BluetoothPnpProtocol.cs`)**: added `ausdom` / `hola` / `阿斯盾` and `md190` device-kind keywords.

---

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
