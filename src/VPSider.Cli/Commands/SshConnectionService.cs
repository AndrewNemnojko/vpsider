using Renci.SshNet.Common;

using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Connections.Models;
using VPSider.Core.Connections;

namespace VPSider.Cli.Commands;

public sealed class SshConnectionService
{
    private readonly IServerConnector _connector;
    private readonly SshCredentialPrompt _credentialPrompt;

    public SshConnectionService(
        IServerConnector connector,
        SshCredentialPrompt credentialPrompt)
    {
        _connector = connector;
        _credentialPrompt = credentialPrompt;
    }

    public async Task<IServerSession> ConnectAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken = default)
    {
        using var credentials = _credentialPrompt.Read(
            profile,
            out var passwordWasPrompted);

        try
        {
            var session = await _connector.ConnectAsync(
                profile,
                credentials,
                cancellationToken);

            if (passwordWasPrompted &&
                profile.Authentication.Method == SshAuthenticationMethod.Password &&
                credentials.Password is { Length: > 0 } password)
            {
                _credentialPrompt.OfferToRememberPassword(profile, password);
            }

            return session;
        }
        catch (SshAuthenticationException) when (
            profile.Authentication.Method == SshAuthenticationMethod.Password &&
            !passwordWasPrompted)
        {
            _credentialPrompt.ForgetPassword(profile);

            using var replacement = _credentialPrompt.ReadPassword();

            var session = await _connector.ConnectAsync(
                profile,
                replacement,
                cancellationToken);

            if (replacement.Password is { Length: > 0 } password)
            {
                _credentialPrompt.OfferToRememberPassword(profile, password);
            }

            return session;
        }
        catch (SshPassPhraseNullOrEmptyException) when (
            profile.Authentication.Method == SshAuthenticationMethod.PrivateKey &&
            credentials.PrivateKeyPassphrase is not { Length: > 0 })
        {
            var passphrase = _credentialPrompt.ReadPrivateKeyPassphrase();

            using var replacement = new SshConnectionCredentials
            {
                PrivateKeyPassphrase = passphrase
            };

            var session = await _connector.ConnectAsync(
                profile,
                replacement,
                cancellationToken);

            _credentialPrompt.OfferToRememberPrivateKeyPassphrase(
                profile,
                passphrase);

            return session;
        }
        catch (SshException exception) when (
            profile.Authentication.Method == SshAuthenticationMethod.PrivateKey &&
            credentials.PrivateKeyPassphrase is { Length: > 0 } &&
            exception.Message.Contains(
                "passphrase",
                StringComparison.OrdinalIgnoreCase))
        {
            _credentialPrompt.ForgetPrivateKeyPassphrase(profile);

            var passphrase = _credentialPrompt.ReadPrivateKeyPassphrase();

            using var replacement = new SshConnectionCredentials
            {
                PrivateKeyPassphrase = passphrase
            };

            var session = await _connector.ConnectAsync(
                profile,
                replacement,
                cancellationToken);

            _credentialPrompt.OfferToRememberPrivateKeyPassphrase(
                profile,
                passphrase);

            return session;
        }
    }
}
