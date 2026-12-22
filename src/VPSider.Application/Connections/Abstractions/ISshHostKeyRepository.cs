using VPSider.Application.Connections.Models;

namespace VPSider.Application.Connections.Abstractions;

public interface ISshHostKeyRepository
{
    SshHostKeyPin? Get(
        string host,
        int port,
        string keyType);

    void Save(SshHostKeyPin pin);

    bool Delete(
        string host,
        int port,
        string keyType);
}
