using System.Security.Cryptography;

using VPSider.Application.SystemAccess.Abstractions;
using VPSider.Application.SystemAccess.Models;
using VPSider.Terminal.Navigation;
using VPSider.Terminal.Rendering;

namespace VPSider.Cli.Commands;

public sealed class SystemAccessCommands
{
    private readonly ISystemAccessManager _manager;
    private readonly InteractiveMenu _menu;
    private readonly SudoCredentialPrompt _sudoCredentialPrompt;

    public SystemAccessCommands(
        ISystemAccessManager manager,
        InteractiveMenu menu,
        SudoCredentialPrompt sudoCredentialPrompt)
    {
        _manager = manager;
        _menu = menu;
        _sudoCredentialPrompt = sudoCredentialPrompt;
    }

    public async Task ShowAsync(
        VPSider.Application.Connections.Abstractions.IServerSession session,
        string serverName,
        CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var overview = await LoadWithSudoPromptAsync(
                "Checking account and sudo access",
                "System Access",
                serverName,
                password => _manager.GetOverviewAsync(session, password, cancellationToken),
                cancellationToken);

            if (!overview.Success || overview.Value is null)
            {
                ShowMessage("System Access", overview.Message, serverName);
                return;
            }

            var access = overview.Value;
            var groups = access.Groups.Count == 0 ? "none" : string.Join(", ", access.Groups);
            var selected = _menu.Show(
                "System Access",
                [
                    new MenuOption("Users", "Review local and interactive accounts"),
                    new MenuOption("Groups", "Review group membership"),
                    new MenuOption("Login history", "Show recent records from last/wtmp")
                ],
                $"SSH user: {access.Username} (UID {access.UserId})  ·  Groups: {groups}  ·  Sudo: {access.SudoAccess}",
                serverName);

            if (selected < 0)
                return;

            if (selected == 0)
                await ShowUsersAsync(session, serverName, cancellationToken);
            else if (selected == 1)
                await ShowGroupsAsync(session, serverName, cancellationToken);
            else
                await ShowHistoryAsync(session, serverName, cancellationToken);
        }
    }

    private async Task ShowUsersAsync(
        VPSider.Application.Connections.Abstractions.IServerSession session,
        string serverName,
        CancellationToken cancellationToken)
    {
        var response = await LoadWithSudoPromptAsync(
            "Reading system users",
            "Users",
            serverName,
            password => _manager.GetUsersAsync(session, password, cancellationToken),
            cancellationToken);
        if (!response.Success || response.Value is null)
        {
            ShowMessage("Users", response.Message, serverName);
            return;
        }

        var users = response.Value;
        var options = users.Select(user => new MenuOption(
            $"{user.Username}  |  UID {user.UserId}",
            $"Home: {user.HomeDirectory}  ·  Shell: {user.Shell}" )).ToArray();
        if (options.Length == 0)
        {
            ShowMessage("Users", "No matching user accounts were found.", serverName);
            return;
        }

        var selected = _menu.Show("Users", options, $"{users.Count} accounts", serverName);
        if (selected < 0 || selected >= users.Count)
            return;

        var user = users[selected];
        ShowMessage(
            $"User: {user.Username}",
            $"UID: {user.UserId}  ·  Primary GID: {user.PrimaryGroupId}  ·  Home: {user.HomeDirectory}  ·  Shell: {user.Shell}",
            serverName);
    }

    private async Task ShowGroupsAsync(
        VPSider.Application.Connections.Abstractions.IServerSession session,
        string serverName,
        CancellationToken cancellationToken)
    {
        var response = await LoadWithSudoPromptAsync(
            "Reading system groups",
            "Groups",
            serverName,
            password => _manager.GetGroupsAsync(session, password, cancellationToken),
            cancellationToken);
        if (!response.Success || response.Value is null)
        {
            ShowMessage("Groups", response.Message, serverName);
            return;
        }

        var groups = response.Value;
        var options = groups.Select(group => new MenuOption(
            $"{group.Name}  |  GID {group.GroupId}",
            group.Members.Count == 0 ? "No explicit supplementary members" : $"Explicit members: {string.Join(", ", group.Members)}")).ToArray();
        if (options.Length == 0)
        {
            ShowMessage("Groups", "No groups were found.", serverName);
            return;
        }

        var selected = _menu.Show("Groups", options, $"{groups.Count} groups", serverName);
        if (selected < 0 || selected >= groups.Count)
            return;

        var group = groups[selected];
        ShowMessage(
            $"Group: {group.Name}",
            $"GID: {group.GroupId}  ·  Explicit members: {(group.Members.Count == 0 ? "none listed" : string.Join(", ", group.Members))}",
            serverName);
    }

    private async Task ShowHistoryAsync(
        VPSider.Application.Connections.Abstractions.IServerSession session,
        string serverName,
        CancellationToken cancellationToken)
    {
        var response = await LoadWithSudoPromptAsync(
            "Reading recent login history",
            "Login history",
            serverName,
            password => _manager.GetLoginHistoryAsync(session, password, cancellationToken),
            cancellationToken);
        if (!response.Success || response.Value is null)
        {
            ShowMessage("Login history", response.Message, serverName);
            return;
        }

        ShowPagedText("Login history", serverName, response.Value);
    }

    private async Task<SystemAccessResponse<T>> LoadWithSudoPromptAsync<T>(
        string message,
        string pageTitle,
        string serverName,
        Func<ReadOnlyMemory<byte>, Task<SystemAccessResponse<T>>> operation,
        CancellationToken cancellationToken)
    {
        var response = await WithSpinnerAsync(
            message,
            pageTitle,
            serverName,
            () => operation(ReadOnlyMemory<byte>.Empty),
            cancellationToken);

        for (var attempt = 0; response.RequiresSudoPassword && attempt < 3; attempt++)
        {
            var password = _sudoCredentialPrompt.Read();
            if (password is null)
                return response with { RequiresSudoPassword = false, Message = "Sudo prompt cancelled.", Value = default };

            try
            {
                var passwordMemory = new ReadOnlyMemory<byte>(password);
                response = await WithSpinnerAsync(
                    message,
                    pageTitle,
                    serverName,
                    () => operation(passwordMemory),
                    cancellationToken);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(password);
            }
        }

        return response;
    }

    private void ShowMessage(string title, string message, string serverName)
    {
        _menu.Show(title, [new MenuOption("Continue")], message, serverName);
    }

    private static void ShowPagedText(string title, string serverName, IReadOnlyList<string> sourceLines)
    {
        var lines = sourceLines.Select(Sanitize).ToArray();
        var width = GetTerminalWidth();
        var pageSize = Math.Max(1, GetTerminalHeight() - TerminalHeader.GetLines(width).Count - 7);
        var pageCount = Math.Max(1, (int)Math.Ceiling(lines.Length / (double)pageSize));
        var page = pageCount - 1;

        while (true)
        {
            Console.Clear();
            foreach (var line in TerminalHeader.GetLines(width))
                Console.WriteLine(line);
            Console.WriteLine(TerminalHeader.GetNavigationRow(width, title, serverName));
            Console.WriteLine();

            if (lines.Length == 0)
                Console.WriteLine("  No login records were returned.");
            else
            {
                foreach (var line in lines.Skip(page * pageSize).Take(pageSize))
                    Console.WriteLine($"  {Fit(line, width - 2)}");
            }

            Console.WriteLine();
            Console.WriteLine($"  Page {page + 1}/{pageCount}  ·  ←/→ change page  ·  Esc Back");
            var key = Console.ReadKey(intercept: true).Key;
            if (key is ConsoleKey.Escape or ConsoleKey.Backspace or ConsoleKey.Q)
                return;
            if (key is ConsoleKey.LeftArrow or ConsoleKey.A)
                page = Math.Max(0, page - 1);
            else if (key is ConsoleKey.RightArrow or ConsoleKey.D)
                page = Math.Min(pageCount - 1, page + 1);
        }
    }

    private static async Task<T> WithSpinnerAsync<T>(
        string message,
        string pageTitle,
        string serverName,
        Func<Task<T>> operation,
        CancellationToken cancellationToken)
    {
        Console.Clear();
        var width = GetTerminalWidth();
        foreach (var line in TerminalHeader.GetLines(width))
            Console.WriteLine(line);
        Console.WriteLine(TerminalHeader.GetNavigationRow(width, pageTitle, serverName));
        Console.WriteLine();
        Console.Write($"  {message} /");

        string[] frames = ["/", "\\", "-"];
        var frame = 0;
        var task = operation();
        try
        {
            while (!task.IsCompleted)
            {
                Console.Write($"\r  {message} {frames[frame++ % frames.Length]}\u001b[K");
                await Task.WhenAny(task, Task.Delay(100, cancellationToken));
                cancellationToken.ThrowIfCancellationRequested();
            }

            return await task;
        }
        finally
        {
            Console.Write("\r\u001b[2K");
        }
    }

    private static string Sanitize(string value) => new string(value.Select(character =>
        char.IsControl(character) ? ' ' : character).ToArray());

    private static string Fit(string value, int width) =>
        value.Length <= width ? value : value[..Math.Max(0, width - 1)] + "…";

    private static int GetTerminalWidth()
    {
        try { return Math.Clamp(Console.WindowWidth - 2, 20, 240); }
        catch (IOException) { return 78; }
    }

    private static int GetTerminalHeight()
    {
        try { return Console.WindowHeight; }
        catch (IOException) { return 30; }
    }
}
