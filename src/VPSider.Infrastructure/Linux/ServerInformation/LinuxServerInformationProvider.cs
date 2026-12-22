using System.Globalization;

using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Servers.Abstractions;
using VPSider.Core.Servers;

namespace VPSider.Infrastructure.Linux.ServerInformation;

public sealed class LinuxServerInformationProvider : IServerInformationProvider
{
    private static readonly TimeSpan CommandTimeout =
        TimeSpan.FromSeconds(10);

    public async Task<ServerOverview> GetOverviewAsync(
        IServerSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (!session.IsConnected)
        {
            throw new InvalidOperationException(
                "SSH session is not connected.");
        }

        var hostname = await ExecuteRequiredAsync(
            session, "hostname", cancellationToken);

        var osRelease = await ExecuteRequiredAsync(
            session,
            "grep -E '^(ID|NAME|VERSION_ID|VERSION_CODENAME)=' /etc/os-release",
            cancellationToken);

        var kernelInfo = await ExecuteRequiredAsync(
            session, "uname -r; uname -m", cancellationToken);

        var uptimeOutput = await ExecuteRequiredAsync(
            session, "cut -d' ' -f1 /proc/uptime", cancellationToken);

        var cpuCoresOutput = await ExecuteRequiredAsync(
            session, "nproc", cancellationToken);

        var cpuModelOutput = await ExecuteRequiredAsync(
            session,
            "awk -F ': ' '/^(model name|Hardware|Model)[[:space:]]*:/ { print $2; exit }' /proc/cpuinfo",
            cancellationToken);

        var memoryOutput = await ExecuteRequiredAsync(
            session,
            "awk '/^MemTotal:/ { mt=$2 } /^MemAvailable:/ { ma=$2 } /^SwapTotal:/ { st=$2 } /^SwapFree:/ { sf=$2 } END { if (mt == \"\" || ma == \"\" || st == \"\" || sf == \"\") exit 1; printf \"%.0f %.0f %.0f %.0f\\n\", mt, ma, st, sf }' /proc/meminfo",
            cancellationToken);

        var filesystemOutput = await ExecuteRequiredAsync(
            session,
            "df -P -B1 / | tail -n 1",
            cancellationToken);

        var os = ParseOperatingSystem(osRelease);
        var kernel = ParseKernel(kernelInfo);
        var uptime = ParseUptime(uptimeOutput);
        var cpu = ParseCpu(cpuCoresOutput, cpuModelOutput);
        var memory = ParseMemory(memoryOutput);
        var filesystem = ParseFilesystem(filesystemOutput);

        return new ServerOverview(
            hostname,
            os,
            kernel.Kernel,
            kernel.Architecture,
            uptime,
            cpu,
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
                $"Remote command returned empty output: {command}");
        }

        return result.StandardOutput.Trim();
    }

    private static OperatingSystemInfo ParseOperatingSystem(string output)
    {
        var values = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = line.IndexOf('=');

            if (separator <= 0)
                continue;

            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();

            if (value.Length >= 2 &&
                value[0] == '"' &&
                value[^1] == '"')
            {
                value = value[1..^1]
                    .Replace("\\\"", "\"")
                    .Replace("\\\\", "\\");
            }

            values[key] = value;
        }

        var id = GetRequiredValue(values, "ID");
        var name = GetRequiredValue(values, "NAME");
        var version = GetRequiredValue(values, "VERSION_ID");

        values.TryGetValue("VERSION_CODENAME", out var codename);

        return new OperatingSystemInfo(
            id,
            name,
            version,
            codename);
    }

    private static (string Kernel, string Architecture) ParseKernel(
        string output)
    {
        var lines = output.Split(
            '\n',
            StringSplitOptions.RemoveEmptyEntries |
            StringSplitOptions.TrimEntries);

        if (lines.Length < 2)
        {
            throw new InvalidDataException(
                "Unable to parse kernel information.");
        }

        return (lines[0], lines[1]);
    }

    private static TimeSpan ParseUptime(string output)
    {
        if (!double.TryParse(
            output,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var seconds) || seconds < 0)
        {
            throw new InvalidDataException("Invalid uptime value.");
        }

        return TimeSpan.FromSeconds(seconds);
    }

    private static CpuInfo ParseCpu(
        string coresOutput,
        string modelOutput)
    {
        if (!int.TryParse(
            coresOutput,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var cores) || cores <= 0)
        {
            throw new InvalidDataException("Invalid CPU core count.");
        }

        return new CpuInfo(
            cores,
            string.IsNullOrWhiteSpace(modelOutput)
                ? null
                : modelOutput.Trim());
    }

    private static MemoryInfo ParseMemory(string output)
    {
        var values = output.Split(
            new[] { ' ', '\t', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries);

        if (values.Length != 4)
        {
            throw new InvalidDataException(
                "Unable to parse memory information.");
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
        var values = output.Split(
            new[] { ' ', '\t' },
            StringSplitOptions.RemoveEmptyEntries);

        if (values.Length < 6)
        {
            throw new InvalidDataException(
                "Unable to parse filesystem information.");
        }

        var total = ParseLong(values[1]);
        var used = ParseLong(values[2]);
        var available = ParseLong(values[3]);

        if (total < 0 || used < 0 || available < 0 ||
            used > total || available > total)
        {
            throw new InvalidDataException(
                "Invalid filesystem statistics.");
        }

        if (!double.TryParse(
            values[4].TrimEnd('%'),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var usedPercent))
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
            usedPercent);
    }

    private static string GetRequiredValue(
        IReadOnlyDictionary<string, string> values,
        string key)
    {
        if (!values.TryGetValue(key, out var value) ||
            string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidDataException(
                $"Missing operating system property: {key}");
        }

        return value;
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
}

