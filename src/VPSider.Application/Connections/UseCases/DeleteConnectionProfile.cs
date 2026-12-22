using VPSider.Application.Connections;
using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Security.Abstractions;

namespace VPSider.Application.Connections.UseCases;

public sealed class DeleteConnectionProfile
{
    private readonly IConnectionProfileRepository _repository;
    private readonly ICredentialStore _credentialStore;

    public DeleteConnectionProfile(
        IConnectionProfileRepository repository,
        ICredentialStore credentialStore)
    {
        _repository = repository;
        _credentialStore = credentialStore;
    }

    public async Task<bool> ExecuteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var profile = await _repository.GetByIdAsync(
            id,
            cancellationToken);

        if (profile is null)
        {
            return false;
        }

        var deleted = await _repository.DeleteAsync(
            id,
            cancellationToken);

        if (!deleted)
        {
            return false;
        }

        _credentialStore.Delete(ConnectionCredentialKeys.SshPassword(id));
        _credentialStore.Delete(ConnectionCredentialKeys.SshPrivateKeyPassphrase(id));

        return true;
    }
}
