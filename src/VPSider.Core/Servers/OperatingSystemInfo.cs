namespace VPSider.Core.Servers;

public sealed record OperatingSystemInfo(
    string Id,
    string Name,
    string Version,
    string? Codename);
