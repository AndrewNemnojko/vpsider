using System.Text;

namespace VPSider.Cli.Commands;

public sealed class SudoCredentialPrompt
{
    public byte[]? Read()
    {
        var buffer = new char[1024];
        var length = 0;

        Console.Write("Sudo password (Enter to submit, Esc to cancel): ");
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Escape)
            {
                Array.Clear(buffer, 0, buffer.Length);
                Console.WriteLine();
                return null;
            }

            if (key.Key == ConsoleKey.Enter)
            {
                var password = Encoding.UTF8.GetBytes(buffer, 0, length);
                Array.Clear(buffer, 0, buffer.Length);
                Console.WriteLine();
                return password;
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (length > 0)
                    buffer[--length] = '\0';
                continue;
            }

            if (!char.IsControl(key.KeyChar) && length < buffer.Length)
                buffer[length++] = key.KeyChar;
        }
    }
}
