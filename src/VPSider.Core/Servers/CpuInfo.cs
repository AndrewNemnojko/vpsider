namespace VPSider.Core.Servers;

public sealed record CpuInfo(
    int LogicalCores,
    string? Model);
