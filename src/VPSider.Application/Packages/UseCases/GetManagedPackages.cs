using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Packages.Abstractions;
using VPSider.Application.Packages.Models;

namespace VPSider.Application.Packages.UseCases;

public sealed class GetManagedPackages
{
    private readonly IReadOnlyList<IManagedPackageModule> _modules;

    public GetManagedPackages(IEnumerable<IManagedPackageModule> modules)
    {
        _modules = modules.ToArray();
    }

    public async Task<IReadOnlyList<ManagedPackageStatus>> ExecuteAsync(
        IServerSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (!session.IsConnected)
            throw new InvalidOperationException("SSH session is not connected.");

        var inspections = _modules.Select(module =>
            InspectSafelyAsync(module, session, cancellationToken));

        var statuses = await Task.WhenAll(inspections);

        return statuses
            .SelectMany(moduleStatuses => moduleStatuses)
            .ToArray();
    }

    private static async Task<IReadOnlyList<ManagedPackageStatus>> InspectSafelyAsync(
        IManagedPackageModule module,
        IServerSession session,
        CancellationToken cancellationToken)
    {
        try
        {
            return await module.InspectAsync(session, cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return
            [
                new ManagedPackageStatus(
                module.Id,
                module.Name,
                ManagedPackageState.Error,
                null,
                exception.Message,
                [])
            ];
        }
    }
}
