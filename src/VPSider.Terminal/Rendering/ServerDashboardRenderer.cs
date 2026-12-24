using System.Text;
using System.Text.RegularExpressions;

using VPSider.Core.Connections;
using VPSider.Core.Servers;

namespace VPSider.Terminal.Rendering;

public sealed class ServerDashboardRenderer
{
    private const string Reset = "\u001b[0m";
    private const string Accent = "\u001b[38;5;51m";
    private const string Gray = "\u001b[38;5;245m";
    private const string Green = "\u001b[38;5;82m";
    private const string Yellow = "\u001b[38;5;220m";
    private const string Red = "\u001b[38;5;196m";
    private const string Selected = "\u001b[30;47m";

    private static readonly Regex AnsiEscape =
        new(@"\u001b\[[0-?]*[ -/]*[@-~]", RegexOptions.Compiled);

    private static readonly string[] SpinnerFrames = ["|", "/", "-", "\\"];
    private static readonly string[] Actions = ["Settings", "Packages", "Docker Runtime", "Access", "Apply preset"];

    public int ActionCount => Actions.Length;

    public string Render(
        ConnectionProfile profile,
        ServerOverview overview,
        ServerMetrics metrics,
        int animationFrame,
        int selectedAction)
    {
        var width = GetTerminalWidth();
        var spinner = SpinnerFrames[animationFrame % SpinnerFrames.Length];
        var memoryPercent = CalculatePercent(
            metrics.Memory.UsedBytes,
            metrics.Memory.TotalBytes);
        var diskPercent = Math.Clamp(metrics.RootFilesystem.UsedPercent, 0, 100);

        var builder = new StringBuilder();

        foreach (var line in TerminalHeader.GetLines(width))
            builder.AppendLine(line);

        AppendLine(builder, TerminalHeader.GetNavigationRow(width, string.Empty, profile.Name), width);

        AppendLine(
            builder,
            $"IP: {profile.Host}:{profile.Port}  |  Login: {profile.Username}  |  SSH: {GetAuthenticationName(profile)}  |  {Green}{spinner} LIVE{Reset}",
            width);

        builder.AppendLine();
        AppendLine(builder, $"{Gray}{new string('─', width)}{Reset}", width);
        AppendLine(builder, $"{Accent}MAIN INFO{Reset}", width);

        var systemRow =
            $"OS: {overview.OperatingSystem.Name} {overview.OperatingSystem.Version}  |  CPU {UsageColor(metrics.CpuUsagePercent)}{BuildBar(metrics.CpuUsagePercent)}{Reset} {metrics.CpuUsagePercent:F0}%  |  RAM {UsageColor(memoryPercent)}{BuildBar(memoryPercent)}{Reset} {memoryPercent:F0}%";
        AppendLine(builder, systemRow, width);

        builder.AppendLine();

        var diskRow =
            $"Disk {UsageColor(diskPercent)}{BuildBar(diskPercent)}{Reset} {diskPercent:F0}% ({FormatBytes(metrics.RootFilesystem.UsedBytes)}/{FormatBytes(metrics.RootFilesystem.TotalBytes)})  |  Uptime: {FormatUptime(metrics.Uptime)}";
        AppendLine(builder, diskRow, width);

        builder.AppendLine();
        AppendLine(builder, $"{Gray}{new string('─', width)}{Reset}", width);
        builder.AppendLine();

        var actionBar = new StringBuilder();

        for (var index = 0; index < Actions.Length; index++)
        {
            if (index > 0)
                actionBar.Append($"  {Gray}|{Reset}  ");

            var action = index == selectedAction
                ? $"{Selected} {Actions[index]} {Reset}"
                : $"{Accent}{Actions[index]}{Reset}";

            actionBar.Append(action);
        }

        AppendLine(builder, actionBar.ToString(), width);
        AppendLine(
            builder,
            $"{Gray}← → Select action  ·  Enter Open  ·  Esc Back  ·  Updated {metrics.CollectedAt.LocalDateTime:HH:mm:ss}{Reset}",
            width);

        return builder.ToString();
    }

    private static string GetAuthenticationName(ConnectionProfile profile)
    {
        return profile.Authentication.Method switch
        {
            SshAuthenticationMethod.Password => "Password",
            SshAuthenticationMethod.PrivateKey => "Private key",
            SshAuthenticationMethod.Agent => "SSH Agent",
            _ => "Unknown"
        };
    }

    private static string BuildBar(double percentage, int width = 8)
    {
        var filled = (int)Math.Round(
            Math.Clamp(percentage, 0, 100) / 100.0 * width);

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

    private static int GetTerminalWidth()
    {
        try
        {
            return Math.Clamp(Console.WindowWidth - 1, 20, 240);
        }
        catch (IOException)
        {
            return 78;
        }
    }

    private static void AppendLine(StringBuilder builder, string line, int width)
    {
        builder.AppendLine(FitAnsi(line, width));
    }

    private static string FitAnsi(string line, int width)
    {
        var visible = AnsiEscape.Replace(line, string.Empty);

        return visible.Length <= width
            ? line
            : visible[..Math.Max(0, width - 1)] + "…";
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

        return $"{value:F1}{units[unit]}";
    }

    private static string FormatUptime(TimeSpan uptime)
    {
        return $"{(int)uptime.TotalDays}d {uptime.Hours}h";
    }
}
