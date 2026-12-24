using VPSider.Terminal.Rendering;

namespace VPSider.Terminal.Navigation;

public sealed record MenuOption(
    string Title,
    string Description = "",
    bool Enabled = true);

public sealed class InteractiveMenu
{
    public int Show(
        string title,
        IReadOnlyList<MenuOption> options,
        string? subtitle = null,
        string? serverName = null,
        bool showBack = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(options);

        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            throw new InvalidOperationException(
                "Interactive menu requires an interactive terminal.");
        }

        if (options.Count == 0)
            return -1;

        var selected = FindEnabled(options, 0, 1);

        if (selected < 0)
            return -1;

        try
        {
            while (true)
            {
                Render(title, subtitle, serverName, showBack, options, selected);

                var key = Console.ReadKey(intercept: true).Key;

                switch (key)
                {
                    case ConsoleKey.UpArrow:
                    case ConsoleKey.W:
                        selected = Move(options, selected, -1);
                        break;

                    case ConsoleKey.DownArrow:
                    case ConsoleKey.S:
                        selected = Move(options, selected, 1);
                        break;

                    case ConsoleKey.Home:
                        selected = FindEnabled(options, 0, 1);
                        break;

                    case ConsoleKey.End:
                        selected = FindEnabled(options, options.Count - 1, -1);
                        break;

                    case ConsoleKey.Enter:
                        return selected;

                    case ConsoleKey.Escape:
                    case ConsoleKey.Backspace:
                    case ConsoleKey.Q:
                        return -1;
                }
            }
        }
        finally
        {
            Console.Write("\u001b[0m");
        }
    }

    private static int Move(
        IReadOnlyList<MenuOption> options,
        int current,
        int direction)
    {
        var index = current;

        for (var i = 0; i < options.Count; i++)
        {
            index = (index + direction + options.Count) % options.Count;

            if (options[index].Enabled)
                return index;
        }

        return current;
    }

    private static int FindEnabled(
        IReadOnlyList<MenuOption> options,
        int start,
        int direction)
    {
        for (var index = start;
             index >= 0 && index < options.Count;
             index += direction)
        {
            if (options[index].Enabled)
                return index;
        }

        return -1;
    }

    private static void Render(
        string title,
        string? subtitle,
        string? serverName,
        bool showBack,
        IReadOnlyList<MenuOption> options,
        int selected)
    {
        Console.Clear();
        Console.SetCursorPosition(0, 0);

        var width = GetTerminalWidth();
        foreach (var line in TerminalHeader.GetLines(width))
            Console.WriteLine(line);

        Console.WriteLine(TerminalHeader.GetNavigationRow(width, title, serverName, showBack));
        Console.WriteLine();
        Console.WriteLine($"  \u001b[90m{new string('─', width)}\u001b[0m");
        Console.WriteLine();

        if (!string.IsNullOrWhiteSpace(subtitle))
            Console.WriteLine($"  \u001b[90m{Fit(subtitle, width - 2)}\u001b[0m");

        Console.WriteLine();

        for (var index = 0; index < options.Count; index++)
        {
            var option = options[index];
            var isSelected = index == selected;
            var label = $"  {(isSelected ? "›" : " ")} {option.Title}";

            if (!option.Enabled)
                label += " [Unavailable]";

            label = Fit(label, width);

            if (isSelected)
            {
                Console.Write("\u001b[48;5;25m\u001b[1;97m");
                Console.WriteLine(label.PadRight(width));
                Console.Write("\u001b[0m");
            }
            else if (!option.Enabled)
            {
                Console.WriteLine($"  \u001b[90m{label.TrimStart()}\u001b[0m");
            }
            else
            {
                Console.WriteLine(label);
            }

            if (!string.IsNullOrWhiteSpace(option.Description))
                Console.WriteLine($"      \u001b[90m{Fit(option.Description, width - 6)}\u001b[0m");

            Console.WriteLine();
        }

        Console.WriteLine(
            $"  \u001b[90m{Fit("↑ ↓ Navigate   Enter Select   Esc Back   Q Back", width - 2)}\u001b[0m");
    }

    private static int GetTerminalWidth()
    {
        try
        {
            return Math.Clamp(Console.WindowWidth - 2, 20, 240);
        }
        catch (IOException)
        {
            return 78;
        }
    }

    private static string Fit(string value, int width)
    {
        var safeValue = new string(
            value.Select(character =>
                char.IsControl(character) ? ' ' : character)
            .ToArray());

        return safeValue.Length <= width
            ? safeValue
            : safeValue[..Math.Max(0, width - 1)] + "…";
    }
}
