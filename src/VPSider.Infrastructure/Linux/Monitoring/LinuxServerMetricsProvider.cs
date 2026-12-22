using System.Globalization;

using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Servers.Abstractions;
using VPSider.Core.Servers;

namespace VPSider.Infrastructure.Linux.Monitoring;

public sealed class LinuxServerMetricsProvider : IServerMetricsProvider
{
    private static readonly TimeSpan CommandTimeout =
        TimeSpan.FromSeconds(10);

    private const string MemoryCommand =
        "awk '/^MemTotal:/ {t=$2} /^MemAvailable:/ {a=$2} /^SwapTotal:/ {st=$2} /^SwapFree:/ {sf=$2} END {if (t==\"\" || a==\"\") exit 1; if (st==\"\") st=0; if (sf==\"\") sf=0; printf \"%.0f %.0f %.0f %.0f\\n\", t,a,st,sf}' /proc/meminfo";

    private const string FilesystemCommand =
        "df -P -B1 / | awk 'NR==2 {print $1, $2, $3, $4, $5, $6}'";

    public async Task<ServerMetrics> GetMetricsAsync(
        IServerSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (!session.IsConnected)
        {
            throw new InvalidOperationException(
                "SSH session is not connected.");
        }

        // Measure CPU using two snapshots separated by one second.
        var firstCpu = ParseCpuCounters(
            await ExecuteRequiredAsync(
                session, "cat /proc/stat", cancellationToken));

        await Task.Delay(
            TimeSpan.FromSeconds(1),
            cancellationToken);

        var secondCpu = ParseCpuCounters(
            await ExecuteRequiredAsync(
                session, "cat /proc/stat", cancellationToken));

        var cpuUsage = CalculateCpuUsage(firstCpu, secondCpu);

        var memory = ParseMemory(
            await ExecuteRequiredAsync(
                session, MemoryCommand, cancellationToken));

        var filesystem = ParseFilesystem(
            await ExecuteRequiredAsync(
                session, FilesystemCommand, cancellationToken));

        var uptime = ParseUptime(
            await ExecuteRequiredAsync(
                session, "cat /proc/uptime", cancellationToken));

        return new ServerMetrics(
            DateTimeOffset.UtcNow,
            cpuUsage,
            uptime,
            memory,
            filesystem);
    }

    private static async Task<string> ExecuteRequiredAsync(
        IServerSession session,
        string command,
        CancellationToken cancellationToken)
    {
        var result = await session.Commands.ExecuteAsync(
            command,
            CommandTimeout,
            cancellationToken);

        if (!result.Success)
        {
            throw new InvalidOperationException(
                $"Remote command failed: {command}. " +
                $"Exit code: {result.ExitCode}. " +
                $"Error: {result.StandardError}");
        }

        if (string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            throw new InvalidDataException(
                $"Empty output received from command: {command}");
        }

        return result.StandardOutput.Trim();
    }

    private static CpuCounters ParseCpuCounters(string output)
    {
        var line = output.Split(
                '\n',
                StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(value =>
                value.StartsWith("cpu ", StringComparison.Ordinal));

        if (line is null)
        {
            throw new InvalidDataException(
                "CPU statistics were not found in /proc/stat.");
        }

        var parts = line.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length < 9)
        {
            throw new InvalidDataException(
                "Invalid CPU statistics format.");
        }

        var counters = parts
            .Skip(1)
            .Take(8)
            .Select(ParseLong)
            .ToArray();

        var total = counters.Aggregate(
            0L,
            (current, value) => checked(current + value));

        var idle = checked(counters[3] + counters[4]);

        return new CpuCounters(total, idle);
    }

    private static double CalculateCpuUsage(
        CpuCounters previous,
        CpuCounters current)
    {
        var totalDelta = current.Total - previous.Total;
        var idleDelta = current.Idle - previous.Idle;

        if (totalDelta <= 0 ||
            idleDelta < 0 ||
            idleDelta > totalDelta)
        {
            throw new InvalidDataException(
                "Unable to calculate CPU usage from the received samples.");
        }

        var usage = (totalDelta - idleDelta)
            / (double)totalDelta
            * 100.0;

        return Math.Clamp(usage, 0.0, 100.0);
    }

    private static MemoryInfo ParseMemory(string output)
    {
        var values = SplitValues(output);

        if (values.Length != 4)
        {
            throw new InvalidDataException(
                "Invalid memory statistics format.");
        }

        var totalKb = ParseLong(values[0]);
        var availableKb = ParseLong(values[1]);
        var swapTotalKb = ParseLong(values[2]);
        var swapFreeKb = ParseLong(values[3]);

        if (availableKb > totalKb || swapFreeKb > swapTotalKb)
        {
            throw new InvalidDataException(
                "Invalid memory statistics.");
        }

        var total = checked(totalKb * 1024);
        var available = checked(availableKb * 1024);
        var swapTotal = checked(swapTotalKb * 1024);
        var swapFree = checked(swapFreeKb * 1024);

        return new MemoryInfo(
            total,
            total - available,
            available,
            swapTotal,
            swapTotal - swapFree);
    }

    private static FilesystemInfo ParseFilesystem(string output)
    {
        var values = SplitValues(output);

        if (values.Length < 6)
        {
            throw new InvalidDataException(
                "Invalid filesystem statistics format.");
        }

        var total = ParseLong(values[1]);
        var used = ParseLong(values[2]);
        var available = ParseLong(values[3]);

        if (total <= 0 ||
            used > total ||
            available > total)
        {
            throw new InvalidDataException(
                "Invalid filesystem capacity.");
        }

        if (!double.TryParse(
            values[4].TrimEnd('%'),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var percentage))
        {
            throw new InvalidDataException(
                "Invalid filesystem usage percentage.");
        }

        return new FilesystemInfo(
            values[0],
            values[^1],
            total,
            used,
            available,
            percentage);
    }

    private static TimeSpan ParseUptime(string output)
    {
        var value = SplitValues(output)[0];

        if (!double.TryParse(
            value,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var seconds) || seconds < 0)
        {
            throw new InvalidDataException(
                "Invalid uptime value.");
        }

        return TimeSpan.FromSeconds(seconds);
    }

    private static string[] SplitValues(string value)
    {
        return value.Split(
            new[] { ' ', '\t', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries);
    }

    private static long ParseLong(string value)
    {
        if (!long.TryParse(
            value,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var result) || result < 0)
        {
            throw new InvalidDataException(
                $"Invalid numeric value: {value}");
        }

        return result;
    }

    private sealed record CpuCounters(long Total, long Idle);
}
