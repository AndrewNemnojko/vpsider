using System.Globalization;

using VPSider.Application.Connections.UseCases;
using VPSider.Core.Connections;
using VPSider.Terminal.Rendering;

namespace VPSider.Cli.Commands;

public sealed class ConnectionCommands
{
    private readonly CreateConnectionProfile _create;
    private readonly ListConnectionProfiles _list;
    private readonly DeleteConnectionProfile _delete;

    public ConnectionCommands(
        CreateConnectionProfile create,
        ListConnectionProfiles list,
        DeleteConnectionProfile delete)
    {
        _create = create;
        _list = list;
        _delete = delete;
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
        WriteHeader("Add server");
        Console.WriteLine();
        Console.WriteLine("CREATE CONNECTION");
        Console.WriteLine(new string('-', 40));

        var name = ReadRequired("Connection name");
        var host = ReadRequired("Hostname / IP");
        var port = ReadPort();
        var username = ReadRequired("Username");

        var authentication = ReadAuthentication();

        var input = new ConnectionProfileInput
        {
            Name = name,
            Host = host,
            Port = port,
            Username = username,
            Authentication = authentication
        };

        var profile = await _create.ExecuteAsync(
            input,
            cancellationToken);

        Console.WriteLine();
        Console.WriteLine("Connection created successfully.");
        Console.WriteLine($"ID: {profile.Id}");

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

    private static SshAuthenticationOptions ReadAuthentication()
    {
        Console.WriteLine();
        Console.WriteLine("SSH AUTHENTICATION");
        Console.WriteLine("1. Password (recommended)");
        Console.WriteLine("2. Private key");
        Console.WriteLine("3. SSH Agent (OpenSSH)");

        while (true)
        {
            Console.Write("Select method [1]: ");
            var choice = Console.ReadLine()?.Trim();

            switch (choice)
            {
                case null:
                case "":
                case "1":
                    return new SshAuthenticationOptions
                    {
                        Method = SshAuthenticationMethod.Password
                    };

                case "2":
                    var path = ReadRequired("Private key path");
                    return new SshAuthenticationOptions
                    {
                        Method = SshAuthenticationMethod.PrivateKey,
                        PrivateKeyPath = Path.GetFullPath(path)
                    };

                case "3":
                    return new SshAuthenticationOptions
                    {
                        Method = SshAuthenticationMethod.Agent
                    };

                default:
                    Console.WriteLine("Invalid selection.");
                    break;
            }
        }
    }

    private static string ReadRequired(string label)
    {
        while (true)
        {
            Console.Write($"{label}: ");

            var value = Console.ReadLine()?.Trim();

            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }

            Console.WriteLine("Value is required.");
        }
    }

    private static int ReadPort()
    {
        while (true)
        {
            Console.Write("SSH port [22]: ");

            var value = Console.ReadLine()?.Trim();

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
