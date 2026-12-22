using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Connections.UseCases;
using VPSider.Application.Servers.UseCases;
using VPSider.Core.Connections;
using VPSider.Terminal.Monitoring;
using VPSider.Terminal.Rendering;

namespace VPSider.Cli.Commands;

public sealed class ServerMonitorCommands
{
    private readonly GetConnectionProfile _getProfile;
    private readonly GetServerOverview _getOverview;
    private readonly GetServerMetrics _getMetrics;

    private readonly SshConnectionService _sshConnection;
    private readonly ServerDashboardRenderer _renderer;

    public ServerMonitorCommands(
        GetConnectionProfile getProfile,
        GetServerOverview getOverview,
        GetServerMetrics getMetrics,
        SshConnectionService sshConnection,
        ServerDashboardRenderer renderer)
    {
        _getProfile = getProfile;
        _getOverview = getOverview;
        _getMetrics = getMetrics;
        _sshConnection = sshConnection;
        _renderer = renderer;
    }

    public async Task<int> ExecuteAsync(
        string[] args,
        CancellationToken cancellationToken = default)
    {
        if (args.Length != 3 ||
            !Guid.TryParse(args[2], out var profileId))
        {
            Console.WriteLine(
                "Usage: vpsider server monitor <profile-id>");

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

        Console.WriteLine($"Connecting to {profile.Name}...");

        var session = await _sshConnection.ConnectAsync(
            profile,
            cancellationToken);

        await using (session)
        {
            Console.WriteLine("SSH connection established.");
            Console.WriteLine("Collecting server information...");

            var overview = await _getOverview.ExecuteAsync(
                session,
                cancellationToken);

            Console.WriteLine("Starting live monitor...");

            Console.Write("\u001b[2J\u001b[?25l");

            var cpuAverage = new MovingAverage(5);

            try
            {
                var frame = 0;

                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (!session.IsConnected)
                    {
                        throw new InvalidOperationException(
                            "SSH connection was lost.");
                    }

                    var metrics = await _getMetrics.ExecuteAsync(
                        session,
                        cancellationToken);

                    var smoothedCpuUsage = cpuAverage.Add(
                        metrics.CpuUsagePercent);

                    var displayMetrics = metrics with
                    {
                        CpuUsagePercent = smoothedCpuUsage
                    };

                    var output = _renderer.Render(
                        profile.Name,
                        overview,
                        displayMetrics,
                        frame++,
                        cpuAverage.Count);

                    Console.Write($"\u001b[H{output}\u001b[J");

                    if (!Console.IsInputRedirected &&
                        Console.KeyAvailable)
                    {
                        var key = Console.ReadKey(intercept: true);

                        if (key.Key is ConsoleKey.Q or ConsoleKey.Escape)
                            break;
                    }

                    await Task.Delay(
                        TimeSpan.FromMilliseconds(300),
                        cancellationToken);
                }
            }
            finally
            {
                Console.Write("\u001b[0m\u001b[?25h");
                Console.WriteLine();
                Console.WriteLine("Dashboard closed.");
            }
        }

        return 0;
    }
}
