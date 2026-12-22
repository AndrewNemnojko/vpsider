using Renci.SshNet;
using Renci.SshNet.Common;
using SshNet.Agent;

using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Connections.Models;
using VPSider.Core.Connections;

namespace VPSider.Infrastructure.SSH.Connections;

public sealed class SshServerConnector : IServerConnector
{
    private readonly ISshHostKeyRepository _hostKeys;
    private readonly ISshHostKeyApprovalPrompt _approvalPrompt;

    public SshServerConnector(
        ISshHostKeyRepository hostKeys,
        ISshHostKeyApprovalPrompt approvalPrompt)
    {
        _hostKeys = hostKeys;
        _approvalPrompt = approvalPrompt;
    }

    public async Task<IServerSession> ConnectAsync(
        ConnectionProfile profile,
        SshConnectionCredentials? credentials = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var resources = new List<IDisposable>();
        SshClient? client = null;

        try
        {
            var authentication = CreateAuthentication(
                profile,
                credentials,
                resources);

            var connectionInfo = new ConnectionInfo(
                profile.Host,
                profile.Port,
                profile.Username,
                authentication)
            {
                Timeout = TimeSpan.FromSeconds(20)
            };

            client = new SshClient(connectionInfo);

            EventHandler<HostKeyEventArgs> hostKeyHandler = (_, args) =>
            {
                var known = _hostKeys.Get(
                    profile.Host,
                    profile.Port,
                    args.HostKeyName);

                if (known is not null &&
                    string.Equals(
                        known.Fingerprint,
                        args.FingerPrintSHA256,
                        StringComparison.Ordinal))
                {
                    args.CanTrust = true;
                    return;
                }

                var challenge = new SshHostKeyChallenge
                {
                    Host = profile.Host,
                    Port = profile.Port,
                    KeyType = args.HostKeyName,
                    Fingerprint = args.FingerPrintSHA256,
                    PreviousFingerprint = known?.Fingerprint
                };

                if (!_approvalPrompt.Confirm(challenge))
                {
                    args.CanTrust = false;
                    return;
                }

                _hostKeys.Save(new SshHostKeyPin
                {
                    Host = profile.Host,
                    Port = profile.Port,
                    KeyType = args.HostKeyName,
                    Fingerprint = args.FingerPrintSHA256,
                    TrustedAt = DateTimeOffset.UtcNow
                });

                args.CanTrust = true;
            };

            client.HostKeyReceived += hostKeyHandler;

            try
            {
                await client.ConnectAsync(cancellationToken);
            }
            finally
            {
                client.HostKeyReceived -= hostKeyHandler;
            }

            if (!client.IsConnected)
            {
                throw new InvalidOperationException(
                    "SSH connection was not established.");
            }

            var session = new SshServerSession(
                profile.Id,
                client,
                resources.ToArray());

            resources.Clear();
            client = null;

            return session;
        }
        catch
        {
            client?.Dispose();
            DisposeResources(resources);
            throw;
        }
    }

    private static AuthenticationMethod CreateAuthentication(
        ConnectionProfile profile,
        SshConnectionCredentials? credentials,
        List<IDisposable> resources)
    {
        switch (profile.Authentication.Method)
        {
            case SshAuthenticationMethod.Password:
            {
                if (credentials?.Password is not { Length: > 0 } password)
                {
                    throw new ArgumentException(
                        "Password credentials are required.",
                        nameof(credentials));
                }

                var authentication = new PasswordAuthenticationMethod(
                    profile.Username,
                    new string(password));

                resources.Add(authentication);

                return authentication;
            }

            case SshAuthenticationMethod.PrivateKey:
            {
                var keyPath = profile.Authentication.PrivateKeyPath;

                if (string.IsNullOrWhiteSpace(keyPath))
                {
                    throw new InvalidOperationException(
                        "Private key path is not configured.");
                }

                if (!File.Exists(keyPath))
                {
                    throw new FileNotFoundException(
                        "Private key file was not found.",
                        keyPath);
                }

                var passphrase = credentials?.PrivateKeyPassphrase;

                var privateKey = new PrivateKeyFile(
                    keyPath,
                    passphrase is { Length: > 0 }
                        ? new string(passphrase)
                        : null);

                resources.Add(privateKey);

                var authentication = new PrivateKeyAuthenticationMethod(
                    profile.Username,
                    privateKey);

                resources.Add(authentication);

                return authentication;
            }

            case SshAuthenticationMethod.Agent:
            {
                var agent = new SshAgent();

                SshAgentPrivateKey[] identities;

                try
                {
                    identities = agent.RequestIdentities();
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException(
                        "Unable to access the SSH Agent. " +
                        "Check that the Windows ssh-agent service is running.",
                        exception);
                }

                if (identities.Length == 0)
                {
                    throw new InvalidOperationException(
                        "SSH Agent contains no identities. " +
                        "Load your key using ssh-add first.");
                }

                IPrivateKeySource[] keys = identities;

                var authentication = new PrivateKeyAuthenticationMethod(
                    profile.Username,
                    keys);

                // Keep the agent reference alive for the session.
                resources.Add(new AgentLifetime(agent));
                resources.Add(authentication);

                return authentication;
            }

            default:
                throw new NotSupportedException(
                    "Unsupported SSH authentication method.");
        }
    }

    private static void DisposeResources(
        IEnumerable<IDisposable> resources)
    {
        foreach (var resource in resources.Reverse())
        {
            try
            {
                resource.Dispose();
            }
            catch
            {
                // Preserve the original connection error.
            }
        }
    }

    private sealed class AgentLifetime : IDisposable
    {
        private readonly SshAgent _agent;

        public AgentLifetime(SshAgent agent)
        {
            _agent = agent;
        }

        public void Dispose()
        {
            GC.KeepAlive(_agent);
        }
    }
}
