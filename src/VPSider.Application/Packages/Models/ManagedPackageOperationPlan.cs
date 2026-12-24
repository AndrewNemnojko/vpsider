namespace VPSider.Application.Packages.Models;

public sealed record ManagedPackageOperationPlan(
    string ModuleId,
    string ComponentId,
    ManagedPackageAction Action,
    string? CurrentVersion,
    string? TargetVersion,
    string Details,
    bool CanExecute,
    bool RequiresPrivilegePassword = false);
