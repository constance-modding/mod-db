using ModDb.Models;
using Xunit;

namespace ModDb.Models.Tests;

public class VersionRangeTests
{
    private static SemVersion V(string version) => SemVersion.Parse(version);

    [Theory]
    [InlineData("1.2.3", "1.2.3", true)]
    [InlineData("1.2.3", "1.2.4", false)]
    [InlineData("1.2.3", "1.2.2", false)]
    [InlineData("=1.2.3", "1.2.3", true)]
    [InlineData("=1.2.3", "1.2.3+build", true)]
    [InlineData(">1.0.0", "1.0.1", true)]
    [InlineData(">1.0.0", "1.0.0", false)]
    [InlineData(">=1.0.0", "1.0.0", true)]
    [InlineData("<2.0.0", "1.9.9", true)]
    [InlineData("<2.0.0", "2.0.0", false)]
    [InlineData("<=2.0.0", "2.0.0", true)]
    public void Comparators(string range, string version, bool expected)
    {
        Assert.Equal(expected, VersionRange.Parse(range).IsSatisfiedBy(V(version)));
    }

    [Theory]
    [InlineData("^1.2.3", "1.2.3", true)]
    [InlineData("^1.2.3", "1.9.9", true)]
    [InlineData("^1.2.3", "2.0.0", false)]
    [InlineData("^1.2.3", "1.2.2", false)]
    [InlineData("^0.2.3", "0.2.9", true)]
    [InlineData("^0.2.3", "0.3.0", false)]
    [InlineData("^0.0.3", "0.0.3", true)]
    [InlineData("^0.0.3", "0.0.4", false)]
    [InlineData("^0.0.3", "0.1.0", false)]
    [InlineData("^1", "1.9.9", true)]
    [InlineData("^1", "2.0.0", false)]
    public void Caret(string range, string version, bool expected)
    {
        Assert.Equal(expected, VersionRange.Parse(range).IsSatisfiedBy(V(version)));
    }

    [Theory]
    [InlineData("~1.2.3", "1.2.9", true)]
    [InlineData("~1.2.3", "1.3.0", false)]
    [InlineData("~1.2", "1.2.0", true)]
    [InlineData("~1.2", "1.3.0", false)]
    [InlineData("~1", "1.99.0", true)]
    [InlineData("~1", "2.0.0", false)]
    [InlineData("~0.2.3", "0.2.9", true)]
    [InlineData("~0.2.3", "0.3.0", false)]
    public void Tilde(string range, string version, bool expected)
    {
        Assert.Equal(expected, VersionRange.Parse(range).IsSatisfiedBy(V(version)));
    }

    [Theory]
    [InlineData("1.x", "1.0.0", true)]
    [InlineData("1.x", "1.99.99", true)]
    [InlineData("1.x", "2.0.0", false)]
    [InlineData("1.2.x", "1.2.0", true)]
    [InlineData("1.2.x", "1.3.0", false)]
    [InlineData("*", "0.0.1", true)]
    [InlineData("1", "1.5.0", true)]
    [InlineData("1", "0.9.0", false)]
    [InlineData("1.2", "1.2.9", true)]
    [InlineData("1.2", "1.3.0", false)]
    public void Wildcards(string range, string version, bool expected)
    {
        Assert.Equal(expected, VersionRange.Parse(range).IsSatisfiedBy(V(version)));
    }

    [Theory]
    [InlineData(">1.2", "1.2.5", false)]
    [InlineData(">1.2", "1.3.0", true)]
    [InlineData(">1", "1.5.0", false)]
    [InlineData(">1", "2.0.0", true)]
    [InlineData(">1.x", "1.5.0", false)]
    [InlineData(">1.x", "2.0.0", true)]
    [InlineData("<=1.2", "1.2.5", true)]
    [InlineData("<=1.2", "1.3.0", false)]
    [InlineData("<=1.x", "1.5.0", true)]
    [InlineData("<=1.x", "2.0.0", false)]
    [InlineData("=1.2", "1.2.0", true)]
    [InlineData("=1.2", "1.2.9", true)]
    [InlineData("=1.2", "1.3.0", false)]
    [InlineData(">=1.2", "1.2.0", true)]
    [InlineData(">=1.2", "1.1.9", false)]
    [InlineData("<1.2", "1.1.9", true)]
    [InlineData("<1.2", "1.2.0", false)]
    public void Partial_versions_after_an_operator_follow_npm_x_range_bounds(string range, string version, bool expected)
    {
        Assert.Equal(expected, VersionRange.Parse(range).IsSatisfiedBy(V(version)));
    }

    [Theory]
    [InlineData("1.2.3 - 2.3.4", "1.2.3", true)]
    [InlineData("1.2.3 - 2.3.4", "2.0.0", true)]
    [InlineData("1.2.3 - 2.3.4", "2.3.4", true)]
    [InlineData("1.2.3 - 2.3.4", "2.3.5", false)]
    [InlineData("1.2.3 - 2.3.4", "1.2.2", false)]
    [InlineData("1.2 - 2.3.4", "1.2.0", true)]
    [InlineData("1 - 2", "1.5.0", true)]
    [InlineData("1 - 2", "2.0.0", true)]
    [InlineData("1 - 2", "2.0.1", true)]
    [InlineData("1 - 2", "3.0.0", false)]
    [InlineData("1.2.3 - 2.3", "2.3.5", true)]
    [InlineData("1.2.3 - 2.3", "2.4.0", false)]
    [InlineData("1.2.3 - 2", "2.9.0", true)]
    [InlineData("1.2.3 - 2", "3.0.0", false)]
    public void HyphenRanges(string range, string version, bool expected)
    {
        Assert.Equal(expected, VersionRange.Parse(range).IsSatisfiedBy(V(version)));
    }

    [Theory]
    [InlineData(">=1.0.0 <2.0.0", "1.5.0", true)]
    [InlineData(">=1.0.0 <2.0.0", "2.0.0", false)]
    [InlineData(">=1.0.0 <2.0.0", "0.9.0", false)]
    [InlineData("^1.0.0 || ^2.0.0", "1.5.0", true)]
    [InlineData("^1.0.0 || ^2.0.0", "2.5.0", true)]
    [InlineData("^1.0.0 || ^2.0.0", "3.0.0", false)]
    [InlineData(">=1.0.0 <1.5.0 || >=2.0.0", "1.2.0", true)]
    [InlineData(">=1.0.0 <1.5.0 || >=2.0.0", "2.0.0", true)]
    [InlineData(">=1.0.0 <1.5.0 || >=2.0.0", "1.7.0", false)]
    public void AndOr(string range, string version, bool expected)
    {
        Assert.Equal(expected, VersionRange.Parse(range).IsSatisfiedBy(V(version)));
    }

    [Theory]
    [InlineData(">= 1.2.3", "1.2.3", true)]
    [InlineData(">= 1.2.3", "1.2.2", false)]
    [InlineData("< 2.0.0", "1.9.9", true)]
    [InlineData("^ 1.2.3", "1.5.0", true)]
    [InlineData("~ 1.2.3", "1.2.9", true)]
    [InlineData(">= 1.0.0 < 2.0.0", "1.5.0", true)]
    [InlineData("> =1.0.0", "1.5.0", true)]
    [InlineData("> =1.0.0", "0.9.0", false)]
    public void Whitespace_between_operator_and_version_is_accepted(string range, string version, bool expected)
    {
        Assert.Equal(expected, VersionRange.Parse(range).IsSatisfiedBy(V(version)));
    }

    [Theory]
    [InlineData("^v1.2.3", "1.5.0", true)]
    [InlineData("~v1.2.3", "1.2.9", true)]
    [InlineData("=v1.2.3", "1.2.3", true)]
    [InlineData(">v1.0.0", "1.0.1", true)]
    [InlineData(">=v1.0.0", "1.0.0", true)]
    [InlineData("<=v1.2.3", "1.2.3", true)]
    [InlineData("<v2.0.0", "1.9.9", true)]
    [InlineData(">=v*", "0.0.1", true)]
    [InlineData("<=v*", "99999.0.0", true)]
    public void Leading_v_is_accepted_after_an_operator(string range, string version, bool expected)
    {
        Assert.Equal(expected, VersionRange.Parse(range).IsSatisfiedBy(V(version)));
    }

    [Theory]
    [InlineData(">=*", "0.0.1", true)]
    [InlineData(">=*", "99999.0.0", true)]
    [InlineData("<=*", "0.0.1", true)]
    [InlineData("^*", "1.2.3", true)]
    [InlineData("~*", "1.2.3", true)]
    public void Star_ranges_match_everything(string range, string version, bool expected)
    {
        Assert.Equal(expected, VersionRange.Parse(range).IsSatisfiedBy(V(version)));
    }

    [Theory]
    [InlineData(">=1.2.3-alpha.1", "1.2.3-beta.4", true)]
    [InlineData("^1.2.3", "1.2.3-beta.4", false)]
    [InlineData("1.2.3-beta.4", "1.2.3-beta.4", true)]
    [InlineData("1.2.3-beta.4", "1.2.3", false)]
    [InlineData(">=1.2.3-alpha", "1.2.3", true)]
    [InlineData("^1.2.3-beta.2", "1.2.3-beta.9", true)]
    [InlineData("^1.2.3-beta.2", "1.2.4", true)]
    [InlineData("^1.2.3-beta.2", "1.2.3-beta.1", false)]
    [InlineData("*", "1.0.0-beta", false)]
    [InlineData(">=1.0.0", "1.0.0-beta", false)]
    [InlineData(">=1.0.0-beta <2.0.0", "1.5.0", true)]
    public void PrereleaseRule(string range, string version, bool expected)
    {
        Assert.Equal(expected, VersionRange.Parse(range).IsSatisfiedBy(V(version)));
    }

    [Theory]
    [InlineData(">=1.0.0", "2.0.0-beta.3", true)]
    [InlineData(">=1.0.0", "1.0.0-beta", false)]
    [InlineData("^1.0.0", "1.0.0-beta", false)]
    [InlineData("^1.0.0", "1.5.0-beta", true)]
    [InlineData(">=1.0.0 <2.0.0", "1.5.0-beta", true)]
    public void IncludePrerelease_skips_the_prerelease_mention_rule(string range, string version, bool expected)
    {
        VersionRange parsed = VersionRange.Parse(range);

        Assert.False(parsed.IsSatisfiedBy(V(version)));
        Assert.Equal(expected, parsed.IsSatisfiedBy(V(version), includePrerelease: true));
    }

    [Fact]
    public void MaxSatisfying_returns_the_highest_match()
    {
        VersionRange range = VersionRange.Parse(">=1.0.0 <2.0.0");
        SemVersion[] candidates = [V("0.9.0"), V("1.0.0"), V("1.5.0"), V("2.0.0")];

        Assert.Equal(V("1.5.0"), range.MaxSatisfying(candidates));
    }

    [Fact]
    public void MaxSatisfying_returns_null_when_nothing_matches()
    {
        VersionRange range = VersionRange.Parse(">=3.0.0");
        SemVersion[] candidates = [V("1.0.0"), V("2.0.0")];

        Assert.Null(range.MaxSatisfying(candidates));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("1.2.3 -")]
    [InlineData("^")]
    [InlineData("~")]
    [InlineData(">=1.0.0 || ")]
    [InlineData("1.2.3.4")]
    [InlineData("v1.2.3")]
    [InlineData(">*")]
    [InlineData("<*")]
    [InlineData("=*")]
    public void Invalid_ranges(string range)
    {
        Assert.False(VersionRange.TryParse(range, out _));
        Assert.Throws<FormatException>(() => VersionRange.Parse(range));
    }

    [Fact]
    public void IsSatisfiedBy_string_overload()
    {
        var range = VersionRange.Parse(">=1.0.0 <2.0.0");

        Assert.True(range.IsSatisfiedBy("1.5.0"));
        Assert.False(range.IsSatisfiedBy("2.5.0"));
        Assert.False(range.IsSatisfiedBy("not-a-version"));
    }

    [Fact]
    public void ToString_returns_original_text()
    {
        Assert.Equal("^1.2.3", VersionRange.Parse("^1.2.3").ToString());
    }

    [Fact]
    public void Equality_ignores_ordering_and_spacing()
    {
        Assert.Equal(
            VersionRange.Parse(">=1.0.0 <2.0.0"),
            VersionRange.Parse("<2.0.0  >=1.0.0"));

        Assert.NotEqual(VersionRange.Parse("^1.0.0"), VersionRange.Parse("^2.0.0"));
    }
}