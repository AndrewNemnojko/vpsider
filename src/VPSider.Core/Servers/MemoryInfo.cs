namespace VPSider.Core.Servers;

public sealed record MemoryInfo(
    long TotalBytes,
    long UsedBytes,
    long AvailableBytes,
    long SwapTotalBytes,
    long SwapUsedBytes);
