namespace VPSider.Application.Packages.Models;

public sealed record ManagedPackageOperationResult(
    bool Success,
    string Message);
