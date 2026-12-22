using VPSider.Application.Connections.Abstractions;
using VPSider.Core.Connections;

namespace VPSider.Application.Connections.UseCases;

public sealed class GetConnectionProfile
{
    private readonly IConnectionProfileRepository _repository;

    public GetConnectionProfile(
        IConnectionProfileRepository repository)
    {
        _repository = repository;
    }

    public Task<ConnectionProfile?> ExecuteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return _repository.GetByIdAsync(id, cancellationToken);
    }
}