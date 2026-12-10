using System.Text.Json.Serialization;

namespace ModDb.Models;

public sealed record ModManifest
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Author { get; init; }
    public required string Version { get; init; }
    public string? Description { get; init; }
    public string? GameVersion { get; init; }
    public IReadOnlyDictionary<string, string> Dependencies { get; init; } = new Dictionary<string, string>();
    public IReadOnlyList<string> Conflicts { get; init; } = [];
    public string? Repo { get; init; }
}