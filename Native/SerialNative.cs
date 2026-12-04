using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace VoltDock.Native
{
    /// <summary>
    /// Minimal Win32 COM port wrapper so the project needs zero external System.IO.Ports package.
    /// </summary>
    internal sealed class Win32SerialPort : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Dcb
        {
            internal uint DCBlength;
            internal uint BaudRate;
            internal uint Flags;
            internal ushort wReserved;
            internal ushort XonLim;
            internal ushort XoffLim;
            internal byte ByteSize;
            internal byte Parity;
            internal byte StopBits;
            internal sbyte XonChar;
            internal sbyte XoffChar;
            internal sbyte ErrorChar;
            internal sbyte EofChar;
            internal sbyte EvtChar;
            internal ushort wReserved1;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CommTimeouts
        {
            internal uint ReadIntervalTimeout;
            internal uint ReadTotalTimeoutMultiplier;
            internal uint ReadTotalTimeoutConstant;
            internal uint WriteTotalTimeoutMultiplier;
            internal uint WriteTotalTimeoutConstant;
        }

        private const uint GenericReadWrite = 0xC0000000;
        private const int OpenExisting = 3;
        private const uint PurgeRxClear = 0x0008;

        private readonly SafeFileHandle _handle;

        private Win32SerialPort(SafeFileHandle handle)
        {
            _handle = handle;
        }

        internal static Win32SerialPort? TryOpen(string portName, uint baudRate, uint readTimeoutMs, uint writeTimeoutMs)
        {
            string devicePath = @"\\.\" + portName.ToUpperInvariant();
            SafeFileHandle handle = CreateFileW(devicePath, GenericReadWrite, 0, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                handle.Dispose();
                return null;
            }

            try
            {
                var dcb = new Dcb { DCBlength = (uint)Marshal.SizeOf<Dcb>() };
                if (!GetCommState(handle, ref dcb))
                {
                    handle.Dispose();
                    return null;
                }

                dcb.BaudRate = baudRate;
                dcb.ByteSize = 8;
                dcb.Parity = 0;   // NOPARITY
                dcb.StopBits = 0; // ONESTOPBIT
                // fBinary (bit 0) | fDtrControl=ENABLE (bit 4) | fRtsControl=ENABLE (bit 12)
                dcb.Flags = 0x0001u | (1u << 4) | (1u << 12);

                if (!SetCommState(handle, ref dcb))
                {
                    handle.Dispose();
                    return null;
                }

                var timeouts = new CommTimeouts
                {
                    ReadIntervalTimeout = readTimeoutMs,
                    ReadTotalTimeoutMultiplier = 0,
                    ReadTotalTimeoutConstant = readTimeoutMs,
                    WriteTotalTimeoutMultiplier = 0,
                    WriteTotalTimeoutConstant = writeTimeoutMs
                };
                SetCommTimeouts(handle, ref timeouts);
                return new Win32SerialPort(handle);
            }
            catch
            {
                handle.Dispose();
                return null;
            }
        }

        internal bool Write(byte[] data)
        {
            return WriteFile(_handle, data, (uint)data.Length, out uint written, IntPtr.Zero) && written == data.Length;
        }

        internal int Read(byte[] buffer, int count)
        {
            return ReadFile(_handle, buffer, (uint)count, out uint read, IntPtr.Zero) ? (int)read : -1;
        }

        internal void DiscardInput()
        {
            PurgeComm(_handle, PurgeRxClear);
        }

        public void Dispose()
        {
            _handle.Dispose();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string fileName, uint access, uint shareMode, IntPtr secAttr, uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetCommState(SafeFileHandle handle, ref Dcb dcb);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetCommState(SafeFileHandle handle, ref Dcb dcb);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetCommTimeouts(SafeFileHandle handle, ref CommTimeouts timeouts);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool PurgeComm(SafeFileHandle handle, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(SafeFileHandle handle, byte[] buffer, uint length, out uint written, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(SafeFileHandle handle, [Out] byte[] buffer, uint length, out uint read, IntPtr overlapped);
    }
}
