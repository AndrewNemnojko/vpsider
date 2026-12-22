using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Servers.Abstractions;
using VPSider.Core.Servers;

namespace VPSider.Application.Servers.UseCases;

public sealed class GetServerMetrics
{
    private readonly IServerMetricsProvider _provider;

    public GetServerMetrics(IServerMetricsProvider provider)
    {
        _provider = provider;
    }

    public Task<ServerMetrics> ExecuteAsync(
        IServerSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (!session.IsConnected)
        {
            throw new InvalidOperationException(
                "Cannot retrieve metrics from a disconnected server.");
        }

        return _provider.GetMetricsAsync(session, cancellationToken);
    }
}
