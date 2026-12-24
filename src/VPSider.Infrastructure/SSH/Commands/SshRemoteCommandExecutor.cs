using System.Diagnostics;

using Renci.SshNet;

using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Connections.Models;

namespace VPSider.Infrastructure.SSH.Commands;

public sealed class SshRemoteCommandExecutor : IRemoteCommandExecutor
{
    private readonly SshClient _client;

    public SshRemoteCommandExecutor(SshClient client)
    {
        _client = client;
    }

    public async Task<RemoteCommandResult> ExecuteAsync(
        string command,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);

        if (!_client.IsConnected)
        {
            throw new InvalidOperationException(
                "SSH client is not connected.");
        }

        using var sshCommand = _client.CreateCommand(command);

        sshCommand.CommandTimeout = timeout ?? TimeSpan.FromSeconds(30);

        var stopwatch = Stopwatch.StartNew();

        await sshCommand.ExecuteAsync(cancellationToken);

        stopwatch.Stop();

        return new RemoteCommandResult(
            sshCommand.Result,
            sshCommand.Error,
            sshCommand.ExitStatus,
            stopwatch.Elapsed);
    }

    public async Task<RemoteCommandResult> ExecutePrivilegedAsync(
        string command,
        ReadOnlyMemory<byte> sudoPassword = default,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);

        var elevatedCommand = $"if [ \"$(id -u)\" -eq 0 ]; then {command}; elif ! command -v sudo >/dev/null 2>&1; then printf '%s\\n' 'VPSIDER_SUDO_UNAVAILABLE' >&2; exit 127; elif sudo -n true >/dev/null 2>&1; then sudo -n {command}; else printf '%s\\n' 'VPSIDER_SUDO_REQUIRED' >&2; exit 126; fi";
        var result = await ExecuteAsync(elevatedCommand, timeout, cancellationToken);
        if (!result.StandardError.Contains("VPSIDER_SUDO_REQUIRED", StringComparison.Ordinal))
            return result;

        if (sudoPassword.IsEmpty)
            return result;

        return await ExecuteWithInputAsync(
            $"sudo -S -p '' {command}",
            sudoPassword,
            timeout,
            cancellationToken);
    }

    private async Task<RemoteCommandResult> ExecuteWithInputAsync(
        string command,
        ReadOnlyMemory<byte> input,
        TimeSpan? timeout,
        CancellationToken cancellationToken)
    {
        if (!_client.IsConnected)
            throw new InvalidOperationException("SSH client is not connected.");

        using var sshCommand = _client.CreateCommand(command);
        sshCommand.CommandTimeout = timeout ?? TimeSpan.FromSeconds(30);
        var stopwatch = Stopwatch.StartNew();
        var executionTask = sshCommand.ExecuteAsync(cancellationToken);

        using (var inputStream = sshCommand.CreateInputStream())
        {
            inputStream.Write(input.Span);
            inputStream.Write("\n"u8);
        }

        await executionTask;
        stopwatch.Stop();

        return new RemoteCommandResult(
            sshCommand.Result,
            sshCommand.Error,
            sshCommand.ExitStatus,
            stopwatch.Elapsed);
    }
}
