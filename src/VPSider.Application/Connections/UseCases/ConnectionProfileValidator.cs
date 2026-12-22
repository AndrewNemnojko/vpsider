using VPSider.Core.Connections;

namespace VPSider.Application.Connections.UseCases;

internal static class ConnectionProfileValidator
{
    public static ConnectionProfileInput ValidateAndNormalize(
        ConnectionProfileInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var name = input.Name?.Trim();
        var host = input.Host?.Trim();
        var username = input.Username?.Trim();

        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Connection name is required.");

        if (name.Any(char.IsControl))
            throw new ArgumentException(
                "Connection name contains invalid characters.");

        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("Host is required.");

        if (host.Any(char.IsWhiteSpace) || host.Any(char.IsControl))
            throw new ArgumentException(
                "Host contains invalid characters.");

        if (string.IsNullOrWhiteSpace(username))
            throw new ArgumentException("Username is required.");

        if (username.Any(char.IsWhiteSpace) || username.Any(char.IsControl))
            throw new ArgumentException(
                "Username contains invalid characters.");

        if (input.Port is < 1 or > 65535)
            throw new ArgumentException(
                "Port must be between 1 and 65535.");

        var authentication = input.Authentication;

        if (authentication is null)
            throw new ArgumentException(
                "Authentication options are required.");

        if (!Enum.IsDefined(authentication.Method))
            throw new ArgumentException(
                "Invalid authentication method.");

        authentication = authentication.Method switch
        {
            SshAuthenticationMethod.Agent =>
                authentication with
                {
                    PrivateKeyPath = null
                },

            SshAuthenticationMethod.Password =>
                authentication with
                {
                    PrivateKeyPath = null
                },

            SshAuthenticationMethod.PrivateKey =>
                ValidatePrivateKey(authentication),

            _ => throw new ArgumentException(
                "Unsupported authentication method.")
        };

        return input with
        {
            Name = name,
            Host = host,
            Username = username,
            Authentication = authentication
        };
    }

    private static SshAuthenticationOptions ValidatePrivateKey(
        SshAuthenticationOptions authentication)
    {
        var keyPath = authentication.PrivateKeyPath?.Trim();

        if (string.IsNullOrWhiteSpace(keyPath))
            throw new ArgumentException(
                "Private key path is required.");

        return authentication with
        {
            PrivateKeyPath = keyPath
        };
    }
}