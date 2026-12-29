using System.Text.Json.Serialization;

namespace ChatGPTChangelog;

internal record ArchiveStats(string Sha256, int Scripts, int Labels);
internal record Setting(string Section, string? TitleId, string? DescriptionId = null, string? HintId = null);
internal record Command(string? MenuTitle, string? Group, string[]? Keys);
internal record Deployment(string Build, DateOnly Date);
internal record Installation(string Resources, string Build);

internal sealed class Snapshot
{
    public const int CurrentSchema = 1;
    public required int Schema { get; init; }
    public required string ToolVersion { get; init; }
    public required string Build { get; init; }
    public required DateTimeOffset Captured { get; init; }
    public required Dictionary<string, ArchiveStats> Archives { get; init; }
    public required Dictionary<string, string[]> Labels { get; init; }
    public required Dictionary<string, Setting> Settings { get; init; }
    public required Dictionary<string, Command> Commands { get; init; }
    public required Deployment[] Deployments { get; init; }

    public bool SamePackage(Snapshot other) =>
        Build == other.Build && Archives.Count == other.Archives.Count &&
        Archives.All(a => other.Archives.TryGetValue(a.Key, out var b) && b.Sha256 == a.Value.Sha256);
}

[JsonSerializable(typeof(Snapshot))]
internal partial class SnapshotJson : JsonSerializerContext;
