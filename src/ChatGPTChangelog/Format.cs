using System.Text;

namespace ChatGPTChangelog;

internal static class Format
{
    public static readonly System.Text.RegularExpressions.Regex OtherPlatform =
        JavaScript.Pattern(@"\b(Mac|macOS|iPhone|iPad|Android|iOS|Linux)\b");
    static readonly System.Text.RegularExpressions.Regex Camel = JavaScript.Pattern("([a-z0-9])([A-Z])");
    static readonly System.Text.RegularExpressions.Regex Ticks = JavaScript.Pattern("`+");

    // Keep extracted strings inert, including Markdown links, headings and HTML.
    public static string Code(string? raw)
    {
        if (raw == null) return "_not captured_";
        if (raw.Length == 0) return "_empty string_";
        var text = new StringBuilder(raw.Length);
        foreach (var c in raw)
        {
            switch (c)
            {
                case '\r': text.Append(@"\r"); break;
                case '\n': text.Append(@"\n"); break;
                case '\t': text.Append(@"\t"); break;
                case '\u2028' or '\u2029' or >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069':
                    text.Append(@"\u").Append(((int)c).ToString("x4")); break;
                default:
                    if (char.IsControl(c)) text.Append(@"\u").Append(((int)c).ToString("x4"));
                    else text.Append(c);
                    break;
            }
        }
        var value = text.ToString();
        string fence = new('`', 1 + Ticks.Matches(value).Select(m => m.Length).DefaultIfEmpty().Max());
        var pad = value.StartsWith('`') || value.EndsWith('`') || (value.StartsWith(' ') && value.EndsWith(' ')) ? " " : "";
        return fence + pad + value + pad + fence;
    }

    public static string Friendly(string id)
    {
        var words = Camel.Replace(id.Replace('-', ' ').Replace('.', ' ').Replace('_', ' '), "$1 $2");
        return words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];
    }

    public static string? Label(Snapshot s, string? id) =>
        id == null ? null : s.Labels.GetValueOrDefault("view/" + id)?.FirstOrDefault();

    public static string Section(Snapshot s, string section) =>
        Label(s, "settings.nav." + section) ?? Friendly(section);

    public static string SettingName(Snapshot s, string id, Setting item)
    {
        if (Label(s, item.TitleId) is { } label) return label;
        if (Label(s, item.HintId) is { } hint) return "~" + hint;
        var prefix = item.Section.Replace("-settings", "") + "-";
        return "~" + Friendly(id.StartsWith(prefix, StringComparison.Ordinal) ? id[prefix.Length..] : id);
    }

    public static string? Setting(Snapshot s, string id, Setting? item) =>
        item == null ? null : $"{Section(s, item.Section)} → {SettingName(s, id, item)} [{item.Section}]";

    public static string CommandName(Snapshot s, string id, Command item) =>
        item.MenuTitle ?? Label(s, "codex.command." + id) ?? "~" + Friendly(id);

    public static string Keys(string[]? keys) => keys switch
    {
        null => "no literal binding captured",
        [] => "empty default list",
        _ => string.Join(" or ", keys.Select(k => k.Replace("CmdOrCtrl+", "Ctrl+").Replace("Control+", "Ctrl+")))
    };

    public static string? Command(Snapshot s, string id, Command? item) => item == null ? null :
        CommandName(s, id, item) + " · " + Keys(item.Keys) + (item.Group == null ? "" : " · " + item.Group);
}
