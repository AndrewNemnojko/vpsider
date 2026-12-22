using VPSider.Application.Connections;
using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Security.Abstractions;
using VPSider.Core.Connections;

namespace VPSider.Application.Connections.UseCases;

public sealed class UpdateConnectionProfile
{
    private readonly IConnectionProfileRepository _repository;
    private readonly ICredentialStore _credentialStore;

    public UpdateConnectionProfile(
        IConnectionProfileRepository repository,
        ICredentialStore credentialStore)
    {
        _repository = repository;
        _credentialStore = credentialStore;
    }

    public async Task<ConnectionProfile?> ExecuteAsync(
        Guid id,
        ConnectionProfileInput input,
        CancellationToken cancellationToken = default)
    {
        var existing = await _repository.GetByIdAsync(
            id,
            cancellationToken);

        if (existing is null)
        {
            return null;
        }

        var normalized =
            ConnectionProfileValidator.ValidateAndNormalize(input);

        var updated = existing with
        {
            Name = normalized.Name,
            Host = normalized.Host,
            Port = normalized.Port,
            Username = normalized.Username,
            Authentication = normalized.Authentication,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        var success = await _repository.UpdateAsync(
            updated,
            cancellationToken);

        if (!success)
        {
            return null;
        }

        var connectionTargetChanged =
            !string.Equals(existing.Host, updated.Host, StringComparison.OrdinalIgnoreCase) ||
            existing.Port != updated.Port ||
            !string.Equals(existing.Username, updated.Username, StringComparison.Ordinal) ||
            existing.Authentication != updated.Authentication;

        if (connectionTargetChanged)
        {
            _credentialStore.Delete(ConnectionCredentialKeys.SshPassword(id));
            _credentialStore.Delete(ConnectionCredentialKeys.SshPrivateKeyPassphrase(id));
        }

        return updated;
    }
}
