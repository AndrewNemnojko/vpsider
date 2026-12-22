using VPSider.Application.Connections.Abstractions;
using VPSider.Core.Servers;

namespace VPSider.Application.Servers.Abstractions;

public interface IServerMetricsProvider
{
    Task<ServerMetrics> GetMetricsAsync(
        IServerSession session,
        CancellationToken cancellationToken = default);
}
