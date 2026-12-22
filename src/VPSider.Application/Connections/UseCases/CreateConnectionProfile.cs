using VPSider.Application.Connections.Abstractions;
using VPSider.Core.Connections;

namespace VPSider.Application.Connections.UseCases;

public sealed class CreateConnectionProfile
{
    private readonly IConnectionProfileRepository _repository;

    public CreateConnectionProfile(
        IConnectionProfileRepository repository)
    {
        _repository = repository;
    }

    public async Task<ConnectionProfile> ExecuteAsync(
        ConnectionProfileInput input,
        CancellationToken cancellationToken = default)
    {
        var normalized =
            ConnectionProfileValidator.ValidateAndNormalize(input);

        var now = DateTimeOffset.UtcNow;

        var profile = new ConnectionProfile
        {
            Id = Guid.NewGuid(),
            Name = normalized.Name,
            Host = normalized.Host,
            Port = normalized.Port,
            Username = normalized.Username,
            Authentication = normalized.Authentication,
            CreatedAt = now,
            UpdatedAt = now
        };

        await _repository.AddAsync(profile, cancellationToken);

        return profile;
    }
}