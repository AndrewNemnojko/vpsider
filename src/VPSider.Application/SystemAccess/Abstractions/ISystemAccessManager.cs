using VPSider.Application.Connections.Abstractions;
using VPSider.Application.SystemAccess.Models;

namespace VPSider.Application.SystemAccess.Abstractions;

public interface ISystemAccessManager
{
    Task<SystemAccessResponse<SystemAccessOverview>> GetOverviewAsync(
        IServerSession session,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default);

    Task<SystemAccessResponse<IReadOnlyList<SystemUserAccount>>> GetUsersAsync(
        IServerSession session,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default);

    Task<SystemAccessResponse<IReadOnlyList<SystemGroupAccount>>> GetGroupsAsync(
        IServerSession session,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default);

    Task<SystemAccessResponse<IReadOnlyList<string>>> GetLoginHistoryAsync(
        IServerSession session,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default);
}
