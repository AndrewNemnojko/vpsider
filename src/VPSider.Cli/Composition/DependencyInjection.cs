using Microsoft.Extensions.DependencyInjection;

using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Connections.UseCases;
using VPSider.Application.Security.Abstractions;
using VPSider.Application.Servers.Abstractions;
using VPSider.Application.Servers.UseCases;

using VPSider.Cli.Commands;
using VPSider.Infrastructure.Configuration;
using VPSider.Infrastructure.Linux.Monitoring;
using VPSider.Infrastructure.Linux.ServerInformation;
using VPSider.Infrastructure.Persistence.Connections;
using VPSider.Infrastructure.Security;
using VPSider.Infrastructure.SSH.Connections;
using VPSider.Terminal.Navigation;
using VPSider.Terminal.Rendering;

namespace VPSider.Cli.Composition;

public static class DependencyInjection
{
    public static IServiceCollection AddVPSider(
        this IServiceCollection services)
    {
        var paths = ApplicationPaths.CreateDefault();

        paths.EnsureDirectories();

        services.AddSingleton(paths);

        // Persistence
        services.AddSingleton<
            IConnectionProfileRepository,
            JsonConnectionProfileRepository>();

        services.AddSingleton<
            ISshHostKeyRepository,
            JsonSshHostKeyRepository>();

        // Security
        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<
                ICredentialStore,
                WindowsCredentialStore>();
        }
        else
        {
            services.AddSingleton<
                ICredentialStore,
                UnsupportedCredentialStore>();
        }

        // SSH
        services.AddSingleton<
            ISshHostKeyApprovalPrompt,
            ConsoleSshHostKeyApprovalPrompt>();

        services.AddTransient<
            IServerConnector,
            SshServerConnector>();

        // Connection use cases
        services.AddTransient<CreateConnectionProfile>();
        services.AddTransient<ListConnectionProfiles>();
        services.AddTransient<GetConnectionProfile>();
        services.AddTransient<UpdateConnectionProfile>();
        services.AddTransient<DeleteConnectionProfile>();

        // Server information
        services.AddSingleton<
            IServerInformationProvider,
            LinuxServerInformationProvider>();

        services.AddTransient<GetServerOverview>();

        // Server monitoring
        services.AddSingleton<
            IServerMetricsProvider,
            LinuxServerMetricsProvider>();

        services.AddTransient<GetServerMetrics>();

        // Terminal
        services.AddSingleton<InteractiveMenu>();
        services.AddSingleton<ServerDashboardRenderer>();

        // SSH credentials
        services.AddTransient<SshCredentialPrompt>();
        services.AddTransient<SshConnectionService>();

        // CLI commands
        services.AddTransient<ConnectionCommands>();
        services.AddTransient<ServerCommands>();
        services.AddTransient<ServerMonitorCommands>();
        services.AddTransient<InteractiveShell>();

        return services;
    }
}
