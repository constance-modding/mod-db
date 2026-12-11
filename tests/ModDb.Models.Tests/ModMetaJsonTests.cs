using ModDb.Models;
using Xunit;

namespace ModDb.Models.Tests;

public class ModMetaJsonTests
{
    [Fact]
    public void RoundTrip_PreservesAllFields()
    {
        var index = new ModMetaIndex
        {
            GeneratedAt = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero),
            Mods = new Dictionary<string, ModMeta>
            {
                ["a.b"] = new ModMeta
                {
                    Id = "a.b",
                    Summary = "Short",
                    DescriptionMarkdown = "# Title",
                    Links = new ModMetaLinks { Website = "https://example.com", Discord = "https://discord.gg/x" },
                    Banner = new ModMetaImage { Url = "https://h/media/1.webp", ThumbUrl = "https://h/media/1_thumb.webp", Width = 1920, Height = 1080 },
                    Screenshots = [new ModMetaImage { Url = "https://h/media/2.webp", ThumbUrl = "https://h/media/2_thumb.webp", Caption = "c", Width = 10, Height = 20 }],
                    Rating = new ModRating { Average = 4.5, Count = 2 },
                    CommentCount = 3,
                    PageUrl = "https://h/mods/a.b",
                    UpdatedAt = new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero),
                },
            },
        };

        var parsed = ModDbJson.DeserializeModMetaIndex(ModDbJson.SerializeModMetaIndex(index));

        Assert.True(parsed.IsSchemaSupported);
        var meta = parsed.Mods["a.b"];
        Assert.Equal("Short", meta.Summary);
        Assert.Equal("https://example.com", meta.Links.Website);
        Assert.Equal(1920, meta.Banner!.Width);
        Assert.Equal("c", Assert.Single(meta.Screenshots).Caption);
        Assert.Equal(4.5, meta.Rating.Average);
        Assert.Equal(3, meta.CommentCount);
        Assert.Equal(index.GeneratedAt, parsed.GeneratedAt);
    }

    [Fact]
    public void Deserialize_ToleratesUnknownMembers()
    {
        const string json = """
        { "schemaVersion": 1, "future": true, "mods": { "x": { "id": "x", "pageUrl": "https://h/x", "newField": [1], "links": { "mastodon": "m" } } } }
        """;

        var parsed = ModDbJson.DeserializeModMetaIndex(json);

        Assert.Equal("x", parsed.Mods["x"].Id);
    }
}
