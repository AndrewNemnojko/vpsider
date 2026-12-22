using System.ComponentModel;

using VPSider.Application.Connections;
using VPSider.Application.Connections.Models;
using VPSider.Application.Security.Abstractions;
using VPSider.Core.Connections;

namespace VPSider.Cli.Commands;

public sealed class SshCredentialPrompt
{
    private readonly ICredentialStore _credentialStore;

    public SshCredentialPrompt(ICredentialStore credentialStore)
    {
        _credentialStore = credentialStore;
    }

    public SshConnectionCredentials Read(
        ConnectionProfile profile,
        out bool passwordWasPrompted)
    {
        ArgumentNullException.ThrowIfNull(profile);
        passwordWasPrompted = false;

        switch (profile.Authentication.Method)
        {
            case SshAuthenticationMethod.Agent:
                return new SshConnectionCredentials();

            case SshAuthenticationMethod.Password:
            {
                var password = _credentialStore.Get(
                    ConnectionCredentialKeys.SshPassword(profile.Id));

                if (password is { Length: > 0 })
                {
                    return new SshConnectionCredentials
                    {
                        Password = password
                    };
                }

                Clear(password);
                passwordWasPrompted = true;

                return ReadPassword();
            }

            case SshAuthenticationMethod.PrivateKey:
            {
                var passphrase = _credentialStore.Get(
                    ConnectionCredentialKeys.SshPrivateKeyPassphrase(profile.Id));

                if (passphrase is { Length: > 0 })
                {
                    return new SshConnectionCredentials
                    {
                        PrivateKeyPassphrase = passphrase
                    };
                }

                Clear(passphrase);
                return new SshConnectionCredentials();
            }

            default:
                throw new NotSupportedException(
                    "Unsupported authentication method.");
        }
    }

    public SshConnectionCredentials ReadPassword()
    {
        return new SshConnectionCredentials
        {
            Password = ReadSecret("SSH password")
        };
    }

    public char[] ReadPrivateKeyPassphrase()
    {
        return ReadSecret("Private key passphrase");
    }

    public void ForgetPassword(ConnectionProfile profile)
    {
        _credentialStore.Delete(
            ConnectionCredentialKeys.SshPassword(profile.Id));
    }

    public void ForgetPrivateKeyPassphrase(ConnectionProfile profile)
    {
        _credentialStore.Delete(
            ConnectionCredentialKeys.SshPrivateKeyPassphrase(profile.Id));
    }

    public void OfferToRememberPassword(
        ConnectionProfile profile,
        char[] password)
    {
        OfferToRemember(
            ConnectionCredentialKeys.SshPassword(profile.Id),
            password,
            "SSH password");
    }

    public void OfferToRememberPrivateKeyPassphrase(
        ConnectionProfile profile,
        char[] passphrase)
    {
        OfferToRemember(
            ConnectionCredentialKeys.SshPrivateKeyPassphrase(profile.Id),
            passphrase,
            "private key passphrase");
    }

    private void OfferToRemember(
        string key,
        char[] secret,
        string description)
    {
        Console.Write(
            $"Remember {description} in Windows Credential Manager? [Y/n]: ");

        var choice = Console.ReadLine()?.Trim();

        if (!string.IsNullOrEmpty(choice) &&
            !string.Equals(choice, "y", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            _credentialStore.Set(key, secret);
            Console.WriteLine("Credential saved securely on this computer.");
        }
        catch (Exception exception) when (
            exception is PlatformNotSupportedException or
            Win32Exception or
            ArgumentException)
        {
            Console.WriteLine(
                $"Credential could not be saved. It will be requested again next time. {exception.Message}");
        }
    }

    private static char[] ReadSecret(string prompt)
    {
        while (true)
        {
            Console.Write($"{prompt}: ");

            var secret = new List<char>();

            try
            {
                while (true)
                {
                    var key = Console.ReadKey(intercept: true);

                    if (key.Key == ConsoleKey.Enter)
                        break;

                    if (key.Key == ConsoleKey.Backspace)
                    {
                        if (secret.Count > 0)
                        {
                            secret.RemoveAt(secret.Count - 1);
                            Console.Write("\b \b");
                        }

                        continue;
                    }

                    if (!char.IsControl(key.KeyChar))
                    {
                        secret.Add(key.KeyChar);
                        Console.Write('*');
                    }
                }

                Console.WriteLine();

                if (secret.Count == 0)
                {
                    Console.WriteLine("Value is required.");
                    continue;
                }

                return secret.ToArray();
            }
            finally
            {
                secret.Clear();
            }
        }
    }

    private static void Clear(char[]? value)
    {
        if (value is not null)
        {
            Array.Clear(value, 0, value.Length);
        }
    }
}
