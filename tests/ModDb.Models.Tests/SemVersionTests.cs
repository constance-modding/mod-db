using ModDb.Models;
using Xunit;

namespace ModDb.Models.Tests;

public class SemVersionTests
{
    [Theory]
    [InlineData("0.0.0")]
    [InlineData("1.2.3")]
    [InlineData("10.20.30")]
    [InlineData("1.0.0-alpha")]
    [InlineData("1.0.0-alpha.1")]
    [InlineData("1.0.0-0.3.7")]
    [InlineData("1.0.0-x.7.z.92")]
    [InlineData("1.0.0+build")]
    [InlineData("1.0.0+build.123")]
    [InlineData("1.0.0-alpha+001")]
    [InlineData("1.0.0-rc.1+exp.sha.5114f85")]
    public void Parse_accepts_valid_versions(string version)
    {
        Assert.True(SemVersion.TryParse(version, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("v1.2.3")]
    [InlineData("01.2.3")]
    [InlineData("1.02.3")]
    [InlineData("1.2.03")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3-01")]
    [InlineData("1.2.3-alpha..1")]
    [InlineData("1.2.3+")]
    [InlineData("1.2.3 beta")]
    [InlineData("abc")]
    public void Parse_rejects_invalid_versions(string version)
    {
        Assert.False(SemVersion.TryParse(version, out var result));
        Assert.Null(result);
    }

    [Fact]
    public void Parse_null_throws_FormatException()
    {
        Assert.Throws<FormatException>(() => SemVersion.Parse("not-a-version"));
    }

    [Fact]
    public void Ordering_follows_semver_spec_examples()
    {
        // https://semver.org/#spec-item-11
        string[] ordered =
        [
            "1.0.0-alpha",
            "1.0.0-alpha.1",
            "1.0.0-alpha.beta",
            "1.0.0-beta",
            "1.0.0-beta.2",
            "1.0.0-beta.11",
            "1.0.0-rc.1",
            "1.0.0",
        ];

        for (int i = 1; i < ordered.Length; i++)
        {
            Assert.True(
                SemVersion.Parse(ordered[i - 1]).CompareTo(SemVersion.Parse(ordered[i])) < 0,
                $"{ordered[i - 1]} should be lower than {ordered[i]}");
        }
    }

    [Theory]
    [InlineData("1.9.0", "1.10.0")]
    [InlineData("2.0.0-alpha", "2.0.0")]
    [InlineData("1.0.0", "1.0.1")]
    [InlineData("1.0.0", "1.1.0")]
    [InlineData("1.0.0", "2.0.0")]
    public void Ordering_compares_numeric_parts_then_prerelease(string lower, string higher)
    {
        Assert.True(SemVersion.Parse(lower) < SemVersion.Parse(higher));
        Assert.True(SemVersion.Parse(higher) > SemVersion.Parse(lower));
    }

    [Fact]
    public void Build_metadata_is_ignored_in_precedence()
    {
        var left = SemVersion.Parse("1.0.0+build.1");
        var right = SemVersion.Parse("1.0.0+build.2");

        Assert.Equal(0, left.CompareTo(right));
        Assert.True(left == right);
        Assert.Equal(left, right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    [Fact]
    public void Build_metadata_is_kept_in_toString()
    {
        Assert.Equal("1.2.3", SemVersion.Parse("1.2.3").ToString());
        Assert.Equal("1.2.3-alpha.1+b.2", SemVersion.Parse("1.2.3-alpha.1+b.2").ToString());
    }

    [Fact]
    public void Properties_are_exposed()
    {
        var version = SemVersion.Parse("1.2.3-rc.1+exp");

        Assert.Equal(1, version.Major);
        Assert.Equal(2, version.Minor);
        Assert.Equal(3, version.Patch);
        Assert.Equal("rc.1", version.PreRelease);
        Assert.Equal("exp", version.BuildMetadata);
    }
}
