using System.Text.RegularExpressions;
using static ChatGPTChangelog.JavaScript;

namespace ChatGPTChangelog;

internal sealed class Extract
{
    const string Key = @"[A-Za-z0-9_.:/@-]{1,256}";
    static readonly Regex Id = Pattern("""(?:\{|,)\s*["']?(?:messageId|id)["']?\s*:\s*["'`](?<id>""" + Key + """)["'`]\s*,\s*""");
    static readonly Regex Message = Pattern("""\G["']?defaultMessage["']?\s*:\s*""");
    static readonly Regex Description = Pattern("""\G["']?description["']?\s*:\s*""");
    static readonly Regex Separator = Pattern(@"\G\s*,\s*");
    static readonly Regex Section = Pattern("""\bsection\s*:\s*["'](?<section>[\w.-]+)["']\s*,\s*id\s*:\s*["'](?<id>[\w.-]+)["']\s*,\s*title\s*:\s*""");
    static readonly Regex Title = Pattern("""\G(?:[\w$.]+\s*\(\s*)?\{\s*id:\s*["'](?<id>[\w.-]+)["']""");
    static readonly Regex Detail = Pattern(""",\s*description\s*:\s*[\w$.]+\s*\(\s*\{\s*id:\s*["'](?<id>[\w.-]+)["']""");
    static readonly Regex Property = Pattern(@"\G(?:[\w$]+\.)+(?<property>[\w$]{3,80})\s*[,}]");
    static readonly Regex Definition = Pattern("""[,{]([\w$]{3,80}):(?:[\w$.]{1,24}\()?\{id:"(settings\.[\w.-]+)",defaultMessage:""");
    static readonly Regex CommandStart = Pattern("""\{\s*(?:\.\.\.[\w$.]+\(\s*["'](?<id>[\w.-]+)["']\s*\)|id\s*:\s*["'](?<id>[\w.-]+)["'])\s*,""");
    static readonly Regex Electron = Pattern(@"\belectron\s*:\s*(?=\{)");
    static readonly Regex MenuTitle = Pattern(@"\bmenuTitle\s*:\s*");
    static readonly Regex Group = Pattern("""\bunifiedSearchGroupKey\s*:\s*["']([\w.-]+)["']""");
    static readonly Regex Bindings = Pattern(@"\bdefaultKeybindings\s*:\s*\[");
    static readonly Regex Platform = Pattern(@"\bplatformDefaultKeybindings\s*:\s*(?=\{)");
    static readonly Regex NonMac = Pattern(@"\bdefault\s*:\s*\[");
    static readonly Regex KeyEntry = Pattern("""\G\s*,?\s*\{\s*key\s*:\s*""");
    static readonly Regex KeyEnd = Pattern(@"\G\s*\}\s*");

    readonly Dictionary<string, HashSet<string>> labels = new(StringComparer.Ordinal);
    readonly Dictionary<string, Setting> settings = new(StringComparer.Ordinal);
    readonly Dictionary<string, Command> commands = new(StringComparer.Ordinal);
    readonly Dictionary<string, string?> aliases = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> indirect = new(StringComparer.Ordinal);

    public void Script(string js, bool native)
    {
        if (js.Contains("defaultMessage", StringComparison.Ordinal))
        {
            foreach (Match m in Id.Matches(js))
            {
                int start = m.Index + m.Length;
                if (Description.Match(js, start) is { Success: true } description)
                {
                    if (Literal(js, start + description.Length, out int end) == null ||
                        Separator.Match(js, end) is not { Success: true } comma) continue;
                    start = end + comma.Length;
                }
                if (Message.Match(js, start) is not { Success: true } field) continue;
                var text = Literal(js, start + field.Length, out var tail);
                if (text == null) continue;
                while (tail < js.Length && char.IsWhiteSpace(js[tail])) tail++;
                if (tail >= js.Length || js[tail] is not (',' or '}')) continue;
                string id = m.Groups["id"].Value;
                if (!labels.TryGetValue(id, out var values)) labels.Add(id, values = new(StringComparer.Ordinal));
                values.Add(text);
            }
        }

        if (!native && js.Contains("settings.", StringComparison.Ordinal))
        {
            foreach (Match m in Definition.Matches(js))
            {
                var name = m.Groups[1].Value;
                var id = m.Groups[2].Value;
                if (!aliases.TryAdd(name, id) && aliases[name] != id) aliases[name] = null;
            }
        }
        if (!native && js.Contains("section", StringComparison.Ordinal))
        {
            foreach (Match m in Section.Matches(js))
            {
                var title = Title.Match(js, m.Index + m.Length);
                var body = m.Index > 0 && js[m.Index - 1] == '{' ? ObjectAt(js, m.Index - 1) : null;
                var detail = Detail.Match(body ?? "");
                var item = new Setting(m.Groups["section"].Value, title.Success ? title.Groups["id"].Value : null,
                    detail.Success ? detail.Groups["id"].Value : null);
                string id = m.Groups["id"].Value;
                if (settings.TryGetValue(id, out var prev) && prev.TitleId != null) continue;
                settings[id] = item;
                if (!title.Success && Property.Match(js, m.Index + m.Length) is { Success: true } field)
                    indirect[id] = field.Groups["property"].Value;
            }
        }
        if (native && js.Contains("electron", StringComparison.Ordinal) &&
            (js.Contains("menuTitle", StringComparison.Ordinal) || js.Contains("Keybindings", StringComparison.Ordinal)))
            ReadCommands(js);
    }

    void ReadCommands(string js)
    {
        foreach (Match m in CommandStart.Matches(js))
        {
            if (ObjectAt(js, m.Index) is not { } entry) continue;
            var desktop = Electron.Match(entry);
            if (!desktop.Success) continue;
            if (ObjectAt(entry, desktop.Index + desktop.Length) is not { } data) continue;
            var menu = MenuTitle.Match(data);
            string? title = menu.Success ? Literal(data, menu.Index + menu.Length, out _) : null;
            var group = Group.Match(entry);
            string[]? keys = Shortcuts(data);
            if (title == null && !group.Success && keys == null) continue;
            commands[m.Groups["id"].Value] = new(title, group.Success ? group.Groups[1].Value : null, keys);
        }
    }

    static string[]? Shortcuts(string data)
    {
        var match = Bindings.Match(data);
        if (Platform.Match(data) is { Success: true } platform)
        {
            if (ObjectAt(data, platform.Index + platform.Length) is not { } table) return null;
            data = table;
            match = NonMac.Match(data);
        }
        if (!match.Success) return null;
        int offset = match.Index + match.Length;
        var keys = new List<string>();
        while (KeyEntry.Match(data, offset) is { Success: true } field)
        {
            if (Literal(data, offset + field.Length, out var end) is not { } key ||
                KeyEnd.Match(data, end) is not { Success: true } close) return null;
            keys.Add(key);
            offset = end + close.Length;
        }
        return data.AsSpan(offset).TrimStart().StartsWith("]") ? keys.ToArray() : null;
    }

    public Snapshot Scan(Installation app, Deployment[] deployments, DateTimeOffset now)
    {
        settings.Clear();
        commands.Clear();
        aliases.Clear();
        indirect.Clear();
        Dictionary<string, ArchiveStats> archives = new(StringComparer.Ordinal);
        Dictionary<string, string[]> strings = new(StringComparer.Ordinal);
        foreach (var name in new[] { "app.asar", "webview.asar" })
        {
            var file = Path.Combine(app.Resources, name);
            if (name == "webview.asar" && !File.Exists(file)) continue;
            labels.Clear();
            bool native = name == "app.asar";
            var stats = Asar.Read(file, script => Script(script, native));
            archives.Add(name, stats with { Labels = labels.Count });
            foreach (var (key, values) in labels)
                strings.Add((native ? "desktop/" : "view/") + key, values.Order(StringComparer.Ordinal).ToArray());
        }
        if (strings.Count < 100 || archives.Values.Any(a => a.Labels == 0) ||
            (archives.Count == 1 && strings.Count < 1000))
            throw new InvalidDataException("Too few readable interface labels. Check the app version and try again after the update finishes.");
        // Never treat guessed labels as a tracked change. Require a unique
        // property mapping plus a matching slug or sibling description.
        foreach (var (id, property) in indirect)
        {
            var item = settings[id];
            if (item.TitleId != null || aliases.GetValueOrDefault(property) is not { } possible) continue;
            var split = item.DescriptionId?.LastIndexOf('.') ?? -1;
            var parent = split > 0 ? item.DescriptionId![..split] : null;
            var areaMatches = id.Split('-').SkipLast(1).Concat(item.Section.Split('-'))
                .Any(part => part.Length > 2 && possible.Contains(part, StringComparison.OrdinalIgnoreCase));
            if ((areaMatches && property.Length >= 5 && id.Replace("-", "").EndsWith(property, StringComparison.OrdinalIgnoreCase)) ||
                (parent != null && parent.Count(c => c == '.') >= 2 && possible.StartsWith(parent + ".", StringComparison.Ordinal)))
                settings[id] = item with { HintId = possible };
        }
        return new()
        {
            Schema = Snapshot.CurrentSchema,
            ToolVersion = Program.Version,
            Build = app.Build,
            Captured = now,
            Archives = archives,
            Labels = strings,
            Settings = new(settings),
            Commands = new(commands),
            Deployments = deployments
        };
    }
}
