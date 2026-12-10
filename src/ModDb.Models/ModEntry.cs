using System.Text.Json.Serialization;

namespace ModDb.Models;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ModEntry
{
    public required string Id { get; init; }
    public required string Repo { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public bool Required { get; init; }
    public bool Hidden { get; init; }
    public string? Icon { get; init; }
    public PinnedSource? Pinned { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PinnedSource
{
    public required string Name { get; init; }
    public required string Author { get; init; }
    public required string Description { get; init; }
    public required string Version { get; init; }
    public required string Url { get; init; }
    public string? GameVersion { get; init; }
    public string? Icon { get; init; }
}