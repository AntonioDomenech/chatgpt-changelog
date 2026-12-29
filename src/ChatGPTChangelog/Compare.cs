namespace ChatGPTChangelog;

internal enum Area { Settings, Commands, Navigation, Composer, Conversation, Desktop, Tools, Other, Learning }
internal enum Kind { Section, Binding, Group, Menu, Added, Removed, Text, Reference }
internal record Change(Area Area, Kind Kind, string Id, string? Before, string? After);
internal record Clue(string Text, string OldId, string NewId);

internal static class Compare
{
    public static List<Change> Between(Snapshot older, Snapshot newer)
    {
        var changes = new List<Change>();
        foreach (var id in older.Settings.Keys.Union(newer.Settings.Keys))
        {
            older.Settings.TryGetValue(id, out var a);
            newer.Settings.TryGetValue(id, out var b);
            if (a == b) continue;
            if (a == null || b == null || a.Section != b.Section)
                changes.Add(new(Area.Settings, a == null ? Kind.Added : b == null ? Kind.Removed : Kind.Section,
                    "setting/" + id, Format.Setting(older, id, a), Format.Setting(newer, id, b)));
            else
            {
                if (a.TitleId != b.TitleId)
                    changes.Add(new(Area.Settings, Kind.Reference, "setting/" + id + "/title", a.TitleId, b.TitleId));
                if (a.DescriptionId != b.DescriptionId)
                    changes.Add(new(Area.Settings, Kind.Reference, "setting/" + id + "/description", a.DescriptionId, b.DescriptionId));
            }
        }
        foreach (var id in older.Commands.Keys.Union(newer.Commands.Keys))
        {
            older.Commands.TryGetValue(id, out var a);
            newer.Commands.TryGetValue(id, out var b);
            string key = "command/" + id;
            if (a == null || b == null)
            {
                changes.Add(new(Area.Commands, a == null ? Kind.Added : Kind.Removed, key,
                    Format.Command(older, id, a), Format.Command(newer, id, b)));
                continue;
            }
            if (a.MenuTitle != b.MenuTitle)
                changes.Add(new(Area.Commands, Kind.Menu, key, a.MenuTitle, b.MenuTitle));
            if (a.Group != b.Group)
                changes.Add(new(Area.Commands, Kind.Group, key, a.Group, b.Group));
            if (Format.Keys(a.Keys) != Format.Keys(b.Keys))
                changes.Add(new(Area.Commands, Kind.Binding, key,
                    Format.CommandName(older, id, a) + " · " + Format.Keys(a.Keys),
                    Format.CommandName(newer, id, b) + " · " + Format.Keys(b.Keys)));
        }
        foreach (var id in older.Labels.Keys.Union(newer.Labels.Keys))
        {
            older.Labels.TryGetValue(id, out var a);
            newer.Labels.TryGetValue(id, out var b);
            if (a != null && b != null && a.SequenceEqual(b)) continue;
            changes.Add(new(Classify(id), a == null ? Kind.Added : b == null ? Kind.Removed : Kind.Text,
                id, Variants(a), Variants(b)));
        }
        return changes.OrderBy(c => c.Area).ThenBy(c => c.Kind)
            .ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
    }

    static string? Variants(string[]? texts) => texts == null ? null : string.Join("  ◇  ", texts);
    static Area Classify(string id)
    {
        var key = id[(id.IndexOf('/') + 1)..];
        if (key.StartsWith("settings.", StringComparison.Ordinal)) return Area.Settings;
        if (key.StartsWith("codex.command", StringComparison.Ordinal)) return Area.Commands;
        return key.Split('.', 2)[0] switch
        {
            "sidebar" or "sidebarElectron" or "app" or "home" or "projects" or "chatgptProjectHome" => Area.Navigation,
            "composer" or "voice" or "modelPicker" => Area.Composer,
            "chatgpt" or "chatgptConversations" or "localConversation" or "thread" => Area.Conversation,
            "desktop" or "electron" or "browserSidebar" or "trayMenu" or "windowsMenuBar" => Area.Desktop,
            "automations" or "skills" or "plugins" or "browser" or "codeReview" or "codex" => Area.Tools,
            "learningBlock" or "learningBlocks" => Area.Learning,
            _ => id.StartsWith("desktop/", StringComparison.Ordinal) ? Area.Desktop : Area.Other
        };
    }

    // Only pair distinctive labels unique to both snapshots. The same text with a
    // different ID can indicate a refactor. It does not prove a visual move.
    public static IEnumerable<Clue> PossibleMoves(Snapshot older, Snapshot newer, List<Change> changes)
    {
        var candidates = changes.Where(c => c.Kind == Kind.Removed &&
            c.Before is { Length: >= 6 and <= 100 } && older.Labels.ContainsKey(c.Id))
            .Select(c => c.Before!).ToHashSet(StringComparer.Ordinal);
        if (candidates.Count == 0) yield break;

        Dictionary<string, string?> Unique(Snapshot s)
        {
            var result = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var (id, strings) in s.Labels)
                foreach (string text in strings)
                    if (candidates.Contains(text) && !result.TryAdd(text, id)) result[text] = null;
            return result;
        }
        var oldIds = Unique(older);
        var newIds = Unique(newer);
        foreach (string text in candidates.Order(StringComparer.Ordinal))
            if (oldIds.GetValueOrDefault(text) is { } from && newIds.GetValueOrDefault(text) is { } to &&
                !older.Labels.ContainsKey(to) && !newer.Labels.ContainsKey(from))
                yield return new(text, from, to);
    }
}
