using Renci.SshNet.Common;

using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Connections.Models;
using VPSider.Core.Connections;

namespace VPSider.Cli.Commands;

public sealed class SshConnectionService : IAsyncDisposable
{
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(10);

    private readonly IServerConnector _connector;
    private readonly SshCredentialPrompt _credentialPrompt;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<Guid, CachedSession> _sessions = [];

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
        ArgumentNullException.ThrowIfNull(profile);

        await _gate.WaitAsync(cancellationToken);

        try
        {
            if (_sessions.TryGetValue(profile.Id, out var cached))
            {
                if (cached.Session.IsConnected &&
                    DateTimeOffset.UtcNow - cached.LastUsedAt < IdleTimeout)
                {
                    cached.LastUsedAt = DateTimeOffset.UtcNow;
                    return cached.Session;
                }

                _sessions.Remove(profile.Id);
                await cached.Session.DisposeAsync();
            }

            var session = await ConnectNewAsync(profile, cancellationToken);
            _sessions[profile.Id] = new CachedSession(session);
            return session;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void MarkUsed(Guid profileId)
    {
        if (_sessions.TryGetValue(profileId, out var cached))
            cached.LastUsedAt = DateTimeOffset.UtcNow;
    }

    public async Task CloseAsync(
        Guid profileId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            if (_sessions.Remove(profileId, out var cached))
                await cached.Session.DisposeAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();

        try
        {
            foreach (var cached in _sessions.Values)
                await cached.Session.DisposeAsync();

            _sessions.Clear();
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }

    private async Task<IServerSession> ConnectNewAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken)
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

    private sealed class CachedSession(IServerSession session)
    {
        public IServerSession Session { get; } = session;

        public DateTimeOffset LastUsedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
