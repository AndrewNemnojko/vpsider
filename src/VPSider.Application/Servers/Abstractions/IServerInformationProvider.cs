using VPSider.Application.Connections.Abstractions;
using VPSider.Core.Servers;

namespace VPSider.Application.Servers.Abstractions;

public interface IServerInformationProvider
{
    Task<ServerOverview> GetOverviewAsync(
        IServerSession session,
        CancellationToken cancellationToken = default);
}
