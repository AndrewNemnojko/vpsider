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
}
