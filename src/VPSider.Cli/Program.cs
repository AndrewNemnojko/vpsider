using Microsoft.Extensions.DependencyInjection;

using VPSider.Cli.Commands;
using VPSider.Cli.Composition;

namespace VPSider.Cli;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        await using var services = new ServiceCollection()
            .AddVPSider()
            .BuildServiceProvider();

        using var cancellationTokenSource =
            new CancellationTokenSource();

        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellationTokenSource.Cancel();
        };

        Console.CancelKeyPress += cancelHandler;

        try
        {
            var cancellationToken = cancellationTokenSource.Token;

            if (args.Length == 0)
            {
                var shell = services.GetRequiredService<InteractiveShell>();

                await shell.RunAsync(cancellationToken);

                return 0;
            }

            if (args.Length >= 2 &&
                string.Equals(args[0], "server", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(args[1], "monitor", StringComparison.OrdinalIgnoreCase))
            {
                var monitor = services.GetRequiredService<ServerMonitorCommands>();

                return await monitor.ExecuteAsync(args, cancellationToken);
            }

            if (args.Length > 0 &&
                string.Equals(args[0], "server", StringComparison.OrdinalIgnoreCase))
            {
                var server = services.GetRequiredService<ServerCommands>();

                return await server.ExecuteAsync(args, cancellationToken);
            }

            var connections = services.GetRequiredService<ConnectionCommands>();

            return await connections.ExecuteAsync(args, cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationTokenSource.IsCancellationRequested)
        {
            Console.WriteLine();
            return 130;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine();
            Console.Error.WriteLine($"Fatal error: {exception.Message}");

            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
        }
    }
}
