namespace VPSider.Core.Servers;

public sealed record ServerOverview(
    string Hostname,
    OperatingSystemInfo OperatingSystem,
    string Kernel,
    string Architecture,
    TimeSpan Uptime,
    CpuInfo Cpu,
    MemoryInfo Memory,
    FilesystemInfo RootFilesystem);
