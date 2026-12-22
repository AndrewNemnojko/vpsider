namespace VPSider.Application.Connections.Models;

public sealed record RemoteCommandResult(
    string StandardOutput,
    string StandardError,
    int? ExitCode,
    TimeSpan Duration)
{
    public bool Success => ExitCode == 0;
}
