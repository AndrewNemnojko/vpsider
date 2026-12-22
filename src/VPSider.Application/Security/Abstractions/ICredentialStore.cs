namespace VPSider.Application.Security.Abstractions;

public interface ICredentialStore
{
    char[]? Get(string key);

    void Set(string key, ReadOnlySpan<char> secret);

    bool Delete(string key);
}