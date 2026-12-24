using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Connections.UseCases;
using VPSider.Application.Servers.UseCases;
using VPSider.Core.Connections;
using VPSider.Core.Servers;
using VPSider.Terminal.Rendering;

namespace VPSider.Cli.Commands;

public sealed class ServerCommands
{
    private readonly GetConnectionProfile _getProfile;
    private readonly GetServerOverview _getOverview;
    private readonly SshConnectionService _sshConnection;

    public ServerCommands(
        GetConnectionProfile getProfile,
        GetServerOverview getOverview,
        SshConnectionService sshConnection)
    {
        _getProfile = getProfile;
        _getOverview = getOverview;
        _sshConnection = sshConnection;
    }

    public async Task<int> ExecuteAsync(
        string[] args,
        CancellationToken cancellationToken = default)
    {
        if (args.Length != 3 ||
            !string.Equals(args[1], "info", StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParse(args[2], out var profileId))
        {
            ShowHelp();
            return 1;
        }

        var profile = await _getProfile.ExecuteAsync(
            profileId,
            cancellationToken);

        if (profile is null)
        {
            Console.WriteLine("Connection profile not found.");
            return 1;
        }

        var width = GetTerminalWidth();

        foreach (var line in TerminalHeader.GetLines(width))
            Console.WriteLine(line);

        Console.WriteLine(
            TerminalHeader.GetNavigationRow(width, "Server information", profile.Name));
        Console.WriteLine();
        try
        {
            var session = await ConnectWithSpinnerAsync(
                profile,
                cancellationToken);

            Console.WriteLine();
            Console.WriteLine("SSH connection established.");

            var overview = await _getOverview.ExecuteAsync(
                session,
                cancellationToken);

            PrintOverview(profile, overview);

            Console.WriteLine();
            Console.WriteLine(
                $"SSH session: {(session.IsConnected ? "ACTIVE" : "DISCONNECTED")}");

            return 0;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            Console.WriteLine();
            Console.WriteLine($"Operation failed: {exception.Message}");

            return 1;
        }
    }

    private static void PrintOverview(
        ConnectionProfile profile,
        ServerOverview overview)
    {
        Console.WriteLine();
        Console.WriteLine("SERVER INFORMATION");
        Console.WriteLine(new string('=', 55));

        Console.WriteLine($"Name:           {profile.Name}");
        Console.WriteLine($"Host:           {profile.Host}");
        Console.WriteLine($"Hostname:       {overview.Hostname}");

        Console.WriteLine();
        Console.WriteLine("OPERATING SYSTEM");
        Console.WriteLine(new string('-', 55));

        var os = overview.OperatingSystem;

        Console.WriteLine($"Distribution:   {os.Name}");
        Console.WriteLine($"Version:        {os.Version}");
        Console.WriteLine($"Codename:       {os.Codename ?? "Unknown"}");
        Console.WriteLine($"Kernel:         {overview.Kernel}");
        Console.WriteLine($"Architecture:   {overview.Architecture}");
        Console.WriteLine($"Uptime:         {FormatUptime(overview.Uptime)}");

        Console.WriteLine();
        Console.WriteLine("CPU");
        Console.WriteLine(new string('-', 55));

        Console.WriteLine($"Cores:          {overview.Cpu.LogicalCores}");
        Console.WriteLine($"Model:          {overview.Cpu.Model ?? "Unknown"}");

        Console.WriteLine();
        Console.WriteLine("MEMORY");
        Console.WriteLine(new string('-', 55));

        Console.WriteLine($"Total:          {FormatBytes(overview.Memory.TotalBytes)}");
        Console.WriteLine($"Used:           {FormatBytes(overview.Memory.UsedBytes)}");
        Console.WriteLine($"Available:      {FormatBytes(overview.Memory.AvailableBytes)}");
        Console.WriteLine($"Swap total:     {FormatBytes(overview.Memory.SwapTotalBytes)}");
        Console.WriteLine($"Swap used:      {FormatBytes(overview.Memory.SwapUsedBytes)}");

        Console.WriteLine();
        Console.WriteLine("ROOT FILESYSTEM");
        Console.WriteLine(new string('-', 55));

        var disk = overview.RootFilesystem;

        Console.WriteLine($"Device:         {disk.Device}");
        Console.WriteLine($"Mount point:    {disk.MountPoint}");
        Console.WriteLine($"Total:          {FormatBytes(disk.TotalBytes)}");
        Console.WriteLine($"Used:           {FormatBytes(disk.UsedBytes)}");
        Console.WriteLine($"Available:      {FormatBytes(disk.AvailableBytes)}");
        Console.WriteLine($"Usage:          {disk.UsedPercent:F1}%");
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

    private static void ShowHelp()
    {
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  vpsider server info <profile-id>");
    }

    private static int GetTerminalWidth()
    {
        try
        {
            return Math.Clamp(Console.WindowWidth - 2, 20, 240);
        }
        catch (IOException)
        {
            return 78;
        }
    }

    private async Task<IServerSession> ConnectWithSpinnerAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken)
    {
        var connectionTask = _sshConnection.ConnectAsync(
            profile,
            cancellationToken);
        string[] frames = ["/", "\\", "-"];
        var frame = 0;

        try
        {
            while (!connectionTask.IsCompleted)
            {
                Console.Write(
                    $"\r\u001b[2KConnecting to \"{profile.Name}\" {frames[frame++ % frames.Length]}");

                await Task.WhenAny(
                    connectionTask,
                    Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken));
            }

            return await connectionTask;
        }
        finally
        {
            Console.Write("\r\u001b[2K");
        }
    }
}
