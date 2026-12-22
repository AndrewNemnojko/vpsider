using VPSider.Core.Connections;

namespace VPSider.Application.Connections.Abstractions;

public interface IConnectionProfileRepository
{
    Task<IReadOnlyList<ConnectionProfile>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<ConnectionProfile?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken = default);

    Task<bool> UpdateAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
