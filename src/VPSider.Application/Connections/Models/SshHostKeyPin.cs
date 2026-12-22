namespace VPSider.Application.Connections.Models;

public sealed record SshHostKeyPin
{
    public required string Host { get; init; }

    public required int Port { get; init; }

    public required string KeyType { get; init; }

    public required string Fingerprint { get; init; }

    public required DateTimeOffset TrustedAt { get; init; }
}
