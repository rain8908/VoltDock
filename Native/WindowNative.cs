using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace VoltDock.Native
{
    internal readonly struct ChildWindowInfo
    {
        internal readonly IntPtr Handle;
        internal readonly IntPtr ParentHandle;
        internal readonly string ClassName;
        internal readonly string ParentClassName;
        internal readonly Rectangle Bounds;

        internal ChildWindowInfo(IntPtr handle, IntPtr parentHandle, string className, string parentClassName, Rectangle bounds)
        {
            Handle = handle;
            ParentHandle = parentHandle;
            ClassName = className;
            ParentClassName = parentClassName;
            Bounds = bounds;
        }
    }

    internal static class WindowNative
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeRect
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;

            internal Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
        }

        private static readonly IntPtr HwndTopMost = new IntPtr(-1);
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoActivate = 0x0010;
        private const int GwlExStyle = -20;
        private const long WsExToolWindow = 0x00000080L;
        private const long WsExNoActivate = 0x08000000L;

        internal const int WmMouseActivate = 0x0021;
        internal const int MaNoActivate = 3;
        internal const int WmDeviceChange = 0x0219;
        internal const int DbtDevNodesChanged = 7;

        internal static bool IsFullscreenActive(Rectangle screenBounds, params IntPtr[] ignoredWindows)
        {
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero)
            {
                return false;
            }

            IntPtr shell = GetShellWindow();
            if (foreground == shell)
            {
                return false;
            }

            foreach (IntPtr ignored in ignoredWindows)
            {
                if (ignored != IntPtr.Zero && foreground == ignored)
                {
                    return false;
                }
            }

            GetWindowThreadProcessId(foreground, out uint fgPid);
            GetWindowThreadProcessId(shell, out uint shellPid);
            if (fgPid == shellPid)
            {
                return false;
            }

            if (!GetWindowRect(foreground, out NativeRect rect))
            {
                return false;
            }

            return rect.Left <= screenBounds.Left
                && rect.Right >= screenBounds.Right
                && rect.Top <= screenBounds.Top
                && rect.Bottom >= screenBounds.Bottom;
        }

        internal static void RaiseTopMostNoActivate(IntPtr hwnd)
        {
            if (hwnd != IntPtr.Zero)
            {
                SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate);
            }
        }

        internal static void BringToForeground(IntPtr hwnd)
        {
            if (hwnd != IntPtr.Zero)
            {
                SetForegroundWindow(hwnd);
            }
        }

        internal static void ApplyNoActivateToolWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            long exStyle = GetWindowLongPtrCompat(hwnd, GwlExStyle).ToInt64();
            exStyle |= WsExToolWindow | WsExNoActivate;
            SetWindowLongPtrCompat(hwnd, GwlExStyle, new IntPtr(exStyle));
        }

        internal static double GetDpiScale(IntPtr hwnd)
        {
            try
            {
                uint dpi = hwnd != IntPtr.Zero ? GetDpiForWindow(hwnd) : GetDpiForSystem();
                if (dpi >= 96 && dpi <= 480)
                {
                    return dpi / 96.0;
                }
            }
            catch
            {
                // Fallback to 1.0 on legacy platforms
            }
            return 1.0;
        }

        internal static List<IntPtr> EnumTopLevelWindowsByClass(string className)
        {
            var result = new List<IntPtr>();
            IntPtr prev = IntPtr.Zero;
            while (true)
            {
                IntPtr next = FindWindowEx(IntPtr.Zero, prev, className, null);
                if (next == IntPtr.Zero)
                {
                    break;
                }
                result.Add(next);
                prev = next;
            }
            return result;
        }

        internal static List<ChildWindowInfo> EnumVisibleChildren(IntPtr parentHwnd)
        {
            var list = new List<ChildWindowInfo>();
            if (parentHwnd == IntPtr.Zero)
            {
                return list;
            }

            EnumChildWindows(parentHwnd, (hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd))
                {
                    return true;
                }
                if (!GetWindowRect(hwnd, out NativeRect raw))
                {
                    return true;
                }
                Rectangle rect = raw.ToRectangle();
                if (rect.Width <= 1 || rect.Height <= 1)
                {
                    return true;
                }

                IntPtr directParent = GetParent(hwnd);
                string cls = ReadClassName(hwnd);
                string pcls = directParent != IntPtr.Zero ? ReadClassName(directParent) : string.Empty;
                list.Add(new ChildWindowInfo(hwnd, directParent, cls, pcls, rect));
                return true;
            }, IntPtr.Zero);

            return list;
        }

        private static string ReadClassName(IntPtr hwnd)
        {
            var sb = new System.Text.StringBuilder(128);
            int len = GetClassName(hwnd, sb, sb.Capacity);
            return len > 0 ? sb.ToString(0, len) : string.Empty;
        }

        private static IntPtr GetWindowLongPtrCompat(IntPtr hWnd, int nIndex)
        {
            return IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : new IntPtr(GetWindowLong32(hWnd, nIndex));
        }

        private static IntPtr SetWindowLongPtrCompat(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        {
            return IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
        }

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        internal static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr FindWindow(string? className, string? windowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowName);

        [DllImport("user32.dll")]
        internal static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        internal static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();
    }
}
