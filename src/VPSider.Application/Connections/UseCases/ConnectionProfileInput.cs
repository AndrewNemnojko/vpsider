using VPSider.Core.Connections;

namespace VPSider.Application.Connections.UseCases;

public sealed record ConnectionProfileInput
{
    public required string Name { get; init; }

    public required string Host { get; init; }

    public int Port { get; init; } = 22;

    public required string Username { get; init; }

    public SshAuthenticationOptions Authentication { get; init; } = new();
}