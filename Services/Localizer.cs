using System;
using System.Collections.Generic;
using System.Globalization;
using VoltDock.Models;

namespace VoltDock.Services
{
    public static class Localizer
    {
        public static AppLanguage CurrentSetting { get; private set; } = AppLanguage.Auto;
        public static AppLanguage ResolvedLanguage { get; private set; } = Resolve(AppLanguage.Auto);

        private static readonly Dictionary<string, (string ZhCn, string ZhTw, string En, string Ja)> Table = new(StringComparer.Ordinal)
        {
            // Brand & general
            ["app.title"] = ("VoltDock 外设电量坞", "VoltDock 週邊電量塢", "VoltDock Battery Monitor", "VoltDock バッテリーモニター"),
            ["app.subtitle"] = ("外设电量控制中心", "週邊電量控制中心", "Peripheral Battery Hub", "周辺機器バッテリーハブ"),
            ["app.already_running"] = ("VoltDock 已在运行中，请查看右下角任务栏或系统托盘图标。", "VoltDock 已在執行中，請查看右下角工作列或系統匣圖示。", "VoltDock is already running. Check the taskbar or system tray.", "VoltDock はすでに起動中です。タスクバーまたはシステムトレイを確認してください。"),
            ["app.demo"] = ("演示", "示範", "DEMO", "デモ"),
            ["app.demo_mode"] = ("演示模式", "示範模式", "Demo Mode", "デモモード"),
            ["app.no_devices"] = ("暂无外设", "暫無週邊", "No devices", "デバイスなし"),
            ["app.refresh"] = ("刷新", "重新整理", "Refresh", "更新"),
            ["app.refreshing"] = ("扫描中...", "掃描中...", "Scanning...", "スキャン中..."),
            ["app.refresh_now"] = ("立即刷新", "立即重新整理", "Refresh Now", "今すぐ更新"),
            ["app.refresh_now_menu"] = ("立即刷新外设", "立即重新整理週邊", "Refresh Peripherals", "デバイスを更新"),
            ["app.scanning_menu"] = ("正在扫描外设...", "正在掃描週邊...", "Scanning peripherals...", "デバイスをスキャン中..."),
            ["app.refresh_tooltip"] = ("立即刷新 (F5)", "立即重新整理 (F5)", "Refresh Now (F5)", "今すぐ更新 (F5)"),
            ["app.control_center"] = ("控制中心", "控制中心", "Control Center", "コントロールセンター"),
            ["app.quick_flyout"] = ("快捷弹窗", "快捷彈窗", "Quick Flyout", "クイック表示"),
            ["app.open_flyout"] = ("打开快捷电量弹窗", "開啟快捷電量彈窗", "Open Quick Flyout", "クイック表示を開く"),
            ["app.open_control_center_fmt"] = ("控制中心与 {0} 套协议", "控制中心與 {0} 套協定", "Control Center & {0} Protocols", "コントロールセンター ({0} 方式)"),
            ["app.click"] = ("单击", "單擊", "Click", "クリック"),
            ["app.double_click"] = ("双击", "雙擊", "Dbl-Click", "Wクリック"),
            ["app.skin"] = ("界面皮肤", "介面皮膚", "Appearance", "テーマ"),
            ["app.skin_obsidian"] = ("暗夜", "暗夜", "Obsidian", "オブシディアン"),
            ["app.skin_telemetry"] = ("仪表", "儀表", "Telemetry", "テレメトリ"),
            ["app.skin_studio"] = ("白瓷", "白瓷", "Studio", "スタジオ"),
            ["app.export_diag"] = ("导出设备诊断报告", "匯出裝置診斷報告", "Export Diagnostics", "診断レポートを出力"),
            ["app.export_diag_short"] = ("导出诊断", "匯出診斷", "Diagnostics", "診断出力"),
            ["app.exit"] = ("退出 VoltDock", "結束 VoltDock", "Exit VoltDock", "VoltDock を終了"),
            ["app.online_count_fmt"] = ("{0} 台在线", "{0} 台連線", "{0} online", "{0} 台接続中"),
            ["app.online_total_fmt"] = ("{0} 在线 / {1} 总计", "{0} 連線 / {1} 總計", "{0} online / {1} total", "{0} 接続 / 計 {1}"),
            ["app.diag_saved_title"] = ("VoltDock 设备诊断", "VoltDock 裝置診斷", "VoltDock Diagnostics", "VoltDock デバイス診断"),
            ["app.diag_saved_msg_fmt"] = ("诊断报告已导出：\n{0}\n\n是否立即打开查看？", "診斷報告已匯出：\n{0}\n\n是否立即開啟檢視？", "Diagnostics report saved to:\n{0}\n\nOpen it now?", "診断レポートを保存しました：\n{0}\n\n今すぐ開きますか？"),
            ["app.diag_failed_fmt"] = ("导出诊断报告失败：{0}", "匯出診斷報告失敗：{0}", "Failed to export diagnostics: {0}", "診断レポートの出力に失敗しました：{0}"),

            // Navigation tabs
            ["nav.devices"] = ("设备总览", "裝置總覽", "Devices", "デバイス一覧"),
            ["nav.trends"] = ("电量趋势", "電量趨勢", "Battery Trends", "バッテリー推移"),
            ["nav.protocols_fmt"] = ("{0} 套协议", "{0} 套協定", "{0} Protocols", "{0} プロトコル"),
            ["nav.settings"] = ("外观与设置", "外觀與設定", "Settings", "設定と外観"),
            ["nav.help"] = ("使用帮助", "使用說明", "Help & Guide", "使い方ガイド"),

            // Headers & footers
            ["hdr.devices_title"] = ("已连接无线外设", "已連線無線週邊", "Connected Peripherals", "接続中の周辺機器"),
            ["hdr.devices_sub_fmt"] = ("当前在线 {0} 台 · 休眠缓存 {1} 台 · 置顶与顺序直接控制任务栏展示", "目前連線 {0} 台 · 休眠快取 {1} 台 · 釘選與順序直接控制工作列顯示", "{0} online · {1} cached · Pin & order control the taskbar strip", "{0} 台接続 · {1} 台休止中 · ピン留めと並び順でタスクバー表示を制御"),
            ["hdr.trends_title"] = ("电量历史与续航趋势", "電量歷史與續航趨勢", "Battery History & Runtime", "バッテリー履歴と稼働予測"),
            ["hdr.trends_sub"] = ("本地保留近 14 天变化记录，放电样本充足时自动估算剩余续航", "本機保留近 14 天變化紀錄，放電樣本充足時自動估算剩餘續航", "Keeps 14 days locally; estimates remaining runtime when discharge data is sufficient", "直近14日間の履歴をローカル保存し、十分な放電データから残り時間を予測します"),
            ["hdr.protocols_title_fmt"] = ("全部 {0} 套原生无线协议", "全部 {0} 套原生無線協定", "All {0} Native Wireless Protocols", "全 {0} 種類のネイティブ通信プロトコル"),
            ["hdr.protocols_sub"] = ("零后台常驻驱动，直接读取标准 HID / 蓝牙 / XInput / 厂商私有通道", "零背景常駐驅動，直接讀取標準 HID / 藍牙 / XInput / 廠商私有通道", "Zero background drivers — direct HID, Bluetooth, XInput & vendor queries", "常駐ドライバ不要で HID / Bluetooth / XInput / 独自プロトコルを直接取得"),
            ["hdr.settings_title"] = ("外观主题与交互设置", "外觀主題與互動設定", "Appearance & Preferences", "外観と動作設定"),
            ["hdr.settings_sub"] = ("所有修改即时生效并保存至本地配置，跨升级不丢失", "所有修改即時生效並儲存至本機設定，跨升級不遺失", "All changes apply immediately and persist locally across upgrades", "変更は即時反映され、ローカル設定へ安全に保存されます"),
            ["hdr.help_title"] = ("功能说明与按钮图例", "功能說明與按鈕圖例", "Quick Guide & Button Legend", "機能ガイド・ボタン一覧"),
            ["hdr.help_sub"] = ("快速了解每个图标按钮的作用、任务栏交互方式与常见问题排查", "快速了解每個圖示按鈕的作用、工作列互動方式與常見問題排查", "Learn what every button, icon, shortcut, and status indicator does", "各ボタンの意味、タスクバー操作、状態表示やよくある質問を確認できます"),

            // Dock status & flyout
            ["dock.tray_only"] = ("仅系统托盘", "僅系統匣", "Tray Only", "トレイのみ"),
            ["dock.inline"] = ("任务栏同排嵌入", "工作列同排嵌入", "Taskbar Inline", "タスクバー埋め込み"),
            ["dock.floating"] = ("任务栏上方悬浮", "工作列上方懸浮", "Floating Strip", "フローティング表示"),
            ["dock.mode_inline_short"] = ("任务栏同排", "工作列同排", "Taskbar", "タスクバー"),
            ["dock.mode_floating_short"] = ("上方悬浮", "上方懸浮", "Floating", "フローティング"),
            ["dock.mode_tray_short"] = ("仅托盘", "僅系統匣", "Tray Only", "トレイのみ"),
            ["flyout.empty_title"] = ("暂未检测到支持的外设电量", "暫未偵測到支援的週邊電量", "No supported peripherals detected", "対応デバイスが見つかりません"),
            ["flyout.empty_hint"] = ("请唤醒鼠标/键盘/手柄，或在“控制中心”导出设备诊断报告。", "請喚醒滑鼠/鍵盤/手把，或在「控制中心」匯出裝置診斷報告。", "Wake your wireless device or export diagnostics from Control Center.", "デバイスをスリープ解除するか、コントロールセンターから診断レポートを出力してください。"),
            ["flyout.summary_hint_fmt"] = ("每 {0}自动同步 · 上次更新 {1}", "每 {0}自動同步 · 上次更新 {1}", "Auto-sync every {0} · Updated {1}", "{0}ごとに自動同期 · 最終更新 {1}"),
            ["flyout.footer_hint"] = ("单击浮层 · 双击控制中心 · 右键菜单", "單擊彈窗 · 雙擊控制中心 · 右鍵選單", "Click: Flyout · Dbl-Click: Hub · Right-Click: Menu", "クリック: 表示 · Wクリック: 設定 · 右クリック: メニュー"),
            ["flyout.telemetry_title"] = ("外设电池遥测", "週邊電池遙測", "PERIPHERAL TELEMETRY", "バッテリーテレメトリ"),
            ["flyout.studio_title"] = ("无线外设电量", "無線週邊電量", "Wireless Batteries", "ワイヤレス機器バッテリー"),

            // Device cards & actions
            ["dev.pin"] = ("☆ 置顶", "☆ 釘選", "☆ Pin", "☆ ピン"),
            ["dev.pinned"] = ("★ 已置顶", "★ 已釘選", "★ Pinned", "★ ピン済"),
            ["dev.charging"] = ("充电中", "充電中", "Charging", "充電中"),
            ["dev.offline_sleep"] = ("休眠", "休眠", "Sleep", "休止中"),
            ["dev.offline_last_fmt"] = ("休眠 · {0}", "休眠 · {0}", "Sleep · {0}", "休止 · {0}"),
            ["dev.est_remaining_fmt"] = ("约剩 {0}", "約剩 {0}", "~{0} left", "残り約 {0}"),
            ["dev.rename"] = ("重命名", "重新命名", "Rename", "名前変更"),
            ["dev.rename_prompt"] = ("输入自定义设备名称（留空可恢复默认名称）：", "輸入自訂裝置名稱（留空可恢復預設名稱）：", "Enter a custom name (leave blank to restore default):", "カスタム名を入力（空欄で元の名前に戻します）："),
            ["dev.rename_save"] = ("保存", "儲存", "Save", "保存"),
            ["dev.rename_cancel"] = ("取消", "取消", "Cancel", "キャンセル"),
            ["dev.change_icon"] = ("切换图标类型", "切換圖示類型", "Change Icon", "アイコン変更"),
            ["dev.hide"] = ("隐藏设备", "隱藏裝置", "Hide Device", "非表示にする"),
            ["dev.forget"] = ("忘记离线记录", "忘記離線紀錄", "Forget Offline", "履歴を削除"),
            ["dev.move_left"] = ("向前移", "向前移", "Move Earlier", "前へ"),
            ["dev.move_right"] = ("向后移", "向後移", "Move Later", "後へ"),
            ["dev.view_trend"] = ("查看趋势", "檢視趨勢", "Trend", "推移"),
            ["dev.hidden_section_fmt"] = ("已隐藏设备 ({0})", "已隱藏裝置 ({0})", "Hidden Devices ({0})", "非表示デバイス ({0})"),
            ["dev.restore"] = ("恢复显示", "恢復顯示", "Restore", "再表示"),
            ["dev.empty_title"] = ("未扫描到在线外设", "未掃描到連線週邊", "No active peripherals found", "接続中の周辺機器が見つかりません"),
            ["dev.empty_desc"] = ("唤醒你的 2.4G / 蓝牙鼠标、键盘、耳机或手柄后点“立即刷新”，或点击下方“导出诊断”获取硬件线索。", "喚醒你的 2.4G / 藍牙滑鼠、鍵盤、耳機或手把後點「立即重新整理」，或點擊下方「匯出診斷」取得硬體線索。", "Wake your 2.4G/Bluetooth peripheral and click Refresh, or export diagnostics to inspect HID endpoints.", "2.4G/Bluetooth 機器を復帰させて「更新」を押すか、診断レポートを出力して確認してください。"),

            // Device kinds
            ["kind.mouse"] = ("鼠标", "滑鼠", "Mouse", "マウス"),
            ["kind.keyboard"] = ("键盘", "鍵盤", "Keyboard", "キーボード"),
            ["kind.headset"] = ("耳机", "耳機", "Headset", "ヘッドセット"),
            ["kind.gamepad"] = ("手柄", "手把", "Gamepad", "ゲームパッド"),
            ["kind.laptop"] = ("系统电池", "系統電池", "System", "本体"),
            ["kind.generic"] = ("通用外设", "通用週邊", "Generic", "汎用"),

            // Trends tab
            ["trend.range_24h"] = ("近 24 小时", "近 24 小時", "Last 24h", "過去 24 時間"),
            ["trend.range_7d"] = ("近 7 天", "近 7 天", "Last 7 Days", "過去 7 日間"),
            ["trend.no_data_title"] = ("暂无足够历史样本", "暫無足夠歷史樣本", "Not enough history yet", "履歴データが不足しています"),
            ["trend.no_data_desc"] = ("保持 VoltDock 后台运行，随着电量变化和周期采样，这里会自动绘制 24 小时 / 7 天变化曲线。", "保持 VoltDock 背景執行，隨著電量變化與週期採樣，這裡會自動繪製 24 小時 / 7 天變化曲線。", "Keep VoltDock running in the background; 24h & 7d charts will appear as samples accumulate.", "VoltDock をバックグラウンドで実行すると、バッテリー変化のグラフが自動的に記録されます。"),
            ["trend.stat_current"] = ("当前 / 上次", "目前 / 上次", "Current / Last", "現在 / 最新"),
            ["trend.stat_remaining"] = ("预计剩余续航", "預計剩餘續航", "Est. Remaining", "推定残り時間"),
            ["trend.stat_drain"] = ("平均耗电速率", "平均耗電速率", "Avg. Drain Rate", "平均消費速度"),
            ["trend.stat_range"] = ("区间最高 / 最低", "區間最高 / 最低", "High / Low", "最高 / 最低"),
            ["trend.collecting"] = ("采集中", "採集中", "Collecting", "計測中"),
            ["trend.charging_now"] = ("正在充电", "正在充電", "Charging", "充電中"),
            ["trend.rate_fmt"] = ("{0:0.0}% / 小时", "{0:0.0}% / 小時", "{0:0.0}% / hr", "{0:0.0}% / 時間"),
            ["trend.points_fmt"] = ("共 {0} 个采样点 · 蓝色标记为充电段", "共 {0} 個採樣點 · 藍色標記為充電段", "{0} samples · Blue segments indicate charging", "{0} サンプル · 青色区間は充電中"),
            ["trend.clear_device"] = ("清空该设备历史", "清空該裝置歷史", "Clear History", "履歴を消去"),

            // Alerts & toasts
            ["alert.low_title"] = ("外设低电量提醒", "週邊低電量提醒", "Low Battery Alert", "バッテリー残量低下"),
            ["alert.low_body_fmt"] = ("{0}，请及时充电", "{0}，請及時充電", "{0} — charge soon", "{0} — 充電してください"),
            ["alert.full_title"] = ("外设已充满电", "週邊已充滿電", "Battery Fully Charged", "充電完了"),
            ["alert.full_body_fmt"] = ("{0} 已充满 100%，可以拔下充电线", "{0} 已充滿 100%，可以拔下充電線", "{0} reached 100% — safe to unplug", "{0} が 100% になりました。ケーブルを外せます"),
            ["alert.update_title_fmt"] = ("发现 VoltDock 新版本 {0}", "發現 VoltDock 新版本 {0}", "VoltDock {0} Available", "新バージョン VoltDock {0}"),
            ["alert.update_action"] = ("前往下载", "前往下載", "Download", "ダウンロード"),
            ["alert.dismiss"] = ("知道了", "知道了", "Dismiss", "閉じる"),
            ["alert.test_device"] = ("示例无线外设 (15%)", "範例無線週邊 (15%)", "Sample Wireless Device (15%)", "サンプル無線機器 (15%)"),

            // Settings sections & rows
            ["set.sec_theme"] = ("外观皮肤", "外觀皮膚", "Visual Theme", "外観テーマ"),
            ["set.sec_dock"] = ("任务栏与交互", "工作列與互動", "Taskbar & Interaction", "タスクバーと操作"),
            ["set.sec_alerts"] = ("提醒与数据策略", "提醒與資料策略", "Alerts & Data Policy", "通知とデータ管理"),
            ["set.sec_system"] = ("语言、启动与更新", "語言、啟動與更新", "Language, Startup & Updates", "言語・起動・アップデート"),
            ["set.theme_obsidian_tag"] = ("深空磨砂玻璃 + 环形表盘", "深空磨砂玻璃 + 環形錶盤", "Dark frosted glass + radial rings", "ダークガラス + リングゲージ"),
            ["set.theme_telemetry_tag"] = ("工业石墨灰 + LED 分段条", "工業石墨灰 + LED 分段條", "Machined graphite + LED segments", "グラファイト + LED セグメント"),
            ["set.theme_studio_tag"] = ("清透白瓷卡片 + 环形组件", "清透白瓷卡片 + 環形元件", "Clean light ceramic + ring cards", "ライトセラミック + リングカード"),
            ["set.dock_mode"] = ("停靠方式", "停靠方式", "Dock Mode", "表示モード"),
            ["set.max_items"] = ("任务栏最多显示", "工作列最多顯示", "Max Strip Devices", "最大表示数"),
            ["set.items_unit_fmt"] = ("{0} 个", "{0} 個", "{0}", "{0} 台"),
            ["set.compact_strip"] = ("任务栏紧凑模式", "工作列緊湊模式", "Compact Taskbar Strip", "コンパクト表示"),
            ["set.compact_strip_desc"] = ("精简槽位间距与宽度，多设备更省空间", "精簡槽位間距與寬度，多裝置更省空間", "Trims ~30% strip width for tighter taskbars", "幅を約30%短縮し、複数台表示に最適化します"),
            ["set.hover_flyout"] = ("悬停自动展开浮层", "懸停自動展開彈窗", "Hover to Open Flyout", "ホバーで自動展開"),
            ["set.hover_flyout_desc"] = ("鼠标停留在任务栏条约 350ms 时自动弹出，移开收起", "滑鼠停留在工作列條約 350ms 時自動彈出，移開收起", "Opens Quick Flyout on 350ms hover and hides on leave", "約350msカーソルを乗せると展開、離れると閉じます"),
            ["set.target_monitor"] = ("目标显示器", "目標顯示器", "Target Display", "表示モニター"),
            ["set.monitor_primary"] = ("主显示器（默认）", "主顯示器（預設）", "Primary Display", "メインディスプレイ"),
            ["set.monitor_item_fmt"] = ("显示器 {0}{1} ({2}×{3})", "顯示器 {0}{1} ({2}×{3})", "Display {0}{1} ({2}×{3})", "ディスプレイ {0}{1} ({2}×{3})"),
            ["set.monitor_primary_tag"] = (" [主]", " [主]", " [Primary]", " [主]"),
            ["set.h_offset"] = ("任务栏水平微调", "工作列水平微調", "Horizontal Offset", "水平位置の微調整"),
            ["set.h_offset_desc"] = ("向左为负、向右为正，用于避开第三方任务栏小组件", "向左為負、向右為正，用於避開第三方工作列小工具", "Negative shifts left, positive shifts right (inline mode)", "マイナスで左、プラスで右に微調整します"),
            ["set.reset"] = ("归零", "歸零", "Reset", "リセット"),
            ["set.reset_float_pos"] = ("重置悬浮位置", "重設懸浮位置", "Reset Float Pos", "位置リセット"),
            ["set.float_drag_hint"] = ("提示：处于“上方悬浮”模式时，可按住任务栏条自由拖动到任意位置", "提示：處於「上方懸浮」模式時，可按住工作列條自由拖曳到任意位置", "Tip: In Floating mode, drag the strip anywhere on screen to reposition it", "ヒント：フローティング表示中はドラッグで自由に位置を移動できます"),
            ["set.refresh_interval"] = ("自动轮询频率", "自動輪詢頻率", "Polling Interval", "自動更新間隔"),
            ["set.seconds_fmt"] = ("{0} 秒", "{0} 秒", "{0}s", "{0} 秒"),
            ["set.minutes_fmt"] = ("{0} 分钟", "{0} 分鐘", "{0} min", "{0} 分"),
            ["set.min_sec_fmt"] = ("{0} 分 {1} 秒", "{0} 分 {1} 秒", "{0}m {1}s", "{0} 分 {1} 秒"),
            ["set.interval_custom"] = ("自定义", "自訂", "Custom", "カスタム"),
            ["set.interval_custom_fmt"] = ("自定义 ({0})", "自訂 ({0})", "Custom ({0})", "カスタム ({0})"),
            ["set.unit_sec"] = ("秒", "秒", "sec", "秒"),
            ["set.unit_min"] = ("分钟", "分鐘", "min", "分"),
            ["set.interval_apply"] = ("应用", "套用", "Apply", "適用"),
            ["set.interval_hint"] = ("支持 5 秒 – 60 分钟（回车确认）", "支援 5 秒 – 60 分鐘（Enter 確認）", "Range: 5s – 60 min (Enter to apply)", "範囲: 5秒〜60分（Enterで適用）"),
            ["set.low_threshold"] = ("低电量警戒阈值", "低電量警戒閾值", "Low Battery Threshold", "低バッテリーしきい値"),
            ["set.offline_cache"] = ("休眠离线保留时长", "休眠離線保留時長", "Offline Cache Duration", "休止中の保持時間"),
            ["set.cache_off"] = ("关闭", "關閉", "Off", "オフ"),
            ["set.hours_fmt"] = ("{0} 小时", "{0} 小時", "{0}h", "{0} 時間"),
            ["set.low_notify"] = ("低电量提醒", "低電量提醒", "Low Battery Alerts", "低バッテリー通知"),
            ["set.alert_mode"] = ("提醒呈现方式", "提醒呈現方式", "Notification Style", "通知の表示形式"),
            ["set.alert_mode_desc"] = ("“系统通知”会写入 Windows 右下角通知中心，方便事后回看", "「系統通知」會寫入 Windows 右下角通知中心，方便事後回看", "Windows Notice appears in the system Notification Center history", "「システム通知」は Windows の通知センター履歴にも残ります"),
            ["set.alert_mode_toast"] = ("主题浮层", "主題彈窗", "Theme Card", "テーマカード"),
            ["set.alert_mode_system"] = ("系统通知", "系統通知", "Windows Notice", "システム通知"),
            ["set.alert_mode_both"] = ("两者同时", "兩者同時", "Both", "両方"),
            ["set.alert_test"] = ("🔔 测试提醒", "🔔 測試提醒", "🔔 Test Alert", "🔔 テスト通知"),
            ["set.full_notify"] = ("充满电（100%）提醒", "充滿電（100%）提醒", "Fully Charged (100%) Alert", "満充電 (100%) 通知"),
            ["set.fullscreen_dnd"] = ("全屏游戏/视频免打扰", "全螢幕遊戲/影片免打擾", "Fullscreen Do Not Disturb", "全画面時の通知抑制"),
            ["set.alert_sound"] = ("提醒柔和提示音", "提醒柔和提示音", "Soft Alert Sound", "通知サウンド"),
            ["set.show_sys_batt"] = ("同时显示笔记本系统电池", "同時顯示筆電系統電池", "Include Laptop System Battery", "ノートPC本体バッテリーを表示"),
            ["set.language"] = ("界面语言", "介面語言", "Interface Language", "表示言語"),
            ["set.lang_auto"] = ("跟随系统", "跟隨系統", "System Auto", "自動 (OS言語)"),
            ["set.launch_login"] = ("开机自动启动 VoltDock", "開機自動啟動 VoltDock", "Launch VoltDock at Sign-in", "Windows 起動時に自動実行"),
            ["set.auto_update"] = ("每日静默检查更新", "每日靜默檢查更新", "Daily Silent Update Check", "毎日アップデートを確認"),
            ["set.check_update_now"] = ("立即检查更新", "立即檢查更新", "Check for Updates", "今すぐ更新確認"),
            ["set.checking_update"] = ("检查中...", "檢查中...", "Checking...", "確認中..."),
            ["set.update_up_to_date_fmt"] = ("已是最新版本 (v{0})", "已是最新版本 (v{0})", "Up to date (v{0})", "最新バージョンです (v{0})"),
            ["set.update_available_fmt"] = ("发现新版本 {0}", "發現新版本 {0}", "Update {0} available", "新バージョン {0} が利用可能"),
            ["set.update_failed"] = ("检查失败，请稍后重试", "檢查失敗，請稍後重試", "Check failed — try again later", "確認に失敗しました"),
            ["set.version_footer_fmt"] = ("VoltDock v{0} · 本地配置与 14 天历史保存在 %LocalAppData%\\VoltDock", "VoltDock v{0} · 本機設定與 14 天歷史儲存於 %LocalAppData%\\VoltDock", "VoltDock v{0} · Local settings & 14-day history stored in %LocalAppData%\\VoltDock", "VoltDock v{0} · 設定と14日履歴は %LocalAppData%\\VoltDock に保存"),
            ["set.font_notice_misans"] = ("界面字体：MiSans（© 小米公司 · 依据 MiSans 字体知识产权许可协议免费商用）", "介面字型：MiSans（© 小米公司 · 依據 MiSans 字型智慧財產權授權協議免費商用）", "Typography: MiSans (© Xiaomi Inc. · Free for commercial use under MiSans License)", "フォント：MiSans（© Xiaomi Inc. · MiSans ライセンスに基づき使用）"),

            // Time relative
            ["time.just_now"] = ("刚刚", "剛剛", "just now", "たった今"),
            ["time.mins_ago_fmt"] = ("{0} 分钟前", "{0} 分鐘前", "{0}m ago", "{0} 分前"),
            ["time.hours_ago_fmt"] = ("{0} 小时前", "{0} 小時前", "{0}h ago", "{0} 時間前"),
            ["time.days_ago_fmt"] = ("{0} 天前", "{0} 天前", "{0}d ago", "{0} 日前"),
            ["dur.mins_fmt"] = ("{0} 分钟", "{0} 分鐘", "{0}m", "{0} 分"),
            ["dur.hours_fmt"] = ("{0:0.#} 小时", "{0:0.#} 小時", "{0:0.#}h", "{0:0.#} 時間"),
            ["dur.days_fmt"] = ("{0:0.#} 天", "{0:0.#} 天", "{0:0.#}d", "{0:0.#} 日"),

            // Help & Guide tab
            ["help.sec_card_buttons"] = ("设备卡片按钮图例", "裝置卡片按鈕圖例", "Device Card Button Legend", "デバイスカードのボタン一覧"),
            ["help.btn_icon_title"] = ("点击设备图标", "點擊裝置圖示", "Click Device Icon", "アイコンをクリック"),
            ["help.btn_icon_desc"] = ("在鼠标 / 键盘 / 耳机 / 手柄 / 通用图标之间循环切换，修正识别类型", "在滑鼠 / 鍵盤 / 耳機 / 手把 / 通用圖示之間循環切換，修正辨識類型", "Cycle between Mouse, Keyboard, Headset, Gamepad & Generic icons", "マウス・キーボード・ヘッドセット・ゲームパッド・汎用アイコンを切替"),
            ["help.btn_pin_title"] = ("置顶到任务栏", "釘選至工作列", "Pin to Taskbar", "タスクバーへピン留め"),
            ["help.btn_pin_desc"] = ("点亮星标后优先显示在任务栏电量条最左侧（受最大显示数量限制）", "點亮星標後優先顯示在工作列電量條最左側（受最大顯示數量限制）", "Prioritizes this device on the taskbar strip (up to max strip slots)", "タスクバーのバッテリーバーへ優先表示します（上限数まで）"),
            ["help.btn_order_title"] = ("调整排列顺序", "調整排列順序", "Reorder Devices", "表示順を入れ替え"),
            ["help.btn_order_desc"] = ("向前或向后移动卡片，同步改变任务栏条与快捷弹窗中的展示先后", "向前或向後移動卡片，同步改變工作列條與快捷彈窗中的展示先後", "Move device earlier or later — updates taskbar strip & flyout order", "カードを前後へ移動し、タスクバーやポップアップの並び順を変更"),
            ["help.btn_rename_title"] = ("原位重命名", "原位重新命名", "Inline Rename", "名前を変更"),
            ["help.btn_rename_desc"] = ("给外设起自定义别名（回车保存、Esc 取消，清空文字可恢复默认名）", "給週邊起自訂別名（Enter 儲存、Esc 取消，清空文字可恢復預設名）", "Set a custom alias (Enter to save, Esc to cancel, blank resets default)", "任意の別名を設定（Enter保存 / Esc取消 / 空欄で既定名へ復元）"),
            ["help.btn_trend_title"] = ("查看电量趋势", "檢視電量趨勢", "View Battery Trend", "バッテリー推移を見る"),
            ["help.btn_trend_desc"] = ("直接跳转到该设备的 24 小时 / 7 天电量变化折线图与耗电统计", "直接跳轉到該裝置的 24 小時 / 7 天電量變化折線圖與耗電統計", "Jump straight to this device's 24h / 7-day chart & drain stats", "選択した機器の24時間/7日間グラフと消費統計へ直接移動"),
            ["help.btn_hide_title"] = ("隐藏不想看的设备", "隱藏不想看的裝置", "Hide Device", "デバイスを非表示"),
            ["help.btn_hide_desc"] = ("屏蔽虚拟设备或不需要监控的外设；可在“设备总览”底部随时展开恢复", "屏蔽虛擬裝置或不需要監控的週邊；可在「裝置總覽」底部隨時展開恢復", "Hide unwanted or virtual devices; restore anytime at the bottom of Devices", "不要な機器や仮想デバイスを非表示にし、一覧下部からいつでも復元可能"),
            ["help.btn_forget_title"] = ("忘记离线记录", "忘記離線紀錄", "Forget Offline Cache", "休止履歴を削除"),
            ["help.btn_forget_desc"] = ("仅休眠离线设备显示：立即清除其保存的“上次电量”快照", "僅休眠離線裝置顯示：立即清除其儲存的「上次電量」快照", "Shown on sleeping devices only — clears the saved last-known battery snapshot", "休止中デバイスのみ表示：保存された前回のバッテリー残量キャッシュを削除"),

            ["help.sec_interactions"] = ("任务栏交互与快捷键", "工作列互動與快捷鍵", "Taskbar Actions & Shortcuts", "タスクバー操作とショートカット"),
            ["help.act_click_badge"] = ("左键单击", "左鍵單擊", "Left Click", "左クリック"),
            ["help.act_click_desc"] = ("打开快捷电量浮层；在设置中开启“悬停自动展开”后，鼠标停留 350ms 即可自动弹出", "開啟快捷電量彈窗；在設定中開啟「懸停自動展開」後，滑鼠停留 350ms 即可自動彈出", "Opens Quick Flyout (or enable Hover to Open in Settings for 350ms hover)", "クイック表示を開きます（設定でホバー自動展開も有効化可能）"),
            ["help.act_dbl_badge"] = ("左键双击", "左鍵雙擊", "Double Click", "ダブルクリック"),
            ["help.act_dbl_desc"] = ("打开完整控制中心（查看全部设备、电量趋势、协议列表与各项偏好设置）", "開啟完整控制中心（檢視全部裝置、電量趨勢、協定清單與各項偏好設定）", "Opens the full Control Center (Devices, Trends, Protocols & Settings)", "コントロールセンターを開きます（一覧・推移・プロトコル・設定）"),
            ["help.act_right_badge"] = ("右键菜单", "右鍵選單", "Right Click", "右クリック"),
            ["help.act_right_desc"] = ("快速切换 3 套主题皮肤（暗夜 / 仪表 / 白瓷）、立即刷新、导出诊断或退出", "快速切換 3 套主題皮膚（暗夜 / 儀表 / 白瓷）、立即重新整理、匯出診斷或結束", "Quickly switch themes (Obsidian / Telemetry / Studio), refresh, diagnose, or exit", "3テーマ即時切替・更新・診断出力・終了メニューを表示"),
            ["help.act_drag_badge"] = ("按住拖动", "按住拖曳", "Click & Drag", "ドラッグ移動"),
            ["help.act_drag_desc"] = ("在“上方悬浮”模式下按住任务栏条可拖到屏幕任意位置并记住坐标；拖动控制中心标题栏也可移动窗口", "在「上方懸浮」模式下按住工作列條可拖到螢幕任意位置並記住座標；拖曳控制中心標題列也可移動視窗", "In Floating mode, drag the strip anywhere and it remembers its position; drag headers to move Control Center", "フローティング表示時はバーを自由な位置へドラッグ保存可能。タイトルバーで画面移動もできます"),
            ["help.act_keys_badge"] = ("F5 / Esc", "F5 / Esc", "F5 / Esc", "F5 / Esc"),
            ["help.act_keys_desc"] = ("在弹窗或控制中心内按 F5 立即重新扫描所有外设；按 Esc 关闭当前弹窗或取消重命名", "在彈窗或控制中心內按 F5 立即重新掃描所有週邊；按 Esc 關閉目前彈窗或取消重新命名", "Press F5 to rescan all peripherals immediately; press Esc to close panels or cancel rename", "F5 で全デバイスを即時再スキャン、Esc でウィンドウを閉じる／名前変更をキャンセル"),

            ["help.sec_status"] = ("状态色、休眠缓存与续航说明", "狀態色、休眠快取與續航說明", "Colors, Sleep Cache & Runtime", "状態カラー・休止キャッシュ・予測"),
            ["help.st_normal"] = ("正常电量", "正常電量", "Healthy", "正常"),
            ["help.st_low"] = ("低电量警戒", "低電量警戒", "Low Battery", "低残量"),
            ["help.st_crit"] = ("极低电量 ≤10%", "極低電量 ≤10%", "Critical ≤10%", "残量危険 ≤10%"),
            ["help.st_chg"] = ("正在充电 ⚡", "正在充電 ⚡", "Charging ⚡", "充電中 ⚡"),
            ["help.st_sleep"] = ("休眠 / 离线缓存", "休眠 / 離線快取", "Sleep / Cached", "休止キャッシュ"),
            ["help.st_detail_1"] = ("• 休眠缓存：无线外设休眠断开后，默认保留上次电量 24 小时并以半透明灰态显示，避免任务栏频繁闪烁消失，也不会重复触发低电量提醒。", "• 休眠快取：無線週邊休眠斷開後，預設保留上次電量 24 小時並以半透明灰態顯示，避免工作列頻繁閃爍消失，也不會重複觸發低電量提醒。", "• Sleep Cache: When a wireless device sleeps, VoltDock keeps its last known percentage dimmed (default 24h) so the strip doesn't flicker or spam alerts.", "• 休止キャッシュ：機器がスリープしても前回の残量を半透明で保持（既定24時間）し、タスクバーの点滅や誤通知を防ぎます。"),
            ["help.st_detail_2"] = ("• 电量趋势与剩余续航：本地保存近 14 天采样点（蓝色线段为充电段）。仅在连续放电样本足够时才展示保守的“约剩时间”，样本不足或粗步进设备不会乱猜。", "• 電量趨勢與剩餘續航：本機儲存近 14 天採樣點（藍色線段為充電段）。僅在連續放電樣本足夠時才展示保守的「約剩時間」，樣本不足或粗步進裝置不會亂猜。", "• Trends & Runtime: Stores 14 days locally (blue = charging). Remaining time is shown only when continuous discharge data is statistically reliable.", "• 推移と残り時間：直近14日間を記録（青色＝充電中）。残り時間は連続放電データが十分に集まった場合のみ控えめに推定表示します。"),
            ["help.st_detail_3"] = ("• 提醒免打扰：开启“全屏游戏/视频免打扰”后，全屏运行期间低电量/充满电/更新提示均会自动静默，不抢焦点、不打断体验。", "• 提醒免打擾：開啟「全螢幕遊戲/影片免打擾」後，全螢幕執行期間低電量/充滿電/更新提示均會自動靜默，不搶焦點、不打斷體驗。", "• Fullscreen DND: Toast alerts and sounds stay completely silent during fullscreen games or videos and never steal window focus.", "• 全画面抑制：ゲームや動画の全画面再生中は通知カードやサウンドを自動抑制し、フォーカスを奪いません。"),

            ["help.sec_faq"] = ("常见问题与快速入口", "常見問題與快速入口", "Troubleshooting & Quick Actions", "よくある質問とクイック操作"),
            ["help.faq_1_q"] = ("没有识别到我的无线鼠标 / 键盘 / 手柄？", "沒有辨識到我的無線滑鼠 / 鍵盤 / 手把？", "My wireless mouse / keyboard / gamepad isn't showing up?", "手持ちのワイヤレス機器が表示されません"),
            ["help.faq_1_a"] = ("先晃动或按键唤醒设备再点“立即刷新”；若仍未出现，点下方“导出设备诊断报告”查看本机 HID 与蓝牙列表。部分纯办公 2.4G 接收器硬件不暴露电量通道，可改用蓝牙模式测试。", "先晃動或按鍵喚醒裝置再點「立即重新整理」；若仍未出現，點下方「匯出裝置診斷報告」檢視本機 HID 與藍牙清單。部分純辦公 2.4G 接收器硬體不暴露電量通道，可改用藍牙模式測試。", "Wake the device and click Refresh. If still missing, export a Diagnostics Report to inspect HID/Bluetooth endpoints (some basic 2.4G office dongles omit battery channels; Bluetooth often works).", "機器を動かしてスリープ解除後に更新してください。見つからない場合は診断レポートを出力して HID/Bluetooth 一覧を確認できます。"),
            ["help.faq_2_q"] = ("任务栏位置想微调，或者想放到副屏上？", "工作列位置想微調，或者想放到副螢幕上？", "Want to fine-tune strip position or move it to a second monitor?", "表示位置の微調整やサブモニターへ移動したい"),
            ["help.faq_2_a"] = ("前往「外观与设置」→“任务栏与交互”即可切换目标显示器，并用 -20 / -4 / +4 / +20 像素微调水平偏移；副屏拔掉后会自动回退到主屏。", "前往「外觀與設定」→「工作列與互動」即可切換目標顯示器，並用 -20 / -4 / +4 / +20 像素微調水平偏移；副螢幕拔掉後會自動回退到主螢幕。", "Open Settings → Taskbar & Interaction to pick a Target Display or nudge Horizontal Offset (-200px to +200px). Unplugging a secondary screen falls back safely.", "「設定と外観」→「タスクバーと操作」で対象ディスプレイ選択や水平オフセット微調整が可能です。サブ画面を外しても自動でメインへ戻ります。"),
            ["help.faq_3_q"] = ("Xbox 手柄有线 / 蓝牙连接有什么区别？", "Xbox 手把有線 / 藍牙連線有什麼區別？", "How do Xbox controllers behave over Wireless vs USB?", "Xbox コントローラーの無線と有線の違いは？"),
            ["help.faq_3_a"] = ("蓝牙或 2.4G 无线适配器均可读取电量（蓝牙同时触发 XInput 时会自动去重，优先保留蓝牙精确百分比）；纯 USB 有线模式下受 Windows 与硬件限制不上报百分比，会自动跳过避免假电量。", "藍牙或 2.4G 無線轉接器均可讀取電量（藍牙同時觸發 XInput 時會自動去重，優先保留藍牙精確百分比）；純 USB 有線模式下受 Windows 與硬體限制不上報百分比，會自動跳過避免假電量。", "Bluetooth & Xbox Wireless Adapter report battery (duplicate XInput estimates are auto-merged in favor of exact Bluetooth %). Wired USB does not expose a battery percentage on Windows and is skipped.", "Bluetooth や専用ワイヤレスアダプタでは残量取得可能（Bluetooth+XInput の重複は自動統合）。USB 有線接続は Windows 仕様上残量が取れないため非表示になります。"),
            ["help.go_settings"] = ("前往外观与设置", "前往外觀與設定", "Open Settings", "設定を開く"),
            ["help.go_protocols"] = ("查看支持的协议", "檢視支援的協定", "View Protocols", "対応プロトコルを見る"),

            // Modern WPF Setup & Uninstaller
            ["setup.window_title"] = ("VoltDock 安装程序", "VoltDock 安裝程式", "VoltDock Setup", "VoltDock インストーラー"),
            ["setup.uninstall_window_title"] = ("卸载 VoltDock", "解除安裝 VoltDock", "Uninstall VoltDock", "VoltDock のアンインストール"),
            ["setup.tagline"] = ("轻量级 Windows 任务栏无线外设电量监视器", "輕量級 Windows 工作列無線週邊電量監視器", "Lightweight Windows taskbar wireless peripheral battery monitor", "Windows タスクバー向けワイヤレス周辺機器バッテリーモニター"),
            ["setup.pill_inline"] = ("⚡ 任务栏同排嵌入", "⚡ 工作列同排嵌入", "⚡ Taskbar Inline", "⚡ タスクバー埋め込み"),
            ["setup.pill_protocols"] = ("🔌 {0} 套无线协议", "🔌 {0} 套無線協定", "🔌 {0} Protocols", "🔌 {0} 種類のプロトコル"),
            ["setup.pill_clean"] = ("🛡️ 零依赖 · 单文件部署", "🛡️ 零相依 · 單檔部署", "🛡️ Zero Dependencies", "🛡️ 依存ゼロ・単一実行"),
            ["setup.pill_appdir"] = ("🚀 AppDir 极速冷启动", "🚀 AppDir 極速冷啟動", "🚀 Fast Cold Start (app\\)", "🚀 高速コールド起動 (app\\)"),
            ["setup.layout_label"] = ("部署结构", "部署結構", "Install Layout", "配置方式"),
            ["setup.layout_appdir"] = ("AppDir 极速目录 (app\\)", "AppDir 極速目錄 (app\\)", "AppDir (app\\ · Fastest)", "AppDir（高速起動）"),
            ["setup.layout_singlefile"] = ("单文件纯净 (1 文件)", "單檔純淨 (1 檔案)", "Single-File (1 file)", "単一ファイル（1ファイル）"),
            ["setup.step_extract_appdir"] = ("正在解压运行库与主程序至 app\\ 目录...", "正在解壓縮執行階段與主程式至 app\\ 目錄...", "Extracting runtime & app to app\\ folder...", "ランタイムと本体を app\\ に展開中..."),
            ["setup.step_extract_appdir_pct"] = ("正在解压运行库与主程序 ({0}%)...", "正在解壓縮執行階段與主程式 ({0}%)...", "Extracting runtime & app ({0}%)...", "ランタイムと本体を展開中 ({0}%)..."),
            ["setup.install_now"] = ("立即安装", "立即安裝", "Install Now", "今すぐインストール"),
            ["setup.upgrade_now_fmt"] = ("立即更新到 v{0}", "立即更新至 v{0}", "Update to v{0}", "v{0} にアップデート"),
            ["setup.existing_hint_fmt"] = ("检测到已安装版本 v{0}，将无缝保留所有配置与历史", "偵測到已安裝版本 v{0}，將無縫保留所有設定與歷史", "Existing v{0} detected — settings and history will be preserved", "既存の v{0} を検出しました（設定と履歴は保持されます）"),
            ["setup.existing_hint_generic"] = ("检测到已安装的旧版 VoltDock，将无缝保留所有配置与历史", "偵測到已安裝的舊版 VoltDock，將無縫保留所有設定與歷史", "Existing VoltDock detected — settings and history will be preserved", "既存の VoltDock を検出しました（設定と履歴は保持されます）"),
            ["setup.existing_path_fmt"] = ("已自动填入原安装路径：{0}", "已自動填入原安裝路徑：{0}", "Auto-filled existing path: {0}", "既存のインストール先を自動入力：{0}"),
            ["setup.step_migrate_old"] = ("正在平滑迁移并清理旧版安装残留（保留配置与历史）...", "正在平滑遷移並清理舊版安裝殘留（保留設定與歷史）...", "Cleaning up previous installation (keeping settings)...", "旧バージョンをクリーンアップ中（設定は保持）..."),
            ["setup.custom_open"] = ("自定义安装选项 ▸", "自訂安裝選項 ▸", "Customize Options ▸", "カスタマイズ ▸"),
            ["setup.custom_close"] = ("收起自定义选项 ▾", "收合自訂選項 ▾", "Hide Options ▾", "オプションを閉じる ▾"),
            ["setup.license_link"] = ("MIT 开源许可", "MIT 開源授權", "MIT License", "MIT ライセンス"),
            ["setup.install_dir"] = ("安装目录", "安裝目錄", "Install Folder", "インストール先"),
            ["setup.browse"] = ("浏览...", "瀏覽...", "Browse...", "参照..."),
            ["setup.opt_desktop"] = ("创建桌面快捷方式", "建立桌面捷徑", "Create Desktop shortcut", "デスクトップショートカットを作成"),
            ["setup.opt_startmenu"] = ("创建开始菜单快捷方式", "建立開始功能表捷徑", "Create Start Menu shortcut", "スタートメニューに追加"),
            ["setup.opt_autostart"] = ("开机自动启动 VoltDock", "開機自動啟動 VoltDock", "Launch VoltDock at sign-in", "Windows 起動時に自動起動"),
            ["setup.installing_title"] = ("正在安装 VoltDock...", "正在安裝 VoltDock...", "Installing VoltDock...", "VoltDock をインストール中..."),
            ["setup.uninstalling_title"] = ("正在卸载 VoltDock...", "正在解除安裝 VoltDock...", "Uninstalling VoltDock...", "VoltDock をアンインストール中..."),
            ["setup.step_stop_old"] = ("正在安全关闭运行中的 VoltDock...", "正在安全關閉執行中的 VoltDock...", "Closing running VoltDock instances...", "実行中の VoltDock を終了中..."),
            ["setup.step_copy_files"] = ("正在部署 VoltDock 主程序...", "正在部署 VoltDock 主程式...", "Deploying VoltDock executable...", "VoltDock 本体を配置中..."),
            ["setup.step_shortcuts"] = ("正在创建快捷方式...", "正在建立捷徑...", "Creating shortcuts...", "ショートカットを作成中..."),
            ["setup.step_register"] = ("正在写入系统卸载入口与自启项...", "正在寫入系統解除安裝入口與自啟項...", "Registering app & startup entry...", "アンインストール情報と自動起動を登録中..."),
            ["setup.step_done"] = ("安装完成", "安裝完成", "Installation complete", "インストール完了"),
            ["setup.done_title"] = ("VoltDock 已准备就绪", "VoltDock 已準備就緒", "VoltDock is ready", "VoltDock の準備が完了しました"),
            ["setup.done_sub_fmt"] = ("已纯净部署至 {0}", "已純淨部署至 {0}", "Installed cleanly to {0}", "{0} にインストールしました"),
            ["setup.launch_now"] = ("立即启动 VoltDock", "立即啟動 VoltDock", "Launch VoltDock", "VoltDock を起動"),
            ["setup.finish"] = ("完成", "完成", "Finish", "完了"),
            ["setup.retry"] = ("重试", "重試", "Retry", "再試行"),
            ["setup.close"] = ("关闭", "關閉", "Close", "閉じる"),
            ["setup.cancel"] = ("取消", "取消", "Cancel", "キャンセル"),
            ["setup.uninstall_title"] = ("卸载 VoltDock", "解除安裝 VoltDock", "Uninstall VoltDock", "VoltDock をアンインストール"),
            ["setup.uninstall_desc"] = ("将移除主程序、桌面与开始菜单快捷方式以及开机自启项。", "將移除主程式、桌面與開始功能表捷徑以及開機自啟項。", "Removes the executable, shortcuts, and Windows startup entry.", "本体、ショートカット、スタートアップ登録を削除します。"),
            ["setup.uninstall_purge"] = ("同时清除本地配置与 14 天电量历史", "同時清除本機設定與 14 天電量歷史", "Also delete local settings & 14-day battery history", "設定ファイルと14日間のバッテリー履歴も削除する"),
            ["setup.uninstall_confirm"] = ("确认卸载", "確認解除安裝", "Uninstall", "アンインストール"),
            ["setup.step_remove_shortcuts"] = ("正在清理桌面与开始菜单快捷方式...", "正在清理桌面與開始功能表捷徑...", "Removing shortcuts...", "ショートカットを削除中..."),
            ["setup.step_remove_reg"] = ("正在清理注册表与卸载入口...", "正在清理登錄檔與解除安裝入口...", "Cleaning registry entries...", "レジストリ登録を削除中..."),
            ["setup.step_remove_data"] = ("正在清除本地配置与历史记录...", "正在清除本機設定與歷史紀錄...", "Deleting local settings & history...", "設定と履歴データを削除中..."),
            ["setup.step_remove_files"] = ("正在移除程序文件...", "正在移除程式檔案...", "Removing application files...", "プログラムファイルを削除中..."),
            ["setup.step_uninstall_done"] = ("卸载完成", "解除安裝完成", "Uninstall complete", "アンインストール完了"),
            ["setup.uninstall_done_title"] = ("已彻底卸载 VoltDock", "已徹底解除安裝 VoltDock", "VoltDock has been removed", "VoltDock を削除しました"),
            ["setup.uninstall_done_sub"] = ("感谢使用 VoltDock，关闭此窗口后将自动清理残留文件。", "感謝使用 VoltDock，關閉此視窗後將自動清理殘留檔案。", "Thank you for using VoltDock. Remaining files will clear when closed.", "ご利用ありがとうございました。ウィンドウを閉じると残りのファイルも消去されます。"),
            ["setup.err_title"] = ("操作未能完成", "操作未能完成", "Operation failed", "処理に失敗しました"),
            ["setup.err_invalid_dir"] = ("请选择有效的安装目录。", "請選擇有效的安裝目錄。", "Please choose a valid installation folder.", "有効なインストール先フォルダーを選択してください。"),
            ["setup.err_dir_invalid_chars"] = ("安装路径包含非法字符。", "安裝路徑包含無效字元。", "Install path contains invalid characters.", "インストールパスに無効な文字が含まれています。"),
            ["setup.err_dir_not_rooted"] = ("请输入完整的绝对路径（例如 D:\\VoltDock）。", "請輸入完整的絕對路徑（例如 D:\\VoltDock）。", "Please enter a full absolute path (e.g. D:\\VoltDock).", "絶対パスを入力してください（例：D:\\VoltDock）。"),
            ["setup.err_dir_root"] = ("不能直接安装到磁盘根目录，请指定子文件夹。", "不能直接安裝到磁碟根目錄，請指定子資料夾。", "Cannot install directly to a drive root; choose a subfolder.", "ドライブのルート直下にはインストールできません。サブフォルダーを指定してください。"),
            ["setup.err_dir_system"] = ("不能安装到 Windows 系统目录内。", "不能安裝到 Windows 系統目錄內。", "Cannot install inside the Windows system directory.", "Windows システムフォルダー内にはインストールできません。"),
            ["setup.err_dir_is_file"] = ("目标路径已存在同名文件，请选择文件夹。", "目標路徑已存在同名檔案，請選擇資料夾。", "Target path points to an existing file; choose a folder.", "指定パスには同名のファイルが存在します。フォルダーを選択してください。"),
            ["setup.err_source_missing"] = ("未能定位安装包自身的可执行文件。", "未能定位安裝包自身的可執行檔。", "Could not locate installer executable.", "インストーラー実行ファイルが見つかりません。"),
            ["setup.err_uac_cancelled"] = ("已取消管理员权限授权，未改动原有旧版安装。请重试并同意移除旧版。", "已取消系統管理員權限授權，未更動原有舊版安裝。請重試並同意移除舊版。", "Administrator elevation was cancelled. Your previous installation remains untouched.", "管理者権限の昇格がキャンセルされました。既存のインストールは変更されていません。"),
            ["setup.err_access_denied_fmt"] = ("无法写入目录「{0}」（权限不足或被安全软件拦截），原有文件已完整保留。请更换用户目录或以管理员身份重试。", "無法寫入目錄「{0}」（權限不足或被防毒軟體攔截），原有檔案已完整保留。請更換使用者目錄或以系統管理員身分重試。", "Access denied writing to \"{0}\" (previous files were preserved). Choose a user-writable folder or retry as Administrator.", "「{0}」への書き込み権限がありません（既存ファイルは保持されています）。書き込み可能なフォルダーを選ぶか管理者として再試行してください。"),
            ["setup.err_corrupt_bundle_fmt"] = ("安装包数据校验失败（{0}），原有安装已完整保留。请重新下载官方安装包。", "安裝包資料校驗失敗（{0}），原有安裝已完整保留。請重新下載官方安裝包。", "Installer integrity check failed ({0}). Your previous installation was preserved — please re-download the installer.", "インストーラーの整合性チェックに失敗しました（{0}）。既存インストールは保持されています。再ダウンロードしてください。"),
            ["setup.err_disk_full_fmt"] = ("目标磁盘空间不足，无法写入「{0}」，原有文件已完整保留。请清理磁盘空间后重试。", "目標磁碟空間不足，無法寫入「{0}」，原有檔案已完整保留。請清理磁碟空間後重試。", "Not enough disk space to write to \"{0}\" (previous files preserved). Free up space and retry.", "「{0}」へのディスク容量が不足しています（既存ファイルは保持されています）。空き容量を確保して再試行してください。"),
            ["setup.err_uninstall_locked_fmt"] = ("目录「{0}」中的程序文件仍被占用，已保留卸载入口以便稍后重试。", "目錄「{0}」中的程式檔案仍被占用，已保留解除安裝入口以便稍後重試。", "Files in \"{0}\" are still locked. The uninstall entry was kept so you can retry later.", "「{0}」内のファイルが使用中のため削除できませんでした。後で再試行できるようアンインストール項目を保持しました。"),
            ["setup.legacy_uac_hint"] = ("注：检测到系统级旧版安装，点击更新时将请求管理员权限以移除旧版。", "註：偵測到系統級舊版安裝，點擊更新時將請求系統管理員權限以移除舊版。", "Note: A per-machine legacy install was detected; elevation will be requested to remove it cleanly.", "注：システム全体の旧版が検出されたため、削除時に管理者権限が求められます。"),
            ["setup.warn_dir_missing"] = ("原安装目录已不存在，已为您清理快捷方式与系统卸载记录。", "原安裝目錄已不存在，已為您清理捷徑與系統解除安裝紀錄。", "The install folder was already missing; shortcuts and registry entries have been cleaned up.", "インストール先フォルダーは既に存在しませんでした。ショートカットと登録情報を削除しました。"),
            ["setup.warn_manual_delete_fmt"] = ("无法启动自动清理脚本（可能被系统策略或安全软件拦截），已保留「应用和功能」卸载入口。你也可以关闭程序后手动删除目录：\n{0}", "無法啟動自動清理腳本（可能被系統原則或防毒軟體攔截），已保留「應用程式與功能」解除安裝入口。你也可以關閉程式後手動刪除目錄：\n{0}", "Could not launch the cleanup script (blocked by policy or antivirus). The Apps & Features entry was kept; you can also delete this folder manually:\n{0}", "自動クリーンアップを起動できませんでした。設定のアンインストール項目は保持しています。手動で次のフォルダーを削除することもできます：\n{0}"),
            ["app.crash_msg_fmt"] = ("VoltDock 遇到未处理的异常并即将退出：\n{0}\n\n崩溃日志已保存至：\n{1}", "VoltDock 遇到未處理的例外狀況並即將結束：\n{0}\n\n當機紀錄已儲存至：\n{1}", "VoltDock encountered an unexpected error and will exit:\n{0}\n\nCrash log saved to:\n{1}", "VoltDock で予期しないエラーが発生したため終了します：\n{0}\n\nクラッシュログ：\n{1}"),
            ["app.crash_msg_nolog_fmt"] = ("VoltDock 遇到未处理的异常并即将退出：\n{0}", "VoltDock 遇到未處理的例外狀況並即將結束：\n{0}", "VoltDock encountered an unexpected error and will exit:\n{0}", "VoltDock で予期しないエラーが発生したため終了します：\n{0}"),
            ["alert.save_failed_fmt"] = ("保存配置文件失败：{0}", "儲存設定檔失敗：{0}", "Failed to save settings: {0}", "設定ファイルの保存に失敗しました：{0}"),
            ["dev.scan_timeout"] = ("外设扫描超时（15 秒），部分无线接收器可能未响应，点击刷新可重试。", "週邊掃描逾時（15 秒），部分無線接收器可能無回應，點擊重新整理可重試。", "Peripheral scan timed out after 15s (a wireless receiver may be unresponsive). Click Refresh to retry.", "周辺機器のスキャンがタイムアウトしました（15秒）。「今すぐ更新」で再試行できます。"),
            ["dev.scan_error_title"] = ("设备扫描异常", "裝置掃描異常", "Peripheral Scan Failed", "スキャンエラー"),
        };

        public static void SetLanguage(AppLanguage setting)
        {
            if (!Enum.IsDefined(typeof(AppLanguage), setting))
            {
                setting = AppLanguage.Auto;
            }
            CurrentSetting = setting;
            ResolvedLanguage = Resolve(setting);
        }

        public static AppLanguage Resolve(AppLanguage setting, CultureInfo? cultureOverride = null)
        {
            if (setting != AppLanguage.Auto)
            {
                return setting;
            }

            string name = (cultureOverride ?? CultureInfo.CurrentUICulture).Name;
            if (name.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("zh-HK", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("zh-MO", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase))
            {
                return AppLanguage.ZhTw;
            }
            if (name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            {
                return AppLanguage.ZhCn;
            }
            if (name.StartsWith("ja", StringComparison.OrdinalIgnoreCase))
            {
                return AppLanguage.Ja;
            }
            return AppLanguage.En;
        }

        public static string T(string key)
        {
            if (!Table.TryGetValue(key, out var entry))
            {
                return key;
            }
            return ResolvedLanguage switch
            {
                AppLanguage.ZhCn => entry.ZhCn,
                AppLanguage.ZhTw => entry.ZhTw,
                AppLanguage.Ja => entry.Ja,
                _ => entry.En
            };
        }

        public static string Tf(string key, params object[] args)
        {
            string fmt = T(key);
            try
            {
                return string.Format(CultureInfo.CurrentCulture, fmt, args);
            }
            catch
            {
                return fmt;
            }
        }

        public static string FormatDeviceKind(DeviceKind kind)
        {
            return kind switch
            {
                DeviceKind.Mouse => T("kind.mouse"),
                DeviceKind.Keyboard => T("kind.keyboard"),
                DeviceKind.Headset => T("kind.headset"),
                DeviceKind.Gamepad => T("kind.gamepad"),
                DeviceKind.Laptop => T("kind.laptop"),
                _ => T("kind.generic")
            };
        }

        public static string FormatIntervalSeconds(int seconds)
        {
            int clamped = AppPreferences.ClampRefreshIntervalSeconds(seconds);
            if (clamped < 60)
            {
                return Tf("set.seconds_fmt", clamped);
            }
            if (clamped % 60 == 0)
            {
                return Tf("set.minutes_fmt", clamped / 60);
            }
            return Tf("set.min_sec_fmt", clamped / 60, clamped % 60);
        }

        public static string FormatDurationHours(double hours)
        {
            if (hours < 1.0)
            {
                int mins = Math.Max(5, (int)Math.Round(hours * 60.0));
                return Tf("dur.mins_fmt", mins);
            }
            if (hours < 48.0)
            {
                return Tf("dur.hours_fmt", Math.Round(hours, 1));
            }
            return Tf("dur.days_fmt", Math.Round(hours / 24.0, 1));
        }

        public static string FormatRelativeAge(DateTime lastSeenUtc, DateTime? nowUtc = null)
        {
            TimeSpan diff = (nowUtc ?? DateTime.UtcNow) - lastSeenUtc;
            if (diff.TotalSeconds < 60)
            {
                return T("time.just_now");
            }
            if (diff.TotalMinutes < 60)
            {
                return Tf("time.mins_ago_fmt", Math.Max(1, (int)Math.Floor(diff.TotalMinutes)));
            }
            if (diff.TotalHours < 24)
            {
                return Tf("time.hours_ago_fmt", Math.Max(1, (int)Math.Floor(diff.TotalHours)));
            }
            return Tf("time.days_ago_fmt", Math.Max(1, (int)Math.Floor(diff.TotalDays)));
        }

        public static bool VerifyAllKeysComplete(out List<string> missing)
        {
            missing = new List<string>();
            foreach (var kv in Table)
            {
                if (string.IsNullOrWhiteSpace(kv.Value.ZhCn)
                    || string.IsNullOrWhiteSpace(kv.Value.ZhTw)
                    || string.IsNullOrWhiteSpace(kv.Value.En)
                    || string.IsNullOrWhiteSpace(kv.Value.Ja))
                {
                    missing.Add(kv.Key);
                }
            }
            return missing.Count == 0;
        }
    }
}
