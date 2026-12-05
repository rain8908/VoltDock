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
        private static readonly HashSet<string> ContainerClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Shell_TrayWnd",
            "ReBarWindow32",
            "MSTaskSwWClass",
            "MSTaskListWClass",
            "Windows.UI.Composition.DesktopWindowContentBridge",
            "DesktopWindowXamlSource",
            "Windows.UI.Input.InputSite.WindowClass",
            "InputSiteWindowClass",
            "Xaml_WindowedPopupClass",
            "TaskbarFrame"
        };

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

            // On Windows 10, widgets & DeskBands (News and Interests DynamicContent2, PeopleBand,
            // Language Bar, TrafficMonitor / custom ReBar toolbars, right-side TrayButtons) sit
            // directly to the left of TrayNotifyWnd as sibling HWNDs or ReBarWindow32 children.
            List<Rectangle> rightChildRects = CollectWin32RightWidgetRects(taskbarHwnd, band);
            if (!tray.IsEmpty && rightChildRects.Count > 0)
            {
                double dpi = WindowNative.GetDpiScale(taskbarHwnd);
                int snapGapPx = Math.Max(36, (int)Math.Round(40 * dpi));
                tray = ExpandTrayWithRightWidgets(band, tray, rightChildRects, snapGapPx);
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
                var rightWidgets = new List<Rectangle>();
                Rectangle tray = band.TrayBounds;

                // Seed occupied & right-side widgets from Win32 child HWNDs (catches Win10 non-Button
                // DeskBands, DynamicContent2 News & Interests, Language Bar, TrafficMonitor, etc.)
                foreach (ChildWindowInfo child in WindowNative.EnumVisibleChildren(band.TaskbarHandle))
                {
                    if (!TryClassifyWin32Child(child, band.BandBounds, out Rectangle clipped, out bool isRightWidget))
                    {
                        continue;
                    }
                    if (isRightWidget)
                    {
                        rightWidgets.Add(clipped);
                    }
                    occupied.Add(clipped);
                }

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
                        string autoId = elem.Cached.AutomationId ?? string.Empty;
                        if (className.StartsWith("SystemTray.SystemTrayFrame", StringComparison.Ordinal)
                            || string.Equals(autoId, "SystemTrayFrame", StringComparison.Ordinal))
                        {
                            Rectangle trayClipped = Rectangle.Intersect(band.BandBounds, rect);
                            if (IsValidTrayArea(band.BandBounds, trayClipped) && (tray.IsEmpty || trayClipped.Left < tray.Left))
                            {
                                tray = trayClipped;
                            }
                        }
                        else if (IsKnownRightWidgetUia(className, autoId) && rect.Left >= band.BandBounds.Left + band.BandBounds.Width / 2 && rect.Width < band.BandBounds.Width / 2)
                        {
                            Rectangle clipped = Rectangle.Intersect(band.BandBounds, rect);
                            if (clipped.Width > 1 && clipped.Height > 1)
                            {
                                rightWidgets.Add(clipped);
                                occupied.Add(clipped);
                            }
                        }
                        else
                        {
                            occupied.Add(rect);
                        }
                    }
                }

                if (!tray.IsEmpty && rightWidgets.Count > 0)
                {
                    double dpi = WindowNative.GetDpiScale(band.TaskbarHandle);
                    int snapGapPx = Math.Max(36, (int)Math.Round(40 * dpi));
                    tray = ExpandTrayWithRightWidgets(band.BandBounds, tray, rightWidgets, snapGapPx);
                }

                System.Drawing.Point? slot = ComputeDockPosition(band.BandBounds, tray, occupied, widgetSize, marginPx);
                return new TaskbarBandSnapshot(band.TaskbarHandle, band.BandBounds, band.TrayBounds, slot);
            }
            catch
            {
                return new TaskbarBandSnapshot(band.TaskbarHandle, band.BandBounds, band.TrayBounds, null);
            }
        }

        private static List<Rectangle> CollectWin32RightWidgetRects(IntPtr taskbarHwnd, Rectangle band)
        {
            var result = new List<Rectangle>();
            foreach (ChildWindowInfo child in WindowNative.EnumVisibleChildren(taskbarHwnd))
            {
                if (TryClassifyWin32Child(child, band, out Rectangle clipped, out bool isRightWidget) && isRightWidget)
                {
                    result.Add(clipped);
                }
            }
            return result;
        }

        private static bool TryClassifyWin32Child(ChildWindowInfo child, Rectangle band, out Rectangle clipped, out bool isRightWidget)
        {
            clipped = Rectangle.Empty;
            isRightWidget = false;

            if (ContainerClasses.Contains(child.ClassName))
            {
                return false;
            }

            // Skip individual task switcher internal child windows; UIA reads each app button accurately.
            if (child.ParentClassName.Equals("MSTaskSwWClass", StringComparison.OrdinalIgnoreCase)
                || child.ParentClassName.Equals("MSTaskListWClass", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            clipped = Rectangle.Intersect(band, child.Bounds);
            if (clipped.Width <= 1 || clipped.Height <= 1)
            {
                return false;
            }

            // Ignore full-width or oversized background host wrappers.
            if (clipped.Width >= (int)(band.Width * 0.45))
            {
                return false;
            }

            bool inRightHalf = clipped.Left >= band.Left + band.Width / 2;
            bool isKnownRightClass = child.ClassName.StartsWith("DynamicContent", StringComparison.OrdinalIgnoreCase)
                || child.ClassName.Equals("PeopleBand", StringComparison.OrdinalIgnoreCase)
                || child.ClassName.Equals("TrayNotifyWnd", StringComparison.OrdinalIgnoreCase)
                || child.ClassName.Equals("TrayInputIndicatorWClass", StringComparison.OrdinalIgnoreCase)
                || child.ClassName.Equals("CiceroUIWndFrame", StringComparison.OrdinalIgnoreCase)
                || child.ClassName.Equals("TrayButton", StringComparison.OrdinalIgnoreCase)
                || child.ParentClassName.Equals("TrayNotifyWnd", StringComparison.OrdinalIgnoreCase)
                || child.ParentClassName.Equals("ReBarWindow32", StringComparison.OrdinalIgnoreCase);

            isRightWidget = inRightHalf && (isKnownRightClass || child.ParentClassName.Equals("Shell_TrayWnd", StringComparison.OrdinalIgnoreCase));
            return true;
        }

        private static bool IsKnownRightWidgetUia(string className, string automationId)
        {
            return automationId.Contains("NewsAndInterests", StringComparison.OrdinalIgnoreCase)
                || automationId.Contains("Feeds", StringComparison.OrdinalIgnoreCase)
                || automationId.Contains("DynamicContent", StringComparison.OrdinalIgnoreCase)
                || automationId.Contains("People", StringComparison.OrdinalIgnoreCase)
                || automationId.Contains("InputIndicator", StringComparison.OrdinalIgnoreCase)
                || automationId.Contains("NotificationChevron", StringComparison.OrdinalIgnoreCase)
                || className.StartsWith("DynamicContent", StringComparison.OrdinalIgnoreCase)
                || className.Contains("TrayNotify", StringComparison.OrdinalIgnoreCase)
                || className.Contains("InputIndicator", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Expands the right-side tray boundary leftward to absorb adjacent Windows 10 right-side
        /// widgets/DeskBands (e.g. News and Interests, People, Language Bar, TrafficMonitor, toolbars)
        /// without swallowing centered taskbar app buttons.
        /// </summary>
        public static Rectangle ExpandTrayWithRightWidgets(
            Rectangle band,
            Rectangle initialTray,
            IEnumerable<Rectangle> rightWidgetRects,
            int snapGapPx = 36)
        {
            if (!IsValidTrayArea(band, initialTray) || rightWidgetRects == null)
            {
                return initialTray;
            }

            int rightHalfStart = band.Left + band.Width / 2;
            int maxWidgetWidth = Math.Max(1, (int)(band.Width * 0.45));
            var candidates = new List<Rectangle>();

            foreach (Rectangle raw in rightWidgetRects)
            {
                Rectangle r = Rectangle.Intersect(band, raw);
                if (r.Width <= 1 || r.Height <= 1 || r.Width >= maxWidgetWidth)
                {
                    continue;
                }
                if (r.Left >= rightHalfStart)
                {
                    candidates.Add(r);
                }
            }

            int trayLeft = initialTray.Left;
            int trayTop = initialTray.Top;
            int trayRight = initialTray.Right;
            int trayBottom = initialTray.Bottom;

            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < candidates.Count; i++)
                {
                    Rectangle r = candidates[i];
                    if (r.Left < trayLeft && r.Right >= trayLeft - snapGapPx)
                    {
                        trayLeft = r.Left;
                        trayTop = Math.Min(trayTop, r.Top);
                        trayBottom = Math.Max(trayBottom, r.Bottom);
                        changed = true;
                    }
                }
            }

            Rectangle expanded = Rectangle.FromLTRB(trayLeft, trayTop, trayRight, trayBottom);
            return IsValidTrayArea(band, expanded) ? expanded : initialTray;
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
