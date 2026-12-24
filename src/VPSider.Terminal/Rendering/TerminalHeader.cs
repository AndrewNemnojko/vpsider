using System.Text.RegularExpressions;

namespace VPSider.Terminal.Rendering;

public static class TerminalHeader
{
    private const string Reset = "\u001b[0m";
    private const string Accent = "\u001b[38;5;51m";

    private static readonly string[] Art =
    [
        """\033[0;31m████ ████\033[0;37m \033[0;31m█████▀█████\033[0;37m \033[0;31m▄███▀████\033[0;37m \033[0;31m█████\033[0;37m \033[0;31m████▀███▄\033[0;37m \033[0;31m████▀████\033[0;37m \033[0;31m█████▀█████\033[0m""",
        """\033[0;31m█\033[0;91m█\033[0;31m██ ████\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m███ █████\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m██ ▀▀▀▀\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m███\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m██ ████\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m██ ████\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m███ █████\033[0m""",
        """\033[0;31m█\033[0;91m█\033[0;31m██ ████\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m███ █████\033[0;37m \033[0;31m ▀▀▀▀███▄\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m███\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m██ ████\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m██ ▀▀▀▀\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m███ █████\033[0m""",
        """\033[0;31m█\033[0;91m█\033[0;31m██ ████\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m███▄█████\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m██ ████\033[0;37m \033[0;31m█████\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m██ ████\033[0;37m \033[0;31m█\033[0;91m█\033[0;31m██▀▀   \033[0;37m \033[0;31m█\033[0;91m█\033[0;31m███▀███▄▄\033[0m""",
        """\033[0;31m ▀██▄██▀ \033[0;37m \033[0;31m█████      \033[0;37m \033[0;31m████▄███▀\033[0;37m \033[0;31m█████\033[0;37m \033[0;31m████▄███▀\033[0;37m \033[0;31m████▄████\033[0;37m \033[0;31m█████ █████\033[0m"""
    ];

    public static IReadOnlyList<string> GetLines(int width)
    {
        var lines = Art
            .Select(line => line.Replace("\\033", "\u001b", StringComparison.Ordinal))
            .ToArray();

        var visibleWidth = lines.Max(line =>
            Regex.Replace(line, @"\u001b\[[0-?]*[ -/]*[@-~]", string.Empty).Length);

        var fittedLines = visibleWidth <= width
            ? lines
            : [$"\u001b[1;31mVPSIDER\u001b[0m"];

        return [string.Empty, .. fittedLines, string.Empty];
    }

    public static string GetNavigationRow(
        int width,
        string pageTitle,
        string? serverName = null,
        bool showBack = true)
    {
        var label = serverName is null
            ? pageTitle
            : $"Server: \"{serverName}\"";

        var back = showBack
            ? $"\u001b[97m← Back (Esc){Reset}  {Accent}|{Reset}  "
            : string.Empty;
        var row = $"{back}{Accent}{label}{Reset}";
        var visible = Regex.Replace(row, @"\u001b\[[0-?]*[ -/]*[@-~]", string.Empty);

        if (visible.Length <= width)
            return row;

        return visible[..Math.Max(0, width - 1)] + "…";
    }
}
