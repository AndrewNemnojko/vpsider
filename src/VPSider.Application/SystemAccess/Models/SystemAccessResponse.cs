namespace VPSider.Application.SystemAccess.Models;

public sealed record SystemAccessResponse<T>(
    bool Success,
    bool RequiresSudoPassword,
    string Message,
    T? Value);
