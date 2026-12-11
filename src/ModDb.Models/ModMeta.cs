namespace ModDb.Models;

public sealed record ModMetaIndex
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public bool IsSchemaSupported => SchemaVersion is >= 1 and <= CurrentSchemaVersion;

    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;

    public IReadOnlyDictionary<string, ModMeta> Mods { get; init; } = new Dictionary<string, ModMeta>();
}

public sealed record ModMeta
{
    public required string Id { get; init; }
    public string? Summary { get; init; }
    public string? DescriptionMarkdown { get; init; }
    public ModMetaLinks Links { get; init; } = new();
    public ModMetaImage? Banner { get; init; }
    public IReadOnlyList<ModMetaImage> Screenshots { get; init; } = [];
    public ModRating Rating { get; init; } = new();
    public int CommentCount { get; init; }
    public required string PageUrl { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
}

public sealed record ModMetaLinks
{
    public string? Website { get; init; }
    public string? Discord { get; init; }
    public string? Wiki { get; init; }
    public string? Issues { get; init; }
    public string? Nexus { get; init; }
}

public sealed record ModMetaImage
{
    public required string Url { get; init; }
    public required string ThumbUrl { get; init; }
    public string? Caption { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
}

public sealed record ModRating
{
    public double Average { get; init; }
    public int Count { get; init; }
}
