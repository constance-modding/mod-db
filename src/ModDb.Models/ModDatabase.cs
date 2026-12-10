namespace ModDb.Models;

public sealed record ModDatabase
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public bool IsSchemaSupported => SchemaVersion is >= 1 and <= CurrentSchemaVersion;

    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;

    public IReadOnlyList<DatabaseMod> Mods { get; init; } = [];
}

public sealed record DatabaseMod
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Author { get; init; }
    public string? Description { get; init; }
    public required string Repo { get; init; }
    public string? Icon { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public bool Required { get; init; }
    public bool Hidden { get; init; }
    public bool Pinned { get; init; }
    public long Downloads { get; init; }
    public IReadOnlyList<DatabaseModVersion> Versions { get; init; } = [];
}

public sealed record DatabaseModVersion
{
    public required string Version { get; init; }
    public required string Url { get; init; }
    public required string Sha256 { get; init; }
    public long Size { get; init; }
    public string? GameVersion { get; init; }
    public IReadOnlyDictionary<string, string> Dependencies { get; init; } = new Dictionary<string, string>();
    public IReadOnlyList<string> Conflicts { get; init; } = [];
    public DateTimeOffset PublishedAt { get; init; }
}