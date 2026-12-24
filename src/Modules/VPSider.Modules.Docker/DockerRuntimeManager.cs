using System.Text.Json;

using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Connections.Models;
using VPSider.Application.DockerRuntime.Abstractions;
using VPSider.Application.DockerRuntime.Models;

namespace VPSider.Modules.Docker;

public sealed class DockerRuntimeManager : IDockerRuntimeManager
{
    private const string ListCommand = "docker container ls --all --format '{{json .}}'";

    public async Task<DockerRuntimeResponse> ListContainersAsync(
        IServerSession session,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteDockerCommandAsync(
            session,
            ListCommand,
            sudoPassword,
            TimeSpan.FromSeconds(30),
            cancellationToken);

        if (!result.Success)
            return Failure(result);

        try
        {
            var containers = result.StandardOutput
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(ParseContainer)
                .Where(container => container is not null)
                .Cast<DockerContainer>()
                .OrderByDescending(container => container.IsRunning)
                .ThenBy(container => container.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            return new DockerRuntimeResponse(true, false, "", containers);
        }
        catch (JsonException exception)
        {
            return new DockerRuntimeResponse(
                false,
                false,
                $"Docker returned an unexpected container list: {exception.Message}",
                []);
        }
    }

    public async Task<DockerRuntimeResponse> ExecuteAsync(
        IServerSession session,
        string containerId,
        DockerContainerAction action,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidContainerId(containerId))
            return new DockerRuntimeResponse(false, false, "Invalid container ID.", []);

        var command = action switch
        {
            DockerContainerAction.Start => $"docker container start {containerId}",
            DockerContainerAction.Stop => $"docker container stop --time 10 {containerId}",
            DockerContainerAction.Restart => $"docker container restart --time 10 {containerId}",
            DockerContainerAction.ViewLogs => $"docker container logs --timestamps --tail 200 {containerId}",
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unsupported container action.")
        };

        var result = await ExecuteDockerCommandAsync(
            session,
            command,
            sudoPassword,
            action == DockerContainerAction.ViewLogs
                ? TimeSpan.FromSeconds(30)
                : TimeSpan.FromMinutes(2),
            cancellationToken);

        return result.Success
            ? new DockerRuntimeResponse(true, false, "", [], result.StandardOutput.TrimEnd())
            : Failure(result);
    }

    private static async Task<RemoteCommandResult> ExecuteDockerCommandAsync(
        IServerSession session,
        string command,
        ReadOnlyMemory<byte> sudoPassword,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!session.IsConnected)
            throw new InvalidOperationException("SSH session is not connected.");

        var directResult = await session.Commands.ExecuteAsync(command, timeout, cancellationToken);
        if (directResult.Success || !IsPermissionError(directResult))
            return directResult;

        return await session.Commands.ExecutePrivilegedAsync(
            command,
            sudoPassword,
            timeout,
            cancellationToken);
    }

    private static DockerRuntimeResponse Failure(RemoteCommandResult result)
    {
        var output = string.Join(
            Environment.NewLine,
            new[] { result.StandardError.Trim(), result.StandardOutput.Trim() }
                .Where(value => !string.IsNullOrWhiteSpace(value)));

        var requiresPassword = result.StandardError.Contains("VPSIDER_SUDO_REQUIRED", StringComparison.Ordinal) ||
                               result.StandardError.Contains("incorrect password", StringComparison.OrdinalIgnoreCase) ||
                               result.StandardError.Contains("Sorry, try again", StringComparison.OrdinalIgnoreCase);
        var sudoUnavailable = result.StandardError.Contains("VPSIDER_SUDO_UNAVAILABLE", StringComparison.Ordinal);
        var message = requiresPassword
            ? "Docker socket access requires sudo. Enter the sudo password to continue."
            : sudoUnavailable
                ? "Docker socket access is denied and sudo is not installed. Add this account to the docker group or connect as root."
                : string.IsNullOrWhiteSpace(output)
                    ? $"Docker command failed (exit {result.ExitCode?.ToString() ?? "unknown"})."
                    : output;

        return new DockerRuntimeResponse(false, requiresPassword, message, []);
    }

    private static bool IsPermissionError(RemoteCommandResult result)
    {
        var output = $"{result.StandardError}\n{result.StandardOutput}";
        return output.Contains("permission denied", StringComparison.OrdinalIgnoreCase);
    }

    private static DockerContainer? ParseContainer(string line)
    {
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;

        return new DockerContainer(
            GetProperty(root, "ID"),
            GetProperty(root, "Names"),
            GetProperty(root, "Image"),
            GetProperty(root, "State"),
            GetProperty(root, "Status"),
            GetProperty(root, "Ports"));
    }

    private static string GetProperty(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.ToString() : "";

    private static bool IsValidContainerId(string id) =>
        !string.IsNullOrWhiteSpace(id) &&
        id.Length is >= 12 and <= 64 &&
        id.All(character => char.IsAsciiHexDigit(character));
}
