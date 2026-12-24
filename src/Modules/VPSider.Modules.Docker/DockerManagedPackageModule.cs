using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Packages.Abstractions;
using VPSider.Application.Packages.Models;

namespace VPSider.Modules.Docker;

public sealed class DockerManagedPackageModule : IManagedPackageModule
{
    private const string EngineComponent = "engine";
    private const string DaemonComponent = "daemon";
    private const string ComposeComponent = "compose";

    public string Id => "docker";

    public string Name => "Docker";

    public async Task<IReadOnlyList<ManagedPackageStatus>> InspectAsync(
        IServerSession session,
        CancellationToken cancellationToken = default)
    {
        var probe = await ProbeAsync(session, cancellationToken);
        var engineSource = GetEngineSource(probe);
        var composeSource = GetComposeSource(probe);
        IReadOnlyList<ManagedPackageAction> engineActions = engineSource switch
        {
            Source.AptDockerCe or Source.AptDockerIo or Source.Snap =>
                new[] { ManagedPackageAction.Update, ManagedPackageAction.Remove },
            Source.None when probe.AptAvailable && probe.CliVersion is null =>
                new[] { ManagedPackageAction.Install },
            _ => []
        };
        IReadOnlyList<ManagedPackageAction> daemonActions = engineSource is Source.AptDockerCe or Source.AptDockerIo or Source.Snap
            ? [ManagedPackageAction.Update]
            : [];
        IReadOnlyList<ManagedPackageAction> composeActions = composeSource switch
        {
            Source.AptComposePlugin or Source.AptComposeV2 or Source.AptComposeLegacy =>
                new[] { ManagedPackageAction.Update, ManagedPackageAction.Remove },
            Source.Snap => [ManagedPackageAction.Update],
            Source.None when probe.AptAvailable && probe.ComposeVersion is null && probe.ComposeCandidateAvailable =>
                [ManagedPackageAction.Install],
            _ => []
        };

        var engineInstalled = probe.CliVersion is not null || engineSource != Source.None;
        var daemonInstalled = probe.DaemonVersion is not null ||
                              probe.Packages.ContainsKey("docker-ce") ||
                              probe.Packages.ContainsKey("docker.io") ||
                              probe.SnapVersion is not null;
        var composeInstalled = probe.ComposeVersion is not null || composeSource != Source.None;

        return
        [
            new ManagedPackageStatus(
                Id,
                "Docker Engine",
                engineInstalled ? ManagedPackageState.Installed : PackageMissingState(probe),
                probe.CliVersion ?? GetEnginePackageVersion(probe),
                $"{FormatEngineSource(probe, engineSource)}; CLI: {probe.CliVersion ?? "unavailable"}.",
                engineActions,
                EngineComponent),
            new ManagedPackageStatus(
                Id,
                "Docker Compose",
                composeInstalled ? ManagedPackageState.Installed : PackageMissingState(probe),
                probe.ComposeVersion ?? GetComposePackageVersion(probe),
                $"{FormatSource(composeSource)}; Compose: {probe.ComposeVersion ?? "not found"}.",
                composeActions,
                ComposeComponent),
            new ManagedPackageStatus(
                Id,
                "Docker Daemon",
                daemonInstalled ? ManagedPackageState.Installed : PackageMissingState(probe),
                probe.DaemonVersion,
                $"{FormatDaemonSource(engineSource)}; service: {probe.ServiceState}; daemon: {(probe.DaemonVersion is null ? "unavailable" : "reachable")}.",
                daemonActions,
                DaemonComponent)
        ];
    }

    public async Task<ManagedPackageOperationPlan> PrepareAsync(
        IServerSession session,
        string componentId,
        ManagedPackageAction action,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default)
    {
        var probe = await ProbeAsync(session, cancellationToken);
        var source = componentId switch
        {
            EngineComponent or DaemonComponent => GetEngineSource(probe),
            ComposeComponent => GetComposeSource(probe),
            _ => Source.None
        };
        var packages = GetPackages(componentId, action, source, probe);
        if (packages.Count == 0)
            return Unavailable(componentId, action, "No supported package source was detected for this component.");

        var currentVersion = componentId switch
        {
            EngineComponent => probe.CliVersion ?? GetEnginePackageVersion(probe),
            DaemonComponent => probe.DaemonVersion ?? GetEnginePackageVersion(probe),
            ComposeComponent => probe.ComposeVersion ?? GetComposePackageVersion(probe),
            _ => null
        };
        var packageCurrentVersion = packages
            .Select(package => probe.Packages.GetValueOrDefault(package))
            .FirstOrDefault(version => version is not null);
        currentVersion = packageCurrentVersion ?? currentVersion;
        if (source == Source.Snap)
            currentVersion = probe.SnapVersion;

        var privilegeCheck = await session.Commands.ExecutePrivilegedAsync(
            "true",
            sudoPassword,
            TimeSpan.FromSeconds(10),
            cancellationToken);
        if (privilegeCheck.StandardError.Contains("VPSIDER_SUDO_REQUIRED", StringComparison.Ordinal))
        {
            return Unavailable(
                componentId,
                action,
                "This operation requires root or sudo. Enter the sudo password to prepare the preview.",
                currentVersion,
                requiresPrivilegePassword: true);
        }
        if (privilegeCheck.StandardError.Contains("VPSIDER_SUDO_UNAVAILABLE", StringComparison.Ordinal))
            return Unavailable(componentId, action, "This SSH account is not root and sudo is not installed.", currentVersion);
        if (!privilegeCheck.Success)
        {
            var rejectedPassword = !sudoPassword.IsEmpty;
            return Unavailable(
                componentId,
                action,
                rejectedPassword
                    ? "Sudo rejected the password. Enter it again."
                    : privilegeCheck.StandardError.Trim(),
                currentVersion,
                rejectedPassword);
        }

        if (source == Source.Snap)
        {
            var targetVersion = probe.SnapLatestVersion;
            if (action == ManagedPackageAction.Remove && componentId == ComposeComponent)
                return Unavailable(componentId, action, "Compose is bundled with the Docker Snap; removing Compose separately is not supported.");
            if (action == ManagedPackageAction.Remove && componentId == EngineComponent)
            {
                return new ManagedPackageOperationPlan(
                    Id, componentId, action, currentVersion, null,
                    "This removes the Docker Snap, including Engine, daemon and bundled Compose.",
                    true);
            }
            if (string.IsNullOrWhiteSpace(targetVersion))
                return Unavailable(componentId, action, "Could not determine the target version from the Snap channel.", currentVersion);

            return new ManagedPackageOperationPlan(
                Id, componentId, action, currentVersion, targetVersion,
                "The Snap package contains Docker components that may be updated together.",
                !string.Equals(currentVersion, targetVersion, StringComparison.Ordinal));
        }

        var packageList = string.Join(' ', packages);
        var operation = action switch
        {
            ManagedPackageAction.Install => $"apt-get -s install -y {packageList}",
            ManagedPackageAction.Update => $"apt-get -s install --only-upgrade -y {packageList}",
            ManagedPackageAction.Remove => $"apt-get -s remove -y {packageList}",
            _ => string.Empty
        };
        var metadataResult = await session.Commands.ExecutePrivilegedAsync(
            "apt-get update -qq",
            sudoPassword,
            TimeSpan.FromMinutes(3),
            cancellationToken);
        if (!metadataResult.Success)
        {
            var message = metadataResult.StandardError.Contains("VPSIDER_SUDO_REQUIRED", StringComparison.Ordinal)
                ? "APT metadata refresh requires root or sudo. Enter the sudo password to continue."
                : string.IsNullOrWhiteSpace(metadataResult.StandardError)
                    ? "Could not refresh APT metadata. Check network access and package repositories."
                    : metadataResult.StandardError.Trim();
            var needsPassword = metadataResult.StandardError.Contains("VPSIDER_SUDO_REQUIRED", StringComparison.Ordinal);
            return Unavailable(componentId, action, message, currentVersion, needsPassword);
        }

        var command = action == ManagedPackageAction.Remove
            ? $"{operation} 2>&1"
            : $"candidate=$(apt-cache policy {packages[0]} 2>/dev/null | awk '/Candidate:/ {{ print $2; exit }}'); printf '__TARGET__%s\\n' \"$candidate\"; {operation} 2>&1";

        var result = await session.Commands.ExecuteAsync(
            command,
            TimeSpan.FromSeconds(30),
            cancellationToken);
        if (!result.Success)
        {
            var error = string.IsNullOrWhiteSpace(result.StandardError)
                ? "Could not refresh APT metadata or simulate this operation. Check sudo access and network connectivity."
                : result.StandardError.Trim();
            return Unavailable(componentId, action, error, currentVersion);
        }

        var lines = SplitLines(result.StandardOutput);
        var targetVersionValue = Marker(lines, "__TARGET__");
        var packageChanges = string.Join(", ", lines
            .Where(line => line.StartsWith("Inst ", StringComparison.Ordinal) ||
                           line.StartsWith("Remv ", StringComparison.Ordinal))
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1))
            .Where(package => !string.IsNullOrWhiteSpace(package))
            .Distinct(StringComparer.Ordinal));

        if (action != ManagedPackageAction.Remove &&
            (string.IsNullOrWhiteSpace(targetVersionValue) || targetVersionValue == "(none)"))
        {
            return Unavailable(componentId, action, "APT could not find a candidate version for this package.", currentVersion);
        }

        var canExecute = !string.IsNullOrWhiteSpace(packageChanges);
        var details = action == ManagedPackageAction.Remove
            ? canExecute
                ? $"Will remove: {packageChanges}."
                : "APT reports no package changes; nothing would be removed."
            : string.IsNullOrWhiteSpace(packageChanges)
                ? "APT reports no package changes."
                : $"Packages changing: {packageChanges}";

        if (!canExecute && action == ManagedPackageAction.Update)
            details = $"Already current at {currentVersion}. No package changes are required.";

        if (source == Source.AptDockerIo && (componentId is EngineComponent or DaemonComponent))
            details += " docker.io bundles engine and daemon, so both change together.";

        return new ManagedPackageOperationPlan(
            Id, componentId, action, currentVersion, targetVersionValue, details, canExecute);
    }

    public async Task<ManagedPackageOperationResult> ExecuteAsync(
        IServerSession session,
        ManagedPackageOperationPlan plan,
        ReadOnlyMemory<byte> sudoPassword = default,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!session.IsConnected)
            return new ManagedPackageOperationResult(false, "SSH session is not connected.");

        var probe = await ProbeAsync(session, cancellationToken);
        var source = plan.ComponentId switch
        {
            EngineComponent or DaemonComponent => GetEngineSource(probe),
            ComposeComponent => GetComposeSource(probe),
            _ => Source.None
        };
        var packages = GetPackages(plan.ComponentId, plan.Action, source, probe);
        if (!plan.CanExecute || packages.Count == 0)
            return new ManagedPackageOperationResult(false, "The operation is no longer available for the current installation.");

        var refreshedPlan = await PrepareAsync(session, plan.ComponentId, plan.Action, sudoPassword, cancellationToken);
        if (!refreshedPlan.CanExecute || !string.Equals(plan.TargetVersion, refreshedPlan.TargetVersion, StringComparison.Ordinal))
            return new ManagedPackageOperationResult(false, "The update target changed. Review the package plan again before applying it.");

        var command = source == Source.Snap
            ? plan.Action == ManagedPackageAction.Remove
                ? "snap remove docker"
                : "snap refresh docker"
            : plan.Action switch
            {
                ManagedPackageAction.Install => $"apt-get install -y {string.Join(' ', packages)}",
                ManagedPackageAction.Update => $"apt-get install --only-upgrade -y {string.Join(' ', packages)}",
                ManagedPackageAction.Remove => $"apt-get remove -y {string.Join(' ', packages)}",
                _ => null
            };

        if (command is null)
            return new ManagedPackageOperationResult(false, "Unsupported operation.");

        var result = await session.Commands.ExecutePrivilegedAsync(
            command,
            sudoPassword,
            TimeSpan.FromMinutes(10),
            cancellationToken);
        var output = string.Join(
            Environment.NewLine,
            new[] { result.StandardOutput.Trim(), result.StandardError.Trim() }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
        if (result.StandardError.Contains("VPSIDER_SUDO_REQUIRED", StringComparison.Ordinal))
            output = "Root or sudo authorization is required. Reopen the operation and enter the sudo password.";
        else if (result.StandardError.Contains("VPSIDER_SUDO_UNAVAILABLE", StringComparison.Ordinal))
            output = "This SSH account is not root and sudo is not installed.";

        return new ManagedPackageOperationResult(
            result.Success,
            result.Success
                ? $"Operation completed. Expected version: {plan.TargetVersion ?? "removed"}."
                : string.IsNullOrWhiteSpace(output) ? $"Operation failed (exit {result.ExitCode?.ToString() ?? "unknown"})." : output);
    }

    private static async Task<Probe> ProbeAsync(
        IServerSession session,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!session.IsConnected)
            throw new InvalidOperationException("SSH session is not connected.");

        const string command = """
            if command -v docker >/dev/null 2>&1; then
              docker --version 2>/dev/null || true
              daemon_version=$(docker info --format '{{.ServerVersion}}' 2>/dev/null || true)
              compose_version=$(docker compose version --short 2>/dev/null || docker-compose version --short 2>/dev/null || true)
            else
              daemon_version=''
              compose_version=''
            fi
            printf '__DAEMON__%s\n' "${daemon_version:-}"
            printf '__COMPOSE__%s\n' "${compose_version:-}"
            service_state=$(systemctl is-active docker 2>/dev/null || true)
            if [ "$service_state" != "active" ]; then
              snap_service_state=$(systemctl is-active snap.docker.dockerd 2>/dev/null || true)
              if [ -n "$snap_service_state" ]; then service_state=$snap_service_state; fi
            fi
            printf '__SERVICE__%s\n' "${service_state:-unknown}"
            if command -v apt-get >/dev/null 2>&1; then printf '%s\n' '__APT__'; fi
            for package in docker-ce docker-ce-cli docker.io docker-compose-plugin docker-compose-v2 docker-compose; do
              package_info=$(dpkg-query -W -f='${db:Status-Status}|${Version}' "$package" 2>/dev/null || true)
              case "$package_info" in
                installed\|*) printf '__PKG__%s|%s\n' "$package" "${package_info#installed|}" ;;
              esac
            done
            if command -v apt-cache >/dev/null 2>&1; then
              compose_candidate=$(apt-cache policy docker-compose-plugin 2>/dev/null | awk '/Candidate:/ { print $2; exit }')
              if [ -n "$compose_candidate" ] && [ "$compose_candidate" != '(none)' ]; then printf '%s\n' '__COMPOSE_CANDIDATE__'; fi
            fi
            if command -v snap >/dev/null 2>&1; then
              snap list docker 2>/dev/null | awk 'NR == 2 { printf "__SNAP_INSTALLED__%s\n", $2 }'
              snap info docker 2>/dev/null | awk -F': ' '/^latest\/stable:/ { print "__SNAP_LATEST__" $2; exit }'
            fi
            """;

        var result = await session.Commands.ExecuteAsync(command, TimeSpan.FromSeconds(30), cancellationToken);
        if (!result.Success)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.StandardError)
                ? "Could not inspect Docker on this server."
                : result.StandardError.Trim());

        var lines = SplitLines(result.StandardOutput);
        var packages = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines.Where(line => line.StartsWith("__PKG__", StringComparison.Ordinal)))
        {
            var value = line["__PKG__".Length..].Split('|', 2);
            if (value.Length == 2)
                packages[value[0]] = value[1];
        }

        var cliLine = lines.FirstOrDefault(line => line.StartsWith("Docker version ", StringComparison.OrdinalIgnoreCase));
        return new Probe(
            lines,
            packages,
            cliLine is null ? null : ParseVersion(cliLine, "Docker version "),
            Marker(lines, "__DAEMON__"),
            Marker(lines, "__COMPOSE__"),
            Marker(lines, "__SERVICE__") ?? "unknown",
            lines.Contains("__APT__", StringComparer.Ordinal),
            lines.Contains("__COMPOSE_CANDIDATE__", StringComparer.Ordinal),
            Marker(lines, "__SNAP_INSTALLED__"),
            Marker(lines, "__SNAP_LATEST__"));
    }

    private static IReadOnlyList<string> GetPackages(string componentId, ManagedPackageAction action, Source source, Probe probe)
    {
        if (componentId == EngineComponent)
        {
            if (action == ManagedPackageAction.Install && source == Source.None) return ["docker.io"];
            if (action == ManagedPackageAction.Remove && source == Source.AptDockerCe) return ["docker-ce", "docker-ce-cli"];
            if (source == Source.AptDockerCe) return ["docker-ce-cli"];
            if (source == Source.AptDockerIo) return ["docker.io"];
            if (source == Source.Snap) return ["docker"];
        }

        if (componentId == DaemonComponent)
        {
            if (source == Source.AptDockerCe) return ["docker-ce"];
            if (source == Source.AptDockerIo) return ["docker.io"];
            if (source == Source.Snap) return ["docker"];
        }

        if (componentId == ComposeComponent)
        {
            if (action == ManagedPackageAction.Install && source == Source.None && probe.ComposeCandidateAvailable)
                return ["docker-compose-plugin"];
            if (source == Source.AptComposePlugin) return ["docker-compose-plugin"];
            if (source == Source.AptComposeV2) return ["docker-compose-v2"];
            if (source == Source.AptComposeLegacy) return ["docker-compose"];
            if (source == Source.Snap && action == ManagedPackageAction.Update) return ["docker"];
        }

        return [];
    }

    private static Source GetEngineSource(Probe probe)
    {
        if (probe.Packages.ContainsKey("docker-ce-cli") || probe.Packages.ContainsKey("docker-ce")) return Source.AptDockerCe;
        if (probe.Packages.ContainsKey("docker.io")) return Source.AptDockerIo;
        if (probe.SnapVersion is not null) return Source.Snap;
        return Source.None;
    }

    private static Source GetComposeSource(Probe probe)
    {
        if (probe.Packages.ContainsKey("docker-compose-plugin")) return Source.AptComposePlugin;
        if (probe.Packages.ContainsKey("docker-compose-v2")) return Source.AptComposeV2;
        if (probe.Packages.ContainsKey("docker-compose")) return Source.AptComposeLegacy;
        if (probe.SnapVersion is not null && probe.ComposeVersion is not null) return Source.Snap;
        return Source.None;
    }

    private static ManagedPackageState PackageMissingState(Probe probe) =>
        probe.AptAvailable ? ManagedPackageState.NotInstalled : ManagedPackageState.Unsupported;

    private static string? GetEnginePackageVersion(Probe probe) =>
        probe.Packages.GetValueOrDefault("docker-ce-cli") ??
        probe.Packages.GetValueOrDefault("docker-ce") ??
        probe.Packages.GetValueOrDefault("docker.io") ?? probe.SnapVersion;

    private static string? GetComposePackageVersion(Probe probe) =>
        probe.Packages.GetValueOrDefault("docker-compose-plugin") ??
        probe.Packages.GetValueOrDefault("docker-compose-v2") ??
        probe.Packages.GetValueOrDefault("docker-compose") ??
        (probe.SnapVersion is not null ? probe.SnapVersion : null);

    private static string FormatSource(Source source) => source switch
    {
        Source.AptDockerCe => "APT docker-ce",
        Source.AptDockerIo => "APT docker.io",
        Source.AptComposePlugin => "APT Compose plugin",
        Source.AptComposeV2 => "APT docker-compose-v2",
        Source.AptComposeLegacy => "APT docker-compose",
        Source.Snap => "Snap",
        Source.None => "Not separately managed",
        _ => "Unknown"
    };

    private static string FormatEngineSource(Probe probe, Source source) => source switch
    {
        Source.AptDockerCe when probe.Packages.ContainsKey("docker-ce-cli") => "APT docker-ce-cli",
        Source.AptDockerCe => "APT docker-ce CLI",
        Source.AptDockerIo => "APT docker.io (Engine + daemon)",
        Source.Snap => "Snap (Engine + daemon)",
        _ => FormatSource(source)
    };

    private static string FormatDaemonSource(Source source) => source switch
    {
        Source.AptDockerCe => "APT docker-ce",
        Source.AptDockerIo => "APT docker.io (Engine + daemon)",
        Source.Snap => "Snap (Engine + daemon)",
        _ => FormatSource(source)
    };

    private ManagedPackageOperationPlan Unavailable(
        string componentId,
        ManagedPackageAction action,
        string details,
        string? currentVersion = null,
        bool requiresPrivilegePassword = false) =>
        new(Id, componentId, action, currentVersion, null, details, false, requiresPrivilegePassword);

    private static string[] SplitLines(string value) =>
        value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string? Marker(IEnumerable<string> lines, string marker)
    {
        var line = lines.FirstOrDefault(value => value.StartsWith(marker, StringComparison.Ordinal));
        return line is null ? null : line[marker.Length..];
    }

    private static string ParseVersion(string value, string marker)
    {
        var start = marker.Length;
        var end = value.IndexOf(',', start);
        return end < 0 ? value[start..].Trim() : value[start..end].Trim();
    }

    private enum Source
    {
        None,
        AptDockerCe,
        AptDockerIo,
        AptComposePlugin,
        AptComposeV2,
        AptComposeLegacy,
        Snap
    }

    private sealed record Probe(
        IReadOnlyList<string> Lines,
        IReadOnlyDictionary<string, string> Packages,
        string? CliVersion,
        string? DaemonVersion,
        string? ComposeVersion,
        string ServiceState,
        bool AptAvailable,
        bool ComposeCandidateAvailable,
        string? SnapVersion,
        string? SnapLatestVersion);
}
