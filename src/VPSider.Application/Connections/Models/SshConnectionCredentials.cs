namespace VPSider.Application.Connections.Models;

public sealed class SshConnectionCredentials : IDisposable
{
    public char[]? Password { get; init; }

    public char[]? PrivateKeyPassphrase { get; init; }

    public void Dispose()
    {
        if (Password is not null)
            Array.Clear(Password, 0, Password.Length);

        if (PrivateKeyPassphrase is not null)
            Array.Clear(
                PrivateKeyPassphrase,
                0,
                PrivateKeyPassphrase.Length);
    }
}
