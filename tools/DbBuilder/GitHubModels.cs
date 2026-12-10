using System.Text.Json;
using System.Text.Json.Serialization;

namespace DbBuilder;

internal sealed record GitHubRelease
{
    [JsonPropertyName("tag_name")]
    public string TagName { get; init; } = "";

    [JsonPropertyName("draft")]
    public bool Draft { get; init; }

    [JsonPropertyName("prerelease")]
    public bool Prerelease { get; init; }

    [JsonPropertyName("published_at")]
    public DateTimeOffset? PublishedAt { get; init; }

    [JsonPropertyName("assets")]
    public List<GitHubAsset> Assets { get; init; } = [];
}

internal sealed record GitHubTag
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("commit")]
    public GitHubTagCommit Commit { get; init; } = new();
}

internal sealed record GitHubTagCommit
{
    [JsonPropertyName("sha")]
    public string Sha { get; init; } = "";
}

internal sealed record GitHubAsset
{
    [JsonPropertyName("id")]
    public long Id { get; init; }

    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("size")]
    public long Size { get; init; }

    [JsonPropertyName("browser_download_url")]
    public string DownloadUrl { get; init; } = "";

    [JsonPropertyName("download_count")]
    public long DownloadCount { get; init; }

    [JsonPropertyName("updated_at")]
    public DateTimeOffset? UpdatedAt { get; init; }
}
