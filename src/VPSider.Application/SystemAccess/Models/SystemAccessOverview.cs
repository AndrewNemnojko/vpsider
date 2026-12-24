namespace VPSider.Application.SystemAccess.Models;

public sealed record SystemAccessOverview(
    string Username,
    string UserId,
    IReadOnlyList<string> Groups,
    string SudoAccess);
