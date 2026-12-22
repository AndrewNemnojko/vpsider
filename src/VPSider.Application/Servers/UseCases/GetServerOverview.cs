using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Servers.Abstractions;
using VPSider.Core.Servers;

namespace VPSider.Application.Servers.UseCases;

public sealed class GetServerOverview
{
    private readonly IServerInformationProvider _provider;

    public GetServerOverview(IServerInformationProvider provider)
    {
        _provider = provider;
    }

    public Task<ServerOverview> ExecuteAsync(
        IServerSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (!session.IsConnected)
        {
            throw new InvalidOperationException(
                "Cannot retrieve server information from a disconnected session.");
        }

        return _provider.GetOverviewAsync(
            session,
            cancellationToken);
    }
}
