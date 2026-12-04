using System;
using System.Collections.Generic;
using System.Drawing;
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

            foreach (UiTheme theme in new[] { UiTheme.Obsidian, UiTheme.Telemetry, UiTheme.Studio })
            {
                using Icon icon = ThemePalette.CreateProgrammaticTrayIcon(theme, 82, theme == UiTheme.Telemetry);
                Check($"Tray icon generation ({theme})", icon.Width >= 16 && icon.Height >= 16);
            }

            var demoPrefs = new AppPreferences(demoMode: true);
            demoPrefs.SetTheme(UiTheme.Telemetry);
            Check("Preferences theme switching", demoPrefs.Theme == UiTheme.Telemetry);

            failures = results;
            return results.Count == 0 ? 0 : results.Count;
        }
    }
}
