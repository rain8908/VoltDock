using System;
using System.Runtime.InteropServices;

namespace VoltDock.Native
{
    internal static class XInputNative
    {
        internal const byte BatteryDevTypeGamepad = 0x00;

        internal const byte BatteryTypeDisconnected = 0x00;
        internal const byte BatteryTypeWired = 0x01;
        internal const byte BatteryTypeAlkaline = 0x02;
        internal const byte BatteryTypeNimh = 0x03;
        internal const byte BatteryTypeUnknown = 0xFF;

        internal const byte BatteryLevelEmpty = 0x00;
        internal const byte BatteryLevelLow = 0x01;
        internal const byte BatteryLevelMedium = 0x02;
        internal const byte BatteryLevelFull = 0x03;

        [StructLayout(LayoutKind.Sequential)]
        internal struct XInputBatteryInformation
        {
            internal byte BatteryType;
            internal byte BatteryLevel;
        }

        internal static bool TryGetBatteryInfo(uint userIndex, out XInputBatteryInformation info)
        {
            info = default;
            try
            {
                return XInputGetBatteryInformation14(userIndex, BatteryDevTypeGamepad, out info) == 0;
            }
            catch (DllNotFoundException)
            {
                try
                {
                    return XInputGetBatteryInformation13(userIndex, BatteryDevTypeGamepad, out info) == 0;
                }
                catch
                {
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation")]
        private static extern uint XInputGetBatteryInformation14(uint dwUserIndex, byte devType, out XInputBatteryInformation pBatteryInformation);

        [DllImport("xinput1_3.dll", EntryPoint = "XInputGetBatteryInformation")]
        private static extern uint XInputGetBatteryInformation13(uint dwUserIndex, byte devType, out XInputBatteryInformation pBatteryInformation);
    }
}
