using System.Text.Json;
using System.Text.Json.Serialization;

using VPSider.Application.Connections.Abstractions;
using VPSider.Core.Connections;
using VPSider.Infrastructure.Configuration;

namespace VPSider.Infrastructure.Persistence.Connections;

public sealed class JsonConnectionProfileRepository
    : IConnectionProfileRepository
{
    private const int CurrentSchemaVersion = 1;

    private readonly string _filePath;

    private readonly SemaphoreSlim _lock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters =
        {
            new JsonStringEnumConverter(
                allowIntegerValues: false)
        }
    };

    public JsonConnectionProfileRepository(ApplicationPaths paths)
    {
        _filePath = paths.ConnectionsFilePath;
    }

    public async Task<IReadOnlyList<ConnectionProfile>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var profiles = await ReadProfilesAsync(cancellationToken);

            return profiles.ToArray();
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<ConnectionProfile?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var profiles = await ReadProfilesAsync(cancellationToken);

            return profiles.FirstOrDefault(profile => profile.Id == id);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task AddAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        ValidateProfile(profile);

        await _lock.WaitAsync(cancellationToken);

        try
        {
            var profiles = await ReadProfilesAsync(cancellationToken);

            if (profiles.Any(existing => existing.Id == profile.Id))
            {
                throw new InvalidOperationException(
                    $"Connection profile with ID '{profile.Id}' already exists.");
            }

            profiles.Add(profile);

            await WriteProfilesAsync(profiles, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<bool> UpdateAsync(
        ConnectionProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        ValidateProfile(profile);

        await _lock.WaitAsync(cancellationToken);

        try
        {
            var profiles = await ReadProfilesAsync(cancellationToken);

            var index = profiles.FindIndex(
                existing => existing.Id == profile.Id);

            if (index < 0)
            {
                return false;
            }

            profiles[index] = profile;

            await WriteProfilesAsync(profiles, cancellationToken);

            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<bool> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var profiles = await ReadProfilesAsync(cancellationToken);

            var index = profiles.FindIndex(
                profile => profile.Id == id);

            if (index < 0)
            {
                return false;
            }

            profiles.RemoveAt(index);

            await WriteProfilesAsync(profiles, cancellationToken);

            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<List<ConnectionProfile>> ReadProfilesAsync(
        CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return [];
        }

        try
        {
            await using var stream = new FileStream(
                _filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            var document = await JsonSerializer.DeserializeAsync<ConnectionsDocument>(
                stream,
                JsonOptions,
                cancellationToken);

            if (document is null)
            {
                throw new InvalidDataException(
                    "Connection profiles file is empty or invalid.");
            }

            if (document.SchemaVersion != CurrentSchemaVersion)
            {
                throw new InvalidDataException(
                    $"Unsupported connections schema version: {document.SchemaVersion}.");
            }

            if (document.Connections is null)
            {
                throw new InvalidDataException(
                    "Connection profiles collection is missing.");
            }

            ValidateProfiles(document.Connections);

            return document.Connections;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                "Unable to deserialize connection profiles.",
                exception);
        }
    }

    private async Task WriteProfilesAsync(
        List<ConnectionProfile> profiles,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException(
                "Invalid connection profiles file path.");

        Directory.CreateDirectory(directory);

        var document = new ConnectionsDocument
        {
            SchemaVersion = CurrentSchemaVersion,
            Connections = profiles
        };

        var temporaryPath = Path.Combine(
            directory,
            $"connections.{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                4096,
                FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    document,
                    JsonOptions,
                    cancellationToken);

                await stream.FlushAsync(cancellationToken);
            }

            File.Move(
                temporaryPath,
                _filePath,
                overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static void ValidateProfiles(
        IReadOnlyCollection<ConnectionProfile> profiles)
    {
        var identifiers = new HashSet<Guid>();

        foreach (var profile in profiles)
        {
            if (profile is null)
            {
                throw new InvalidDataException(
                    "Connection profiles collection contains a null entry.");
            }

            try
            {
                ValidateProfile(profile);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidDataException(
                    "A connection profile contains invalid data.",
                    exception);
            }

            if (!identifiers.Add(profile.Id))
            {
                throw new InvalidDataException(
                    $"Duplicate connection profile ID: {profile.Id}.");
            }
        }
    }

    private static void ValidateProfile(ConnectionProfile profile)
    {
        if (profile.Id == Guid.Empty)
            throw new ArgumentException("Profile ID cannot be empty.");

        if (string.IsNullOrWhiteSpace(profile.Name))
            throw new ArgumentException("Profile name is required.");

        if (string.IsNullOrWhiteSpace(profile.Host))
            throw new ArgumentException("Host is required.");

        if (profile.Port is < 1 or > 65535)
            throw new ArgumentException("Invalid SSH port.");

        if (string.IsNullOrWhiteSpace(profile.Username))
            throw new ArgumentException("Username is required.");

        if (profile.Authentication is null)
            throw new ArgumentException("Authentication options are required.");

        if (!Enum.IsDefined(profile.Authentication.Method))
            throw new ArgumentException("Invalid authentication method.");

        if (profile.Authentication.Method == SshAuthenticationMethod.PrivateKey
            && string.IsNullOrWhiteSpace(profile.Authentication.PrivateKeyPath))
        {
            throw new ArgumentException("Private key path is required.");
        }
    }

    private sealed class ConnectionsDocument
    {
        public ConnectionsDocument()
        {
        }

        public int SchemaVersion { get; init; } = CurrentSchemaVersion;

        public List<ConnectionProfile> Connections { get; init; } = [];
    }
}