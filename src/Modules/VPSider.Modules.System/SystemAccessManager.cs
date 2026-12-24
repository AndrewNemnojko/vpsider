using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Connections.Models;
using VPSider.Application.SystemAccess.Abstractions;
using VPSider.Application.SystemAccess.Models;

namespace VPSider.Modules.System;

public sealed class SystemAccessManager : ISystemAccessManager
{
    public async Task<SystemAccessResponse<SystemAccessOverview>> GetOverviewAsync(
        IServerSession session,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default)
    {
        const string command = """
            printf '__USER__%s\n' "$(id -un)"
            printf '__UID__%s\n' "$(id -u)"
            printf '__GROUPS__%s\n' "$(id -Gn)"
            if [ "$(id -u)" -eq 0 ]; then
              printf '%s\n' '__SUDO__root'
            elif ! command -v sudo >/dev/null 2>&1; then
              printf '%s\n' '__SUDO__not installed'
            elif sudo -n true >/dev/null 2>&1; then
              printf '%s\n' '__SUDO__available without password'
            else
              printf '%s\n' '__SUDO__available; password required'
            fi
            """;

        var result = await RunAsync(session, command, sudoPassword, cancellationToken);
        if (!result.Success)
            return Fail<SystemAccessOverview>(result);

        var lines = SplitLines(result.StandardOutput);
        var username = Marker(lines, "__USER__") ?? "unknown";
        var userId = Marker(lines, "__UID__") ?? "unknown";
        var groups = (Marker(lines, "__GROUPS__") ?? "")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var sudo = Marker(lines, "__SUDO__") ?? "unknown";

        return new SystemAccessResponse<SystemAccessOverview>(
            true,
            false,
            "",
            new SystemAccessOverview(username, userId, groups, sudo));
    }

    public async Task<SystemAccessResponse<IReadOnlyList<SystemUserAccount>>> GetUsersAsync(
        IServerSession session,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default)
    {
        const string command = """
            if ! command -v getent >/dev/null 2>&1; then
              printf '%s\n' 'getent is not installed' >&2
              exit 127
            fi
            getent passwd | awk -F: '$3 == 0 || ($3 >= 1000 && $3 < 60000) { printf "%s|%s|%s|%s|%s\n", $1, $3, $4, $6, $7 }'
            """;

        var result = await RunAsync(session, command, sudoPassword, cancellationToken);
        if (!result.Success)
            return Fail<IReadOnlyList<SystemUserAccount>>(result);

        var users = SplitLines(result.StandardOutput)
            .Select(line => line.Split('|'))
            .Where(fields => fields.Length == 5)
            .Select(fields => new SystemUserAccount(fields[0], fields[1], fields[2], fields[3], fields[4]))
            .OrderBy(user => user.UserId == "0" ? 0 : 1)
            .ThenBy(user => user.Username, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new SystemAccessResponse<IReadOnlyList<SystemUserAccount>>(true, false, "", users);
    }

    public async Task<SystemAccessResponse<IReadOnlyList<SystemGroupAccount>>> GetGroupsAsync(
        IServerSession session,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default)
    {
        const string command = """
            if ! command -v getent >/dev/null 2>&1; then
              printf '%s\n' 'getent is not installed' >&2
              exit 127
            fi
            getent group | awk -F: '{ printf "%s|%s|%s\n", $1, $3, $4 }'
            """;

        var result = await RunAsync(session, command, sudoPassword, cancellationToken);
        if (!result.Success)
            return Fail<IReadOnlyList<SystemGroupAccount>>(result);

        var groups = SplitLines(result.StandardOutput)
            .Select(line => line.Split('|'))
            .Where(fields => fields.Length == 3)
            .Select(fields => new SystemGroupAccount(
                fields[0],
                fields[1],
                fields[2].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
            .OrderBy(group => group.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new SystemAccessResponse<IReadOnlyList<SystemGroupAccount>>(true, false, "", groups);
    }

    public async Task<SystemAccessResponse<IReadOnlyList<string>>> GetLoginHistoryAsync(
        IServerSession session,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default)
    {
        const string command = """
            if command -v last >/dev/null 2>&1; then
              last -F -w -n 30 2>/dev/null || last -n 30 2>/dev/null
            else
              printf '%s\n' 'The last command is not installed.' >&2
              exit 127
            fi
            """;

        var result = await RunAsync(session, command, sudoPassword, cancellationToken);
        if (!result.Success)
            return Fail<IReadOnlyList<string>>(result);

        return new SystemAccessResponse<IReadOnlyList<string>>(
            true,
            false,
            "",
            SplitLines(result.StandardOutput));
    }

    private static async Task<RemoteCommandResult> RunAsync(
        IServerSession session,
        string command,
        ReadOnlyMemory<byte> sudoPassword,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!session.IsConnected)
            throw new InvalidOperationException("SSH session is not connected.");

        var result = await session.Commands.ExecuteAsync(command, TimeSpan.FromSeconds(30), cancellationToken);
        if (result.Success || !IsPermissionError(result))
            return result;

        return await session.Commands.ExecutePrivilegedAsync(
            command,
            sudoPassword,
            TimeSpan.FromSeconds(30),
            cancellationToken);
    }

    private static bool IsPermissionError(RemoteCommandResult result) =>
        $"{result.StandardError}\n{result.StandardOutput}"
            .Contains("permission denied", StringComparison.OrdinalIgnoreCase);

    private static SystemAccessResponse<T> Fail<T>(RemoteCommandResult result)
    {
        var requiresPassword = result.StandardError.Contains("VPSIDER_SUDO_REQUIRED", StringComparison.Ordinal) ||
                               result.StandardError.Contains("incorrect password", StringComparison.OrdinalIgnoreCase) ||
                               result.StandardError.Contains("Sorry, try again", StringComparison.OrdinalIgnoreCase);
        var unavailable = result.StandardError.Contains("VPSIDER_SUDO_UNAVAILABLE", StringComparison.Ordinal);
        var message = requiresPassword
            ? "This information requires sudo. Enter the sudo password to continue."
            : unavailable
                ? "Access was denied and sudo is not installed."
                : string.IsNullOrWhiteSpace(result.StandardError)
                    ? $"Remote command failed (exit {result.ExitCode?.ToString() ?? "unknown"})."
                    : result.StandardError.Trim();

        return new SystemAccessResponse<T>(false, requiresPassword, message, default);
    }

    private static string[] SplitLines(string value) =>
        value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string? Marker(IEnumerable<string> lines, string marker)
    {
        var line = lines.FirstOrDefault(value => value.StartsWith(marker, StringComparison.Ordinal));
        return line is null ? null : line[marker.Length..];
    }
}
