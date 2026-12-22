using VPSider.Application.Connections.Abstractions;
using VPSider.Core.Connections;

namespace VPSider.Application.Connections.UseCases;

public sealed class ListConnectionProfiles
{
    private readonly IConnectionProfileRepository _repository;

    public ListConnectionProfiles(
        IConnectionProfileRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<ConnectionProfile>> ExecuteAsync(
        CancellationToken cancellationToken = default)
    {
        return _repository.GetAllAsync(cancellationToken);
    }
}