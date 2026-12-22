namespace VPSider.Application.Connections.Models;

public sealed record SshHostKeyChallenge
{
    public required string Host { get; init; }

    public required int Port { get; init; }

    public required string KeyType { get; init; }

    public required string Fingerprint { get; init; }

    public string? PreviousFingerprint { get; init; }

    public bool IsKeyChanged => PreviousFingerprint is not null;
}
