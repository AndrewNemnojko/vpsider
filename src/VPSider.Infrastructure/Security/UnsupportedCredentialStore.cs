using VPSider.Application.Security.Abstractions;

namespace VPSider.Infrastructure.Security;

public sealed class UnsupportedCredentialStore : ICredentialStore
{
    public char[]? Get(string key)
    {
        return null;
    }

    public void Set(string key, ReadOnlySpan<char> secret)
    {
        throw new PlatformNotSupportedException(
            "Persistent credential storage is not supported on this platform.");
    }

    public bool Delete(string key)
    {
        return false;
    }
}