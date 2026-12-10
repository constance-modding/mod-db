using Xunit;

namespace DbBuilder.Tests;

public class ReleaseSourceTests
{
    private static GitHubRelease Release(params string[] assets) => new()
    {
        TagName = "v1.0.0",
        Assets = assets.Select((name, i) => new GitHubAsset { Id = i, Name = name, DownloadUrl = $"https://example.test/{name}" }).ToList(),
    };

    [Fact]
    public void Select_PrefersZipOverDll()
    {
        ReleaseSource source = ReleaseSource.Select(Release("Mod.dll", "Mod.zip"));

        Assert.Equal("Mod.zip", source.Zip?.Name);
        Assert.Null(source.Dll);
        Assert.Null(source.Error);
    }

    [Fact]
    public void Select_FallsBackToSingleDll()
    {
        ReleaseSource source = ReleaseSource.Select(Release("Mod.dll", "notes.txt"));

        Assert.Null(source.Zip);
        Assert.Equal("Mod.dll", source.Dll?.Name);
        Assert.Null(source.Error);
    }

    [Fact]
    public void Select_RejectsSeveralDlls()
    {
        ReleaseSource source = ReleaseSource.Select(Release("A.dll", "B.dll"));

        Assert.Null(source.Zip);
        Assert.Null(source.Dll);
        Assert.Contains("exactly one .dll", source.Error);
    }

    [Fact]
    public void Select_IgnoresReleaseWithoutCandidates()
    {
        ReleaseSource source = ReleaseSource.Select(Release("notes.txt"));

        Assert.Null(source.Zip);
        Assert.Null(source.Dll);
        Assert.Null(source.Error);
    }
}
