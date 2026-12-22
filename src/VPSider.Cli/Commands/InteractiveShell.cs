using VPSider.Application.Connections.UseCases;
using VPSider.Core.Connections;
using VPSider.Terminal.Navigation;

namespace VPSider.Cli.Commands;

public sealed class InteractiveShell
{
    private readonly InteractiveMenu _menu;
    private readonly ListConnectionProfiles _listProfiles;
    private readonly ConnectionCommands _connectionCommands;
    private readonly ServerCommands _serverCommands;
    private readonly ServerMonitorCommands _monitorCommands;

    public InteractiveShell(
        InteractiveMenu menu,
        ListConnectionProfiles listProfiles,
        ConnectionCommands connectionCommands,
        ServerCommands serverCommands,
        ServerMonitorCommands monitorCommands)
    {
        _menu = menu;
        _listProfiles = listProfiles;
        _connectionCommands = connectionCommands;
        _serverCommands = serverCommands;
        _monitorCommands = monitorCommands;
    }

    public async Task RunAsync(
        CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var selected = _menu.Show(
                "Main menu",
                [
                    new MenuOption("Servers", "Manage VPS"),
                    new MenuOption("Presets", "Manage desired server configurations"),
                    new MenuOption("Settings", "Application settings"),
                    new MenuOption("Exit")
                ]);

            switch (selected)
            {
                case 0:
                    await ShowServersAsync(cancellationToken);
                    break;

                case 1:
                    ShowComingSoon("Presets");
                    break;

                case 2:
                    ShowComingSoon("Settings");
                    break;

                default:
                    return;
            }
        }
    }

    private async Task ShowServersAsync(
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var profiles = await _listProfiles.ExecuteAsync(
                cancellationToken);

            var options = profiles
                .Select(profile => new MenuOption(
                    profile.Name,
                    $"{profile.Host}:{profile.Port}  ·  {profile.Username}  ·  {GetAuthenticationName(profile)}"))
                .ToList();

            options.Add(
                new MenuOption("+ Add server", "Add a new VPS"));

            options.Add(
                new MenuOption("Back"));

            var selected = _menu.Show(
                "Servers",
                options,
                $"{profiles.Count} configured");

            if (selected < 0 || selected == options.Count - 1)
                return;

            if (selected == profiles.Count)
            {
                await _connectionCommands.ExecuteAsync(
                    ["connections", "add"],
                    cancellationToken);

                Pause();
                continue;
            }

            if (selected < profiles.Count)
            {
                await ShowServerDetailsAsync(
                    profiles[selected],
                    cancellationToken);
            }
        }
    }

    private async Task ShowServerDetailsAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var selected = _menu.Show(
                profile.Name,
                [
                    new MenuOption("Server information"),
                    new MenuOption("Live monitor"),
                    new MenuOption("Connection details"),
                    new MenuOption("Remove server"),
                    new MenuOption("Back")
                ],
                $"{profile.Host}:{profile.Port}");

            switch (selected)
            {
                case 0:
                    await _serverCommands.ExecuteAsync(
                        ["server", "info", profile.Id.ToString()],
                        cancellationToken);

                    Pause();
                    break;

                case 1:
                    await _monitorCommands.ExecuteAsync(
                        ["server", "monitor", profile.Id.ToString()],
                        cancellationToken);

                    Pause();
                    break;

                case 2:
                    ShowConnectionDetails(profile);
                    break;

                case 3:
                    await _connectionCommands.ExecuteAsync(
                        ["connections", "remove", profile.Id.ToString()],
                        cancellationToken);

                    Pause();
                    return;

                default:
                    return;
            }
        }
    }

    private void ShowConnectionDetails(ConnectionProfile profile)
    {
        Console.Clear();

        Console.WriteLine();
        Console.WriteLine($"  {profile.Name}");
        Console.WriteLine(new string('-', 55));

        Console.WriteLine($"  Host:           {profile.Host}");
        Console.WriteLine($"  Port:           {profile.Port}");
        Console.WriteLine($"  Username:       {profile.Username}");
        Console.WriteLine($"  Authentication: {GetAuthenticationName(profile)}");

        if (profile.Authentication.Method == SshAuthenticationMethod.PrivateKey)
        {
            Console.WriteLine(
                $"  Private key:    {profile.Authentication.PrivateKeyPath}");
        }

        Pause();
    }

    private static string GetAuthenticationName(
        ConnectionProfile profile)
    {
        return profile.Authentication.Method switch
        {
            SshAuthenticationMethod.Password => "Password",
            SshAuthenticationMethod.PrivateKey => "Private Key",
            SshAuthenticationMethod.Agent => "SSH Agent",
            _ => "Unknown"
        };
    }

    private void ShowComingSoon(string title)
    {
        _menu.Show(
            title,
            [
                new MenuOption("Back")
            ],
            "This section will be implemented in a later stage.");
    }

    private static void Pause()
    {
        Console.WriteLine();
        Console.Write("Press any key to continue...");
        Console.ReadKey(intercept: true);
        Console.WriteLine();
    }
}
