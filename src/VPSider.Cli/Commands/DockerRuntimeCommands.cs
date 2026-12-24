using System.Security.Cryptography;

using VPSider.Application.DockerRuntime.Abstractions;
using VPSider.Application.DockerRuntime.Models;
using VPSider.Terminal.Navigation;
using VPSider.Terminal.Rendering;

namespace VPSider.Cli.Commands;

public sealed class DockerRuntimeCommands
{
    private readonly IDockerRuntimeManager _runtime;
    private readonly InteractiveMenu _menu;
    private readonly SudoCredentialPrompt _sudoCredentialPrompt;

    public DockerRuntimeCommands(
        IDockerRuntimeManager runtime,
        InteractiveMenu menu,
        SudoCredentialPrompt sudoCredentialPrompt)
    {
        _runtime = runtime;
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
            var response = await WithSudoPromptAsync(
                "Searching Docker containers",
                "Docker Runtime",
                serverName,
                password => _runtime.ListContainersAsync(session, password, cancellationToken),
                cancellationToken);

            if (!response.Success)
            {
                ShowMessage("Docker Runtime", response.Message, serverName);
                return;
            }

            if (response.Containers.Count == 0)
            {
                ShowMessage("Docker Runtime", "No containers were found on this server.", serverName);
                return;
            }

            var options = response.Containers.Select(container => new MenuOption(
                $"{container.Name}  |  {container.State}",
                $"{container.Image}  |  {FormatPorts(container.Ports)}"));
            var selectedContainer = _menu.Show(
                "Docker Runtime",
                options.ToArray(),
                $"{response.Containers.Count} containers  ·  select one to manage",
                serverName);

            if (selectedContainer < 0 || selectedContainer >= response.Containers.Count)
                return;

            var container = response.Containers[selectedContainer];
            var actions = GetActions(container);
            var selectedAction = _menu.Show(
                $"Container: {container.Name}",
                actions.Select(action => new MenuOption(FormatAction(action))).ToArray(),
                $"Image: {container.Image}  ·  State: {container.Status}  ·  Ports: {FormatPorts(container.Ports)}",
                serverName);

            if (selectedAction < 0 || selectedAction >= actions.Length)
                continue;

            var action = actions[selectedAction];
            if (action == DockerContainerAction.ViewLogs)
            {
                var logs = await WithSudoPromptAsync(
                    $"Loading logs for {container.Name}",
                    $"Logs: {container.Name}",
                    serverName,
                    password => _runtime.ExecuteAsync(session, container.Id, action, password, cancellationToken),
                    cancellationToken);

                if (!logs.Success)
                    ShowMessage($"Logs: {container.Name}", logs.Message, serverName);
                else
                    ShowLogs(container.Name, serverName, logs.Output);

                continue;
            }

            var confirmed = _menu.Show(
                $"{FormatAction(action)} container",
                [new MenuOption("Cancel"), new MenuOption($"Confirm {FormatAction(action).ToLowerInvariant()}")],
                $"{container.Name}  ·  {container.Image}  ·  {container.Status}",
                serverName);
            if (confirmed != 1)
                continue;

            var result = await WithSudoPromptAsync(
                $"{FormatAction(action)} {container.Name}",
                "Docker Runtime",
                serverName,
                password => _runtime.ExecuteAsync(session, container.Id, action, password, cancellationToken),
                cancellationToken);

            ShowMessage(
                $"{FormatAction(action)}: {container.Name}",
                result.Success ? "Container action completed." : result.Message,
                serverName);
        }
    }

    private async Task<DockerRuntimeResponse> WithSudoPromptAsync(
        string message,
        string pageTitle,
        string serverName,
        Func<ReadOnlyMemory<byte>, Task<DockerRuntimeResponse>> operation,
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
                return response with { RequiresSudoPassword = false, Message = "Sudo prompt cancelled." };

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

    private static DockerContainerAction[] GetActions(DockerContainer container)
    {
        if (container.IsRunning)
            return [DockerContainerAction.Stop, DockerContainerAction.Restart, DockerContainerAction.ViewLogs];

        if (string.Equals(container.State, "paused", StringComparison.OrdinalIgnoreCase))
            return [DockerContainerAction.Restart, DockerContainerAction.ViewLogs];

        return [DockerContainerAction.Start, DockerContainerAction.ViewLogs];
    }

    private void ShowLogs(string containerName, string serverName, string output)
    {
        var safeLines = output
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(SanitizeLogLine)
            .ToArray();
        var page = 0;
        var width = GetTerminalWidth();
        var pageSize = Math.Max(1, GetTerminalHeight() - TerminalHeader.GetLines(width).Count - 7);
        var pageCount = Math.Max(1, (int)Math.Ceiling(safeLines.Length / (double)pageSize));
        page = pageCount - 1;

        while (true)
        {
            Console.Clear();
            foreach (var line in TerminalHeader.GetLines(width))
                Console.WriteLine(line);
            Console.WriteLine(TerminalHeader.GetNavigationRow(width, $"Logs: {containerName}", serverName));
            Console.WriteLine();

            if (safeLines.Length == 0)
            {
                Console.WriteLine("  No log output.");
            }
            else
            {
                var start = page * pageSize;
                foreach (var line in safeLines.Skip(start).Take(pageSize))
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

    private static string SanitizeLogLine(string line) => new string(line.Select(character =>
        char.IsControl(character) ? ' ' : character).ToArray());

    private void ShowMessage(string title, string message, string serverName)
    {
        _menu.Show(title, [new MenuOption("Continue")], message, serverName);
    }

    private static string FormatPorts(string ports) =>
        string.IsNullOrWhiteSpace(ports) ? "no published ports" : ports;

    private static string FormatAction(DockerContainerAction action) => action switch
    {
        DockerContainerAction.Start => "Start",
        DockerContainerAction.Stop => "Stop",
        DockerContainerAction.Restart => "Restart",
        DockerContainerAction.ViewLogs => "View logs",
        _ => action.ToString()
    };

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

    private static string Fit(string value, int width) =>
        value.Length <= width ? value : value[..Math.Max(0, width - 1)] + "…";
}
