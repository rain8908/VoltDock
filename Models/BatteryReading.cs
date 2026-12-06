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

    public enum AppLanguage
    {
        Auto = 0,
        ZhCn = 1,
        ZhTw = 2,
        En = 3,
        Ja = 4
    }

    public enum AlertDeliveryMode
    {
        ThemeToast = 0,
        WindowsNotification = 1,
        Both = 2
    }

    public sealed class BatteryReading
    {
        public string Id { get; }
        public string Name { get; }
        public string RawName { get; }
        public string Brand { get; }
        public string ProtocolName { get; }
        public DeviceKind Kind { get; }
        public DeviceKind RawKind { get; }
        public int? Percent { get; }
        public bool IsCharging { get; }
        public bool IsEstimated { get; }
        public bool IsOfflineCached { get; }
        public string StatusText { get; }
        public string LinkText { get; }
        public DateTime? UpdatedAt { get; }
        public DateTime? LastSeenUtc { get; }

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
            : this(
                id: id,
                name: name,
                rawName: name,
                brand: brand,
                protocolName: protocolName,
                kind: kind,
                rawKind: kind,
                percent: percent,
                isCharging: isCharging,
                isEstimated: isEstimated,
                isOfflineCached: false,
                statusText: statusText,
                linkText: linkText,
                updatedAt: (percent.HasValue && fresh) ? DateTime.Now : null,
                lastSeenUtc: percent.HasValue ? DateTime.UtcNow : null)
        {
        }

        private BatteryReading(
            string id,
            string name,
            string rawName,
            string brand,
            string protocolName,
            DeviceKind kind,
            DeviceKind rawKind,
            int? percent,
            bool isCharging,
            bool isEstimated,
            bool isOfflineCached,
            string statusText,
            string linkText,
            DateTime? updatedAt,
            DateTime? lastSeenUtc)
        {
            Id = id;
            RawName = string.IsNullOrWhiteSpace(rawName) ? "无线外设" : rawName.Trim();
            Name = string.IsNullOrWhiteSpace(name) ? RawName : name.Trim();
            Brand = string.IsNullOrWhiteSpace(brand) ? "外设" : brand.Trim();
            ProtocolName = string.IsNullOrWhiteSpace(protocolName) ? Brand : protocolName.Trim();
            RawKind = rawKind;
            Kind = kind;
            Percent = percent.HasValue ? Math.Clamp(percent.Value, 0, 100) : null;
            IsCharging = !isOfflineCached && isCharging;
            IsEstimated = isEstimated;
            IsOfflineCached = isOfflineCached;
            StatusText = statusText;
            LinkText = linkText;
            UpdatedAt = updatedAt;
            LastSeenUtc = lastSeenUtc;
        }

        public BatteryReading WithOverrides(string? alias, DeviceKind? kindOverride, string? statusOverride = null)
        {
            string effectiveName = !string.IsNullOrWhiteSpace(alias) ? alias.Trim() : RawName;
            DeviceKind effectiveKind = kindOverride ?? RawKind;
            string effectiveStatus = statusOverride ?? StatusText;

            if (string.Equals(effectiveName, Name, StringComparison.Ordinal)
                && effectiveKind == Kind
                && string.Equals(effectiveStatus, StatusText, StringComparison.Ordinal))
            {
                return this;
            }

            return new BatteryReading(
                id: Id,
                name: effectiveName,
                rawName: RawName,
                brand: Brand,
                protocolName: ProtocolName,
                kind: effectiveKind,
                rawKind: RawKind,
                percent: Percent,
                isCharging: IsCharging,
                isEstimated: IsEstimated,
                isOfflineCached: IsOfflineCached,
                statusText: effectiveStatus,
                linkText: LinkText,
                updatedAt: UpdatedAt,
                lastSeenUtc: LastSeenUtc);
        }

        public static BatteryReading CreateOfflineCached(
            string id,
            string rawName,
            string? alias,
            string brand,
            string protocolName,
            DeviceKind rawKind,
            DeviceKind? kindOverride,
            int percent,
            bool isEstimated,
            string linkText,
            DateTime lastSeenUtc,
            string offlineStatusText)
        {
            return new BatteryReading(
                id: id,
                name: !string.IsNullOrWhiteSpace(alias) ? alias.Trim() : rawName,
                rawName: rawName,
                brand: brand,
                protocolName: protocolName,
                kind: kindOverride ?? rawKind,
                rawKind: rawKind,
                percent: percent,
                isCharging: false,
                isEstimated: isEstimated,
                isOfflineCached: true,
                statusText: offlineStatusText,
                linkText: linkText,
                updatedAt: lastSeenUtc.ToLocalTime(),
                lastSeenUtc: lastSeenUtc);
        }
    }
}
