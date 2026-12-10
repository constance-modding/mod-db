using DbBuilder;
using ModDb.Models;
using Xunit;

namespace DbBuilder.Tests;

public class VersionMergeTests
{
    private static DatabaseModVersion Version(string version, string? url = null) => new()
    {
        Version = version,
        Url = url ?? $"https://example.test/{version}.zip",
        Sha256 = new string('a', 64),
        Size = 100,
        PublishedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
    };

    [Fact]
    public void Failed_mod_keeps_its_previous_versions()
    {
        List<DatabaseModVersion> previous =
        [
            Version("1.0.0"),
            Version("1.1.0"),
        ];

        List<DatabaseModVersion> merged = VersionMerge.Merge(previous, []);

        Assert.Equal(2, merged.Count);
        Assert.Equal(["1.1.0", "1.0.0"], merged.Select(v => v.Version));
    }

    [Fact]
    public void KeepLive_drops_versions_whose_release_was_deleted()
    {
        List<DatabaseModVersion> previous =
        [
            Version("1.0.0", "https://example.test/1.0.0.zip"),
            Version("1.1.0", "https://example.test/1.1.0.zip"),
            Version("1.2.0", "https://example.test/1.2.0.zip"),
        ];

        HashSet<string> liveUrls = new(StringComparer.OrdinalIgnoreCase)
        {
            "https://example.test/1.0.0.zip",
            "https://example.test/1.2.0.zip",
        };

        IReadOnlyList<DatabaseModVersion> live = VersionMerge.KeepLive(previous, liveUrls);

        Assert.Equal(["1.0.0", "1.2.0"], live.Select(v => v.Version));
    }

    [Fact]
    public void KeepLive_matches_urls_case_insensitively()
    {
        List<DatabaseModVersion> previous = [Version("1.0.0", "https://example.test/1.0.0.zip")];

        HashSet<string> liveUrls = new(StringComparer.OrdinalIgnoreCase)
        {
            "https://EXAMPLE.test/1.0.0.ZIP",
        };

        Assert.Single(VersionMerge.KeepLive(previous, liveUrls));
    }

    [Fact]
    public void KeepLive_tolerates_null_previous()
    {
        Assert.Empty(VersionMerge.KeepLive(null, new HashSet<string>(StringComparer.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Fresh_versions_win_over_previous_ones()
    {
        var previousVersion = Version("1.0.0");
        var freshVersion = Version("1.0.0", "https://example.test/new-1.0.0.zip");

        List<DatabaseModVersion> merged = VersionMerge.Merge([previousVersion], [freshVersion]);

        DatabaseModVersion winner = Assert.Single(merged);
        Assert.Equal("https://example.test/new-1.0.0.zip", winner.Url);
    }

    [Fact]
    public void Previous_versions_fill_the_gaps()
    {
        List<DatabaseModVersion> previous =
        [
            Version("1.0.0"),
            Version("1.1.0"),
            Version("1.2.0"),
        ];

        List<DatabaseModVersion> fresh = [Version("1.3.0")];

        List<DatabaseModVersion> merged = VersionMerge.Merge(previous, fresh);

        Assert.Equal(["1.3.0", "1.2.0", "1.1.0", "1.0.0"], merged.Select(v => v.Version));
    }

    [Fact]
    public void Result_is_sorted_newest_first()
    {
        List<DatabaseModVersion> fresh =
        [
            Version("1.10.0"),
            Version("1.2.0"),
            Version("2.0.0"),
            Version("1.2.0-beta"),
        ];

        List<DatabaseModVersion> merged = VersionMerge.Merge([], fresh);

        Assert.Equal(["2.0.0", "1.10.0", "1.2.0", "1.2.0-beta"], merged.Select(v => v.Version));
    }

    [Fact]
    public void Unparseable_versions_sort_last()
    {
        List<DatabaseModVersion> fresh =
        [
            Version("not-a-version"),
            Version("1.0.0"),
        ];

        List<DatabaseModVersion> merged = VersionMerge.Merge([], fresh);

        Assert.Equal(["1.0.0", "not-a-version"], merged.Select(v => v.Version));
    }

    [Fact]
    public void Build_metadata_versions_compare_numerically()
    {
        // BepInEx stores 5.4.23.6 as 5.4.23+6.
        List<DatabaseModVersion> fresh =
        [
            Version("5.4.23+6"),
            Version("5.4.22+6"),
        ];

        List<DatabaseModVersion> merged = VersionMerge.Merge([], fresh);

        Assert.Equal(["5.4.23+6", "5.4.22+6"], merged.Select(v => v.Version));
    }

    [Fact]
    public void Null_inputs_are_tolerated()
    {
        Assert.Empty(VersionMerge.Merge(null, null));
        Assert.Single(VersionMerge.Merge(null, [Version("1.0.0")]));
        Assert.Single(VersionMerge.Merge([Version("1.0.0")], null));
    }
}
