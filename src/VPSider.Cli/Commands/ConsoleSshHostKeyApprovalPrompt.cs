using VPSider.Application.Connections.Abstractions;
using VPSider.Application.Connections.Models;

namespace VPSider.Cli.Commands;

public sealed class ConsoleSshHostKeyApprovalPrompt
    : ISshHostKeyApprovalPrompt
{
    public bool Confirm(SshHostKeyChallenge challenge)
    {
        Console.WriteLine();

        Console.WriteLine(
            challenge.IsKeyChanged
                ? "WARNING: SSH HOST KEY CHANGED"
                : "UNKNOWN SSH SERVER");

        Console.WriteLine($"Host: {challenge.Host}:{challenge.Port}");
        Console.WriteLine($"Key type: {challenge.KeyType}");

        if (challenge.PreviousFingerprint is not null)
        {
            Console.WriteLine(
                $"Previous fingerprint: SHA256:{challenge.PreviousFingerprint}");
        }

        Console.WriteLine(
            $"New fingerprint: SHA256:{challenge.Fingerprint}");

        Console.WriteLine();
        Console.WriteLine(
            "Verify this fingerprint through a trusted external channel.");

        var expected = challenge.IsKeyChanged ? "REPLACE" : "TRUST";

        Console.Write($"Type {expected} to continue: ");

        return string.Equals(
            Console.ReadLine()?.Trim(),
            expected,
            StringComparison.OrdinalIgnoreCase);
    }
}
