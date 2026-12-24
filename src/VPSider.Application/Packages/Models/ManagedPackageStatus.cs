namespace VPSider.Application.Packages.Models;

public sealed record ManagedPackageStatus(
    string ModuleId,
    string Name,
    ManagedPackageState State,
    string? Version,
    string Details,
    IReadOnlyList<ManagedPackageAction> AvailableActions,
    string ComponentId = "default");
