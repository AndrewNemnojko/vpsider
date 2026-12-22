namespace VPSider.Infrastructure.Configuration;

public sealed class ApplicationPaths
{
    public string RootDirectory { get; }

    public string ConfigDirectory { get; }

    public string ConnectionsFilePath { get; }

    public string KnownHostsFilePath { get; }

    public string PresetsDirectory { get; }

    public string CustomPresetsDirectory { get; }

    public string HistoryDirectory { get; }

    public string LogsDirectory { get; }

    public string CacheDirectory { get; }

    private ApplicationPaths(string rootDirectory)
    {
        RootDirectory = rootDirectory;

        ConfigDirectory = Path.Combine(rootDirectory, "config");

        ConnectionsFilePath = Path.Combine(
            ConfigDirectory,
            "connections.json");

        KnownHostsFilePath = Path.Combine(
            ConfigDirectory,
            "known-hosts.json");

        PresetsDirectory = Path.Combine(rootDirectory, "presets");

        CustomPresetsDirectory = Path.Combine(
            PresetsDirectory,
            "custom");

        HistoryDirectory = Path.Combine(rootDirectory, "history");

        LogsDirectory = Path.Combine(rootDirectory, "logs");

        CacheDirectory = Path.Combine(rootDirectory, "cache");
    }

    public static ApplicationPaths CreateDefault()
    {
        var localAppData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData);

        if (string.IsNullOrWhiteSpace(localAppData))
        {
            throw new InvalidOperationException(
                "Unable to determine the local application data directory.");
        }

        return new ApplicationPaths(
            Path.Combine(localAppData, "VPSider"));
    }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(ConfigDirectory);
        Directory.CreateDirectory(CustomPresetsDirectory);
        Directory.CreateDirectory(HistoryDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(CacheDirectory);
    }
}
