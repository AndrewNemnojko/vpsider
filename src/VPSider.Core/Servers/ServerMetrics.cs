namespace VPSider.Core.Servers;

public sealed record ServerMetrics(
    DateTimeOffset CollectedAt,
    double CpuUsagePercent,
    TimeSpan Uptime,
    MemoryInfo Memory,
    FilesystemInfo RootFilesystem);
