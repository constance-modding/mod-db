using ModDb.Models;
using Xunit;

namespace ModDb.Models.Tests;

public class ModDbJsonTests
{
    // The sample database from the brief ("Index de mods" section).
    private const string SampleDatabaseJson = """
    {
      "schemaVersion": 1,
      "generatedAt": "2026-12-10T14:00:00Z",
      "mods": [
        {
          "id": "net.itsthesky.ConstanceDifficultyTweaker",
          "name": "Constance Difficulty Tweaker",
          "author": "Sky",
          "description": "...",
          "repo": "constance-modding/ConstanceDifficultyTweaker",
          "icon": "https://.../icon.png",
          "tags": ["gameplay", "difficulty"],
          "required": false,
          "downloads": 128,
          "versions": [
            {
              "version": "1.2.0",
              "url": "https://github.com/.../ConstanceDifficultyTweaker-1.2.0.zip",
              "sha256": "...",
              "size": 48213,
              "gameVersion": ">=1.0.0",
              "dependencies": { "constance-modding.constancekit": "^0.1.0" },
              "publishedAt": "2026-12-10T13:42:00Z"
            }
          ]
        }
      ]
    }
    """;

    [Fact]
    public void Sample_database_roundtrips()
    {
        ModDatabase database = ModDbJson.DeserializeModDatabase(SampleDatabaseJson);

        Assert.Equal(1, database.SchemaVersion);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 14, 0, 0, TimeSpan.Zero), database.GeneratedAt);

        DatabaseMod mod = Assert.Single(database.Mods);
        Assert.Equal("net.itsthesky.ConstanceDifficultyTweaker", mod.Id);
        Assert.Equal("Constance Difficulty Tweaker", mod.Name);
        Assert.Equal("Sky", mod.Author);
        Assert.Equal("...", mod.Description);
        Assert.Equal("constance-modding/ConstanceDifficultyTweaker", mod.Repo);
        Assert.Equal("https://.../icon.png", mod.Icon);
        Assert.Equal(new[] { "gameplay", "difficulty" }, mod.Tags);
        Assert.False(mod.Required);
        Assert.Equal(128, mod.Downloads);

        DatabaseModVersion version = Assert.Single(mod.Versions);
        Assert.Equal("1.2.0", version.Version);
        Assert.Equal("https://github.com/.../ConstanceDifficultyTweaker-1.2.0.zip", version.Url);
        Assert.Equal("...", version.Sha256);
        Assert.Equal(48213, version.Size);
        Assert.Equal(">=1.0.0", version.GameVersion);
        Assert.Equal("^0.1.0", Assert.Single(version.Dependencies.Values));
        Assert.Equal("constance-modding.constancekit", Assert.Single(version.Dependencies.Keys));
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 13, 42, 0, TimeSpan.Zero), version.PublishedAt);

        string json = ModDbJson.SerializeModDatabase(database);
        ModDatabase reparsed = ModDbJson.DeserializeModDatabase(json);
        Assert.Equal(database.SchemaVersion, reparsed.SchemaVersion);
        Assert.Equal(database.GeneratedAt, reparsed.GeneratedAt);
        Assert.Equal(database.Mods.Count, reparsed.Mods.Count);
        Assert.Equal(database.Mods[0].Id, reparsed.Mods[0].Id);
        Assert.Equal(database.Mods[0].Versions[0].Sha256, reparsed.Mods[0].Versions[0].Sha256);
        Assert.Equal(database.Mods[0].Versions[0].Size, reparsed.Mods[0].Versions[0].Size);
    }

    [Fact]
    public void Serialized_json_is_camelCase()
    {
        var manifest = new ModManifest
        {
            Id = "com.example.mod",
            Name = "Example",
            Author = "Someone",
            Version = "1.0.0",
            GameVersion = ">=1.0.0",
            Dependencies = new Dictionary<string, string> { ["constance-modding.constancekit"] = "^0.1.0" },
            Conflicts = new List<string> { "other.mod" },
            Repo = "owner/repo",
        };

        string json = ModDbJson.SerializeModManifest(manifest);

        Assert.Contains("\"id\"", json);
        Assert.Contains("\"gameVersion\"", json);
        Assert.Contains("\"dependencies\"", json);
        Assert.Contains("\"conflicts\"", json);
        Assert.DoesNotContain("\"Id\"", json);
        Assert.DoesNotContain("\"GameVersion\"", json);
    }

    [Fact]
    public void Nulls_are_ignored_when_serializing()
    {
        var manifest = new ModManifest
        {
            Id = "com.example.mod",
            Name = "Example",
            Author = "Someone",
            Version = "1.0.0",
        };

        string json = ModDbJson.SerializeModManifest(manifest);

        Assert.DoesNotContain("\"description\"", json);
        Assert.DoesNotContain("\"gameVersion\"", json);
        Assert.DoesNotContain("\"repo\"", json);
    }

    [Fact]
    public void Entry_and_pinned_icon_roundtrip()
    {
        ModEntry entry = ModDbJson.DeserializeModEntry(
            """{"id":"bepinex","repo":"BepInEx/BepInEx","icon":"https://example.test/e.png","pinned":{"name":"B","author":"B","description":"d","version":"1.0.0","url":"https://example.test/b.zip","icon":"https://example.test/p.png"}}""");

        Assert.Equal("https://example.test/e.png", entry.Icon);
        Assert.Equal("https://example.test/p.png", entry.Pinned!.Icon);
        Assert.Equal("https://example.test/e.png", ModDbJson.DeserializeModEntry(ModDbJson.SerializeModEntry(entry)).Icon);
    }

    [Fact]
    public void Entry_with_pinned_source_roundtrips()
    {
        var entry = new ModEntry
        {
            Id = "bepinex",
            Repo = "BepInEx/BepInEx",
            Required = true,
            Pinned = new PinnedSource
            {
                Name = "BepInEx",
                Author = "BepInEx",
                Description = "The framework.",
                Version = "5.4.23+6",
                Url = "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip",
                GameVersion = "*",
            },
        };

        string json = ModDbJson.SerializeModEntry(entry);
        ModEntry reparsed = ModDbJson.DeserializeModEntry(json);

        Assert.Equal(entry.Id, reparsed.Id);
        Assert.NotNull(reparsed.Pinned);
        Assert.Equal("5.4.23+6", reparsed.Pinned!.Version);
        Assert.Equal(entry.Pinned.Url, reparsed.Pinned.Url);
        Assert.True(reparsed.Required);
    }

    [Fact]
    public async Task Stream_roundtrip()
    {
        var manifest = new ModManifest
        {
            Id = "com.example.mod",
            Name = "Example",
            Author = "Someone",
            Version = "1.0.0",
        };

        using var stream = new MemoryStream();
        // Write manually: ModDbJson has no stream serializer, only stream deserializer.
        await using (var writer = new StreamWriter(stream, leaveOpen: true))
        {
            await writer.WriteAsync(ModDbJson.SerializeModManifest(manifest));
        }

        stream.Position = 0;
        ModManifest reparsed = ModDbJson.DeserializeModManifest(stream);

        Assert.Equal(manifest.Id, reparsed.Id);
        Assert.Equal(manifest.Version, reparsed.Version);
    }

    [Fact]
    public void Invalid_json_throws_ModDbJsonException()
    {
        var ex = Assert.Throws<ModDbJsonException>(() => ModDbJson.DeserializeModDatabase("{ not json"));
        Assert.Contains(nameof(ModDatabase), ex.Message);
        Assert.IsType<System.Text.Json.JsonException>(ex.InnerException);
    }

    [Fact]
    public void Wrong_shape_throws_ModDbJsonException()
    {
        Assert.Throws<ModDbJsonException>(() => ModDbJson.DeserializeModEntry("""{"id": 42}"""));
    }

    [Fact]
    public void CurrentSchemaVersion_is_1()
    {
        Assert.Equal(1, ModDatabase.CurrentSchemaVersion);
        Assert.Equal(1, new ModDatabase().SchemaVersion);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(99, false)]
    public void IsSchemaSupported_covers_the_supported_range(int schemaVersion, bool expected)
    {
        Assert.Equal(expected, new ModDatabase { SchemaVersion = schemaVersion }.IsSchemaSupported);
    }

    [Fact]
    public void GeneratedAt_preserves_the_utc_offset()
    {
        ModDatabase database = ModDbJson.DeserializeModDatabase(
            """{"schemaVersion":1,"generatedAt":"2026-12-10T14:00:00+02:00","mods":[]}""");

        Assert.Equal(new DateTimeOffset(2026, 12, 10, 14, 0, 0, TimeSpan.FromHours(2)), database.GeneratedAt);
    }

    [Fact]
    public void Missing_required_manifest_member_throws()
    {
        Assert.Throws<ModDbJsonException>(
            () => ModDbJson.DeserializeModManifest("""{"id":"com.example.mod","author":"Someone","version":"1.0.0"}"""));
    }

    [Fact]
    public void Explicit_null_for_a_required_manifest_member_is_accepted()
    {
        ModManifest manifest = ModDbJson.DeserializeModManifest(
            """{"id":"com.example.mod","name":null,"author":"Someone","version":"1.0.0"}""");

        Assert.Null(manifest.Name);
    }

    [Fact]
    public void Unknown_entry_properties_are_rejected()
    {
        ModDbJsonException ex = Assert.Throws<ModDbJsonException>(
            () => ModDbJson.DeserializeModEntry("""{"id":"bepinex","repo":"BepInEx/BepInEx","requierd":true}"""));

        Assert.Contains(nameof(ModEntry), ex.Message);
    }

    [Fact]
    public void Unknown_pinned_source_properties_are_rejected()
    {
        Assert.Throws<ModDbJsonException>(
            () => ModDbJson.DeserializeModEntry(
                """{"id":"bepinex","repo":"BepInEx/BepInEx","pinned":{"name":"B","author":"B","description":"d","version":"1.0.0","url":"https://example.test/b.zip","nope":1}}"""));
    }

    [Fact]
    public void Pinned_flag_roundtrips_in_the_database()
    {
        var mod = new DatabaseMod
        {
            Id = "bepinex",
            Name = "BepInEx",
            Author = "BepInEx",
            Repo = "BepInEx/BepInEx",
            Pinned = true,
            Versions =
            [
                new DatabaseModVersion
                {
                    Version = "5.4.23+6",
                    Url = "https://example.test/b.zip",
                    Sha256 = new string('a', 64),
                    Size = 100,
                    PublishedAt = DateTimeOffset.UnixEpoch,
                },
            ],
        };

        string json = ModDbJson.SerializeModDatabase(new ModDatabase { Mods = [mod] });
        ModDatabase reparsed = ModDbJson.DeserializeModDatabase(json);

        Assert.Contains("\"pinned\": true", json);
        Assert.True(Assert.Single(reparsed.Mods).Pinned);
    }

    [Fact]
    public void Serialization_does_not_escape_plus_and_question_marks()
    {
        var version = new DatabaseModVersion
        {
            Version = "5.4.23+6",
            Url = "https://example.test/b.zip?a=b",
            Sha256 = new string('a', 64),
            Size = 100,
            PublishedAt = DateTimeOffset.UnixEpoch,
        };

        string json = ModDbJson.SerializeDatabaseModVersion(version);

        Assert.Contains("5.4.23+6", json);
        Assert.Contains("b.zip?a=b", json);
        Assert.DoesNotContain("\\u002B", json);
    }
}
