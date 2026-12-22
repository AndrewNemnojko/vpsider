namespace VPSider.Core.Connections;

public sealed record SshAuthenticationOptions
{
    public SshAuthenticationMethod Method { get; init; }
        = SshAuthenticationMethod.Password;

    public string? PrivateKeyPath { get; init; }
}