using System;

namespace VoltDock.Models
{
    public enum DeviceKind
    {
        Generic,
        Mouse,
        Keyboard,
        Headset,
        Gamepad,
        Laptop
    }

    public enum DockMode
    {
        TaskbarInline = 0,
        AboveTaskbar = 1,
        TrayOnly = 2
    }

    public enum UiTheme
    {
        Obsidian = 0,
        Telemetry = 1,
        Studio = 2
    }

    public sealed class BatteryReading
    {
        public string Id { get; }
        public string Name { get; }
        public string Brand { get; }
        public string ProtocolName { get; }
        public DeviceKind Kind { get; }
        public int? Percent { get; }
        public bool IsCharging { get; }
        public bool IsEstimated { get; }
        public string StatusText { get; }
        public string LinkText { get; }
        public DateTime? UpdatedAt { get; }

        public static readonly BatteryReading Empty = new BatteryReading(
            id: string.Empty,
            name: "暂无设备",
            brand: "—",
            protocolName: "—",
            kind: DeviceKind.Generic,
            percent: null,
            isCharging: false,
            isEstimated: false,
            statusText: "未检测到外设",
            linkText: "—",
            fresh: false);

        public string DisplayPercent => Percent.HasValue ? $"{Percent.Value}%" : "—";

        public BatteryReading(
            string id,
            string name,
            string brand,
            string protocolName,
            DeviceKind kind,
            int? percent,
            bool isCharging,
            bool isEstimated,
            string statusText,
            string linkText,
            bool fresh = true)
        {
            Id = id;
            Name = string.IsNullOrWhiteSpace(name) ? "无线外设" : name.Trim();
            Brand = string.IsNullOrWhiteSpace(brand) ? "外设" : brand.Trim();
            ProtocolName = string.IsNullOrWhiteSpace(protocolName) ? Brand : protocolName.Trim();
            Kind = kind;
            Percent = percent.HasValue ? Math.Clamp(percent.Value, 0, 100) : null;
            IsCharging = isCharging;
            IsEstimated = isEstimated;
            StatusText = statusText;
            LinkText = linkText;
            UpdatedAt = (Percent.HasValue && fresh) ? DateTime.Now : null;
        }
    }
}
