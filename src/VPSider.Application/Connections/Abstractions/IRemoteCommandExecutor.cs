using VPSider.Application.Connections.Models;

namespace VPSider.Application.Connections.Abstractions;

public interface IRemoteCommandExecutor
{
    Task<RemoteCommandResult> ExecuteAsync(
        string command,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    Task<RemoteCommandResult> ExecutePrivilegedAsync(
        string command,
        ReadOnlyMemory<byte> sudoPassword = default,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);
}
