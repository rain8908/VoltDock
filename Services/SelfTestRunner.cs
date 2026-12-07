using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using VoltDock.Models;
using VoltDock.Native;
using VoltDock.Protocols;
using VoltDock.UI;

namespace VoltDock.Services
{
    public static class SelfTestRunner
    {
        public static int Run(out List<string> failures)
        {
            var results = new List<string>();
            int passed = 0;

            void Check(string name, bool condition)
            {
                if (condition) passed++;
                else results.Add("FAIL: " + name);
            }

            // 1. Struct layout sizes
            Check("PnpNative.SpDevinfoData size", Marshal.SizeOf<PnpNative.SpDevinfoData>() == (IntPtr.Size == 8 ? 32 : 28));

            // 2. HidNative.NormalizeRange
            Check("HID normalize 127/255 => 50", HidNative.NormalizeRange(127, 8, 0, 255) == 50);
            Check("HID normalize 3/4 => 75", HidNative.NormalizeRange(3, 4, 0, 4) == 75);
            Check("HID normalize out of range => null", !HidNative.NormalizeRange(255, 8, 0, 100).HasValue);
            Check("HID normalize signed -2..0", HidNative.NormalizeRange(255, 8, -2, 0) == 50);
            Check("HID normalize zero", HidNative.NormalizeRange(0, 8, 0, 100) == 0);

            // 3. ATK BitMouse & CompX & Pulsar
            byte[] atkReq = AtkCompxProtocol.BuildBitMouseRequest(65, wireless: true);
            Check("ATK BitMouse checksum request", atkReq.Length == 65 && atkReq[0] == 8 && atkReq[2] == 114 && atkReq[1] == 125 && atkReq[5] == 1);
            Check("ATK BitMouse wired flag", AtkCompxProtocol.BuildBitMouseRequest(64, wireless: false)[5] == 0);

            byte[] atkLegacyResp = { 8, 114, 0, 5, 0, 7, 1, 88, 82, 16 };
            Check("ATK BitMouse legacy 88%", AtkCompxProtocol.ParseBitMouseResponse(atkLegacyResp, atkLegacyResp.Length) == 88);
            Check("ATK BitMouse short reject", !AtkCompxProtocol.ParseBitMouseResponse(atkLegacyResp, 9).HasValue);

            byte[] atkChkResp = AtkCompxProtocol.BuildBitMouseRequest(64, wireless: true);
            atkChkResp[8] = 83;
            atkChkResp[1] = AtkCompxProtocol.ComputeBitMouseChecksum(atkChkResp);
            Check("ATK BitMouse checksummed 83%", AtkCompxProtocol.ParseBitMouseResponse(atkChkResp, 64) == 83);
            atkChkResp[8] = 84;
            Check("ATK BitMouse bad checksum reject", !AtkCompxProtocol.ParseBitMouseResponse(atkChkResp, 64).HasValue);

            byte[] compX = ProtocolHelpers.BuildCompXFrame(4);
            Check("CompX frame checksum", compX[16] == 73 && ProtocolHelpers.IsCompXReply(compX, 17, 4) && !ProtocolHelpers.IsCompXReply(compX, 17, 3));
            Check("CompX empty payload reject", !ProtocolHelpers.DecodeCompXBattery(compX, out _).HasValue);
            compX[6] = 67;
            compX[7] = 1;
            compX[8] = 15;
            compX[16] = ProtocolHelpers.ComputeCompXChecksum(compX);
            Check("CompX decode 67% charging", ProtocolHelpers.DecodeCompXBattery(compX, out bool cxChg) == 67 && cxChg);
            Check("ATK candidate VID 373B & 3554", AtkCompxProtocol.IsCandidateInterface(new HidInterfaceInfo(@"\\?\hid#vid_373b&pid_1031#1", 0)) && AtkCompxProtocol.IsCandidateInterface(new HidInterfaceInfo(@"\\?\hid#vid_3554&pid_f58a#1", 0)));

            // 4. Logitech HID++ 2.0
            byte[] hidpp = { 0x10, 1, 8, 25, 72, 2, 0 };
            Check("Logitech HID++ match", LogitechHidppProtocol.MatchHidppResponse(hidpp, 7, 1, 8, 25) == 1 && LogitechHidppProtocol.MatchHidppResponse(hidpp, 7, 2, 8, 25) == 0);
            Check("Logitech G915X detection", LogitechHidppProtocol.IsG915X("G915 X LS TKL") && !LogitechHidppProtocol.IsG915X("G915 TKL"));
            Check("Logitech legacy percent", LogitechHidppProtocol.DecodeLegacyPercent(0, 3) == 100 && !LogitechHidppProtocol.DecodeLegacyPercent(0, 1).HasValue);
            Check("Logitech voltage curve", LogitechHidppProtocol.EstimateFromMillivolts(3811, false) == 50 && !LogitechHidppProtocol.EstimateFromMillivolts(0, false).HasValue);

            // 5. Razer 91B Feature
            byte[] razer = RazerProtocol.BuildRequest(0x80, 0x1F);
            Check("Razer CRC request", razer[89] == 133);
            razer[1] = 2;
            razer[10] = 171;
            razer[89] = RazerProtocol.ComputeCrc(razer);
            Check("Razer response parse", RazerProtocol.ParseResponse(razer, 0x80, 0x1F) == 171 && !RazerProtocol.ParseResponse(razer, 0x84, 0x1F).HasValue);
            razer[10] ^= 1;
            Check("Razer bad CRC reject", !RazerProtocol.ParseResponse(razer, 0x80, 0x1F).HasValue);

            // 6. SteelSeries (Nova 7, Nova Pro, Arctis 7, Aerox)
            byte[] nova7 = { 0, 0xB0, 3, 4, 1 };
            Check("SteelSeries Nova 7 original & gen2", SteelSeriesProtocol.ParseNova7(nova7, 5, true) == 100 && SteelSeriesProtocol.ParseNova7(nova7, 5, false) == 4);
            byte[] novaPro = { 6, 0xB0, 0, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 8 };
            Check("SteelSeries Nova Pro 50%", SteelSeriesProtocol.ParseNovaPro(novaPro, 16) == 50);
            byte[] arctis7 = { 0x06, 0x18, 76, 0 };
            Check("SteelSeries Arctis 7 classic 76%", SteelSeriesProtocol.ParseClassicArctis(arctis7, 4) == 76);
            byte[] aerox = { 0, 0xD2, 4 };
            Check("SteelSeries Aerox 15%", SteelSeriesProtocol.ParseMouseBattery(aerox, 3) == 15);

            // 7. ASUS ROG
            byte[] rog = { 3, 0x12, 0x07, 0, 0, 53, 2, 20, 253, 14, 0 };
            Check("ASUS ROG 53%", AsusRogProtocol.ParseRogBattery(rog, rog.Length, 3) == 53 && !AsusRogProtocol.ParseRogBattery(rog, rog.Length, 0).HasValue);

            // 8. Corsair VOID
            byte[] corsair = { 0xC9, 0x00, 0x55, 0x00, 0x01 };
            Check("Corsair VOID 85%", CorsairProtocol.ParseVoidResponse(corsair, 5) == 85 && !CorsairProtocol.IsVoidCharging(corsair));
            byte[] corsairChg = { 0xC9, 0x00, 0xD0, 0x00, 0x04 }; // 0xD0 & 0x7F = 80
            Check("Corsair VOID 80% charging", CorsairProtocol.ParseVoidResponse(corsairChg, 5) == 80 && CorsairProtocol.IsVoidCharging(corsairChg));

            // 9. Rapoo
            byte[] rapoo = { 7, 0, 0, 0, 0, 0, 2, 62 };
            Check("Rapoo standard 62%", RapooProtocol.ParseStandardMouse(rapoo, 8) == 62);
            byte[] rapooNordic = { 7, 32, 3, 32, 3, 32, 3, 1, 25, 0, 4, 132, 0, 23, 70, 0, 2, 3, 188 };
            Check("Rapoo Nordic 25%", RapooProtocol.ParseNordicMouse(rapooNordic, 19, 17943) == 25 && !RapooProtocol.ParseNordicMouse(rapooNordic, 19, 17940).HasValue);

            // 10. MCHOSE
            byte[] mchose = { 17, 249, 172, 173, 206, 255, 253, 250, 248, 255, 246, 155, 255, 155 };
            Check("MCHOSE 100%", MchoseProtocol.ParseResponse(mchose, 17, strictM7: true) == 100 && !MchoseProtocol.ParseResponse(mchose, 18).HasValue);

            // 11. HyperX
            byte[] hx3s = HyperXProtocol.BuildCloud3SRequest(64);
            hx3s[6] = 89;
            Check("HyperX Cloud III S 89%", HyperXProtocol.ParseCloud3SResponse(hx3s, 64) == 89);
            byte[] hxCloud3 = { 0x66, 0x89, 14, 215, 48 };
            Check("HyperX Cloud III 48%", HyperXProtocol.ParseCloudResponse(hxCloud3, 5, old: false) == 48);

            // 12. Sony INZONE H5/H9 + DualSense + DualShock 4
            byte[] h5Req = SonyProtocol.BuildInzoneH5Request(0x1234, 64);
            Check("Sony H5 request checksum", h5Req[13] == 229);
            byte[] h5Resp = { 2, 14, 4, 255, 11, 0, 150, 195, 20, 4, 16, 52, 18, 0, 70, 13 };
            Check("Sony H5 70%", SonyProtocol.ParseInzoneH5Response(h5Resp, h5Resp.Length, 0x1234) == 70);
            byte[] h9Stream = { 0, 4, 255, 11, 0, 150, 195, 20, 4, 0, 0, 0, 1, 64, 0 };
            Check("Sony H9 serial 64% charging", SonyProtocol.ParseInzoneH9Stream(h9Stream, out bool h9Chg) == 64 && h9Chg);

            byte[] dsUsb = new byte[64];
            dsUsb[0] = 0x01;
            dsUsb[53] = 0x17; // charging (1) + step 7 => 75%
            Check("Sony DualSense USB 75% charging", SonyProtocol.ParseDualSenseReport(dsUsb, 64, out bool dsChg, out bool dsFull) == 75 && dsChg && !dsFull);
            byte[] dsBt = new byte[78];
            dsBt[0] = 0x31;
            dsBt[54] = 0x2A; // full (2) => 100%
            Check("Sony DualSense BT full 100%", SonyProtocol.ParseDualSenseReport(dsBt, 78, out _, out dsFull) == 100 && dsFull);

            byte[] ds4Usb = new byte[64];
            ds4Usb[0] = 0x01;
            ds4Usb[30] = 0x18; // cable + 8 => 80% charging
            Check("Sony DualShock 4 USB 80% charging", SonyProtocol.ParseDualShock4Report(ds4Usb, 64, out bool ds4Chg, out _) == 80 && ds4Chg);

            // 13. CHERRY
            byte[] cherryReq = CherryProtocol.BuildRequest(64);
            Check("CHERRY request", cherryReq[0] == 4 && cherryReq[1] == 114 && cherryReq[3] == 26 && cherryReq[7] == 85);
            byte[] cherryResp = { 4, 89, 0, 26, 0, 0, 0, 0, 62, 1 };
            Check("CHERRY 62%", CherryProtocol.ParseResponse(cherryResp, 10) == 62);

            // 13b. CompX 20-byte Wireless Keyboard (3554:FA09, AULA F75/F87/F99)
            byte[] cxKbdReq = CompXKeyboardProtocol.BuildBatteryQuery();
            Check("CompX 20B keyboard query checksum", cxKbdReq.Length == 20 && cxKbdReq[0] == 0x13 && cxKbdReq[1] == 0x4A && cxKbdReq[19] == 0x5D);
            byte[] cxKbdResp97 = { 0x13, 0x4A, 0x01, 0x00, 0x02, 0x61, 0x01, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xC2 };
            Check("CompX 20B keyboard 97% discharging", CompXKeyboardProtocol.ParseBatteryReply(cxKbdResp97, 20) == 97);
            byte[] cxKbdRespChg = { 0x13, 0x4A, 0x01, 0x00, 0x02, 0x64, 0x10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xD4 };
            Check("CompX 20B keyboard 100% charging", CompXKeyboardProtocol.ParseBatteryReply(cxKbdRespChg, 20) == 100);
            cxKbdResp97[19] ^= 1;
            Check("CompX 20B bad checksum reject", !CompXKeyboardProtocol.ParseBatteryReply(cxKbdResp97, 20).HasValue);

            // 14. Xbox XInput & Bluetooth inference
            Check("Xbox level mapping", XboxControllerProtocol.MapBatteryLevel(XInputNative.BatteryLevelMedium) == 65 && XboxControllerProtocol.MapBatteryLevel(XInputNative.BatteryLevelFull) == 100);
            Check("Bluetooth kind inference",
                BluetoothPnpProtocol.InferDeviceKind("Keychron Q1 Pro") == DeviceKind.Keyboard
                && BluetoothPnpProtocol.InferDeviceKind("AirPods Pro") == DeviceKind.Headset
                && BluetoothPnpProtocol.InferDeviceKind("MX Master 3S") == DeviceKind.Mouse
                && BluetoothPnpProtocol.InferDeviceKind("8BitDo Ultimate Controller") == DeviceKind.Gamepad);

            // 15. Taskbar docking & summary pinning
            var band = new Rectangle(0, 1040, 1920, 40);
            var tray = new Rectangle(1712, 1040, 208, 40);
            var occupied = new[] { new Rectangle(880, 1040, 440, 40), tray };
            Check("TaskbarDock gap calculation", TaskbarDockLocator.ComputeDockPosition(band, tray, occupied, new Size(146, 30), 7) == new Point(1559, 1045));
            Check("TaskbarDock tight reject", !TaskbarDockLocator.ComputeDockPosition(band, tray, new[] { new Rectangle(880, 1040, 700, 40), tray }, new Size(146, 30), 7).HasValue);

            // Windows 10 right-side widget / DeskBand expansion tests
            var win10Band = new Rectangle(0, 860, 1600, 40);
            var win10Tray = new Rectangle(1410, 860, 190, 40);
            var win10Weather = new Rectangle(1280, 860, 126, 40); // DynamicContent2 News & Interests
            var win10DeskBand = new Rectangle(1170, 860, 104, 40); // ReBar toolbar / TrafficMonitor
            var win10CenterApp = new Rectangle(820, 860, 180, 40); // Unrelated far-away app
            Rectangle expandedTray = TaskbarDockLocator.ExpandTrayWithRightWidgets(win10Band, win10Tray, new[] { win10Weather, win10DeskBand, win10CenterApp }, snapGapPx: 36);
            Check("Win10 tray absorbs weather + DeskBand only", expandedTray.Left == 1170 && expandedTray.Right == 1600);
            Point? win10Pos = TaskbarDockLocator.ComputeDockPosition(win10Band, expandedTray, new[] { new Rectangle(0, 860, 720, 40), win10Weather, win10DeskBand, win10Tray }, new Size(90, 30), 7);
            Check("Win10 dock sits cleanly left of DeskBand", win10Pos == new Point(1073, 865));

            // In-flight optimistic inline docking prevents transient floating bounce during settings/offset/width rescans
            var prevSnap = new TaskbarBandSnapshot(new IntPtr(0x1001), band, tray, new Point(1559, 1045), isSecondaryTaskbar: false, appliedOffsetPx: 0);
            var curBand = new TaskbarBandSnapshot(new IntPtr(0x1001), band, tray, null, isSecondaryTaskbar: false, appliedOffsetPx: 0);
            Point? optCompact = TaskbarDockLocator.ComputeOptimisticInlinePosition(curBand, prevSnap, new Size(146, 30), new Size(106, 30), 7, 0);
            Check("Optimistic inline keeps right edge glued when strip shrinks", optCompact == new Point(1599, 1045));
            Point? optOffset = TaskbarDockLocator.ComputeOptimisticInlinePosition(curBand, prevSnap, new Size(146, 30), new Size(146, 30), 7, -20);
            Check("Optimistic inline shifts smoothly on negative offset", optOffset == new Point(1539, 1045));
            var otherBand = new TaskbarBandSnapshot(new IntPtr(0x2002), band, tray, null, isSecondaryTaskbar: true, appliedOffsetPx: 0);
            Check("Optimistic inline rejects mismatched taskbar handle", !TaskbarDockLocator.ComputeOptimisticInlinePosition(otherBand, prevSnap, new Size(146, 30), new Size(146, 30), 7, 0).HasValue);

            var r1 = new BatteryReading("a", "A", "B", "P", DeviceKind.Mouse, 10, false, false, "", "");
            var r2 = new BatteryReading("b", "B", "B", "P", DeviceKind.Mouse, 20, false, false, "", "");
            var r3 = new BatteryReading("c", "C", "B", "P", DeviceKind.Mouse, null, false, false, "", "");
            var r4 = new BatteryReading("d", "D", "B", "P", DeviceKind.Mouse, 40, false, false, "", "");
            BatteryReading[] summary = ProtocolRegistry.SelectSummary(new[] { r1, r2, r3, r4 }, new[] { "D", "c" }, 3);
            Check("Summary pinned ordering", summary.Length == 3 && summary[0] == r4 && summary[1] == r1 && summary[2] == r2);

            Check("Strip logical width math",
                DockStripWindow.ComputeLogicalWidth(0, UiTheme.Obsidian, false) == 0
                && DockStripWindow.ComputeLogicalWidth(3, UiTheme.Obsidian, false) > 200
                && DockStripWindow.ComputeLogicalWidth(3, UiTheme.Telemetry, false) > 200
                && DockStripWindow.ComputeLogicalWidth(3, UiTheme.Studio, false) > 200
                && DockStripWindow.ComputeLogicalWidth(2, UiTheme.Obsidian, true) > DockStripWindow.ComputeLogicalWidth(2, UiTheme.Obsidian, false));

            // 16. 3-Theme palette integrity & programmatic tray icon generation
            ThemePalette palObs = ThemePalette.Get(UiTheme.Obsidian);
            ThemePalette palTel = ThemePalette.Get(UiTheme.Telemetry);
            ThemePalette palStu = ThemePalette.Get(UiTheme.Studio);
            Check("3-Theme distinct palettes",
                palObs.IsDark && palTel.IsDark && !palStu.IsDark
                && palObs.DisplayName != palTel.DisplayName
                && palTel.DisplayName != palStu.DisplayName);

            if (ThemePalette.HasEmbeddedMiSans)
            {
                var tfRegular = new System.Windows.Media.Typeface(palObs.UiFont, System.Windows.FontStyles.Normal, System.Windows.FontWeights.Normal, System.Windows.FontStretches.Normal);
                var tfSemi = new System.Windows.Media.Typeface(palObs.UiFont, System.Windows.FontStyles.Normal, System.Windows.FontWeights.SemiBold, System.Windows.FontStretches.Normal);
                bool okReg = tfRegular.TryGetGlyphTypeface(out var gReg) && gReg != null && gReg.FamilyNames.Values.Any(v => v.Contains("MiSans", StringComparison.OrdinalIgnoreCase));
                bool okSemi = tfSemi.TryGetGlyphTypeface(out var gSemi) && gSemi != null && gSemi.FamilyNames.Values.Any(v => v.Contains("MiSans", StringComparison.OrdinalIgnoreCase)) && gSemi.Weight.ToOpenTypeWeight() >= 600;
                Check("Embedded MiSans Regular + SemiBold resolved by WPF", okReg && okSemi);
            }

            foreach (UiTheme theme in new[] { UiTheme.Obsidian, UiTheme.Telemetry, UiTheme.Studio })
            {
                using Icon icon = ThemePalette.CreateProgrammaticTrayIcon(theme, 82, theme == UiTheme.Telemetry);
                Check($"Tray icon generation ({theme})", icon.Width >= 16 && icon.Height >= 16);
            }

            var demoPrefs = new AppPreferences(demoMode: true);
            demoPrefs.SetTheme(UiTheme.Telemetry);
            Check("Preferences theme switching", demoPrefs.Theme == UiTheme.Telemetry);

            // 17. Protocol registry & v2.2 domestic + global protocol parser tests
            Check("31 protocols registered", ProtocolRegistry.All.Length == 31);
            Check("Bluetooth AUSDOM & MD190L kind inference",
                BluetoothPnpProtocol.InferDeviceKind("AUSDOM 98Pro") == DeviceKind.Keyboard
                && BluetoothPnpProtocol.InferDeviceKind("B.O.W MD190L") == DeviceKind.Mouse);

            // RongYuan / AUSDOM / Akko / MonsGeek (VID 3151)
            byte[] ryF7Req = RongYuanProtocol.BuildFeatureRequest(0xF7);
            Check("RongYuan 0xF7 Bit7 checksum", ryF7Req.Length == 65 && ryF7Req[0] == 0x00 && ryF7Req[1] == 0xF7 && ryF7Req[8] == 0x08);
            byte[] ry82Req = RongYuanProtocol.BuildFeatureRequest(0x82);
            Check("RongYuan 0x82 Bit7 checksum", ry82Req.Length == 65 && ry82Req[1] == 0x82 && ry82Req[8] == 0x7D);
            byte[] ryF7Resp = new byte[65]; ryF7Resp[0] = 0x00; ryF7Resp[1] = 0x00; ryF7Resp[2] = 86;
            var ryOk = RongYuanProtocol.ParseDongleF7Reply(ryF7Resp, ryF7Resp.Length);
            Check("RongYuan 0xF7 86%", ryOk.HasValue && ryOk.Value.Percent == 86 && !ryOk.Value.IsCharging);
            ryF7Resp[1] = 0xAA;
            Check("RongYuan 0xF7 busy reject", !RongYuanProtocol.ParseDongleF7Reply(ryF7Resp, ryF7Resp.Length).HasValue);
            Check("RongYuan 0xF7 echo reject", !RongYuanProtocol.ParseDongleF7Reply(ryF7Req, ryF7Req.Length).HasValue);
            byte[] ry82Resp = new byte[65]; ry82Resp[0] = 0x00; ry82Resp[1] = 0x82; ry82Resp[2] = 74; ry82Resp[3] = 1;
            var ryW = RongYuanProtocol.ParseWired82Reply(ry82Resp, ry82Resp.Length);
            Check("RongYuan 0x82 wired 74% charging", ryW.HasValue && ryW.Value.Percent == 74 && ryW.Value.IsCharging);
            Check("RongYuan 0x82 echo reject", !RongYuanProtocol.ParseWired82Reply(ry82Req, ry82Req.Length).HasValue);

            // Flydigi (Vader 4/5 Pro & Apex 6)
            byte[] fdVader = { 0x00, 0x5A, 0xA5, 0x01, 0, 0, 0, 0, 0, 0, 0, 0, 0x14 };
            var fdV = FlydigiProtocol.ParseResponse(fdVader, fdVader.Length, isApex6: false);
            Check("Flydigi Vader 80% charging", fdV.HasValue && fdV.Value.Percent == 80 && fdV.Value.IsCharging);
            byte[] fdApex6 = { 0x5A, 0xA5, 0x01, 0, 0, 0, 0, 0, 0, 0, 0, 0x07 };
            var fdA = FlydigiProtocol.ParseResponse(fdApex6, fdApex6.Length, isApex6: true);
            Check("Flydigi Apex 6 70%", fdA.HasValue && fdA.Value.Percent == 70 && !fdA.Value.IsCharging);

            // GameSir (Nova 2 Lite & Cyclone 2)
            byte[] gsNova = new byte[20]; gsNova[0] = 0x00; gsNova[1] = 0x01; gsNova[19] = 84;
            var gsN = GameSirProtocol.ParseNova2Response(gsNova, gsNova.Length);
            Check("GameSir Nova 2 Lite 84%", gsN.HasValue && gsN.Value.Percent == 84 && !gsN.Value.IsCharging);
            gsNova[19] = 0xFF;
            var gsNC = GameSirProtocol.ParseNova2Response(gsNova, gsNova.Length);
            Check("GameSir Nova 2 Lite charging", gsNC.HasValue && !gsNC.Value.Percent.HasValue && gsNC.Value.IsCharging);
            byte[] gsCyc = new byte[37]; gsCyc[0] = 0x12; gsCyc[35] = 1; gsCyc[36] = 63;
            var gsC = GameSirProtocol.ParseCyclone2StateReport(gsCyc, gsCyc.Length);
            Check("GameSir Cyclone 2 63% charging", gsC.HasValue && gsC.Value.Percent == 63 && gsC.Value.IsCharging);

            // Betop KP20
            byte[] betopChg = { 0x02, 0x15, 0x64, 0x00, 0x51 };
            var bt1 = BetopProtocol.ParseStatusReport(betopChg, betopChg.Length);
            Check("Betop KP20 100% charging", bt1.HasValue && bt1.Value.Percent == 100 && bt1.Value.IsCharging);
            byte[] betopDis = { 0x02, 0x15, 0x4E, 0x00, 0x50 };
            var bt2 = BetopProtocol.ParseStatusReport(betopDis, betopDis.Length);
            Check("Betop KP20 78% discharging", bt2.HasValue && bt2.Value.Percent == 78 && !bt2.Value.IsCharging);

            // 8BitDo (D-Input & Ultimate 2 2.4G dongle)
            byte[] ebdD = new byte[15]; ebdD[0] = 0x01; ebdD[14] = 0xC8; // 0x80 | 72
            var ebd1 = EightBitDoProtocol.ParseDInputReport(ebdD, ebdD.Length);
            Check("8BitDo D-Input 72% charging", ebd1.HasValue && ebd1.Value.Percent == 72 && ebd1.Value.IsCharging);
            byte[] ebdId = new byte[24]; ebdId[0] = 0x02; ebdId[1] = 0x04; ebdId[5] = 0x01; ebdId[22] = 0x13; ebdId[23] = 0x60;
            Check("8BitDo 310B Ultimate 2 detect", EightBitDoProtocol.ParseDongleDeviceType(ebdId, ebdId.Length) == 0x6013);
            byte[] ebdU2 = new byte[19]; ebdU2[0] = 0x02; ebdU2[1] = 0x04; ebdU2[4] = 0x21; ebdU2[5] = 0x01; ebdU2[18] = 88;
            var ebd2 = EightBitDoProtocol.ParseUltimate2DongleReport(ebdU2, ebdU2.Length);
            Check("8BitDo Ultimate 2 dongle 88%", ebd2.HasValue && ebd2.Value.Percent == 88 && !ebd2.Value.IsCharging);

            // Nintendo Switch / Joy-Con
            byte[] swReq = NintendoSwitchProtocol.BuildDeviceInfoRequest(5, 49);
            Check("Switch device info request", swReq.Length == 49 && swReq[0] == 0x01 && swReq[1] == 0x05 && swReq[10] == 0x02);
            var swRep = NintendoSwitchProtocol.ParseInputReport(new byte[] { 0x21, 0x00, 0x70 }, 3);
            Check("Switch Pro 75% charging", swRep.HasValue && swRep.Value.Percent == 75 && swRep.Value.IsCharging);

            // Edifier HECATE G5 Max
            var hecOk = EdifierHecateProtocol.ParseResponse(new byte[] { 0xD0, 0x35, 0xBB, 0x04, 0x00, 0x01, 88, 0x01 }, 8, 0xD0);
            Check("HECATE G5 Max 88% charging", hecOk.HasValue && hecOk.Value.Percent == 88 && hecOk.Value.IsCharging && !hecOk.Value.IsOffline);
            var hecOff = EdifierHecateProtocol.ParseResponse(new byte[] { 0xD0, 0x35, 0xBB, 0x04, 0x00, 0x00, 88, 0x00 }, 8, 0xD0);
            Check("HECATE G5 Max offline detect", hecOff.HasValue && hecOff.Value.IsOffline);

            // Audeze Maxwell / Skullcandy RACE
            byte[] raceReq = AudezeRaceProtocol.BuildBatteryRequest(62);
            Check("Audeze RACE request", raceReq.Length == 62 && raceReq[0] == 0x06 && raceReq[7] == 0xD6 && raceReq[8] == 0x0C);
            var raceRep = AudezeRaceProtocol.ParseRaceReports(new[] { new byte[] { 0x07, 9, 0x80, 0x05, 0x5D, 0x05, 0x00, 0xD6, 0x0C, 0x00, 0x00, 74 } });
            Check("Audeze RACE 74%", raceRep.HasValue && raceRep.Value.Percent == 74 && !raceRep.Value.IsOffline);

            // Sinowealth (WLmouse / LAMZU / Glorious)
            var wlRep = SinowealthMouseProtocol.ParseReply(new byte[] { 0x00, 0xA2, 0, 0x02, 0x02, 0, 0x83, 0x01, 96 }, false, "36a7");
            Check("WLmouse 96% charging", wlRep.HasValue && wlRep.Value.Percent == 96 && wlRep.Value.IsCharging);
            var lamzuOff = SinowealthMouseProtocol.ParseReply(new byte[] { 0x00, 0xA4, 0, 0x02, 0x02, 0, 0x83, 0, 0 }, false, "373e");
            Check("LAMZU sleep detect", lamzuOff.HasValue && lamzuOff.Value.IsOffline);

            // Beken passive broadcast (Attack Shark / Delux / Inphic)
            var bkR1 = BekenMouseProtocol.ParseBroadcastFrame(new byte[] { 0x03, 0x10, 0x40, 0x01, 0x09 }, 5, "fa60");
            Check("Beken R1 90%", bkR1.HasValue && bkR1.Value.Percent == 90 && !bkR1.Value.IsCharging);
            var bk8k = BekenMouseProtocol.ParseBroadcastFrame(new byte[] { 0x03, 0x4E, 0x40, 0x03, 72 }, 5, "fa65");
            Check("Beken 8K 72% charging", bk8k.HasValue && bk8k.Value.Percent == 72 && bk8k.Value.IsCharging);
            Check("Beken lone 100% filtered", !BekenMouseProtocol.PickConfirmed(new[] { new BekenMouseProtocol.BatteryInfo(100, false) }).HasValue);

            // Bloody (A4Tech)
            var blOk = BloodyMouseProtocol.ParseStatusFrame(new byte[] { 0x06, 0x56, 82, 0x01 }, 4);
            Check("Bloody 82% charging", blOk.HasValue && blOk.Value.Percent == 82 && blOk.Value.IsCharging);
            var blOff = BloodyMouseProtocol.ParseStatusFrame(new byte[] { 0x06, 0x56, 0xFF, 0x00 }, 4);
            Check("Bloody offline detect", blOff.HasValue && blOff.Value.IsOffline);

            // Darmoshark / Waizowl / Delux M800
            Check("Darmoshark Telink 77%", DarmosharkProtocol.ParseTelinkReply(new byte[] { 0x51, 0x06, 0x01, 0, 0, 0, 0, 0, 0, 0, 0, 77 }) == 77);
            byte[] nordicA1 = new byte[64]; nordicA1[0] = 0x01; nordicA1[3] = 0x01; nordicA1[6] = 63; nordicA1[63] = 0x60;
            Check("Waizowl/Darmoshark Nordic 0xA1 63%", DarmosharkProtocol.ParseNordicReply(nordicA1, 64) == 63);
            byte[] m800 = new byte[20]; m800[0] = 0x0C; m800[2] = 0x20; m800[18] = 68; m800[19] = 1;
            var dlx = DarmosharkProtocol.ParseDeluxM800Reply(m800);
            Check("Delux M800 68% charging", dlx.HasValue && dlx.Value.Percent == 68 && dlx.Value.IsCharging);

            // YJX (VGN Y2 / MCHOSE G3 A)
            var yjx = YjxMouseProtocol.ParseBatteryReply(new byte[] { 0x00, 0xAA, 0x30, 0, 0, 0, 0, 0, 0, 84, 0x01 }, 11);
            Check("YJX 84% charging", yjx.HasValue && yjx.Value.Percent == 84 && yjx.Value.IsCharging);
            Check("YJX G3A online status", YjxMouseProtocol.ParseStatusReply(new byte[] { 0x00, 0xAA, 0xED, 0, 0, 0, 0, 0, 0, 0x02 }, 10) == true);

            // Domestic keyboards (SONiX / AJAZZ / AULA / Lofree / NuPhy / VGN)
            var snx = DomesticKeyboardProtocol.ParseSonix2001Reply(new byte[] { 0x00, 0x20, 0x01, 0x00, 33 }, 5);
            Check("SONiX 20 01 33%", snx.HasValue && snx.Value.Percent == 33);
            var akBars = DomesticKeyboardProtocol.ParseAk820BarsReply(new byte[] { 0x00, 0x02, 0x00, 0x00, 0x40 }, 5);
            Check("AJAZZ AK820 Pro 4 bars = 100%", akBars.HasValue && akBars.Value.Percent == 100 && akBars.Value.IsEstimated);
            byte[] snxInfo = new byte[28]; snxInfo[0] = 0x00; snxInfo[1] = 0x55; snxInfo[2] = 0x10; snxInfo[26] = 79; snxInfo[27] = 1;
            var snxI = DomesticKeyboardProtocol.ParseSonixDeviceInfoReply(snxInfo, 28);
            Check("SONiX Info 79% charging", snxI.HasValue && snxI.Value.Percent == 79 && snxI.Value.IsCharging);
            byte[] lofReq = DomesticKeyboardProtocol.BuildLofreeFrame(0x04);
            Check("Lofree checksum 0xC9", lofReq[16] == 0xC9);
            var lofRep = DomesticKeyboardProtocol.ParseLofreeBatteryReply(new byte[] { 0x08, 0x04, 0, 0, 0, 0x80, 91, 1 }, 8);
            Check("Lofree 91% charging", lofRep.HasValue && lofRep.Value.Percent == 91 && lofRep.Value.IsCharging);
            byte[] aj200 = new byte[21]; aj200[0] = 0x0B; aj200[1] = 0x13; aj200[2] = 18; aj200[17] = 1; aj200[18] = 66;
            var ajRep = DomesticKeyboardProtocol.ParseAjazzAj200Reply(aj200, 21);
            Check("AJAZZ AJ200 66% charging", ajRep.HasValue && ajRep.Value.Percent == 66 && ajRep.Value.IsCharging);
            var npRep = DomesticKeyboardProtocol.ParseNuphyBatteryReply(new byte[] { 0x00, 0xAA, 0x05, 0x00, 0xF9, 0x01, 0x20, 0x00, 0x00, 0xD8 }, 10, 0x20);
            Check("NuPhy IO 88% charging", npRep.HasValue && npRep.Value.Percent == 88 && npRep.Value.IsCharging);
            var v98Rep = DomesticKeyboardProtocol.ParseVgnV98Reply(new byte[] { 0x09, 0x87, 0x00, 0x00, 0x01, 0x00, 0x04, 73, 0x10 }, 9);
            Check("VGN V98Pro V4 73% charging", v98Rep.HasValue && v98Rep.Value.Percent == 73 && v98Rep.Value.IsCharging);

            // Keychron / SKN / Akko / Wobkey
            byte[] kcRep = new byte[21]; kcRep[0] = 0xB4; kcRep[1] = 0x06; kcRep[20] = 0x80 | 85;
            var kc1 = KeychronAkkoProtocol.ParseUltraLinkReply(kcRep, 21);
            Check("Keychron Ultra-Link 85% charging", kc1.HasValue && kc1.Value.Percent == 85 && kc1.Value.IsCharging);
            var kcPush = KeychronAkkoProtocol.ParseUltraLinkReply(new byte[] { 0xB6, 0xE2, 0x01, 0x01, 0x00, 0x55 }, 6);
            Check("Keychron monitor push 85%", kcPush.HasValue && kcPush.Value.Percent == 85 && !kcPush.Value.IsCharging);
            var akkoRep = KeychronAkkoProtocol.ParseAkkoReply(new byte[] { 0x04, 0, 0, 0x1A, 0, 0, 0, 0, 92, 1 }, 10);
            Check("Akko/Wobkey 92% charging", akkoRep.HasValue && akkoRep.Value.Percent == 92 && akkoRep.Value.IsCharging);

            // Expanded MCHOSE / ATK / Corsair / HyperX / Sony checks
            var mcV9 = MchoseProtocol.ParseV9Pro2(new byte[] { 0x55, 0xAA, 0x01, 0, 0, 0x00, 0x01, 0x0B, 0x01, 0xC6 }, 10);
            Check("MCHOSE V9 Pro 2 70% charging", mcV9.HasValue && mcV9.Value.Percent == 70 && mcV9.Value.IsCharging);
            var mcQhw = MchoseProtocol.ParseKeyboardQhw(new byte[] { 0x4D, 1, 3, 2, 4, 9, 0, 3, 1, 84 }, 10);
            Check("MCHOSE K87 V3 QHW 84% charging", mcQhw.HasValue && mcQhw.Value.Percent == 84 && mcQhw.Value.IsCharging);
            var atkHol = AtkCompxProtocol.ParseHoltekReply(new byte[] { 0x00, 0x82, 0, 0, 0, 0, 0, 0, 0, 0xC8, 1 }, 11);
            Check("ATK Holtek 72% charging", atkHol.HasValue && atkHol.Value.Level == 72 && atkHol.Value.Charging);
            var atkNl = AtkCompxProtocol.ParseNearLinkReply(new byte[] { 0x05, 0x01, 0x00, 0, 0, 0, 0, 0, 91, 1 }, 10);
            Check("ATK NearLink 91% charging", atkNl.HasValue && atkNl.Value.Level == 91 && atkNl.Value.Charging);
            Check("Corsair Bragi 100%", CorsairProtocol.ParseBragiReply(new byte[] { 0x01, 0x01, 0x02, 0x00, 0xE8, 0x03 }, 6, 0x01, true) == 100);
            Check("Corsair Slipstream 55%", CorsairProtocol.ParseSlipstreamOlhReply(new byte[] { 0x01, 0x02, 0x00, 0x26, 0x02 }, 5, 0x01) == 55);
            Check("HyperX Alpha 93%", HyperXProtocol.ParseCloudAlphaReply(new byte[] { 0x21, 0xBB, 0x0B, 93 }, 4, 0x0B) == 93);
            byte[] hxFlt = new byte[20]; hxFlt[3] = 0x0E; hxFlt[4] = 0xD8; // 3800 mV => 50%
            Check("HyperX Flight 3800mV = 50%", HyperXProtocol.ParseCloudFlightReply(hxFlt, 20, out bool fltChg) == 50 && !fltChg);

            byte[] budsFrame = { 0x02, 0x12, 0x04, 0xFF, 0x0F, 0x00, 0x96, 0xC3, 0x14, 0x04, 0x10, 0x01, 0x40, 0x01, 85, 0x01, 90, 0x01, 100, 0 };
            int budsSum = 0; for (int i = 5; i < 19; i++) budsSum += budsFrame[i]; budsFrame[19] = (byte)budsSum;
            var buds = SonyProtocol.ParseInzoneBudsResponse(budsFrame, 20, 0x4001);
            Check("Sony INZONE Buds L85/R90/C100", buds.HasValue && buds.Value.Left == 85 && buds.Value.Right == 90 && buds.Value.Case == 100);
            var p3d1 = SonyProtocol.MergePulse3DReport(default, new byte[] { 0xB0, 0, 0, 76, 0x08, 0, 0x11, 0 }, 8);
            var p3d2 = SonyProtocol.MergePulse3DReport(p3d1, new byte[] { 0xB0, 0, 0, 0x80, 0x08, 0, 0x11, 0 }, 8);
            Check("Sony PULSE 3D 76% -> charging keeps 76%", p3d2.Capacity == 76 && p3d2.Charging && p3d2.Connected);

            // 15. v2.3.0 Localizer (4 languages completeness & culture resolution)
            Check("Localizer all 4 languages complete", Localizer.VerifyAllKeysComplete(out _));
            Check("Localizer culture resolution",
                Localizer.Resolve(AppLanguage.Auto, new CultureInfo("zh-CN")) == AppLanguage.ZhCn
                && Localizer.Resolve(AppLanguage.Auto, new CultureInfo("zh-TW")) == AppLanguage.ZhTw
                && Localizer.Resolve(AppLanguage.Auto, new CultureInfo("ja-JP")) == AppLanguage.Ja
                && Localizer.Resolve(AppLanguage.Auto, new CultureInfo("en-US")) == AppLanguage.En
                && Localizer.Resolve(AppLanguage.Auto, new CultureInfo("fr-FR")) == AppLanguage.En);

            // 16. v2.3.0 UpdateChecker version parsing & comparison
            Check("UpdateChecker semver compare",
                UpdateChecker.IsNewerVersion("2.3.0", "v2.3.1")
                && UpdateChecker.IsNewerVersion("2.3.0", "v2.10.0")
                && UpdateChecker.IsNewerVersion("2.3.0-rc1", "v2.3.0")
                && !UpdateChecker.IsNewerVersion("2.3.0", "v2.3.0")
                && !UpdateChecker.IsNewerVersion("2.3.0", "v2.2.1"));
            string highlights = UpdateChecker.ExtractReleaseHighlights("## Changes\n- **Feature A**: added\n- Feature B\n");
            Check("UpdateChecker release highlights", highlights.Contains("Feature A") && highlights.Contains("Feature B"));

            // 17. v2.3.0 Xbox Bluetooth / XInput deduplication
            var btXbox = new BatteryReading("bluetooth:xbox-1", "Xbox Wireless Controller", "Windows 蓝牙", "Bluetooth PnP", DeviceKind.Gamepad, 78, false, false, "已连接", "Bluetooth");
            var xiXbox1 = new BatteryReading("xbox:xinput:slot1", "Xbox 无线手柄", "Xbox", "XInput", DeviceKind.Gamepad, 65, false, true, "可充电电池 · 估算", "无线 / 蓝牙");
            var xiXbox2 = new BatteryReading("xbox:xinput:slot2", "Xbox 无线手柄 #2", "Xbox", "XInput", DeviceKind.Gamepad, 100, false, true, "可充电电池 · 估算", "无线 / 蓝牙");
            var dedup1 = ProtocolRegistry.DeduplicateReadings(new[] { xiXbox1, btXbox });
            Check("Xbox BT+XInput dedup (1 pad)", dedup1.Count == 1 && dedup1[0].Id == btXbox.Id && dedup1[0].Percent == 78);
            var dedup2 = ProtocolRegistry.DeduplicateReadings(new[] { xiXbox1, xiXbox2, btXbox });
            Check("Xbox BT+2xXInput keeps 2nd dongle pad", dedup2.Count == 2 && dedup2.Any(x => x.Id == btXbox.Id) && dedup2.Any(x => x.Id == xiXbox2.Id));

            // 18. v2.3.0 Compact strip width & taskbar horizontal offset + secondary empty slot
            double normalW = DockStripWindow.ComputeLogicalWidth(3, UiTheme.Obsidian, false, compact: false);
            double compactW = DockStripWindow.ComputeLogicalWidth(3, UiTheme.Obsidian, false, compact: true);
            Check("Compact strip narrows width >=25%", compactW > 0 && compactW <= normalW * 0.75);

            var bandRect = new Rectangle(0, 1040, 1920, 40);
            var trayRect = new Rectangle(1680, 1040, 240, 40);
            var occList = new List<Rectangle> { new Rectangle(0, 1040, 620, 40) };
            var baseDock = TaskbarDockLocator.ComputeDockPosition(bandRect, trayRect, occList, new Size(200, 30), 8, horizontalOffsetPx: 0);
            var shiftedDock = TaskbarDockLocator.ComputeDockPosition(bandRect, trayRect, occList, new Size(200, 30), 8, horizontalOffsetPx: -40);
            Check("Taskbar horizontal offset shifts left", baseDock.HasValue && shiftedDock.HasValue && shiftedDock.Value.X == baseDock.Value.X - 40);

            var secTray = new Rectangle(1918, 1040, 2, 40);
            var secDock = TaskbarDockLocator.ComputeDockPosition(bandRect, secTray, new List<Rectangle>(), new Size(200, 30), 8, allowEmptyOccupied: true);
            Check("Secondary empty taskbar dock slot", secDock.HasValue && secDock.Value.X == 1918 - 8 - 200);

            // 19. v2.3.0 JSON preferences, device overrides, offline cache & 14-day history / runtime estimate
            string tempDir = Path.Combine(Path.GetTempPath(), "VoltDock_SelfTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                DateTime t0 = new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc);
                var prefs = new AppPreferences(demoMode: false, dataDirectory: tempDir, allowRegistryMigration: false);
                prefs.SetLanguage(AppLanguage.En);
                prefs.SetRefreshIntervalSeconds(45);
                prefs.SetStripPreferences(compactStrip: true, hoverToOpenFlyout: true, preferredMonitorDevice: "DISPLAY2", horizontalOffsetPx: -24);
                prefs.SetAlertPreferences(lowBattery: true, fullBattery: true, fullscreenDnd: true, soundEnabled: false);
                prefs.SetAlertMode(AlertDeliveryMode.Both);
                prefs.SetOfflineCacheHours(24);
                prefs.SetDeviceAlias("dev:kb", "Work 98Pro");
                prefs.SetDeviceKindOverride("dev:kb", DeviceKind.Keyboard);
                prefs.SetDeviceHidden("dev:hid", true);

                var liveKb = new BatteryReading("dev:kb", "2.4G Keyboard", "AUSDOM", "RongYuan", DeviceKind.Generic, 80, false, false, "OK", "2.4G");
                var liveMs = new BatteryReading("dev:ms", "Mouse A", "ATK", "CompX", DeviceKind.Mouse, 50, false, false, "OK", "2.4G");
                var liveHid = new BatteryReading("dev:hid", "Hidden Pad", "Xbox", "XInput", DeviceKind.Gamepad, 65, false, true, "OK", "BT");
                prefs.UpdateOfflineCache(new[] { liveKb, liveMs, liveHid }, nowUtc: t0);
                prefs.MoveDeviceOrder("dev:ms", -1, new[] { "dev:kb", "dev:ms" });

                // Reload from JSON to verify persistence
                var reloaded = new AppPreferences(demoMode: false, dataDirectory: tempDir, allowRegistryMigration: false);
                Check("JSON prefs reload",
                    reloaded.Language == AppLanguage.En
                    && reloaded.RefreshIntervalSeconds == 45
                    && !reloaded.IsPresetInterval
                    && reloaded.CompactStrip
                    && reloaded.HoverToOpenFlyout
                    && reloaded.HorizontalOffsetPx == -24
                    && !reloaded.AlertSoundEnabled
                    && reloaded.AlertMode == AlertDeliveryMode.Both
                    && reloaded.PreferredMonitorDevice == "DISPLAY2");

                // Verify new preset interval options (10s, 30s, 1m, 3m, 5m; 10m/15m removed) & clamping & legacy migration
                Check("Polling presets include 10s/30s and exclude 10m/15m",
                    AppPreferences.PresetIntervalSeconds.SequenceEqual(new[] { 10, 30, 60, 180, 300 })
                    && AppPreferences.ClampRefreshIntervalSeconds(1) == AppPreferences.MinRefreshIntervalSeconds
                    && AppPreferences.ClampRefreshIntervalSeconds(99999) == AppPreferences.MaxRefreshIntervalSeconds);

                Check("Interval formatting in English",
                    Localizer.FormatIntervalSeconds(10) == "10s"
                    && Localizer.FormatIntervalSeconds(30) == "30s"
                    && Localizer.FormatIntervalSeconds(60) == "1 min"
                    && Localizer.FormatIntervalSeconds(90) == "1m 30s");

                string legacyDir = Path.Combine(tempDir, "legacy_interval");
                Directory.CreateDirectory(legacyDir);
                File.WriteAllText(Path.Combine(legacyDir, "settings.json"), "{ \"SchemaVersion\": 2, \"RefreshIntervalMinutes\": 10 }");
                var migratedLegacy = new AppPreferences(demoMode: false, dataDirectory: legacyDir, allowRegistryMigration: false);
                Check("Legacy RefreshIntervalMinutes migrates cleanly to seconds",
                    migratedLegacy.RefreshIntervalSeconds == 600 && !migratedLegacy.IsPresetInterval);

                // Merge with only mouse online 3h later: keyboard appears as offline cached with alias + icon, hidden pad stays hidden
                BatteryReading[] merged3h = ProtocolRegistry.MergeWithPreferences(new[] { liveMs }, reloaded, out BatteryReading[] hiddenOut, nowUtc: t0.AddHours(3));
                Check("Offline cache & overrides merge",
                    merged3h.Length == 2
                    && merged3h[0].Id == "dev:ms"
                    && merged3h[1].Id == "dev:kb"
                    && merged3h[1].IsOfflineCached
                    && merged3h[1].Name == "Work 98Pro"
                    && merged3h[1].Kind == DeviceKind.Keyboard
                    && hiddenOut.Length == 1 && hiddenOut[0].Id == "dev:hid");

                // Expired after 25h
                BatteryReading[] merged25h = ProtocolRegistry.MergeWithPreferences(new[] { liveMs }, reloaded, out _, nowUtc: t0.AddHours(25));
                Check("Offline cache expires after 24h", merged25h.Length == 1 && merged25h[0].Id == "dev:ms");

                // Forget offline cache
                reloaded.ForgetOfflineDevice("dev:kb");
                Check("Forget offline device removes snapshot", !reloaded.OfflineCache.ContainsKey("dev:kb"));

                // History store: 14-day retention & conservative runtime estimate
                var hist = new BatteryHistoryStore(tempDir, demoMode: false);
                hist.RecordLiveReadings(new[] { new BatteryReading("dev:ms", "Mouse A", "ATK", "CompX", DeviceKind.Mouse, 95, false, false, "OK", "2.4G") }, t0.AddDays(-16));
                hist.RecordLiveReadings(new[] { new BatteryReading("dev:ms", "Mouse A", "ATK", "CompX", DeviceKind.Mouse, 60, false, false, "OK", "2.4G") }, t0.AddHours(-2));
                hist.RecordLiveReadings(new[] { new BatteryReading("dev:ms", "Mouse A", "ATK", "CompX", DeviceKind.Mouse, 54, false, false, "OK", "2.4G") }, t0);
                var reloadedHist = new BatteryHistoryStore(tempDir, demoMode: false);
                var samples7d = reloadedHist.GetSamples("dev:ms", TimeSpan.FromDays(7), t0);
                var curMs54 = new BatteryReading("dev:ms", "Mouse A", "ATK", "CompX", DeviceKind.Mouse, 54, false, false, "OK", "2.4G");
                (double? rate, double? remHours) = reloadedHist.EstimateDischarge("dev:ms", curMs54, t0);
                Check("History 14d prune & 3%/h => 18h estimate",
                    samples7d.Count == 2
                    && rate.HasValue && Math.Abs(rate.Value - 3.0) < 0.05
                    && remHours.HasValue && Math.Abs(remHours.Value - 18.0) < 0.2);

                var chgMs54 = new BatteryReading("dev:ms", "Mouse A", "ATK", "CompX", DeviceKind.Mouse, 54, true, false, "OK", "2.4G");
                Check("Charging device returns null estimate", !reloadedHist.EstimateDischarge("dev:ms", chgMs54, t0).RemainingHours.HasValue);

                // 20. ControlCenterWindow scroll preservation across settings clicks, double rebuilds, theme/lang switches, and reset on tab switch
                RunControlCenterScrollChecks(tempDir, Check);

                // 21. Modern WPF InstallerEngine launch-mode detection & sandboxed install/shortcut/uninstall cycle
                RunInstallerEngineChecks(tempDir, Check);

                // Restore Localizer to Auto after tests
                Localizer.SetLanguage(AppLanguage.Auto);
            }
            finally
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
            }

            failures = results;
            return results.Count == 0 ? 0 : results.Count;
        }

        private static void RunControlCenterScrollChecks(string tempDir, Action<string, bool> check)
        {
            static void PumpDispatcher(System.Windows.Threading.Dispatcher dispatcher)
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.ContextIdle,
                    new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
            }

            var uiPrefs = new AppPreferences(demoMode: true, dataDirectory: tempDir, allowRegistryMigration: false);
            var uiHist = new BatteryHistoryStore(tempDir, demoMode: true);
            ControlCenterWindow? win = null;
            var callbacks = new ControlCenterCallbacks
            {
                VisibleReadingsProvider = () => Array.Empty<BatteryReading>(),
                HiddenReadingsProvider = () => Array.Empty<BatteryReading>(),
                HistoryStore = uiHist,
                OnRefresh = () => { },
                OnExportDiagnostics = () => { },
                OnSwitchToFlyout = () => { },
                OnSelectTheme = t => { uiPrefs.SetTheme(t); win!.ApplyTheme(t); },
                OnSelectLanguage = l => { uiPrefs.SetLanguage(l); win!.SyncUiState(); },
                OnPreferencesChanged = _ => win!.SyncUiState(),
                OnResetFloatingPosition = () => { },
                OnTogglePin = _ => { },
                OnRenameDevice = (_, _) => { },
                OnSetDeviceKind = (_, _) => { },
                OnSetDeviceHidden = (_, _) => { },
                OnMoveDeviceOrder = (_, _) => { },
                OnForgetOfflineDevice = _ => { },
                OnClearDeviceHistory = _ => { },
                OnCheckUpdates = () => { },
                OnOpenUrl = _ => { },
                OnTestAlert = () => { }
            };

            win = new ControlCenterWindow(demoMode: true, uiPrefs, callbacks)
            {
                ShowActivated = false,
                Opacity = 0.0,
                Left = -20000,
                Top = -20000
            };

            try
            {
                win.OpenSettingsTab();
                win.Show();
                PumpDispatcher(win.Dispatcher);

                System.Windows.Controls.ScrollViewer scroller = win.BodyScrollerForTest;
                double maxScroll = scroller.ScrollableHeight;
                double target = Math.Min(360.0, maxScroll);
                scroller.ScrollToVerticalOffset(target);
                PumpDispatcher(win.Dispatcher);
                check("ControlCenter Settings scrollable", maxScroll > 200.0 && Math.Abs(scroller.VerticalOffset - target) < 1.0);

                // Single settings click rebuild
                uiPrefs.SetAlertMode(AlertDeliveryMode.Both);
                win.SyncUiState();
                PumpDispatcher(win.Dispatcher);
                check("ControlCenter preserves scroll on settings click", Math.Abs(scroller.VerticalOffset - target) < 1.0);

                // Double rebuild in the same UI tick (e.g. showSystemBattery toggle -> SyncUiState + SetRefreshState)
                win.SyncUiState();
                win.SetRefreshState(true, DateTime.Now);
                PumpDispatcher(win.Dispatcher);
                check("ControlCenter preserves scroll on same-tick double rebuild", Math.Abs(scroller.VerticalOffset - target) < 1.0);

                // Theme switch updates thumb brush while preserving scroll position
                uiPrefs.SetTheme(UiTheme.Studio);
                win.ApplyTheme(UiTheme.Studio);
                PumpDispatcher(win.Dispatcher);
                bool thumbUpdated = ReferenceEquals(scroller.Resources["VoltDockScrollThumbBrush"], ThemePalette.Get(UiTheme.Studio).ScrollThumbBrush);
                check("ControlCenter preserves scroll & updates scrollbar on theme switch",
                    Math.Abs(scroller.VerticalOffset - target) < 1.0 && thumbUpdated);

                // Language switch keeps clamped scroll offset
                uiPrefs.SetLanguage(AppLanguage.En);
                win.SyncUiState();
                PumpDispatcher(win.Dispatcher);
                double expectedLangOffset = Math.Clamp(target, 0.0, scroller.ScrollableHeight);
                check("ControlCenter preserves scroll on language switch", Math.Abs(scroller.VerticalOffset - expectedLangOffset) < 1.0);

                // Switching to another tab resets scroll back to top
                win.OpenTrendsTab();
                PumpDispatcher(win.Dispatcher);
                check("ControlCenter resets scroll to top on tab switch", scroller.VerticalOffset < 0.5);
            }
            finally
            {
                win.Close();
            }
        }

        private static void RunInstallerEngineChecks(string tempDir, Action<string, bool> check)
        {
            check("Installer mode detection (setup/uninstall/normal/renamed/portable)",
                InstallerEngine.DetectLaunchMode(Array.Empty<string>(), @"C:\Downloads\VoltDock-v2.3.2-win-x64-setup.exe") == SetupLaunchMode.Install
                && InstallerEngine.DetectLaunchMode(Array.Empty<string>(), @"C:\Users\me\AppData\Local\Programs\VoltDock\VoltDock.exe", _ => true) == SetupLaunchMode.NormalApp
                && InstallerEngine.DetectLaunchMode(Array.Empty<string>(), @"C:\Downloads\VoltDock (1).exe", _ => true) == SetupLaunchMode.Install
                && InstallerEngine.DetectLaunchMode(Array.Empty<string>(), @"C:\Downloads\VoltDock (1).exe", _ => false) == SetupLaunchMode.NormalApp
                && InstallerEngine.DetectLaunchMode(new[] { "--portable" }, @"C:\Downloads\VoltDock-v2.3.2-win-x64-setup.exe", _ => true) == SetupLaunchMode.NormalApp
                && InstallerEngine.DetectLaunchMode(Array.Empty<string>(), @"C:\Downloads\VoltDock-v2.3.2-win-x64-portable.exe") == SetupLaunchMode.NormalApp
                && InstallerEngine.DetectLaunchMode(Array.Empty<string>(), @"C:\Downloads\VoltDock-v2.3.2-win-x64-standalone.exe") == SetupLaunchMode.NormalApp
                && InstallerEngine.DetectLaunchMode(new[] { "--setup" }, @"C:\Tools\VoltDock.exe") == SetupLaunchMode.Install
                && InstallerEngine.DetectLaunchMode(new[] { "--uninstall" }, @"C:\Tools\VoltDock.exe") == SetupLaunchMode.Uninstall);

            // P2-10: Install directory validation & P2-14 batch path escaping & P2-1 HidpValueCaps ABI check
            string tempExistingFile = Path.Combine(tempDir, "not_a_dir.txt");
            File.WriteAllText(tempExistingFile, "x");
            check("Install directory validation, batch path escaping & HidpValueCaps ABI",
                InstallerEngine.ValidateInstallDir(@"D:\VoltDock", out _)
                && !InstallerEngine.ValidateInstallDir("", out _)
                && !InstallerEngine.ValidateInstallDir(@"relative\VoltDock", out _)
                && !InstallerEngine.ValidateInstallDir(@"C:\", out _)
                && !InstallerEngine.ValidateInstallDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "VoltDock"), out _)
                && !InstallerEngine.ValidateInstallDir(@"D:\Bad*Name", out _)
                && !InstallerEngine.ValidateInstallDir(tempExistingFile, out _)
                && InstallerEngine.EscapeBatchQuotedPath(@"D:\A&B\%TEMP%\""VoltDock""") == @"D:\A&B\%%TEMP%%\VoltDock"
                && HidNative.HidpValueCapsSize == 72);

            // P1-8: CLI string & boolean argument parsing
            bool parsedSpaceFalse = Program.TryParseBoolArg(new[] { "--desktop", "false" }, "--desktop", true, out bool v1, out _) && !v1;
            bool parsedEqZero = Program.TryParseBoolArg(new[] { "--desktop=0" }, "--desktop", true, out bool v2, out _) && !v2;
            bool parsedEqOn = Program.TryParseBoolArg(new[] { "--desktop=on" }, "--desktop", false, out bool v3, out _) && v3;
            bool rejectedGarbage = !Program.TryParseBoolArg(new[] { "--desktop=maybe" }, "--desktop", true, out _, out string? badVal) && badVal == "maybe";
            check("CLI argument parser supports = and space forms and rejects invalid booleans",
                Program.ParseStringArg(new[] { "--dir", @"D:\My App" }, "--dir") == @"D:\My App"
                && Program.ParseStringArg(new[] { "--dir=D:\\My App" }, "--dir") == @"D:\My App"
                && parsedSpaceFalse && parsedEqZero && parsedEqOn && rejectedGarbage);

            // P0-5: Fullscreen DND must NOT consume low-battery or full-charge alerts
            var lowDev = new BatteryReading("dev:mouse1", "Test Mouse", "Test", "Mock", DeviceKind.Mouse, 12, false, false, "12%", "2.4G");
            var recoveredDev = new BatteryReading("dev:mouse1", "Test Mouse", "Test", "Mock", DeviceKind.Mouse, 40, false, false, "40%", "2.4G");
            var chargingDev = new BatteryReading("dev:mouse1", "Test Mouse", "Test", "Mock", DeviceKind.Mouse, 85, true, false, "85%", "2.4G");
            var fullDev = new BatteryReading("dev:mouse1", "Test Mouse", "Test", "Mock", DeviceKind.Mouse, 100, true, false, "100%", "2.4G");
            var nLow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nCharging = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nFull = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var r1 = VoltDockApplication.EvaluateBatteryAlerts(new[] { lowDev }, 20, true, true, suppressed: true, nLow, nCharging, nFull);
            var r2 = VoltDockApplication.EvaluateBatteryAlerts(new[] { lowDev }, 20, true, true, suppressed: false, nLow, nCharging, nFull);
            var r3 = VoltDockApplication.EvaluateBatteryAlerts(new[] { lowDev }, 20, true, true, suppressed: false, nLow, nCharging, nFull);
            _ = VoltDockApplication.EvaluateBatteryAlerts(new[] { recoveredDev }, 20, true, true, suppressed: false, nLow, nCharging, nFull);
            var r4 = VoltDockApplication.EvaluateBatteryAlerts(new[] { lowDev }, 20, true, true, suppressed: false, nLow, nCharging, nFull);
            _ = VoltDockApplication.EvaluateBatteryAlerts(new[] { chargingDev }, 20, true, true, suppressed: true, nLow, nCharging, nFull);
            var r5 = VoltDockApplication.EvaluateBatteryAlerts(new[] { fullDev }, 20, true, true, suppressed: true, nLow, nCharging, nFull);
            var r6 = VoltDockApplication.EvaluateBatteryAlerts(new[] { fullDev }, 20, true, true, suppressed: false, nLow, nCharging, nFull);

            check("Fullscreen DND defers low-battery & full-charge alerts until exit",
                r1.LowAlerts.Count == 0
                && r2.LowAlerts.Count == 1
                && r3.LowAlerts.Count == 0
                && r4.LowAlerts.Count == 1
                && r5.FullAlerts.Count == 0
                && r6.FullAlerts.Count == 1);

            check("Legacy install path normalization (appdir & quoted exe)",
                InstallerEngine.NormalizeLegacyInstallDir(@"d:\VoltDock\") == @"d:\VoltDock"
                && InstallerEngine.NormalizeLegacyInstallDir(@"""d:\VoltDock\app\VoltDock.exe""") == @"d:\VoltDock"
                && InstallerEngine.NormalizeLegacyInstallDir(@"d:\VoltDock\VoltDock.exe,0") == @"d:\VoltDock"
                && InstallerEngine.ExtractExecutablePath(@"""d:\VoltDock\unins000.exe"" /VERYSILENT") == @"d:\VoltDock\unins000.exe");

            // Regression checks for disk-verified version resolution & stale HKCU registry shadowing
            DateTime tOld = new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);
            DateTime tNew = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
            ExistingInstallationInfo? resolvedSameDir = InstallerEngine.SelectBestExistingInstallation(
                new[]
                {
                    new ExistingInstallationInfo
                    {
                        InstallDir = @"d:\VoltDock",
                        Version = "2.3.1",
                        RegistryVersion = "2.3.1",
                        Kind = ExistingInstallKind.ModernSetup
                    },
                    new ExistingInstallationInfo
                    {
                        InstallDir = @"d:\VoltDock",
                        Version = "2.2.0",
                        RegistryVersion = "2.2.0",
                        Kind = ExistingInstallKind.InnoSetup,
                        IsPerMachine = true
                    }
                },
                activeRunExePath: @"d:\VoltDock\VoltDock.exe",
                diskProbe: dir => dir.Equals(@"d:\VoltDock", StringComparison.OrdinalIgnoreCase)
                    ? (true, "2.2.0", tNew, @"d:\VoltDock\VoltDock.exe")
                    : (false, string.Empty, DateTime.MinValue, string.Empty));

            ExistingInstallationInfo? resolvedOrphaned = InstallerEngine.SelectBestExistingInstallation(
                new[]
                {
                    new ExistingInstallationInfo
                    {
                        InstallDir = @"C:\Gone\VoltDock",
                        Version = "2.3.1",
                        RegistryVersion = "2.3.1",
                        Kind = ExistingInstallKind.ModernSetup
                    }
                },
                diskProbe: _ => (false, string.Empty, DateTime.MinValue, string.Empty));

            ExistingInstallationInfo? resolvedTwoDirs = InstallerEngine.SelectBestExistingInstallation(
                new[]
                {
                    new ExistingInstallationInfo
                    {
                        InstallDir = @"C:\Old\VoltDock",
                        Version = "2.3.1",
                        RegistryVersion = "2.3.1",
                        Kind = ExistingInstallKind.ModernSetup
                    },
                    new ExistingInstallationInfo
                    {
                        InstallDir = @"d:\VoltDock",
                        Version = "2.3.2",
                        RegistryVersion = "2.3.2",
                        Kind = ExistingInstallKind.Msi
                    }
                },
                diskProbe: dir => dir.Equals(@"d:\VoltDock", StringComparison.OrdinalIgnoreCase)
                    ? (true, "2.3.2", tNew, @"d:\VoltDock\VoltDock.exe")
                    : (true, "2.3.1", tOld, @"C:\Old\VoltDock\VoltDock.exe"));

            check("Disk-verified version detection ignores stale registry & orphaned entries",
                InstallerEngine.NormalizeVersionString("2.2.0+62e34444") == "2.2.0"
                && InstallerEngine.NormalizeVersionString("v2.3.2.0") == "2.3.2"
                && InstallerEngine.NormalizeVersionString("0.0.0.0") == string.Empty
                && resolvedSameDir != null
                && resolvedSameDir.Version == "2.2.0"
                && resolvedSameDir.Kind == ExistingInstallKind.InnoSetup
                && resolvedOrphaned == null
                && resolvedTwoDirs != null
                && resolvedTwoDirs.InstallDir == @"d:\VoltDock"
                && resolvedTwoDirs.Version == "2.3.2");

            string sandbox = Path.Combine(tempDir, "installer_sandbox");
            string srcDir = Path.Combine(sandbox, "src");
            string srcExe = Path.Combine(srcDir, "VoltDock-Setup.exe");
            string targetDir = Path.Combine(sandbox, "installed", "VoltDock");
            string desktopDir = Path.Combine(sandbox, "desktop");
            string startDir = Path.Combine(sandbox, "startmenu");
            string dataDir = Path.Combine(sandbox, "appdata");
            Directory.CreateDirectory(srcDir);
            Directory.CreateDirectory(dataDir);
            byte[] originalPayload = new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x11, 0x22 };
            File.WriteAllBytes(srcExe, originalPayload);
            // P1-2 test: place dev manifest + unrelated bystander files in srcDir
            File.WriteAllText(Path.Combine(srcDir, "VoltDock.deps.json"), "{}");
            File.WriteAllBytes(Path.Combine(srcDir, "VoltDock.dll"), new byte[] { 0x4D, 0x5A });
            File.WriteAllText(Path.Combine(srcDir, "photo.jpg"), "bystander");
            File.WriteAllText(Path.Combine(srcDir, "other.exe"), "bystander");
            File.WriteAllText(Path.Combine(dataDir, "settings.json"), "{}");

            var opts = new InstallOptions
            {
                InstallDir = targetDir,
                CreateDesktopShortcut = true,
                CreateStartMenuShortcut = true,
                LaunchAtLogin = false
            };

            InstallerResult instRes = InstallerEngine.InstallCore(
                opts,
                sourceExeOverride: srcExe,
                desktopDirOverride: desktopDir,
                startMenuDirOverride: startDir,
                writeRegistry: false,
                stopOtherProcesses: false,
                onProgress: null);

            string deployedExe = Path.Combine(targetDir, InstallerEngine.TargetExeName);
            string desktopLnk = Path.Combine(desktopDir, "VoltDock.lnk");
            string startLnk = Path.Combine(startDir, "VoltDock.lnk");
            check("InstallerEngine sandboxed install + COM shortcuts + payload whitelist",
                instRes.Success
                && File.Exists(deployedExe)
                && File.Exists(Path.Combine(targetDir, "VoltDock.dll"))
                && !File.Exists(Path.Combine(targetDir, "photo.jpg"))
                && !File.Exists(Path.Combine(targetDir, "other.exe"))
                && File.Exists(desktopLnk) && new FileInfo(desktopLnk).Length > 0
                && File.Exists(startLnk) && new FileInfo(startLnk).Length > 0);

            // P0-1 transactional rollback test: empty/corrupt source fails staging without deleting existing VoltDock.exe
            string badSrcExe = Path.Combine(sandbox, "bad_empty.exe");
            File.WriteAllBytes(badSrcExe, Array.Empty<byte>());
            InstallerResult failedUpgrade = InstallerEngine.InstallCore(
                opts,
                sourceExeOverride: badSrcExe,
                desktopDirOverride: desktopDir,
                startMenuDirOverride: startDir,
                writeRegistry: false,
                stopOtherProcesses: false,
                onProgress: null);
            check("InstallerEngine preserves existing install when upgrade fails",
                !failedUpgrade.Success
                && File.Exists(deployedExe)
                && File.ReadAllBytes(deployedExe).SequenceEqual(originalPayload)
                && !File.Exists(deployedExe + ".new")
                && !File.Exists(deployedExe + ".bak"));

            // Clean up whitelisted dev files before uninstall check (which removes targetExe + app\ + empty targetDir)
            File.Delete(Path.Combine(targetDir, "VoltDock.dll"));
            File.Delete(Path.Combine(targetDir, "VoltDock.deps.json"));

            InstallerResult uninstRes = InstallerEngine.UninstallCore(
                targetDir,
                purgeUserData: true,
                desktopDirOverride: desktopDir,
                startMenuDirOverride: startDir,
                dataDirOverride: dataDir,
                touchRegistry: false,
                stopOtherProcesses: false,
                onProgress: null);

            // P1-7 missing dir uninstall reports warning
            InstallerResult missingUninstRes = InstallerEngine.UninstallCore(
                Path.Combine(sandbox, "never_existed_dir"),
                purgeUserData: false,
                desktopDirOverride: desktopDir,
                startMenuDirOverride: startDir,
                dataDirOverride: dataDir,
                touchRegistry: false,
                stopOtherProcesses: false,
                onProgress: null);

            check("InstallerEngine sandboxed uninstall leaves zero residue & warns on missing dir",
                uninstRes.Success
                && !File.Exists(deployedExe)
                && !Directory.Exists(targetDir)
                && !File.Exists(desktopLnk)
                && !File.Exists(startLnk)
                && !Directory.Exists(dataDir)
                && missingUninstRes.Success
                && !string.IsNullOrWhiteSpace(missingUninstRes.WarningMessage));

            // P1-3 + P1-4: Corrupt bundle signature / bogus offset rejected cleanly
            string fakeBundle = Path.Combine(sandbox, "fake_bundle.exe");
            byte[] fakeSig =
            {
                0x8b, 0x12, 0x02, 0xb9, 0x6a, 0x61, 0x20, 0x38,
                0x72, 0x7b, 0x93, 0x02, 0x14, 0xd7, 0xa0, 0x32,
                0x13, 0xf5, 0xb9, 0xe6, 0xef, 0xae, 0x33, 0x18,
                0xee, 0x3b, 0x2d, 0xce, 0x24, 0xb3, 0x6a, 0xae
            };
            using (var msFake = new MemoryStream())
            {
                msFake.Write(BitConverter.GetBytes(99999999L)); // bogus out-of-range offset
                msFake.Write(fakeSig);
                File.WriteAllBytes(fakeBundle, msFake.ToArray());
            }
            using (FileStream fakeFs = File.OpenRead(fakeBundle))
            {
                check("Bundle locator rejects bogus signature collisions",
                    SingleFileBundleExtractor.LocateBundleHeaderOffset(fakeFs) == -1L);
            }

            if (SingleFileBundleExtractor.HasEmbeddedAppDirOverlay())
            {
                using Stream? overlay = typeof(SingleFileBundleExtractor).Assembly.GetManifestResourceStream(SingleFileBundleExtractor.OverlayResourceName);
                bool validOverlay = false;
                if (overlay != null)
                {
                    using var zip = new System.IO.Compression.ZipArchive(overlay, System.IO.Compression.ZipArchiveMode.Read);
                    var names = new HashSet<string>(zip.Entries.Select(e => e.Name), StringComparer.OrdinalIgnoreCase);
                    validOverlay = names.Contains("VoltDock.exe")
                        && names.Contains("coreclr.dll")
                        && names.Contains("hostfxr.dll")
                        && names.Contains("hostpolicy.dll")
                        && names.Contains("VoltDock.deps.json");
                }
                check("Embedded AppDir overlay archive integrity", validOverlay);
            }
        }
    }
}
