namespace VPSider.Application.Connections;

public static class ConnectionCredentialKeys
{
    public static string SshPassword(Guid profileId)
    {
        ValidateProfileId(profileId);
        return $"VPSider:Connection:{profileId:N}:SshPassword";
    }

    public static string SshPrivateKeyPassphrase(Guid profileId)
    {
        ValidateProfileId(profileId);
        return $"VPSider:Connection:{profileId:N}:SshPrivateKeyPassphrase";
    }

    private static void ValidateProfileId(Guid profileId)
    {
        if (profileId == Guid.Empty)
        {
            throw new ArgumentException(
                "Profile ID cannot be empty.",
                nameof(profileId));
        }
    }
}