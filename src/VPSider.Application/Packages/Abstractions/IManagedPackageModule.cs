using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Packages.Models;

namespace VPSider.Application.Packages.Abstractions;

public interface IManagedPackageModule
{
    string Id { get; }

    string Name { get; }

    Task<IReadOnlyList<ManagedPackageStatus>> InspectAsync(
        IServerSession session,
        CancellationToken cancellationToken = default);

    Task<ManagedPackageOperationResult> ExecuteAsync(
        IServerSession session,
        ManagedPackageOperationPlan plan,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default);

    Task<ManagedPackageOperationPlan> PrepareAsync(
        IServerSession session,
        string componentId,
        ManagedPackageAction action,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default);
}
