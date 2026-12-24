using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Connections.UseCases;
using VPSider.Application.Servers.UseCases;
using VPSider.Core.Connections;
using VPSider.Core.Servers;
using VPSider.Terminal.Monitoring;
using VPSider.Terminal.Navigation;
using VPSider.Terminal.Rendering;

namespace VPSider.Cli.Commands;

public sealed class ServerMonitorCommands
{
    private readonly GetConnectionProfile _getProfile;
    private readonly GetServerOverview _getOverview;
    private readonly GetServerMetrics _getMetrics;
    private readonly UpdateConnectionProfile _updateProfile;

    private readonly SshConnectionService _sshConnection;
    private readonly ServerDashboardRenderer _renderer;
    private readonly InteractiveMenu _menu;
    private readonly ConnectionCommands _connectionCommands;
    private readonly PackageManagerCommands _packageManager;
    private readonly DockerRuntimeCommands _dockerRuntime;
    private readonly SystemAccessCommands _systemAccess;

    public ServerMonitorCommands(
        GetConnectionProfile getProfile,
        GetServerOverview getOverview,
        GetServerMetrics getMetrics,
        UpdateConnectionProfile updateProfile,
        SshConnectionService sshConnection,
        ServerDashboardRenderer renderer,
        InteractiveMenu menu,
        ConnectionCommands connectionCommands,
        PackageManagerCommands packageManager,
        DockerRuntimeCommands dockerRuntime,
        SystemAccessCommands systemAccess)
    {
        _getProfile = getProfile;
        _getOverview = getOverview;
        _getMetrics = getMetrics;
        _updateProfile = updateProfile;
        _sshConnection = sshConnection;
        _renderer = renderer;
        _menu = menu;
        _connectionCommands = connectionCommands;
        _packageManager = packageManager;
        _dockerRuntime = dockerRuntime;
        _systemAccess = systemAccess;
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

        var session = await ConnectWithSpinnerAsync(
            profile,
            cancellationToken);

        Console.WriteLine();
        Console.WriteLine("Loading server information...");

        var overview = await _getOverview.ExecuteAsync(
            session,
            cancellationToken);

        Console.WriteLine("Loading live metrics...");
        Console.Write("\u001b[?25l");

        var cpuAverage = new MovingAverage(5);
        ServerMetrics currentMetrics;

        try
        {
            var frame = 0;
            var selectedAction = 0;
            currentMetrics = await _getMetrics.ExecuteAsync(
                session,
                cancellationToken);

            currentMetrics = currentMetrics with
            {
                CpuUsagePercent = cpuAverage.Add(currentMetrics.CpuUsagePercent)
            };

            _sshConnection.MarkUsed(profile.Id);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!session.IsConnected)
                {
                    throw new InvalidOperationException(
                        "SSH connection was lost.");
                }

                DrawFrame();

                using var sampleCancellation =
                    CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

                var sampleTask = _getMetrics.ExecuteAsync(
                    session,
                    sampleCancellation.Token);

                var goBack = false;
                var openAction = false;

                while (!sampleTask.IsCompleted)
                {
                    if (!Console.IsInputRedirected && Console.KeyAvailable)
                    {
                        var key = Console.ReadKey(intercept: true).Key;

                        if (key is ConsoleKey.Q or ConsoleKey.Escape or ConsoleKey.Backspace)
                        {
                            goBack = true;
                            break;
                        }

                        if (key is ConsoleKey.LeftArrow or ConsoleKey.A)
                        {
                            selectedAction = (selectedAction + _renderer.ActionCount - 1) % _renderer.ActionCount;
                            DrawFrame();
                        }
                        else if (key is ConsoleKey.RightArrow or ConsoleKey.D)
                        {
                            selectedAction = (selectedAction + 1) % _renderer.ActionCount;
                            DrawFrame();
                        }
                        else if (key == ConsoleKey.Enter)
                        {
                            openAction = true;
                            break;
                        }
                    }

                    await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken);
                }

                if (goBack || openAction)
                {
                    sampleCancellation.Cancel();

                    try
                    {
                        await sampleTask;
                    }
                    catch (OperationCanceledException)
                        when (sampleCancellation.IsCancellationRequested)
                    {
                    }

                    if (goBack)
                        break;

                    if (selectedAction == 0)
                    {
                        if (await ShowSettingsAsync(profile, cancellationToken))
                            break;

                        profile = await _getProfile.ExecuteAsync(
                            profile.Id,
                            cancellationToken) ?? profile;
                    }
                    else if (selectedAction == 1)
                    {
                        await _packageManager.ShowAsync(session, profile.Name, cancellationToken);
                    }
                    else if (selectedAction == 2)
                    {
                        await _dockerRuntime.ShowAsync(session, profile.Name, cancellationToken);
                    }
                    else if (selectedAction == 3)
                    {
                        await _systemAccess.ShowAsync(session, profile.Name, cancellationToken);
                    }
                    else
                    {
                        ShowUnavailable("Apply preset", "Preset application is not implemented yet.", profile.Name);
                    }

                    continue;
                }

                currentMetrics = await sampleTask;
                _sshConnection.MarkUsed(profile.Id);
                currentMetrics = currentMetrics with
                {
                    CpuUsagePercent = cpuAverage.Add(currentMetrics.CpuUsagePercent)
                };
            }

            void DrawFrame()
            {
                var output = _renderer.Render(
                    profile,
                    overview,
                    currentMetrics,
                    frame++,
                    selectedAction);

                Console.Write($"\u001b[2J\u001b[H{output}");
            }
        }
        finally
        {
            Console.Write("\u001b[0m\u001b[?25h");
            Console.WriteLine();
            Console.WriteLine("Dashboard closed.");
        }

        return 0;
    }

    private async Task<bool> ShowSettingsAsync(
        VPSider.Core.Connections.ConnectionProfile profile,
        CancellationToken cancellationToken)
    {
        var selected = _menu.Show(
            "Server settings",
            [
                new MenuOption("Remove server"),
                new MenuOption("Change SSH connection type"),
                new MenuOption("Change server name")
            ],
            $"{profile.Host}:{profile.Port}",
            profile.Name);

        switch (selected)
        {
            case 0:
                await _connectionCommands.ExecuteAsync(
                    ["connections", "remove", profile.Id.ToString()],
                    cancellationToken);

                if (await _getProfile.ExecuteAsync(profile.Id, cancellationToken) is null)
                {
                    await _sshConnection.CloseAsync(profile.Id, cancellationToken);
                    return true;
                }

                return false;

            case 1:
                return await ChangeAuthenticationAsync(profile, cancellationToken);

            case 2:
                await RenameServerAsync(profile, cancellationToken);
                break;
        }

        return false;
    }

    private async Task<IServerSession> ConnectWithSpinnerAsync(
        VPSider.Core.Connections.ConnectionProfile profile,
        CancellationToken cancellationToken)
    {
        RenderConnectionPage(profile);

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

    private static void RenderConnectionPage(
        VPSider.Core.Connections.ConnectionProfile profile)
    {
        Console.Clear();

        var width = 78;

        try
        {
            width = Math.Clamp(Console.WindowWidth - 2, 20, 240);
        }
        catch (IOException)
        {
        }

        foreach (var line in TerminalHeader.GetLines(width))
            Console.WriteLine(line);

        Console.WriteLine(
            TerminalHeader.GetNavigationRow(width, string.Empty, profile.Name));
        Console.WriteLine();
    }

    private async Task<bool> ChangeAuthenticationAsync(
        VPSider.Core.Connections.ConnectionProfile profile,
        CancellationToken cancellationToken)
    {
        var selected = _menu.Show(
            "SSH connection type",
            [
                new MenuOption("Password"),
                new MenuOption("Private key"),
                new MenuOption("SSH Agent")
            ],
            serverName: profile.Name);

        var authentication = selected switch
        {
            0 => new VPSider.Core.Connections.SshAuthenticationOptions
            {
                Method = VPSider.Core.Connections.SshAuthenticationMethod.Password
            },
            1 => new VPSider.Core.Connections.SshAuthenticationOptions
            {
                Method = VPSider.Core.Connections.SshAuthenticationMethod.PrivateKey,
                PrivateKeyPath = ReadRequired("Private key path")
            },
            2 => new VPSider.Core.Connections.SshAuthenticationOptions
            {
                Method = VPSider.Core.Connections.SshAuthenticationMethod.Agent
            },
            _ => null
        };

        if (authentication is null)
            return false;

        var updated = await _updateProfile.ExecuteAsync(
            profile.Id,
            new ConnectionProfileInput
            {
                Name = profile.Name,
                Host = profile.Host,
                Port = profile.Port,
                Username = profile.Username,
                Authentication = authentication
            },
            cancellationToken);

        if (updated is null)
        {
            ShowMessage("Unable to update the SSH connection type.", profile.Name);
            return false;
        }

        await _sshConnection.CloseAsync(profile.Id, cancellationToken);
        ShowMessage("SSH connection type updated. Reopen the server to connect again.", profile.Name);
        return true;
    }

    private async Task RenameServerAsync(
        VPSider.Core.Connections.ConnectionProfile profile,
        CancellationToken cancellationToken)
    {
        var name = ReadRequired("New server name");

        var updated = await _updateProfile.ExecuteAsync(
            profile.Id,
            new ConnectionProfileInput
            {
                Name = name,
                Host = profile.Host,
                Port = profile.Port,
                Username = profile.Username,
                Authentication = profile.Authentication
            },
            cancellationToken);

        ShowMessage(updated is null
            ? "Unable to rename the server."
            : "Server name updated.",
            profile.Name);
    }

    private void ShowUnavailable(string title, string message, string serverName)
    {
        _menu.Show(
            title,
            [new MenuOption("Feature not implemented yet")],
            message,
            serverName);
    }

    private static string ReadRequired(string prompt)
    {
        while (true)
        {
            Console.Write($"{prompt}: ");
            var value = Console.ReadLine()?.Trim();

            if (!string.IsNullOrWhiteSpace(value))
                return value;

            Console.WriteLine("A value is required.");
        }
    }

    private void ShowMessage(string message, string serverName)
    {
        _menu.Show(
            "Server settings",
            [new MenuOption("Continue")],
            message,
            serverName);
    }
}
