using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace VoltDock.Native
{
    internal static class PnpNative
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct SpDevinfoData
        {
            internal int Size;
            internal Guid ClassGuid;
            internal uint DevInst;
            internal IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DevPropKey
        {
            internal Guid FmtId;
            internal uint Pid;

            internal DevPropKey(string guid, uint pid)
            {
                FmtId = new Guid(guid);
                Pid = pid;
            }
        }

        private const uint DigcfPresent = 0x00000002;
        private const uint DigcfAllClasses = 0x00000004;

        private const uint DevPropTypeByte = 3;
        private const uint DevPropTypeGuid = 13;
        private const uint DevPropTypeBoolean = 17;
        private const uint DevPropTypeString = 18;

        private static readonly DevPropKey KeyBluetoothBattery = new DevPropKey("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
        private static readonly DevPropKey KeyIsConnected = new DevPropKey("78C34FC8-104A-4ACA-9EA4-524D52996E57", 55);
        private static readonly DevPropKey KeyContainerId = new DevPropKey("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C", 2);
        private static readonly DevPropKey KeyFriendlyName = new DevPropKey("A45C254E-DF1C-4EFD-8020-67D146A850E0", 14);
        private static readonly DevPropKey KeyDeviceDesc = new DevPropKey("A45C254E-DF1C-4EFD-8020-67D146A850E0", 2);
        private static readonly DevPropKey KeyBusReportedDesc = new DevPropKey("540B947E-8B40-45BC-A8A2-6A0B894CBDA2", 4);
        private static readonly Guid BaseContainerGuid = new Guid("00000000-0000-0000-FFFF-FFFFFFFFFFFF");

        internal static List<uint> PresentNodes(string enumerator)
        {
            var nodes = new List<uint>();
            IntPtr set = SetupDiGetClassDevsW(IntPtr.Zero, enumerator, IntPtr.Zero, DigcfPresent | DigcfAllClasses);
            if (set == new IntPtr(-1))
            {
                return nodes;
            }

            try
            {
                uint index = 0;
                while (true)
                {
                    var info = new SpDevinfoData { Size = Marshal.SizeOf<SpDevinfoData>() };
                    if (!SetupDiEnumDeviceInfo(set, index, ref info))
                    {
                        break;
                    }
                    nodes.Add(info.DevInst);
                    index++;
                }
                return nodes;
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
        }

        private static byte[]? ReadProperty(uint devNode, DevPropKey key, uint expectedType, int maxBytes)
        {
            uint size = (uint)maxBytes;
            byte[] buffer = new byte[maxBytes];
            uint status = CM_Get_DevNode_PropertyW(devNode, ref key, out uint propType, buffer, ref size, 0);
            if (status != 0 || propType != expectedType || size == 0 || size > buffer.Length)
            {
                return null;
            }
            Array.Resize(ref buffer, (int)size);
            return buffer;
        }

        internal static int? ReadBatteryPercent(uint devNode)
        {
            byte[]? raw = ReadProperty(devNode, KeyBluetoothBattery, DevPropTypeByte, 1);
            if (raw == null || raw[0] > 100)
            {
                return null;
            }
            return raw[0];
        }

        internal static bool? ReadConnected(uint devNode)
        {
            byte[]? raw = ReadProperty(devNode, KeyIsConnected, DevPropTypeBoolean, 1);
            return raw == null ? null : raw[0] != 0;
        }

        internal static string? ContainerId(uint devNode)
        {
            byte[]? raw = ReadProperty(devNode, KeyContainerId, DevPropTypeGuid, 16);
            if (raw == null || raw.Length != 16)
            {
                return null;
            }
            var guid = new Guid(raw);
            if (guid == Guid.Empty || guid == BaseContainerGuid)
            {
                return null;
            }
            return guid.ToString();
        }

        internal static string? DeviceName(uint devNode)
        {
            return ReadString(devNode, KeyFriendlyName)
                ?? ReadString(devNode, KeyBusReportedDesc)
                ?? ReadString(devNode, KeyDeviceDesc);
        }

        private static string? ReadString(uint devNode, DevPropKey key)
        {
            byte[]? raw = ReadProperty(devNode, key, DevPropTypeString, 1024);
            if (raw == null || raw.Length % 2 != 0)
            {
                return null;
            }
            string text = Encoding.Unicode.GetString(raw).TrimEnd('\0').Trim();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        internal static string? InstanceId(uint devNode)
        {
            var sb = new StringBuilder(512);
            if (CM_Get_Device_IDW(devNode, sb, sb.Capacity, 0) != 0)
            {
                return null;
            }
            return sb.ToString();
        }

        internal static bool IsUsbBacked(uint devNode)
        {
            uint current = devNode;
            for (int depth = 0; depth < 8; depth++)
            {
                if (CM_Get_Parent(out uint parent, current, 0) != 0)
                {
                    return false;
                }
                string? id = InstanceId(parent);
                if (id != null)
                {
                    if (id.StartsWith("USB\\VID_", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                    if (id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
                current = parent;
            }
            return false;
        }

        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Get_Parent(out uint parent, uint devInst, uint flags);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr SetupDiGetClassDevsW(IntPtr classGuid, string enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, uint memberIndex, ref SpDevinfoData deviceInfoData);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("cfgmgr32.dll", ExactSpelling = true)]
        private static extern uint CM_Get_DevNode_PropertyW(uint devInst, ref DevPropKey propertyKey, out uint propertyType, [Out] byte[] propertyBuffer, ref uint propertyBufferSize, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_IDW(uint devInst, StringBuilder buffer, int bufferLen, uint flags);
    }
}
