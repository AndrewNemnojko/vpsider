namespace VPSider.Core.Servers;

public sealed record FilesystemInfo(
    string Device,
    string MountPoint,
    long TotalBytes,
    long UsedBytes,
    long AvailableBytes,
    double UsedPercent);
