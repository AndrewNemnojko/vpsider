namespace VPSider.Application.DockerRuntime.Models;

public sealed record DockerRuntimeResponse(
    bool Success,
    bool RequiresSudoPassword,
    string Message,
    IReadOnlyList<DockerContainer> Containers,
    string Output = "");
