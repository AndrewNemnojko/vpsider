using System.Text;

using VPSider.Core.Servers;

namespace VPSider.Terminal.Rendering;

public sealed class ServerDashboardRenderer
{
    private const string Reset = "\u001b[0m";
    private const string Purple = "\u001b[38;5;141m";
    private const string Gray = "\u001b[38;5;245m";
    private const string Green = "\u001b[38;5;82m";
    private const string Yellow = "\u001b[38;5;220m";
    private const string Red = "\u001b[38;5;196m";
    private const string Blue = "\u001b[38;5;75m";

    private static readonly string[] SpinnerFrames =
    [
        "|", "/", "-", "\\"
    ];

    public string Render(
        string profileName,
        ServerOverview overview,
        ServerMetrics metrics,
        int animationFrame,
        int cpuSampleCount)
    {
        var builder = new StringBuilder();

        var spinner = SpinnerFrames[
            Math.Abs(animationFrame % SpinnerFrames.Length)];

        var memoryPercent = CalculatePercent(
            metrics.Memory.UsedBytes,
            metrics.Memory.TotalBytes);

        var diskPercent = metrics.RootFilesystem.UsedPercent;

        builder.AppendLine($"{Purple}╭─ VPSIDER / SERVER MONITOR ─────────────────────────────╮{Reset}");
        builder.AppendLine($"│ {Green}{spinner} LIVE{Reset}  {profileName,-24} {Gray}{DateTime.Now:HH:mm:ss}{Reset} │");
        builder.AppendLine("╰───────────────────────────────────────────────────────╯");
        builder.AppendLine();

        builder.AppendLine($"{Purple}SERVER INFORMATION{Reset}");
        builder.AppendLine($"  Hostname:       {overview.Hostname}");
        builder.AppendLine($"  Operating Sys:  {overview.OperatingSystem.Name} {overview.OperatingSystem.Version}");
        builder.AppendLine($"  Kernel:         {overview.Kernel}");
        builder.AppendLine($"  Architecture:   {overview.Architecture}");
        builder.AppendLine($"  Uptime:         {FormatUptime(metrics.Uptime)}");
        builder.AppendLine();

        var cpuLabel = cpuSampleCount < 5
            ? $"Usage (SMA {cpuSampleCount}/5):"
            : "Usage (5-sample SMA):";

        builder.AppendLine($"{Purple}CPU{Reset}");
        builder.AppendLine($"  Model:          {overview.Cpu.Model ?? "Unknown"}");
        builder.AppendLine($"  Logical cores:  {overview.Cpu.LogicalCores}");
        builder.AppendLine(
            $"  {cpuLabel,-23}{UsageColor(metrics.CpuUsagePercent)}{metrics.CpuUsagePercent,5:F1}%{Reset}  " +
            $"{BuildBar(metrics.CpuUsagePercent)}");
        builder.AppendLine();

        builder.AppendLine($"{Purple}MEMORY{Reset}");
        builder.AppendLine(
            $"  Usage:          {Blue}{FormatBytes(metrics.Memory.UsedBytes)} / {FormatBytes(metrics.Memory.TotalBytes)}{Reset}");

        builder.AppendLine(
            $"  Available:      {FormatBytes(metrics.Memory.AvailableBytes)}");

        builder.AppendLine(
            $"  Usage:          {UsageColor(memoryPercent)}{memoryPercent,5:F1}%{Reset}  " +
            $"{BuildBar(memoryPercent)}");

        builder.AppendLine(
            $"  Swap:           {FormatBytes(metrics.Memory.SwapUsedBytes)} / {FormatBytes(metrics.Memory.SwapTotalBytes)}");

        builder.AppendLine();

        builder.AppendLine($"{Purple}ROOT FILESYSTEM{Reset}");
        builder.AppendLine(
            $"  Device:         {metrics.RootFilesystem.Device}");

        builder.AppendLine(
            $"  Mount point:    {metrics.RootFilesystem.MountPoint}");

        builder.AppendLine(
            $"  Usage:          {UsageColor(diskPercent)}{diskPercent,5:F1}%{Reset}  " +
            $"{BuildBar(diskPercent)}");

        builder.AppendLine(
            $"  Capacity:       {FormatBytes(metrics.RootFilesystem.UsedBytes)} / " +
            $"{FormatBytes(metrics.RootFilesystem.TotalBytes)}");

        builder.AppendLine(
            $"  Available:      {FormatBytes(metrics.RootFilesystem.AvailableBytes)}");

        builder.AppendLine();
        builder.AppendLine(
            $"{Gray}Last updated: {metrics.CollectedAt.LocalDateTime:HH:mm:ss}  |  Q: Disconnect{Reset}");

        return builder.ToString();
    }

    private static string BuildBar(double percentage, int width = 24)
    {
        var value = Math.Clamp(percentage, 0, 100);

        var filled = (int)Math.Round(
            value / 100.0 * width);

        return $"{new string('█', filled)}{new string('░', width - filled)}";
    }

    private static string UsageColor(double percentage)
    {
        if (percentage >= 90)
            return Red;

        if (percentage >= 70)
            return Yellow;

        return Green;
    }

    private static double CalculatePercent(long used, long total)
    {
        if (total <= 0)
            return 0;

        return Math.Clamp(used / (double)total * 100, 0, 100);
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KiB", "MiB", "GiB", "TiB"];

        double value = bytes;
        var unit = 0;

        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value:F2} {units[unit]}";
    }

    private static string FormatUptime(TimeSpan uptime)
    {
        return $"{(int)uptime.TotalDays}d " +
               $"{uptime.Hours}h {uptime.Minutes}m";
    }
}

