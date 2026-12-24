namespace VPSider.Application.SystemAccess.Models;

public sealed record SystemUserAccount(
    string Username,
    string UserId,
    string PrimaryGroupId,
    string HomeDirectory,
    string Shell);
