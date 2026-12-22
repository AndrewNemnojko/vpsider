using VPSider.Application.Connections.Models;

namespace VPSider.Application.Connections.Abstractions;

public interface ISshHostKeyApprovalPrompt
{
    bool Confirm(SshHostKeyChallenge challenge);
}
