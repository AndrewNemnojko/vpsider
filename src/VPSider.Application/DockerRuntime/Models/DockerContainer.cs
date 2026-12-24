namespace VPSider.Application.DockerRuntime.Models;

public sealed record DockerContainer(
    string Id,
    string Name,
    string Image,
    string State,
    string Status,
    string Ports)
{
    public bool IsRunning => string.Equals(State, "running", StringComparison.OrdinalIgnoreCase);
}
