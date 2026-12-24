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
                var pages = BuildPages(options, subtitle);
                var pageIndex = FindPageIndex(pages, selected);
                Render(title, subtitle, serverName, showBack, options, selected, pages[pageIndex], pageIndex, pages.Count);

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

                    case ConsoleKey.PageDown:
                        selected = MovePage(options, pages, pageIndex + 1, 1, selected);
                        break;

                    case ConsoleKey.PageUp:
                        selected = MovePage(options, pages, pageIndex - 1, -1, selected);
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

    private static int MovePage(
        IReadOnlyList<MenuOption> options,
        IReadOnlyList<MenuPage> pages,
        int pageIndex,
        int direction,
        int fallback)
    {
        while (pageIndex >= 0 && pageIndex < pages.Count)
        {
            var page = pages[pageIndex];
            var start = direction > 0 ? page.Start : page.Start + page.Count - 1;
            var end = direction > 0 ? page.Start + page.Count : page.Start - 1;

            for (var index = start;
                 direction > 0 ? index < end : index > end;
                 index += direction)
            {
                if (options[index].Enabled)
                    return index;
            }

            pageIndex += direction;
        }

        return fallback;
    }

    private static IReadOnlyList<MenuPage> BuildPages(
        IReadOnlyList<MenuOption> options,
        string? subtitle)
    {
        var width = GetTerminalWidth();
        var terminalHeight = GetTerminalHeight();
        var headerRows = GetHeaderLines(width, terminalHeight).Count;
        var fixedRows = headerRows + (string.IsNullOrWhiteSpace(subtitle) ? 6 : 7);
        var availableRows = Math.Max(1, terminalHeight - fixedRows);
        var showDescriptions = availableRows >= 3;
        var pages = new List<MenuPage>();
        var start = 0;
        var count = 0;
        var usedRows = 0;

        for (var index = 0; index < options.Count; index++)
        {
            var optionRows = 2 + (showDescriptions && !string.IsNullOrWhiteSpace(options[index].Description) ? 1 : 0);
            if (count > 0 && usedRows + optionRows > availableRows)
            {
                pages.Add(new MenuPage(start, count, showDescriptions));
                start = index;
                count = 0;
                usedRows = 0;
            }

            count++;
            usedRows += optionRows;
        }

        if (count > 0)
            pages.Add(new MenuPage(start, count, showDescriptions));

        return pages.Count == 0 ? [new MenuPage(0, 0, showDescriptions)] : pages;
    }

    private static int FindPageIndex(IReadOnlyList<MenuPage> pages, int selected)
    {
        for (var index = 0; index < pages.Count; index++)
        {
            var page = pages[index];
            if (selected >= page.Start && selected < page.Start + page.Count)
                return index;
        }

        return 0;
    }

    private static void Render(
        string title,
        string? subtitle,
        string? serverName,
        bool showBack,
        IReadOnlyList<MenuOption> options,
        int selected,
        MenuPage page,
        int pageIndex,
        int pageCount)
    {
        Console.Clear();
        Console.SetCursorPosition(0, 0);

        var width = GetTerminalWidth();
        foreach (var line in GetHeaderLines(width, GetTerminalHeight()))
            Console.WriteLine(line);

        Console.WriteLine(TerminalHeader.GetNavigationRow(width, title, serverName, showBack));
        Console.WriteLine();
        Console.WriteLine($"  \u001b[90m{new string('\u2500', width)}\u001b[0m");
        Console.WriteLine();

        if (!string.IsNullOrWhiteSpace(subtitle))
            Console.WriteLine($"  \u001b[90m{Fit(subtitle, width - 2)}\u001b[0m");

        Console.WriteLine();

        for (var index = page.Start; index < page.Start + page.Count; index++)
        {
            var option = options[index];
            var isSelected = index == selected;
            var label = $"  {(isSelected ? "\u203a" : " ")} {option.Title}";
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

            if (page.ShowDescriptions && !string.IsNullOrWhiteSpace(option.Description))
                Console.WriteLine($"      \u001b[90m{Fit(option.Description, width - 6)}\u001b[0m");

            Console.WriteLine();
        }

        var pageHint = pageCount > 1 ? $"  PgUp/PgDn Page {pageIndex + 1}/{pageCount}" : "";
        Console.WriteLine($"  \u001b[90m{Fit($"↑ ↓ Navigate   Enter Select   Esc/Q Back{pageHint}", width - 2)}\u001b[0m");
    }

    private static int GetTerminalWidth()
    {
        try { return Math.Clamp(Console.WindowWidth - 2, 20, 240); }
        catch (IOException) { return 78; }
    }

    private static int GetTerminalHeight()
    {
        try { return Math.Max(10, Console.WindowHeight); }
        catch (IOException) { return 30; }
    }

    private static IReadOnlyList<string> GetHeaderLines(int width, int height) =>
        height < 18 ? ["VPSIDER"] : TerminalHeader.GetLines(width);

    private static string Fit(string value, int width)
    {
        var safeValue = new string(value.Select(character =>
            char.IsControl(character) ? ' ' : character).ToArray());

        return safeValue.Length <= width
            ? safeValue
            : safeValue[..Math.Max(0, width - 1)] + "\u2026";
    }

    private sealed record MenuPage(int Start, int Count, bool ShowDescriptions);
}
