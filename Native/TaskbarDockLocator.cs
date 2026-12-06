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
        public bool IsSecondaryTaskbar { get; }
        public int AppliedOffsetPx { get; }

        public TaskbarBandSnapshot(
            IntPtr handle,
            Rectangle bandBounds,
            Rectangle trayBounds,
            System.Drawing.Point? dockPosition,
            bool isSecondaryTaskbar = false,
            int appliedOffsetPx = 0)
        {
            TaskbarHandle = handle;
            BandBounds = bandBounds;
            TrayBounds = trayBounds;
            DockPosition = dockPosition;
            IsSecondaryTaskbar = isSecondaryTaskbar;
            AppliedOffsetPx = appliedOffsetPx;
            CapturedUtc = DateTime.UtcNow;
        }

        public bool MatchesGeometry(TaskbarBandSnapshot? other)
        {
            return other != null
                && TaskbarHandle == other.TaskbarHandle
                && BandBounds == other.BandBounds
                && TrayBounds == other.TrayBounds
                && IsSecondaryTaskbar == other.IsSecondaryTaskbar;
        }
    }

    public static class TaskbarDockLocator
    {
        private static readonly HashSet<string> ContainerClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Shell_TrayWnd",
            "Shell_SecondaryTrayWnd",
            "ReBarWindow32",
            "MSTaskSwWClass",
            "MSTaskListWClass",
            "WorkerW",
            "Windows.UI.Composition.DesktopWindowContentBridge",
            "DesktopWindowXamlSource",
            "Windows.UI.Input.InputSite.WindowClass",
            "InputSiteWindowClass",
            "Xaml_WindowedPopupClass",
            "TaskbarFrame"
        };

        public static IntPtr FindTaskbarForScreen(Rectangle screenBounds, out bool isSecondary)
        {
            IntPtr primaryHwnd = WindowNative.FindWindow("Shell_TrayWnd", null);
            if (primaryHwnd != IntPtr.Zero
                && WindowNative.IsWindowVisible(primaryHwnd)
                && WindowNative.GetWindowRect(primaryHwnd, out WindowNative.NativeRect primaryRaw))
            {
                Rectangle inter = Rectangle.Intersect(primaryRaw.ToRectangle(), screenBounds);
                if (inter.Width >= screenBounds.Width / 2 && inter.Height > 0)
                {
                    isSecondary = false;
                    return primaryHwnd;
                }
            }

            foreach (IntPtr secHwnd in WindowNative.EnumTopLevelWindowsByClass("Shell_SecondaryTrayWnd"))
            {
                if (!WindowNative.IsWindowVisible(secHwnd)
                    || !WindowNative.GetWindowRect(secHwnd, out WindowNative.NativeRect secRaw))
                {
                    continue;
                }
                Rectangle inter = Rectangle.Intersect(secRaw.ToRectangle(), screenBounds);
                if (inter.Width >= screenBounds.Width / 2 && inter.Height > 0)
                {
                    isSecondary = true;
                    return secHwnd;
                }
            }

            isSecondary = false;
            return IntPtr.Zero;
        }

        public static TaskbarBandSnapshot? CaptureBand(Rectangle screenBounds, System.Drawing.Size widgetSize)
        {
            IntPtr taskbarHwnd = FindTaskbarForScreen(screenBounds, out bool isSecondary);
            if (taskbarHwnd == IntPtr.Zero
                || !WindowNative.GetWindowRect(taskbarHwnd, out WindowNative.NativeRect rawBar))
            {
                return null;
            }

            Rectangle band = Rectangle.Intersect(rawBar.ToRectangle(), screenBounds);
            if (band.Width < screenBounds.Width / 2 || band.Height < widgetSize.Height || band.Height >= band.Width)
            {
                return null;
            }

            Rectangle tray = Rectangle.Empty;
            if (!isSecondary)
            {
                IntPtr trayHwnd = WindowNative.FindWindowEx(taskbarHwnd, IntPtr.Zero, "TrayNotifyWnd", null);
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
            }
            else
            {
                // Secondary Win10/Win11 taskbars may have ClockButton or no TrayNotifyWnd at all.
                IntPtr secClock = WindowNative.FindWindowEx(taskbarHwnd, IntPtr.Zero, "ClockButton", null);
                if (secClock != IntPtr.Zero
                    && WindowNative.IsWindowVisible(secClock)
                    && WindowNative.GetWindowRect(secClock, out WindowNative.NativeRect rawClock))
                {
                    Rectangle candidate = Rectangle.Intersect(band, rawClock.ToRectangle());
                    if (IsValidTrayArea(band, candidate))
                    {
                        tray = candidate;
                    }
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

            return new TaskbarBandSnapshot(taskbarHwnd, band, tray, null, isSecondary);
        }

        public static TaskbarBandSnapshot InspectFreeSlot(
            TaskbarBandSnapshot band,
            System.Drawing.Size widgetSize,
            int marginPx,
            int horizontalOffsetPx = 0)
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
                            || string.Equals(autoId, "SystemTrayFrame", StringComparison.Ordinal)
                            || (band.IsSecondaryTaskbar && autoId.Contains("Clock", StringComparison.OrdinalIgnoreCase)))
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

                // On secondary taskbars without a clock/tray frame (common on Windows 10),
                // synthesize a 2px right-edge anchor so VoltDock sits neatly on the right side.
                if (tray.IsEmpty && band.IsSecondaryTaskbar)
                {
                    tray = new Rectangle(band.BandBounds.Right - 2, band.BandBounds.Top, 2, band.BandBounds.Height);
                }

                if (!tray.IsEmpty && rightWidgets.Count > 0)
                {
                    double dpi = WindowNative.GetDpiScale(band.TaskbarHandle);
                    int snapGapPx = Math.Max(36, (int)Math.Round(40 * dpi));
                    tray = ExpandTrayWithRightWidgets(band.BandBounds, tray, rightWidgets, snapGapPx);
                }

                System.Drawing.Point? slot = ComputeDockPosition(
                    band.BandBounds,
                    tray,
                    occupied,
                    widgetSize,
                    marginPx,
                    horizontalOffsetPx,
                    allowEmptyOccupied: band.IsSecondaryTaskbar);
                return new TaskbarBandSnapshot(band.TaskbarHandle, band.BandBounds, band.TrayBounds, slot, band.IsSecondaryTaskbar, horizontalOffsetPx);
            }
            catch
            {
                return new TaskbarBandSnapshot(band.TaskbarHandle, band.BandBounds, band.TrayBounds, null, band.IsSecondaryTaskbar, horizontalOffsetPx);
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
                || child.ClassName.Equals("ClockButton", StringComparison.OrdinalIgnoreCase)
                || child.ParentClassName.Equals("TrayNotifyWnd", StringComparison.OrdinalIgnoreCase)
                || child.ParentClassName.Equals("ReBarWindow32", StringComparison.OrdinalIgnoreCase);

            isRightWidget = inRightHalf && (isKnownRightClass
                || child.ParentClassName.Equals("Shell_TrayWnd", StringComparison.OrdinalIgnoreCase)
                || child.ParentClassName.Equals("Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase));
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
            int marginPx,
            int horizontalOffsetPx = 0,
            bool allowEmptyOccupied = false)
        {
            if (!IsValidTrayArea(band, tray) || widgetSize.Height > band.Height)
            {
                return null;
            }

            int trayLeft = tray.Left;
            int rightMostOccupied = band.Left;
            int y = band.Top + (band.Height - widgetSize.Height) / 2;
            var corridor = new Rectangle(band.Left, y, Math.Max(0, trayLeft - band.Left), widgetSize.Height);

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
            if ((!sawAnyOccupied && !allowEmptyOccupied) || candidateX < rightMostOccupied + marginPx)
            {
                return null;
            }

            if (horizontalOffsetPx != 0)
            {
                int minSafeX = Math.Max(band.Left + 8, rightMostOccupied + Math.Max(2, marginPx / 2));
                int maxSafeX = band.Right - widgetSize.Width - 4;
                if (minSafeX <= maxSafeX)
                {
                    candidateX = Math.Clamp(candidateX + horizontalOffsetPx, minSafeX, maxSafeX);
                }
            }

            return new System.Drawing.Point(candidateX, y);
        }

        public static System.Drawing.Point? ComputeOptimisticInlinePosition(
            TaskbarBandSnapshot currentBand,
            TaskbarBandSnapshot previousSnapshot,
            System.Drawing.Size previousStripSize,
            System.Drawing.Size currentStripSize,
            int marginPx,
            int targetOffsetPx)
        {
            if (previousSnapshot.DockPosition == null
                || currentBand.TaskbarHandle != previousSnapshot.TaskbarHandle
                || currentBand.BandBounds != previousSnapshot.BandBounds
                || currentStripSize.Height > currentBand.BandBounds.Height)
            {
                return null;
            }

            int prevW = previousStripSize.Width > 0 ? previousStripSize.Width : currentStripSize.Width;
            int widthDelta = currentStripSize.Width - prevW;
            int offsetDelta = targetOffsetPx - previousSnapshot.AppliedOffsetPx;
            int trayDelta = (currentBand.TrayBounds.Width > 0 && previousSnapshot.TrayBounds.Width > 0)
                ? currentBand.TrayBounds.Left - previousSnapshot.TrayBounds.Left
                : 0;

            int minX = currentBand.BandBounds.Left + 8;
            int maxX = targetOffsetPx > 0
                ? currentBand.BandBounds.Right - currentStripSize.Width - 4
                : (currentBand.TrayBounds.Width > 0
                    ? currentBand.TrayBounds.Left - marginPx - currentStripSize.Width
                    : currentBand.BandBounds.Right - marginPx - currentStripSize.Width);

            if (maxX < minX)
            {
                return null;
            }

            int desiredX = previousSnapshot.DockPosition.Value.X + trayDelta - widthDelta + offsetDelta;
            int clampedX = Math.Clamp(desiredX, minX, maxX);
            int y = currentBand.BandBounds.Top + (currentBand.BandBounds.Height - currentStripSize.Height) / 2;
            return new System.Drawing.Point(clampedX, y);
        }
    }
}
