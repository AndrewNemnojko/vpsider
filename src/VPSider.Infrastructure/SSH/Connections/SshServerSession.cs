using Renci.SshNet;

using VPSider.Application.Connections.Abstractions;
using VPSider.Infrastructure.SSH.Commands;

namespace VPSider.Infrastructure.SSH.Connections;

public sealed class SshServerSession : IServerSession
{
    private readonly SshClient _client;
    private readonly IDisposable[] _ownedResources;

    public Guid ProfileId { get; }

    public bool IsConnected => _client.IsConnected;

    public IRemoteCommandExecutor Commands { get; }

    public SshServerSession(
        Guid profileId,
        SshClient client,
        IDisposable[] ownedResources)
    {
        ProfileId = profileId;
        _client = client;
        _ownedResources = ownedResources;

        Commands = new SshRemoteCommandExecutor(client);
    }

    public ValueTask DisposeAsync()
    {
        var errors = new List<Exception>();

        try
        {
            if (_client.IsConnected)
                _client.Disconnect();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        try
        {
            _client.Dispose();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        foreach (var resource in _ownedResources.Reverse())
        {
            try
            {
                resource.Dispose();
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        if (errors.Count == 1)
            throw errors[0];

        if (errors.Count > 1)
            throw new AggregateException(
                "Errors occurred while disposing the SSH session.",
                errors);

        return ValueTask.CompletedTask;
    }
}
