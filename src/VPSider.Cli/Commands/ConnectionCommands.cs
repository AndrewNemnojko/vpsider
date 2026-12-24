using System.Globalization;

using VPSider.Application.Connections.UseCases;
using VPSider.Core.Connections;
using VPSider.Terminal.Navigation;
using VPSider.Terminal.Rendering;

namespace VPSider.Cli.Commands;

public sealed class ConnectionCommands
{
    private readonly CreateConnectionProfile _create;
    private readonly ListConnectionProfiles _list;
    private readonly DeleteConnectionProfile _delete;
    private readonly InteractiveMenu _menu;

    public ConnectionCommands(
        CreateConnectionProfile create,
        ListConnectionProfiles list,
        DeleteConnectionProfile delete,
        InteractiveMenu menu)
    {
        _create = create;
        _list = list;
        _delete = delete;
        _menu = menu;
    }

    public async Task<int> ExecuteAsync(
        string[] args,
        CancellationToken cancellationToken = default)
    {
        if (args.Length == 0 ||
            args[0] is "--help" or "-h")
        {
            ShowHelp();
            return 0;
        }

        if (!string.Equals(
            args[0],
            "connections",
            StringComparison.OrdinalIgnoreCase))
        {
            ShowHelp();
            return 1;
        }

        if (args.Length < 2)
        {
            ShowHelp();
            return 1;
        }

        return args[1].ToLowerInvariant() switch
        {
            "list" => await ListAsync(cancellationToken),

            "add" => await AddAsync(cancellationToken),

            "remove" => await RemoveAsync(
                args,
                cancellationToken),

            _ => ShowUnknownCommand()
        };
    }

    private async Task<int> ListAsync(
        CancellationToken cancellationToken)
    {
        WriteHeader("Saved connections");
        var profiles = await _list.ExecuteAsync(cancellationToken);

        Console.WriteLine();
        Console.WriteLine("SAVED CONNECTIONS");
        Console.WriteLine(new string('-', 90));

        if (profiles.Count == 0)
        {
            Console.WriteLine("No connections found.");
            Console.WriteLine("Use 'connections add' to create one.");
            return 0;
        }

        Console.WriteLine(
            $"{"ID",-36} {"NAME",-20} {"HOST",-22} {"USER",-12}");

        Console.WriteLine(new string('-', 90));

        foreach (var profile in profiles)
        {
            Console.WriteLine(
                $"{profile.Id,-36} " +
                $"{Format(profile.Name, 20),-20} " +
                $"{Format($"{profile.Host}:{profile.Port}", 22),-22} " +
                $"{Format(profile.Username, 12),-12}");
        }

        Console.WriteLine();
        Console.WriteLine($"Total: {profiles.Count}");

        return 0;
    }

    private async Task<int> AddAsync(
        CancellationToken cancellationToken)
    {
        Console.Clear();
        WriteHeader("Add server");
        Console.WriteLine("  CONNECTION DETAILS");
        Console.WriteLine("  " + new string('\u2500', 36));
        Console.WriteLine();

        var name = ReadRequired("Connection name");
        if (name is null)
            return CancelAdd();

        var host = ReadHost();
        if (host is null)
            return CancelAdd();

        var port = ReadPort();
        if (port is null)
            return CancelAdd();

        var username = ReadUsername();
        if (username is null)
            return CancelAdd();

        var authentication = ReadAuthentication();
        if (authentication is null)
        {
            Console.WriteLine("Server creation cancelled.");
            return 0;
        }

        var input = new ConnectionProfileInput
        {
            Name = name,
            Host = host,
            Port = port.Value,
            Username = username,
            Authentication = authentication
        };

        var summary = $"Name: {name}  |  Host: {host}:{port}  |  User: {username}  |  Auth: {GetAuthenticationName(authentication.Method)}";
        var confirmed = _menu.Show(
            "Review connection",
            [new MenuOption("Cancel", "Return without saving"), new MenuOption("Create server", "Save this connection profile")],
            summary,
            showBack: true);

        if (confirmed != 1)
        {
            Console.WriteLine("Server creation cancelled.");
            return 0;
        }

        ConnectionProfile profile;
        try
        {
            profile = await _create.ExecuteAsync(input, cancellationToken);
        }
        catch (ArgumentException exception)
        {
            _menu.Show("Unable to create server", [new MenuOption("Continue")], exception.Message);
            return 1;
        }

        _menu.Show(
            "Server created",
            [new MenuOption("Continue")],
            $"{profile.Name}  |  {profile.Host}:{profile.Port}  |  {profile.Username}");

        return 0;
    }

    private async Task<int> RemoveAsync(
        string[] args,
        CancellationToken cancellationToken)
    {
        if (args.Length != 3 ||
            !Guid.TryParse(args[2], out var id) ||
            id == Guid.Empty)
        {
            Console.WriteLine(
                "Usage: vpsider connections remove <profile-id>");

            return 1;
        }

        var profiles = await _list.ExecuteAsync(cancellationToken);

        var profile = profiles.FirstOrDefault(
            profile => profile.Id == id);

        if (profile is null)
        {
            Console.WriteLine("Connection not found.");
            return 1;
        }

        WriteHeader("Remove server", profile.Name);
        Console.WriteLine();
        Console.WriteLine($"Connection: {profile.Name}");
        Console.WriteLine($"Host: {profile.Host}:{profile.Port}");

        Console.Write("Remove this connection? [y/N]: ");

        var confirmation = Console.ReadLine();

        if (!string.Equals(
            confirmation?.Trim(),
            "y",
            StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("Operation cancelled.");
            return 0;
        }

        var removed = await _delete.ExecuteAsync(
            id,
            cancellationToken);

        Console.WriteLine(
            removed
                ? "Connection removed successfully."
                : "Connection was not found.");

        return removed ? 0 : 1;
    }

    private SshAuthenticationOptions? ReadAuthentication()
    {
        var selected = _menu.Show(
            "SSH authentication",
            [
                new MenuOption("Password", "Ask for the password when connecting"),
                new MenuOption("Private key", "Use a local private key file"),
                new MenuOption("SSH Agent", "Use a key loaded in the OpenSSH agent")
            ],
            "Choose how VPSider should authenticate to this server.");

        return selected switch
        {
            0 => new SshAuthenticationOptions { Method = SshAuthenticationMethod.Password },
            1 => ReadPrivateKeyAuthentication(),
            2 => new SshAuthenticationOptions { Method = SshAuthenticationMethod.Agent },
            _ => null
        };
    }

    private static SshAuthenticationOptions? ReadPrivateKeyAuthentication()
    {
        Console.Clear();
        WriteHeader("Add server");
        Console.WriteLine("  SSH AUTHENTICATION · PRIVATE KEY");
        Console.WriteLine();

        while (true)
        {
            var path = ReadRequired("Private key path");
            if (path is null)
                return null;

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(path);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                Console.WriteLine("Enter a valid local key path.");
                continue;
            }

            if (!File.Exists(fullPath))
            {
                Console.WriteLine("Private key file was not found on this computer.");
                continue;
            }

            return new SshAuthenticationOptions
            {
                Method = SshAuthenticationMethod.PrivateKey,
                PrivateKeyPath = fullPath
            };
        }
    }

    private static string? ReadHost()
    {
        while (true)
        {
            var host = ReadRequired("Hostname / IP");
            if (host is null)
                return null;

            if (!host.Any(char.IsWhiteSpace) && !host.Any(char.IsControl))
                return host;

            Console.WriteLine("Enter a hostname or IP address without spaces.");
        }
    }

    private static string? ReadUsername()
    {
        while (true)
        {
            var username = ReadRequired("Username");
            if (username is null)
                return null;

            if (!username.Any(char.IsWhiteSpace) && !username.Any(char.IsControl))
                return username;

            Console.WriteLine("Username cannot contain spaces.");
        }
    }

    private static string GetAuthenticationName(SshAuthenticationMethod method) => method switch
    {
        SshAuthenticationMethod.Password => "Password",
        SshAuthenticationMethod.PrivateKey => "Private key",
        SshAuthenticationMethod.Agent => "SSH Agent",
        _ => "Unknown"
    };

    private static string? ReadRequired(string label)
    {
        while (true)
        {
            Console.Write($"{label}: ");

            var value = ReadLineOrCancel()?.Trim();

            if (value is null)
                return null;

            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }

            Console.WriteLine("Value is required.");
        }
    }

    private static int? ReadPort()
    {
        while (true)
        {
            Console.Write("SSH port [22]: ");

            var value = ReadLineOrCancel()?.Trim();

            if (value is null)
                return null;

            if (string.IsNullOrEmpty(value))
            {
                return 22;
            }

            if (int.TryParse(
                value,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var port) &&
                port is >= 1 and <= 65535)
            {
                return port;
            }

            Console.WriteLine("Enter a valid port (1-65535).");
        }
    }

    private static string? ReadLineOrCancel()
    {
        var value = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Escape)
            {
                Console.WriteLine();
                return null;
            }

            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return value.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (value.Length > 0)
                {
                    value.Length--;
                    Console.Write("\b \b");
                }
                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                value.Append(key.KeyChar);
                Console.Write(key.KeyChar);
            }
        }
    }

    private static int CancelAdd()
    {
        Console.WriteLine("Server creation cancelled.");
        return 0;
    }

    private static string Format(string value, int maxLength)
    {
        var safeValue = new string(
            value.Select(character =>
                char.IsControl(character) ? '?' : character)
            .ToArray());

        return safeValue.Length <= maxLength
            ? safeValue
            : safeValue[..(maxLength - 3)] + "...";
    }

    private static int ShowUnknownCommand()
    {
        Console.WriteLine("Unknown connections command.");
        ShowHelp();

        return 1;
    }

    private static void WriteHeader(string title, string? serverName = null)
    {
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

        Console.WriteLine(TerminalHeader.GetNavigationRow(width, title, serverName));
        Console.WriteLine();
    }

    private static void ShowHelp()
    {
        Console.WriteLine();
        Console.WriteLine("VPSider");
        Console.WriteLine("Server management utility");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  vpsider connections list");
        Console.WriteLine("  vpsider connections add");
        Console.WriteLine("  vpsider connections remove <profile-id>");
        Console.WriteLine();
    }
}
