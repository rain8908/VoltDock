<div align="center">

<img src="docs/logo.png" width="96" height="96" alt="VoltDock Logo" />

<h1>VoltDock</h1>

<p><strong>31 種類のネイティブ無線プロトコルを搭載した Windows タスクバー常駐型バッテリーモニター</strong></p>

<p>
  <a href="https://github.com/rain8908/VoltDock/releases/latest"><img src="https://img.shields.io/github/v/release/rain8908/VoltDock?label=version&color=0ea5e9" alt="Version" /></a>
  <a href="https://github.com/rain8908/VoltDock/actions/workflows/release.yml"><img src="https://img.shields.io/github/actions/workflow/status/rain8908/VoltDock/release.yml?label=build" alt="Build" /></a>
  <a href="https://dotnet.microsoft.com/download/dotnet/10.0"><img src="https://img.shields.io/badge/.NET-10%20LTS%20(RollForward%2011%2B)-512BD4" alt=".NET 10 LTS" /></a>
  <img src="https://img.shields.io/badge/protocols-31-10b981" alt="31 プロトコル" />
  <img src="https://img.shields.io/badge/runtime%20deps-0-0284c7" alt="外部依存ゼロ" />
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-475569" alt="対応 OS" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-22c55e" alt="MIT ライセンス" /></a>
</p>

<p>
  <a href="README.md">English</a> ·
  <a href="README.zh-CN.md">简体中文</a> ·
  <a href="README.zh-TW.md">繁體中文</a> ·
  <strong>日本語</strong> ·
  <a href="#クイックスタート">クイックスタート</a> ·
  <a href="#3-つのライブテーマ">テーマ</a> ·
  <a href="#31-種類の内蔵プロトコル">31 プロトコル</a> ·
  <a href="#ソースからビルド">ビルド</a> ·
  <a href="CHANGELOG.md">変更履歴</a>
</p>

</div>

**VoltDock** は、**.NET 10 LTS + WPF** で構築された外部 NuGet 依存ゼロの軽量 Windows 10/11 タスクバー常駐型ワイヤレス周辺機器バッテリーモニターです（`Major RollForward` 有効化により `.NET 11+` にも対応）。ゲームやアプリのフォーカスを奪わずにシステムトレイ左横へ自然にドッキングし、ネイティブ Win32 HID / PnP / XInput / シリアル API 経由でワイヤレスマウス・キーボード・ヘッドセット・ゲームパッド・Bluetooth 機器・USB UPS のバッテリー残量をリアルタイム監視できます。

| プロトコル対応数 | ライブテーマ | 外部 NuGet 依存 | 配布パッケージ |
| :---: | :---: | :---: | :---: |
| **31 モジュール**（65+ ブランド） | **3 種類の即時切替テーマ** | **0**（純 Win32 + WPF） | **約 51 MB** インストーラー / **約 699 KB** ポータブル |

> [thehiddenonelty/Peripheral-Battery-Monitor](https://github.com/thehiddenonelty/Peripheral-Battery-Monitor)（BatteryBar Device Edition）にインスパイアされて設計・開発されました。

![VoltDock 3 種類のライブテーマとタスクバープレビュー](docs/screenshots/hero-themes.png)

---

## 3 つのライブテーマ

**コントロールセンター → 外観と設定**、または **カスタム WPF 右クリックメニュー** からワンクリックで即時切替でき、タスクバーストリップ・クイックフライアウト・右クリックメニュー・トレイアイコンが一括同期されます：

- **Obsidian Fluent**：Windows 11 のダークタスクバーに馴染むスモークガラス質感＋リング型バッテリーゲージ。
- **Machined Telemetry**：アルマイト調グラファイト筐体に 14/16 セグメント発光 LED バー、等幅テレメトリ数値、オレンジ色の低残量アラートを搭載。
- **Studio Glass**：清潔感のあるライトポーセリン調＋ 2×2 サークルウィジェット構成。

### Obsidian Fluent — デバイス一覧＆右クリックメニュー
![Obsidian Fluent](docs/screenshots/control-center-obsidian.png)

### Machined Telemetry — ライブテーマ切替＆設定
![Machined Telemetry](docs/screenshots/control-center-telemetry-settings.png)

### Studio Glass — ライトテーマ一覧＆右クリックメニュー
![Studio Glass](docs/screenshots/control-center-studio.png)

---

## 主な機能

- **タスクバー統合＆マルチモニター対応**：メイン・サブ画面のタスクバー（`Shell_SecondaryTrayWnd`）を自動検出し、**コンパクト表示**、**`-200px 〜 +200px` 水平微調整**、**フローティング時の自由ドラッグ保存**、Per-Monitor 高 DPI、フルスクリーン自動非表示に対応。
- **高機能コントロールセンター・14 日履歴＆使い方ガイド**：**シングルクリック**（または任意の **350ms ホバー自動展開**）でクイック表示、**ダブルクリック**でコントロールセンターを起動。名前変更・アイコン切替・並び替え・非表示・24 時間休止キャッシュ・Xbox 重複統合・**24h/7d バッテリー推移グラフ＆残り時間予測**・**4 言語即時切替**・**GitHub 更新確認**・**ボタン一覧ヘルプ**を内蔵。
- **テーマ連動通知＆安全な読み取り専用ポーリング**：ホットプラグやスリープ復帰を自動検知し、フォーカスを奪わない**低残量・満充電 (100%) トースト通知**（全画面通知抑制・サウンド設定付き）を提供。未検証の書き込みパケットは一切送信しません。

---

## 31 種類の内蔵プロトコル

### ワイヤレスマウス＆キーボード

| # | プロトコルモジュール | 主な対応ブランド・機種 |
| :-: | :--- | :--- |
| 1 | **ATK / VXE / VGN / Pulsar / CompX** | ATK ZERO / F1 / X1 / A9 / NearLink / Holtek / Hechi / Duckbill、VXE R1 / MAD R、VGN F1 / MasterGT、Pulsar X2H / Fusion2、Redragon / XM2we、汎用 CompX |
| 2 | **MCHOSE フルエコシステム** | M7 / L7 / A7 / K7 / A5 V3 / G3 マウス、V9 Turbo+ / V9 Pro 2 / X9 ヘッドセット、G75 / G87 / K87 / K99 2.4G キーボード |
| 3 | **WLmouse / LAMZU / Glorious** | WLmouse Beast X シリーズ、LAMZU Maya / Atlantis / Thorn / Paro / Inca、Attack Shark R5 Ultra、Glorious Model O/D、MCHOSE A5 旧型（Feature `0x83`） |
| 4 | **Attack Shark / Delux / Inphic (Beken)** | Attack Shark X3 Max / X6 / X11 / R1 / V3 Pro / V6、Delux M900 Pro、Inphic、IO Nova SE（完全パッシブ受信・書き込みゼロ） |
| 5 | **A4Tech Bloody** | Bloody R73 Pro / SG5 Pro デュアルチャンネル無線マウス（`VID 1956`） |
| 6 | **Darmoshark / Waizowl / Delux M800** | Darmoshark M3 / M3S / N3 / N5、Waizowl OGM 8K、Delux M800 Pro（`VID 248A / 1915`） |
| 7 | **YJX プラットフォームマウス** | VGN Dragonfly Y2 / F1 V2、MCHOSE G3 A、NACODEX（`0xFF01:0x0010`） |
| 8 | **AJAZZ / AULA / NuPhy / Lofree / GANSS / VGN** | AJAZZ AK820 Pro/MAX & AJ200、AULA F108 / F87 / MINI60 HE、EWEADN、GANSS GS3075T、NuPhy IO、Lofree Flow Lite84、VGN V98Pro V4 |
| 9 | **CompX / AULA / Leobog 2.4G キーボード** | AULA F75 / F87 Pro / F99、Leobog Hi75C Pro（`3554:FA09` 20 バイト HID） |
| 10 | **Keychron / SKN / Akko / Wobkey** | Keychron & SKN Ultra-Link 8K、Nape Pro、VGN Keychron プラットフォーム、Akko 8K / Wobkey / Telink（`0xFF1C:0x0092`） |
| 11 | **RongYuan / AUSDOM / Akko / MonsGeek** | AUSDOM 98Pro（`3151:4021`）、Akko、MonsGeek など `VID 3151` 3 モードキーボード（`0xFFFF:0x0002` Feature `0xF7` / `0x82`） |
| 12 | **Rapoo** | VT9 Pro V2、VT7 / VT3 / VT9 Gen 2（Nordic）、V700DIY-98 |
| 13 | **CHERRY** | CHERRY MX 3.0S Wireless、PIXIU 75 |

### ワイヤレスゲームパッド

| # | プロトコルモジュール | 主な対応ブランド・機種 |
| :-: | :--- | :--- |
| 14 | **Flydigi** | Vader 4 / 5 Pro、Apex 4 / 5 / 6（読み取り専用 `GET_INFO`、公式ソフトと非干渉） |
| 15 | **GameSir** | Nova 2 / Nova 2 Lite（`0xFF7A`）、Cyclone 2（`0xFFF0`） |
| 16 | **Betop** | Kunpeng 20（`BTP-KP20EB`）および同一プロトコル系レシーバー |
| 17 | **8BitDo** | Ultimate 2（2.4G / Bluetooth / D-Input）、Ultimate 3（モード切替不要） |
| 18 | **Nintendo Switch / Joy-Con** | Switch Pro コントローラー（互換パッド含む）、Joy-Con (L/R) |
| 19 | **Xbox ワイヤレスコントローラー** | ネイティブ `xinput1_4.dll` バッテリー取得 |

### ワイヤレスヘッドセット・グローバル周辺機器・電源

| # | プロトコルモジュール | 主な対応ブランド・機種 |
| :-: | :--- | :--- |
| 20 | **Edifier HECATE** | HECATE G5 Max / ドック版 / G5 MAX v2（`VID 35BB`、スロットル付きウェイク対応） |
| 21 | **Audeze / Skullcandy** | Audeze Maxwell / Maxwell 2（PC & Xbox）、Skullcandy PLYR / 720（ネイティブ Airoha RACE） |
| 22 | **Logitech HID++ 2.0** | Lightspeed / Bolt / Unifying マウス・キーボード・ヘッドセット（電圧推定対応） |
| 23 | **Razer Wireless** | 91 バイト Feature Report プロトコル（25 機種以上＋汎用自動検出） |
| 24 | **SteelSeries** | Arctis Nova 7 / 3 / Pro、旧 Arctis 7 / 1 / 9 / Pro、Aerox、Rival、Prime |
| 25 | **ASUS ROG** | Harpe、Keris、Gladius III、Chakram X、OMNI レシーバー、Azoth |
| 26 | **Corsair** | VOID / HS70、Bragi ヘッドセット（VOID v2 / HS80 / HS80 MAX / Virtuoso SE·XT·MAX）、Slipstream マウス＆K65 PLUS |
| 27 | **HyperX** | Cloud Alpha / Alpha 2 / Flight / Flight S / II / III / III S / Stinger 2、Pulsefire Haste 2 |
| 28 | **Sony INZONE & PlayStation** | INZONE H5 / H9 / H9 II / Buds（左右＆ケース）、PULSE 3D / Gold、DualSense / Edge、DualShock 4 |
| 29 | **Windows Bluetooth PnP** | `DEVPKEY_Bluetooth_Battery` を報告する全 Bluetooth デバイス |
| 30 | **標準 USB HID / USB UPS** | 標準 HID バッテリー（`0x06:0x20` / `0x85:0x66`）、APC / CyberPower / Santak USB UPS |
| 31 | **ノート PC 内蔵バッテリー** | オプションで本体のシステムバッテリー表示に対応 |

---

## クイックスタート

[最新リリースページ](https://github.com/rain8908/VoltDock/releases/latest) から用途に合わせてダウンロードしてください（ファイル名にはバージョン `vX.Y.Z` が自動付与され、`SHA256SUMS.txt` が同梱されます）：

- **`VoltDock-v2.3.2-win-x64-setup-singlefile.exe`**（約 82.6 MB・**推奨**）：独自モダン WPF ワンクリックインストーラー（角丸 Obsidian/Studio テーマ自動切替・4 言語・既存インストール先の自動検出＆移行・1 ファイル構成・MiSans フォント内蔵・モダンアンインストーラー対応）。
- **`VoltDock-v2.3.2-win-x64-setup-appdir.exe`**（約 90.4 MB）：独自モダン WPF `AppDir` ワンクリックインストーラー（ランタイムを `app\` に約 0.6 秒で展開し最速コールド起動を実現、カスタム画面で配置方式の切替にも対応）。
- **`VoltDock-v2.3.2-win-x64.msi`**（約 76 MB）：ネイティブ 64-bit Windows Installer `.msi`（WiX 5、UAC 不要ユーザーインストール、1 ファイル構成、`msiexec /i ... /qn` サイレント配布対応）。
- **`VoltDock-v2.3.2-win-x64-portable.exe`**（約 15.9 MB）：MiSans 内蔵の軽量ポータブル版（[.NET 10 / 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) が必要）。
- **`VoltDock-v2.3.2-win-x64-standalone.exe`**（約 82.6 MB）：インストール不要のランタイム＆MiSans 同梱単一 EXE 版。

### コマンドラインオプション

```powershell
VoltDock.exe                        # 通常起動（タスクバー＆システムトレイ常駐）
VoltDock.exe --demo                 # デモモード（仮想デバイス＆履歴グラフ表示）
VoltDock.exe --demo --theme studio  # テーマ指定デモ（obsidian / telemetry / studio）
VoltDock.exe --demo --lang ja       # 表示言語指定（auto / zh-cn / zh-tw / en / ja）
VoltDock.exe --diagnose             # 接続機器をスキャンし VoltDock-Diagnostics.txt を出力
VoltDock.exe --self-test            # 内蔵 31 プロトコル・ドッキング・多言語・履歴の自己診断を実行
```

---

## ソースからビルド

Windows 環境に [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) が必要です：

```powershell
# 任意：ビルド時に公式 MiSans フォントを自動取得して埋め込む
./scripts/fetch-misans.ps1

# Release ビルド
dotnet build -c Release --nologo

# ポータブル単一 EXE 発行
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist/portable --nologo

# スタンドアロン EXE ＆ モダン WPF 単一ファイルインストーラー（*-setup-singlefile.exe として複製）
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist/standalone --nologo

# モダン WPF AppDir インストーラー ＆ ネイティブ WiX 5 MSI
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o dist/installer-payload --nologo
./scripts/build-appdir-overlay.ps1 -SingleFileExe dist/standalone/VoltDock.exe -AppDir dist/installer-payload -OutputZip dist/appdir-overlay/appdir-overlay.zip
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:AppDirOverlayZip=dist/appdir-overlay/appdir-overlay.zip -o dist/setup-appdir --nologo
wix build -arch x64 -ext WixToolset.UI.wixext -ext WixToolset.Util.wixext -d ProductVersion=2.3.2.0 -d SourceExe=dist\standalone\VoltDock.exe installer\VoltDock.wxs -o dist\VoltDock-v2.3.2-win-x64.msi
```

---

## インスピレーション＆謝辞

- 本プロジェクトの基本構想、タスクバー通知領域左横へのインライン常駐レイアウト、およびシングルクリック・フライアウト／ダブルクリック・コントロールセンターの操作設計は **[thehiddenonelty/Peripheral-Battery-Monitor](https://github.com/thehiddenonelty/Peripheral-Battery-Monitor)**（BatteryBar Device Edition）からインスピレーションを得ています。
- **VoltDock** は `.NET 10 LTS + WPF` で UI と下層プロトコルエンジンを完全クリーンルーム実装し、3 種類のライブテーマ・カスタム WPF コンテキストメニュー・31 種類のモジュラープロトコルへと拡張しています。
- 原作者の [thehiddenonelty](https://github.com/thehiddenonelty) 氏、ならびに MIT / zlib ライセンスのもとで読み取り専用 HID バッテリー仕様を公開・整理しているオープンソースコミュニティ（[battery-hub](https://github.com/battery-hub/battery-hub)、[libsdl-org/SDL](https://github.com/libsdl-org/SDL)、[oitsukiii/betop-battery](https://github.com/oitsukiii/betop-battery)、[pedrosegato/gamesir-reverse-engineering](https://github.com/pedrosegato/gamesir-reverse-engineering)、[AJAY0406/Gamesir-Nova-2-Lite-Battery-Detection](https://github.com/AJAY0406/Gamesir-Nova-2-Lite-Battery-Detection) など）に深く感謝いたします。
- リリースビルドにはビルド時に公式配布元から取得した未改変の **MiSans** フォント（© Xiaomi Inc.、[MiSans ライセンス](https://hyperos.mi.com/font) に基づき商用利用可）を埋め込んでおり、本 MIT ソースリポジトリにはフォントファイルを同梱していません。

## ライセンス

[MIT License](LICENSE) の下で公開されています。
