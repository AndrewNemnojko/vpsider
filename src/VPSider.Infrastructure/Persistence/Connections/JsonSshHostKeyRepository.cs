using System.Text.Json;

using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Connections.Models;
using VPSider.Infrastructure.Configuration;

namespace VPSider.Infrastructure.Persistence.Connections;

public sealed class JsonSshHostKeyRepository : ISshHostKeyRepository
{
    private readonly string _filePath;
    private readonly object _sync = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public JsonSshHostKeyRepository(ApplicationPaths paths)
    {
        _filePath = paths.KnownHostsFilePath;
    }

    public SshHostKeyPin? Get(string host, int port, string keyType)
    {
        lock (_sync)
        {
            return ReadDocument().Pins.FirstOrDefault(pin =>
                pin.Port == port &&
                string.Equals(pin.Host, host, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(pin.KeyType, keyType, StringComparison.Ordinal));
        }
    }

    public void Save(SshHostKeyPin pin)
    {
        ArgumentNullException.ThrowIfNull(pin);

        lock (_sync)
        {
            var document = ReadDocument();

            document.Pins.RemoveAll(existing =>
                existing.Port == pin.Port &&
                string.Equals(existing.Host, pin.Host, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(existing.KeyType, pin.KeyType, StringComparison.Ordinal));

            document.Pins.Add(pin);

            WriteDocument(document);
        }
    }

    public bool Delete(string host, int port, string keyType)
    {
        lock (_sync)
        {
            var document = ReadDocument();

            var removed = document.Pins.RemoveAll(pin =>
                pin.Port == port &&
                string.Equals(pin.Host, host, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(pin.KeyType, keyType, StringComparison.Ordinal)) > 0;

            if (removed)
                WriteDocument(document);

            return removed;
        }
    }

    private HostKeysDocument ReadDocument()
    {
        if (!File.Exists(_filePath))
            return new HostKeysDocument();

        var json = File.ReadAllText(_filePath);

        var document = JsonSerializer.Deserialize<HostKeysDocument>(
            json,
            JsonOptions);

        if (document is null || document.SchemaVersion != 1)
        {
            throw new InvalidDataException(
                "Invalid or unsupported SSH host keys file.");
        }

        return document;
    }

    private void WriteDocument(HostKeysDocument document)
    {
        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException("Invalid file path.");

        Directory.CreateDirectory(directory);

        var temporaryPath = Path.Combine(
            directory,
            $"known-hosts.{Guid.NewGuid():N}.tmp");

        try
        {
            var json = JsonSerializer.Serialize(document, JsonOptions);

            File.WriteAllText(temporaryPath, json);

            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private sealed class HostKeysDocument
    {
        public int SchemaVersion { get; init; } = 1;

        public List<SshHostKeyPin> Pins { get; init; } = [];
    }
}
