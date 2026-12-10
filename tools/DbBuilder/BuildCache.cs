using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DbBuilder;

internal sealed record BuildCacheEntry
{
    [JsonPropertyName("assetId")]
    public long AssetId { get; init; }

    [JsonPropertyName("updatedAt")]
    public DateTimeOffset? UpdatedAt { get; init; }

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; init; }

    [JsonPropertyName("size")]
    public long Size { get; init; }

    [JsonPropertyName("sourceCommit")]
    public string? SourceCommit { get; init; }

    [JsonPropertyName("error")]
    public string? Error { get; init; }
}

internal sealed class BuildCache
{
    private const string CacheFileName = "build-cache.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public Dictionary<string, BuildCacheEntry> Entries { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static async Task<BuildCache> LoadAsync(string? previousSource, HttpClient http, CancellationToken cancellationToken)
    {
        var cache = new BuildCache();
        if (string.IsNullOrWhiteSpace(previousSource))
        {
            return cache;
        }

        string cacheSource = ToCacheSource(previousSource);
        try
        {
            if (Uri.TryCreate(cacheSource, UriKind.Absolute, out Uri? uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                using HttpResponseMessage response = await http.GetAsync(uri, cancellationToken);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return cache;
                }

                response.EnsureSuccessStatusCode();
                await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                cache.MergeFrom(await ReadAsync(stream, cancellationToken));
            }
            else if (File.Exists(cacheSource))
            {
                cache.MergeFrom(JsonSerializer.Deserialize<Dictionary<string, BuildCacheEntry>>(
                    await File.ReadAllTextAsync(cacheSource, cancellationToken), JsonOptions));
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or
            UnauthorizedAccessException or JsonException)
        {
            // A broken cache only degrades version reuse to the size-match fallback; it must not break the build.
        }

        return cache;
    }

    public async Task SaveAsync(string path, CancellationToken cancellationToken)
    {
        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(Entries, JsonOptions), cancellationToken);
    }

    public bool TryGet(string url, [NotNullWhen(true)] out BuildCacheEntry? entry) => Entries.TryGetValue(url, out entry);

    public void Set(string url, BuildCacheEntry entry) => Entries[url] = entry;

    private static string ToCacheSource(string previousSource)
    {
        int separator = previousSource.LastIndexOfAny(['/', '\\']);
        return separator >= 0
            ? string.Concat(previousSource.AsSpan(0, separator + 1), CacheFileName)
            : CacheFileName;
    }

    private void MergeFrom(Dictionary<string, BuildCacheEntry>? loaded)
    {
        if (loaded is null)
        {
            return;
        }

        foreach ((string url, BuildCacheEntry entry) in loaded)
        {
            Entries[url] = entry;
        }
    }

    private static async Task<Dictionary<string, BuildCacheEntry>?> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        return await JsonSerializer.DeserializeAsync<Dictionary<string, BuildCacheEntry>>(stream, JsonOptions, cancellationToken);
    }
}