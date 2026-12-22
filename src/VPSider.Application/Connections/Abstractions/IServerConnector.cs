using VPSider.Application.Connections.Models;
using VPSider.Core.Connections;

namespace VPSider.Application.Connections.Abstractions;

public interface IServerConnector
{
    Task<IServerSession> ConnectAsync(
        ConnectionProfile profile,
        SshConnectionCredentials? credentials = null,
        CancellationToken cancellationToken = default);
}
