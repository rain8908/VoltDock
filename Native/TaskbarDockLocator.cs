using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows;
using System.Windows.Automation;

namespace VoltDock.Native
{
    public sealed class TaskbarBandSnapshot
    {
        public IntPtr TaskbarHandle { get; }
        public Rectangle BandBounds { get; }
        public Rectangle TrayBounds { get; }
        public System.Drawing.Point? DockPosition { get; }
        public DateTime CapturedUtc { get; }

        public TaskbarBandSnapshot(IntPtr handle, Rectangle bandBounds, Rectangle trayBounds, System.Drawing.Point? dockPosition)
        {
            TaskbarHandle = handle;
            BandBounds = bandBounds;
            TrayBounds = trayBounds;
            DockPosition = dockPosition;
            CapturedUtc = DateTime.UtcNow;
        }

        public bool MatchesGeometry(TaskbarBandSnapshot? other)
        {
            return other != null
                && TaskbarHandle == other.TaskbarHandle
                && BandBounds == other.BandBounds
                && TrayBounds == other.TrayBounds;
        }
    }

    public static class TaskbarDockLocator
    {
        public static TaskbarBandSnapshot? CaptureBand(Rectangle screenBounds, System.Drawing.Size widgetSize)
        {
            IntPtr taskbarHwnd = WindowNative.FindWindow("Shell_TrayWnd", null);
            if (taskbarHwnd == IntPtr.Zero
                || !WindowNative.IsWindowVisible(taskbarHwnd)
                || !WindowNative.GetWindowRect(taskbarHwnd, out WindowNative.NativeRect rawBar))
            {
                return null;
            }

            Rectangle band = Rectangle.Intersect(rawBar.ToRectangle(), screenBounds);
            if (band.Width < screenBounds.Width / 2 || band.Height < widgetSize.Height || band.Height >= band.Width)
            {
                return null;
            }

            IntPtr trayHwnd = WindowNative.FindWindowEx(taskbarHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
            Rectangle tray = Rectangle.Empty;
            if (trayHwnd != IntPtr.Zero
                && WindowNative.IsWindowVisible(trayHwnd)
                && WindowNative.GetWindowRect(trayHwnd, out WindowNative.NativeRect rawTray))
            {
                Rectangle candidate = Rectangle.Intersect(band, rawTray.ToRectangle());
                if (IsValidTrayArea(band, candidate))
                {
                    tray = candidate;
                }
            }

            return new TaskbarBandSnapshot(taskbarHwnd, band, tray, null);
        }

        public static TaskbarBandSnapshot InspectFreeSlot(TaskbarBandSnapshot band, System.Drawing.Size widgetSize, int marginPx)
        {
            try
            {
                AutomationElement root = AutomationElement.FromHandle(band.TaskbarHandle);
                var condition = new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.SplitButton),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem),
                    new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.SystemTrayFrame"),
                    new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.SystemTrayFrameAutomationPeer"),
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "SystemTrayFrame"));

                var cache = new CacheRequest
                {
                    AutomationElementMode = AutomationElementMode.None
                };
                cache.Add(AutomationElement.BoundingRectangleProperty);
                cache.Add(AutomationElement.IsOffscreenProperty);
                cache.Add(AutomationElement.ClassNameProperty);
                cache.Add(AutomationElement.AutomationIdProperty);

                var occupied = new List<Rectangle>();
                Rectangle tray = band.TrayBounds;

                using (cache.Activate())
                {
                    foreach (AutomationElement elem in root.FindAll(TreeScope.Descendants, condition))
                    {
                        if (elem.Cached.IsOffscreen)
                        {
                            continue;
                        }
                        Rect r = elem.Cached.BoundingRectangle;
                        if (r.IsEmpty || r.Width <= 1.0 || r.Height <= 1.0)
                        {
                            continue;
                        }

                        var rect = Rectangle.FromLTRB(
                            (int)Math.Floor(r.Left),
                            (int)Math.Floor(r.Top),
                            (int)Math.Ceiling(r.Right),
                            (int)Math.Ceiling(r.Bottom));

                        if (!rect.IntersectsWith(band.BandBounds))
                        {
                            continue;
                        }

                        string className = elem.Cached.ClassName ?? string.Empty;
                        if (className.StartsWith("SystemTray.SystemTrayFrame", StringComparison.Ordinal)
                            || string.Equals(elem.Cached.AutomationId, "SystemTrayFrame", StringComparison.Ordinal))
                        {
                            Rectangle trayClipped = Rectangle.Intersect(band.BandBounds, rect);
                            if (IsValidTrayArea(band.BandBounds, trayClipped) && (tray.IsEmpty || trayClipped.Left < tray.Left))
                            {
                                tray = trayClipped;
                            }
                        }
                        else
                        {
                            occupied.Add(rect);
                        }
                    }
                }

                System.Drawing.Point? slot = ComputeDockPosition(band.BandBounds, tray, occupied, widgetSize, marginPx);
                return new TaskbarBandSnapshot(band.TaskbarHandle, band.BandBounds, band.TrayBounds, slot);
            }
            catch
            {
                return new TaskbarBandSnapshot(band.TaskbarHandle, band.BandBounds, band.TrayBounds, null);
            }
        }

        private static bool IsValidTrayArea(Rectangle band, Rectangle tray)
        {
            return tray.Width > 0
                && tray.Height > 0
                && tray.Left >= band.Left + band.Width / 2
                && tray.Right <= band.Right
                && tray.Right >= band.Right - band.Height
                && band.IntersectsWith(tray);
        }

        public static System.Drawing.Point? ComputeDockPosition(
            Rectangle band,
            Rectangle tray,
            IList<Rectangle> occupied,
            System.Drawing.Size widgetSize,
            int marginPx)
        {
            if (!IsValidTrayArea(band, tray) || widgetSize.Height > band.Height)
            {
                return null;
            }

            int trayLeft = tray.Left;
            int rightMostOccupied = band.Left;
            int y = band.Top + (band.Height - widgetSize.Height) / 2;
            var corridor = new Rectangle(band.Left, y, trayLeft - band.Left, widgetSize.Height);

            bool sawAnyOccupied = false;
            foreach (Rectangle item in occupied)
            {
                if (corridor.IntersectsWith(item))
                {
                    sawAnyOccupied = true;
                    rightMostOccupied = Math.Max(rightMostOccupied, item.Right);
                }
            }

            int candidateX = trayLeft - marginPx - widgetSize.Width;
            if (!sawAnyOccupied || candidateX < rightMostOccupied + marginPx)
            {
                return null;
            }
            return new System.Drawing.Point(candidateX, y);
        }
    }
}
