namespace VPSider.Application.SystemAccess.Models;

public sealed record SystemGroupAccount(
    string Name,
    string GroupId,
    IReadOnlyList<string> Members);
