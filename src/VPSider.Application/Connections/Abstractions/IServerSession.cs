namespace VPSider.Application.Connections.Abstractions;

public interface IServerSession : IAsyncDisposable
{
    Guid ProfileId { get; }

    bool IsConnected { get; }

    IRemoteCommandExecutor Commands { get; }
}
