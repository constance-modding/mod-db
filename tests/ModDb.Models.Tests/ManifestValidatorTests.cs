using ModDb.Models;
using Xunit;

namespace ModDb.Models.Tests;

public class ManifestValidatorTests
{
    private static ModManifest ValidManifest() => new()
    {
        Id = "net.itsthesky.ConstanceDifficultyTweaker",
        Name = "Constance Difficulty Tweaker",
        Author = "Sky",
        Version = "1.2.0",
        Description = "Tweaks damage, health and balancing.",
        GameVersion = ">=1.0.0",
        Dependencies = new Dictionary<string, string>
        {
            ["constance-modding.constancekit"] = "^0.1.0",
        },
        Conflicts = ["some.other.mod"],
        Repo = "https://github.com/constance-modding/ConstanceDifficultyTweaker",
    };

    [Fact]
    public void Valid_manifest_has_no_errors()
    {
        Assert.Empty(ManifestValidator.Validate(ValidManifest()));
    }

    [Fact]
    public void Minimal_manifest_is_valid()
    {
        var manifest = new ModManifest
        {
            Id = "com.example.mod",
            Name = "Example",
            Author = "Someone",
            Version = "0.1.0",
        };

        Assert.Empty(ManifestValidator.Validate(manifest));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Missing_required_fields_are_reported(string value)
    {
        var manifest = ValidManifest() with { Id = value, Name = value, Author = value, Version = value };
        IReadOnlyList<string> errors = ManifestValidator.Validate(manifest);

        Assert.Contains(errors, e => e.Contains("id"));
        Assert.Contains(errors, e => e.Contains("name"));
        Assert.Contains(errors, e => e.Contains("author"));
        Assert.Contains(errors, e => e.Contains("version"));
    }

    [Theory]
    [InlineData("bad id")]
    [InlineData("bad/id")]
    [InlineData("bad:id")]
    public void Invalid_id_format_is_reported(string id)
    {
        var errors = ManifestValidator.Validate(ValidManifest() with { Id = id });

        Assert.Contains(errors, e => e.StartsWith("id '"));
    }

    [Theory]
    [InlineData("1.2")]
    [InlineData("v1.2.3")]
    [InlineData("abc")]
    public void Invalid_version_is_reported(string version)
    {
        var errors = ManifestValidator.Validate(ValidManifest() with { Version = version });

        Assert.Contains(errors, e => e.Contains("not valid SemVer"));
    }

    [Theory]
    [InlineData(">=abc")]
    [InlineData("")]
    public void Invalid_gameVersion_range_is_reported(string gameVersion)
    {
        var errors = ManifestValidator.Validate(ValidManifest() with { GameVersion = gameVersion });

        Assert.Contains(errors, e => e.Contains("gameVersion"));
    }

    [Fact]
    public void Invalid_dependency_range_is_reported()
    {
        var manifest = ValidManifest() with
        {
            Dependencies = new Dictionary<string, string> { ["constance-modding.constancekit"] = "not a range" },
        };

        var errors = ManifestValidator.Validate(manifest);

        Assert.Contains(errors, e => e.Contains("dependency range"));
    }

    [Fact]
    public void Invalid_dependency_id_is_reported()
    {
        var manifest = ValidManifest() with
        {
            Dependencies = new Dictionary<string, string> { ["bad id!"] = "^1.0.0" },
        };

        var errors = ManifestValidator.Validate(manifest);

        Assert.Contains(errors, e => e.Contains("dependency id"));
    }

    [Fact]
    public void Invalid_conflict_id_is_reported()
    {
        var manifest = ValidManifest() with { Conflicts = ["ok-id", "bad id"] };

        var errors = ManifestValidator.Validate(manifest);

        Assert.Contains(errors, e => e.Contains("conflict id 'bad id'"));
    }

    [Theory]
    [InlineData("not a repo")]
    [InlineData("owner/repo/extra")]
    public void Invalid_repo_is_reported(string repo)
    {
        var errors = ManifestValidator.Validate(ValidManifest() with { Repo = repo });

        Assert.Contains(errors, e => e.Contains("repo '"));
    }

    [Theory]
    [InlineData("https://github.com/owner/repo")]
    [InlineData("owner/repo")]
    public void Valid_repo_formats_pass(string repo)
    {
        Assert.Empty(ManifestValidator.Validate(ValidManifest() with { Repo = repo }));
    }

    [Fact]
    public void Self_dependency_is_reported()
    {
        var manifest = ValidManifest();
        var withSelf = manifest with
        {
            Dependencies = new Dictionary<string, string> { [manifest.Id] = "^1.0.0" },
        };

        var errors = ManifestValidator.Validate(withSelf);

        Assert.Contains(errors, e => e.Contains("cannot depend on itself"));
    }

    [Fact]
    public void Self_conflict_is_reported()
    {
        var manifest = ValidManifest();
        var withSelf = manifest with { Conflicts = [manifest.Id, "ok-id"] };

        var errors = ManifestValidator.Validate(withSelf);

        Assert.Contains(errors, e => e.Contains("cannot conflict with itself"));
    }

    [Fact]
    public void Id_in_both_dependencies_and_conflicts_is_reported()
    {
        var manifest = ValidManifest();
        var withBoth = manifest with
        {
            Dependencies = new Dictionary<string, string> { ["some.other.mod"] = "^1.0.0" },
            Conflicts = ["some.other.mod"],
        };

        var errors = ManifestValidator.Validate(withBoth);

        Assert.Contains(errors, e => e.Contains("listed in both dependencies and conflicts"));
    }

    [Theory]
    [InlineData("net.itsthesky.ConstanceDifficultyTweaker", true)]
    [InlineData("constance-modding.constancekit", true)]
    [InlineData("a-b_c.d", true)]
    [InlineData("", false)]
    [InlineData("bad id", false)]
    [InlineData("bad/id", false)]
    [InlineData(null, false)]
    public void IsValidId_checks_the_id_pattern(string? id, bool expected)
    {
        Assert.Equal(expected, ManifestValidator.IsValidId(id));
    }

    [Theory]
    [InlineData("owner/repo", true)]
    [InlineData("constance-modding/ConstanceKit", true)]
    [InlineData("a-b_c.d/x-y_z.w", true)]
    [InlineData("./owner/repo", false)]
    [InlineData("owner/..", false)]
    [InlineData("owner/repo/extra", false)]
    [InlineData("bad id/repo", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValidRepoShorthand_checks_owner_name(string? repo, bool expected)
    {
        Assert.Equal(expected, ManifestValidator.IsValidRepoShorthand(repo));
    }
}
