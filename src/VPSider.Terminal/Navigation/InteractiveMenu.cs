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
        string? subtitle = null)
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
                Render(title, subtitle, options, selected);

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
                        selected = FindEnabled(
                            options,
                            options.Count - 1,
                            -1);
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
        for (var i = start;
             i >= 0 && i < options.Count;
             i += direction)
        {
            if (options[i].Enabled)
                return i;
        }

        return -1;
    }

    private static void Render(
        string title,
        string? subtitle,
        IReadOnlyList<MenuOption> options,
        int selected)
    {
        Console.Write("\u001b[2J\u001b[H");

        var width = 72;

        try
        {
            width = Math.Clamp(Console.WindowWidth - 4, 32, 100);
        }
        catch (IOException)
        {
            // Use the default width.
        }

        Console.WriteLine();
        Console.WriteLine("\u001b[1;96m  VPSIDER\u001b[0m");
        Console.WriteLine(
            $"  \u001b[90m{new string('─', width)}\u001b[0m");

        Console.WriteLine();
        Console.WriteLine($"  \u001b[1;97m{title}\u001b[0m");

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            Console.WriteLine($"  \u001b[90m{subtitle}\u001b[0m");
        }

        Console.WriteLine();

        for (var i = 0; i < options.Count; i++)
        {
            var option = options[i];
            var isSelected = i == selected;

            var label = $"  {(isSelected ? "›" : " ")} {option.Title}";

            if (!option.Enabled)
                label += " [Unavailable]";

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
            {
                Console.WriteLine(
                    $"      \u001b[90m{option.Description}\u001b[0m");
            }

            Console.WriteLine();
        }

        Console.WriteLine(
            "  \u001b[90m↑ ↓ Navigate   Enter Select   Esc Back   Q Back\u001b[0m");
    }
}
