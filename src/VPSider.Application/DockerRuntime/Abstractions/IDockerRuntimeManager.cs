using VPSider.Application.Connections.Abstractions;
using VPSider.Application.DockerRuntime.Models;

namespace VPSider.Application.DockerRuntime.Abstractions;

public interface IDockerRuntimeManager
{
    Task<DockerRuntimeResponse> ListContainersAsync(
        IServerSession session,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default);

    Task<DockerRuntimeResponse> ExecuteAsync(
        IServerSession session,
        string containerId,
        DockerContainerAction action,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default);
}
