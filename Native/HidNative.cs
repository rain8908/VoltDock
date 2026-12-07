using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using VoltDock.Models;

namespace VoltDock.Native
{
    internal readonly struct HidCapsInfo
    {
        internal readonly int UsagePage;
        internal readonly int Usage;
        internal readonly int InputLength;
        internal readonly int OutputLength;
        internal readonly int FeatureLength;

        internal HidCapsInfo(int usagePage, int usage, int inputLength, int outputLength, int featureLength)
        {
            UsagePage = usagePage;
            Usage = usage;
            InputLength = inputLength;
            OutputLength = outputLength;
            FeatureLength = featureLength;
        }
    }

    internal static class HidNative
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SpDeviceInterfaceData
        {
            internal int Size;
            internal Guid InterfaceClassGuid;
            internal int Flags;
            internal IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeOverlapped
        {
            internal IntPtr InternalLow;
            internal IntPtr InternalHigh;
            internal int Offset;
            internal int OffsetHigh;
            internal IntPtr EventHandle;
        }

        [StructLayout(LayoutKind.Explicit, Size = 72)]
        private struct HidpValueCaps
        {
            [FieldOffset(2)] internal byte ReportId;
            [FieldOffset(6)] internal ushort LinkCollection;
            [FieldOffset(18)] internal ushort BitSize;
            [FieldOffset(20)] internal ushort ReportCount;
            [FieldOffset(40)] internal int LogicalMin;
            [FieldOffset(44)] internal int LogicalMax;
        }

        internal static int HidpValueCapsSize => Marshal.SizeOf<HidpValueCaps>();

        private const int HidpStatusSuccess = 0x00110000;
        private const int HidpInput = 0;
        private const int HidpOutput = 1;
        private const int HidpFeature = 2;

        private const uint GenericRead = 0x80000000;
        private const uint GenericReadWrite = 0xC0000000;
        private const int FileShareReadWrite = 3;
        private const int OpenExisting = 3;
        private const uint FileFlagOverlapped = 0x40000000;
        private const int ErrorIoPending = 997;

        internal static List<HidInterfaceInfo> Discover()
        {
            HidD_GetHidGuid(out Guid hidGuid);
            var devices = new List<HidInterfaceInfo>();
            IntPtr set = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, 0x12); // PRESENT | DEVICEINTERFACE
            if (set == new IntPtr(-1))
            {
                return devices;
            }

            try
            {
                uint index = 0;
                while (true)
                {
                    var iface = new SpDeviceInterfaceData { Size = Marshal.SizeOf<SpDeviceInterfaceData>() };
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, index, ref iface))
                    {
                        break;
                    }

                    SetupDiGetDeviceInterfaceDetail(set, ref iface, IntPtr.Zero, 0, out int required, IntPtr.Zero);
                    if (required >= 8 && required <= 65536)
                    {
                        IntPtr detailBuf = Marshal.AllocHGlobal(required);
                        try
                        {
                            Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                            var devInfo = new PnpNative.SpDevinfoData { Size = Marshal.SizeOf<PnpNative.SpDevinfoData>() };
                            if (SetupDiGetDeviceInterfaceDetailWithNode(set, ref iface, detailBuf, required, out _, ref devInfo))
                            {
                                string? path = Marshal.PtrToStringUni(IntPtr.Add(detailBuf, 4));
                                if (!string.IsNullOrEmpty(path))
                                {
                                    devices.Add(new HidInterfaceInfo(path.ToLowerInvariant(), devInfo.DevInst));
                                }
                            }
                        }
                        finally
                        {
                            Marshal.FreeHGlobal(detailBuf);
                        }
                    }

                    index++;
                }
                return devices;
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
        }

        internal static SafeFileHandle Open(string path, bool overlapped, bool metadataOnly = false)
        {
            uint access = metadataOnly ? 0u : GenericReadWrite;
            uint flags = overlapped ? FileFlagOverlapped : 0u;
            return CreateFile(path, access, FileShareReadWrite, IntPtr.Zero, OpenExisting, flags, IntPtr.Zero);
        }

        internal static SafeFileHandle OpenReadOnly(string path, bool overlapped)
        {
            uint flags = overlapped ? FileFlagOverlapped : 0u;
            return CreateFile(path, GenericRead, FileShareReadWrite, IntPtr.Zero, OpenExisting, flags, IntPtr.Zero);
        }

        internal static bool TryGetCaps(SafeFileHandle handle, out HidCapsInfo caps)
        {
            caps = default;
            if (handle.IsInvalid || !HidD_GetPreparsedData(handle, out IntPtr preparsed))
            {
                return false;
            }

            IntPtr capsBuf = Marshal.AllocHGlobal(64);
            try
            {
                if (HidP_GetCaps(preparsed, capsBuf) != HidpStatusSuccess)
                {
                    return false;
                }
                int usage = (ushort)Marshal.ReadInt16(capsBuf, 0);
                int page = (ushort)Marshal.ReadInt16(capsBuf, 2);
                int input = (ushort)Marshal.ReadInt16(capsBuf, 4);
                int output = (ushort)Marshal.ReadInt16(capsBuf, 6);
                int feature = (ushort)Marshal.ReadInt16(capsBuf, 8);
                caps = new HidCapsInfo(page, usage, input, output, feature);
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(capsBuf);
                HidD_FreePreparsedData(preparsed);
            }
        }

        internal static bool HasReportId(SafeFileHandle handle, int reportType, byte reportId)
        {
            byte[] ids = ListReportIds(handle, reportType);
            for (int i = 0; i < ids.Length; i++)
            {
                if (ids[i] == reportId)
                {
                    return true;
                }
            }
            return false;
        }

        internal static byte[] ListReportIds(SafeFileHandle handle, int reportType)
        {
            if (handle.IsInvalid || !HidD_GetPreparsedData(handle, out IntPtr preparsed))
            {
                return Array.Empty<byte>();
            }

            IntPtr capsBuf = Marshal.AllocHGlobal(64);
            try
            {
                if (HidP_GetCaps(preparsed, capsBuf) != HidpStatusSuccess)
                {
                    return Array.Empty<byte>();
                }

                int baseOffset = reportType switch
                {
                    HidpInput => 46,
                    HidpOutput => 52,
                    _ => 58
                };

                var ids = new SortedSet<byte>();
                for (int kind = 0; kind < 2; kind++)
                {
                    ushort count = (ushort)Marshal.ReadInt16(capsBuf, baseOffset + kind * 2);
                    if (count == 0 || count > 1024)
                    {
                        continue;
                    }

                    IntPtr itemBuf = Marshal.AllocHGlobal(count * 72);
                    try
                    {
                        int status = kind == 0
                            ? HidP_GetButtonCaps(reportType, itemBuf, ref count, preparsed)
                            : HidP_GetValueCaps(reportType, itemBuf, ref count, preparsed);
                        if (status != HidpStatusSuccess)
                        {
                            continue;
                        }
                        for (int i = 0; i < count; i++)
                        {
                            ids.Add(Marshal.ReadByte(itemBuf, i * 72 + 2));
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(itemBuf);
                    }
                }

                if (ids.Count == 0)
                {
                    return Array.Empty<byte>();
                }

                byte[] result = new byte[ids.Count];
                ids.CopyTo(result);
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(capsBuf);
                HidD_FreePreparsedData(preparsed);
            }
        }

        internal static int Transfer(SafeFileHandle handle, byte[] buffer, bool write, int timeoutMs)
        {
            using var waitEvent = new EventWaitHandle(false, EventResetMode.ManualReset);
            IntPtr overlapPtr = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());
            GCHandle pinned = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try
            {
                Marshal.StructureToPtr(new NativeOverlapped
                {
                    EventHandle = waitEvent.SafeWaitHandle.DangerousGetHandle()
                }, overlapPtr, false);

                bool ok = write
                    ? WriteFile(handle, pinned.AddrOfPinnedObject(), buffer.Length, out int transferred, overlapPtr)
                    : ReadFile(handle, pinned.AddrOfPinnedObject(), buffer.Length, out transferred, overlapPtr);

                if (ok)
                {
                    return transferred;
                }
                if (Marshal.GetLastWin32Error() != ErrorIoPending)
                {
                    return -1;
                }
                if (!waitEvent.WaitOne(timeoutMs))
                {
                    CancelIoEx(handle, overlapPtr);
                    GetOverlappedResult(handle, overlapPtr, out _, wait: true);
                    return -1;
                }
                return GetOverlappedResult(handle, overlapPtr, out transferred, wait: false) ? transferred : -1;
            }
            finally
            {
                pinned.Free();
                Marshal.FreeHGlobal(overlapPtr);
            }
        }

        internal static string? ReadProductName(string path)
        {
            return ReadUnicodeHidString(path, HidD_GetProductString);
        }

        internal static string? ReadManufacturerName(string path)
        {
            return ReadUnicodeHidString(path, HidD_GetManufacturerString);
        }

        private static string? ReadUnicodeHidString(string path, Func<SafeFileHandle, byte[], int, bool> reader)
        {
            using SafeFileHandle handle = Open(path, overlapped: false, metadataOnly: true);
            if (handle.IsInvalid)
            {
                return null;
            }
            byte[] buf = new byte[512];
            if (!reader(handle, buf, buf.Length))
            {
                return null;
            }
            string raw = Encoding.Unicode.GetString(buf);
            int nul = raw.IndexOf('\0');
            string name = (nul >= 0 ? raw.Substring(0, nul) : raw).Trim();
            return name.Length == 0 ? null : name;
        }

        internal static int? ReadStandardBattery(string path, out DeviceKind kind)
        {
            kind = DeviceKind.Generic;
            using SafeFileHandle handle = Open(path, overlapped: false, metadataOnly: true);
            if (handle.IsInvalid || !HidD_GetPreparsedData(handle, out IntPtr preparsed))
            {
                return null;
            }

            IntPtr capsBuf = Marshal.AllocHGlobal(64);
            try
            {
                if (HidP_GetCaps(preparsed, capsBuf) != HidpStatusSuccess)
                {
                    return null;
                }

                ushort usage = (ushort)Marshal.ReadInt16(capsBuf, 0);
                ushort page = (ushort)Marshal.ReadInt16(capsBuf, 2);
                if (page == 0x01)
                {
                    if (usage == 0x02) kind = DeviceKind.Mouse;
                    else if (usage == 0x06) kind = DeviceKind.Keyboard;
                    else if (usage == 0x04 || usage == 0x05) kind = DeviceKind.Gamepad;
                }

                int featureLen = (ushort)Marshal.ReadInt16(capsBuf, 8);
                ushort featureValueCount = (ushort)Marshal.ReadInt16(capsBuf, 60);
                if (featureLen < 2 || featureValueCount == 0 || featureValueCount > 1024)
                {
                    return null;
                }

                // 1) Usage Page 0x06 (Generic Device Controls), Usage 0x20 (Battery Strength)
                // 2) Usage Page 0x85 (Battery System), Usage 0x66 (RemainingCapacity)
                (ushort Page, ushort Usage)[] targets =
                {
                    (0x0006, 0x0020),
                    (0x0085, 0x0066)
                };

                foreach (var target in targets)
                {
                    ushort len = featureValueCount;
                    var caps = new HidpValueCaps[len];
                    if (HidP_GetSpecificValueCaps(HidpFeature, target.Page, 0, target.Usage, caps, ref len, preparsed) != HidpStatusSuccess)
                    {
                        continue;
                    }

                    for (int i = 0; i < len; i++)
                    {
                        HidpValueCaps vc = caps[i];
                        if (vc.ReportCount != 1 || vc.BitSize == 0 || vc.BitSize > 32 || vc.LogicalMax <= vc.LogicalMin)
                        {
                            continue;
                        }

                        byte[] report = new byte[featureLen];
                        report[0] = vc.ReportId;
                        bool fetched = HidD_GetFeature(handle, report, featureLen);
                        if (!fetched)
                        {
                            using SafeFileHandle rwHandle = Open(path, overlapped: false, metadataOnly: false);
                            report[0] = vc.ReportId;
                            fetched = !rwHandle.IsInvalid && HidD_GetFeature(rwHandle, report, featureLen);
                        }

                        if (!fetched)
                        {
                            continue;
                        }

                        if (HidP_GetUsageValue(HidpFeature, target.Page, vc.LinkCollection, target.Usage, out uint rawVal, preparsed, report, featureLen) == HidpStatusSuccess)
                        {
                            int? percent = NormalizeRange(rawVal, vc.BitSize, vc.LogicalMin, vc.LogicalMax);
                            if (percent.HasValue)
                            {
                                return percent;
                            }
                        }
                    }
                }

                return null;
            }
            finally
            {
                Marshal.FreeHGlobal(capsBuf);
                HidD_FreePreparsedData(preparsed);
            }
        }

        internal static int? NormalizeRange(uint rawValue, int bitSize, int logicalMin, int logicalMax)
        {
            if (bitSize < 1 || bitSize > 32 || logicalMax <= logicalMin)
            {
                return null;
            }

            long val = rawValue;
            long span = 1L << bitSize;
            if (val >= span)
            {
                return null;
            }

            if (logicalMin < 0 && (val & (span >> 1)) != 0)
            {
                val -= span;
            }

            if (val < logicalMin || val > logicalMax)
            {
                return null;
            }

            return (int)Math.Round((double)(val - logicalMin) * 100.0 / (double)((long)logicalMax - (long)logicalMin), MidpointRounding.AwayFromZero);
        }

        [DllImport("hid.dll")]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr preparsedData);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(IntPtr preparsedData, IntPtr capabilities);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] report, int reportLength);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static extern bool HidD_GetFeature(SafeFileHandle handle, [In, Out] byte[] report, int reportLength);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static extern bool HidD_SetOutputReport(SafeFileHandle handle, byte[] report, int reportLength);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static extern bool HidD_GetInputReport(SafeFileHandle handle, [In, Out] byte[] report, int reportLength);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetProductString(SafeFileHandle handle, [Out] byte[] buffer, int bufferLength);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetManufacturerString(SafeFileHandle handle, [Out] byte[] buffer, int bufferLength);

        [DllImport("hid.dll")]
        private static extern int HidP_GetSpecificValueCaps(int reportType, ushort usagePage, ushort linkCollection, ushort usage, [Out] HidpValueCaps[] valueCaps, ref ushort valueCapsLength, IntPtr preparsedData);

        [DllImport("hid.dll")]
        private static extern int HidP_GetUsageValue(int reportType, ushort usagePage, ushort linkCollection, ushort usage, out uint usageValue, IntPtr preparsedData, byte[] report, int reportLength);

        [DllImport("hid.dll")]
        private static extern int HidP_GetButtonCaps(int reportType, IntPtr buttonCaps, ref ushort buttonCapsLength, IntPtr preparsedData);

        [DllImport("hid.dll")]
        private static extern int HidP_GetValueCaps(int reportType, IntPtr valueCaps, ref ushort valueCapsLength, IntPtr preparsedData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SpDeviceInterfaceData deviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SpDeviceInterfaceData deviceInterfaceData, IntPtr detailData, int detailDataSize, out int requiredSize, IntPtr deviceInfoData);

        [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW", ExactSpelling = true, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetailWithNode(IntPtr deviceInfoSet, ref SpDeviceInterfaceData deviceInterfaceData, IntPtr detailData, int detailDataSize, out int requiredSize, ref PnpNative.SpDevinfoData deviceInfoData);

        [DllImport("setupapi.dll")]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, int shareMode, IntPtr securityAttributes, int creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(SafeFileHandle handle, IntPtr buffer, int numBytesToRead, out int numBytesRead, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(SafeFileHandle handle, IntPtr buffer, int numBytesToWrite, out int numBytesWritten, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CancelIoEx(SafeFileHandle handle, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetOverlappedResult(SafeFileHandle handle, IntPtr overlapped, out int bytesTransferred, bool wait);
    }
}
