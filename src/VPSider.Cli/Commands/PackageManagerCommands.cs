using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Packages.Abstractions;
using VPSider.Application.Packages.Models;
using VPSider.Application.Packages.UseCases;
using VPSider.Terminal.Navigation;
using VPSider.Terminal.Rendering;
using System.Security.Cryptography;

namespace VPSider.Cli.Commands;

public sealed class PackageManagerCommands
{
    private readonly GetManagedPackages _getPackages;
    private readonly IReadOnlyDictionary<string, IManagedPackageModule> _modules;
    private readonly InteractiveMenu _menu;
    private readonly SudoCredentialPrompt _sudoCredentialPrompt;

    public PackageManagerCommands(
        GetManagedPackages getPackages,
        IEnumerable<IManagedPackageModule> modules,
        InteractiveMenu menu,
        SudoCredentialPrompt sudoCredentialPrompt)
    {
        _getPackages = getPackages;
        _modules = modules.ToDictionary(module => module.Id, StringComparer.OrdinalIgnoreCase);
        _menu = menu;
        _sudoCredentialPrompt = sudoCredentialPrompt;
    }

    public async Task ShowAsync(
        IServerSession session,
        string serverName,
        CancellationToken cancellationToken = default)
    {
        while (true)
        {
            IReadOnlyList<ManagedPackageStatus> statuses;
            try
            {
                statuses = await WithSpinnerAsync(
                    "Checking packages on the server",
                    "Packages",
                    serverName,
                    () => _getPackages.ExecuteAsync(session, cancellationToken),
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                ShowMessage("Packages", $"Unable to inspect packages: {exception.Message}", serverName);
                return;
            }

            var options = statuses.Select(status => new MenuOption(
                FormatTitle(status),
                status.Details)).ToArray();

            if (options.Length == 0)
                options = [new MenuOption("No package modules are available", "Register a package module to manage software on this server.")];

            var selected = _menu.Show(
                "Packages",
                options,
                "Select a component to inspect available actions.",
                serverName);

            if (selected < 0 || selected >= statuses.Count)
                return;

            var status = statuses[selected];
            if (status.AvailableActions.Count == 0 || !_modules.TryGetValue(status.ModuleId, out var module))
            {
                ShowMessage(status.Name, status.Details, serverName);
                continue;
            }

            var actionIndex = _menu.Show(
                status.Name,
                status.AvailableActions.Select(action => new MenuOption(FormatAction(action))).ToArray(),
                status.Details,
                serverName);
            if (actionIndex < 0 || actionIndex >= status.AvailableActions.Count)
                continue;

            var action = status.AvailableActions[actionIndex];
            ManagedPackageOperationPlan plan;
            try
            {
                plan = await WithSpinnerAsync(
                    $"Preparing {FormatAction(action).ToLowerInvariant()} preview for {status.Name}",
                    status.Name,
                    serverName,
                    () => module.PrepareAsync(session, status.ComponentId, action, ReadOnlyMemory<byte>.Empty, cancellationToken),
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                ShowMessage($"{status.Name}: {FormatAction(action)}", exception.Message, serverName);
                continue;
            }

            byte[]? sudoPassword = null;
            try
            {
                for (var attempt = 0; plan.RequiresPrivilegePassword && attempt < 3; attempt++)
                {
                    if (sudoPassword is not null)
                    {
                        CryptographicOperations.ZeroMemory(sudoPassword);
                        sudoPassword = null;
                    }

                    sudoPassword = _sudoCredentialPrompt.Read();
                    if (sudoPassword is null)
                        break;

                    var sudoPasswordMemory = new ReadOnlyMemory<byte>(sudoPassword);
                    plan = await WithSpinnerAsync(
                        $"Preparing {FormatAction(action).ToLowerInvariant()} preview for {status.Name}",
                        status.Name,
                        serverName,
                        () => module.PrepareAsync(session, status.ComponentId, action, sudoPasswordMemory, cancellationToken),
                        cancellationToken);
                }

                if (plan.RequiresPrivilegePassword)
                {
                    if (sudoPassword is not null)
                        ShowMessage("Sudo authorization", plan.Details, serverName);
                    continue;
                }

                if (!plan.CanExecute)
                {
                    ShowMessage($"{status.Name}: preview", plan.Details, serverName);
                    continue;
                }

                var current = plan.CurrentVersion ?? "not installed / unknown";
                var target = action == ManagedPackageAction.Remove
                    ? "will be removed"
                    : plan.TargetVersion ?? "unknown";
                var confirmed = _menu.Show(
                    $"Review {FormatAction(action).ToLowerInvariant()}",
                    [
                        new MenuOption("Cancel", $"Current version: {current}"),
                        new MenuOption($"Confirm {FormatAction(action).ToLowerInvariant()}",
                            $"Target: {target}. {plan.Details}")
                    ],
                    $"{status.Name}: {current} -> {target}",
                    serverName);

                if (confirmed != 1)
                    continue;

                ManagedPackageOperationResult result;
                var sudoPasswordMemoryForOperation = sudoPassword is null
                    ? ReadOnlyMemory<byte>.Empty
                    : new ReadOnlyMemory<byte>(sudoPassword);
                try
                {
                    result = await WithSpinnerAsync(
                        $"{FormatAction(action)} {status.Name}",
                        status.Name,
                        serverName,
                        () => module.ExecuteAsync(session, plan, sudoPasswordMemoryForOperation, cancellationToken),
                        cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    result = new ManagedPackageOperationResult(false, exception.Message);
                }

                ShowMessage(
                    $"{status.Name}: {FormatAction(action)}",
                    result.Success ? $"Success. {result.Message}" : $"Failed. {result.Message}",
                    serverName);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                ShowMessage($"{status.Name}: {FormatAction(action)}", exception.Message, serverName);
            }
            finally
            {
                if (sudoPassword is not null)
                    CryptographicOperations.ZeroMemory(sudoPassword);
            }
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

    private void ShowMessage(string title, string message, string serverName)
    {
        _menu.Show(title, [new MenuOption("Continue")], message, serverName);
    }

    private static string FormatTitle(ManagedPackageStatus status)
    {
        var state = status.State switch
        {
            ManagedPackageState.Installed => "Installed",
            ManagedPackageState.NotInstalled => "Not installed",
            ManagedPackageState.Unsupported => "Unsupported",
            _ => "Check failed"
        };

        return status.Version is null
            ? $"{status.Name}  |  {state}"
            : $"{status.Name}  |  {state}  |  {status.Version}";
    }

    private static string FormatAction(ManagedPackageAction action) => action switch
    {
        ManagedPackageAction.Install => "Install",
        ManagedPackageAction.Update => "Update",
        ManagedPackageAction.Remove => "Remove",
        _ => action.ToString()
    };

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
}
