using System.Net;
using System.Security.Cryptography;
using System.Text;
using ModDb.Models;
using Xunit;

namespace DbBuilder.Tests;

public sealed class DllBuildFlowTests : IDisposable
{
    private const string Id = "net.test.mod";
    private const string RawBase = "https://raw.githubusercontent.com/o/r/refs/tags/v1.0.0";
    private const string DllUrl = "https://github.com/o/r/releases/download/v1.0.0/Mod.dll";

    private static readonly byte[] DllBytes = [.. "MZ"u8.ToArray(), .. new byte[100]];
    private static readonly string PackageUrl = ReleaseSource.PackageUrl(Id, "1.0.0");

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"moddb-tests-{Guid.NewGuid():N}");
    private readonly StubHandler _stub = new();

    private static readonly ModEntry Entry = new() { Id = Id, Repo = "o/r" };
    private static readonly GitHubRelease Release = new() { TagName = "v1.0.0", PublishedAt = DateTimeOffset.UnixEpoch };
    private static readonly GitHubAsset Dll = new() { Id = 7, Name = "Mod.dll", DownloadUrl = DllUrl, UpdatedAt = DateTimeOffset.UnixEpoch };

    private string IconsDirectory => Path.Combine(_root, "icons");

    public DllBuildFlowTests()
    {
        Directory.CreateDirectory(IconsDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task ValidRelease_WritesPackageAndMatchingSha()
    {
        ServeRelease(Manifest(Id));

        BuildCommand.DllReleaseResult result = await Build(previousMod: null, new BuildCache(), "commit1");

        Assert.Empty(result.Errors);
        Assert.NotNull(result.Version);
        string path = PackagePath();
        Assert.True(File.Exists(path));
        Assert.Equal(Sha(File.ReadAllBytes(path)), result.Version.Sha256);
        Assert.Equal(PackageUrl, result.Url);
    }

    [Fact]
    public async Task ManifestMismatch_WithPreviousAndLivePages_KeepsPreviousAndWritesPackage()
    {
        (DatabaseMod previous, byte[] previousZip) = PreviousMod();
        _stub.Serve(PackageUrl, previousZip);
        ServeRelease(Manifest("net.other.mod"));

        BuildCommand.DllReleaseResult result = await Build(previous, new BuildCache(), "commit1");

        Assert.NotEmpty(result.Errors);
        Assert.Equal(previous.Versions[0], result.Version);
        Assert.True(File.Exists(PackagePath()));
    }

    [Fact]
    public async Task ManifestMismatch_WithPreviousAndPagesDown_DropsVersion()
    {
        (DatabaseMod previous, _) = PreviousMod();
        ServeRelease(Manifest("net.other.mod"));

        BuildCommand.DllReleaseResult result = await Build(previous, new BuildCache(), "commit1");

        Assert.NotEmpty(result.Errors);
        Assert.Null(result.Url);
        Assert.Null(result.Version);
        Assert.False(File.Exists(PackagePath()));
    }

    [Fact]
    public async Task TransientManifestFailure_KeepsPreviousVersion()
    {
        (DatabaseMod previous, byte[] previousZip) = PreviousMod();
        _stub.Serve(PackageUrl, previousZip);
        _stub.Serve($"{RawBase}/manifest.json", [], HttpStatusCode.InternalServerError);

        BuildCommand.DllReleaseResult result = await Build(previous, new BuildCache(), "commit1");

        Assert.NotEmpty(result.Errors);
        Assert.Equal(previous.Versions[0], result.Version);
        Assert.True(File.Exists(PackagePath()));
    }

    [Fact]
    public async Task UnchangedSource_ReusesPreviousWithoutFetchingRawFiles()
    {
        ServeRelease(Manifest(Id));
        var cache = new BuildCache();
        BuildCommand.DllReleaseResult first = await Build(null, cache, "commit1");
        DatabaseMod previous = ModWith(first.Version!);
        byte[] builtZip = File.ReadAllBytes(PackagePath());
        File.Delete(PackagePath());
        _stub.Serve(PackageUrl, builtZip);
        _stub.Requests.Clear();

        BuildCommand.DllReleaseResult second = await Build(previous, cache, "commit1");

        Assert.Empty(second.Errors);
        Assert.Equal(first.Version, second.Version);
        Assert.DoesNotContain(_stub.Requests, r => r.Contains("raw.githubusercontent.com") || r == DllUrl);
        Assert.True(File.Exists(PackagePath()));
    }

    [Fact]
    public async Task KeepPrevious_DropsVersionsWhosePackageCannotBeCarried()
    {
        (DatabaseMod previous, _) = PreviousMod();

        BuildOutcome outcome = await BuildCommand.KeepPreviousAsync(
            previous, Entry, Path.Combine(IconsDirectory, $"{Id}.png"), new HttpClient(_stub), [], CancellationToken.None);

        Assert.Null(outcome.Mod);
        Assert.Contains(outcome.Errors, e => e.Contains("version dropped"));
    }

    private const string IconUrl = "https://example.test/icon.png";

    [Fact]
    public async Task KeepPrevious_PublishesTheEntryIconWhenItIsAPng()
    {
        (DatabaseMod previous, byte[] previousZip) = PreviousMod();
        _stub.Serve(PackageUrl, previousZip);
        _stub.Serve(IconUrl, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3]);
        string iconPath = Path.Combine(IconsDirectory, $"{Id}.png");

        BuildOutcome outcome = await BuildCommand.KeepPreviousAsync(
            previous, Entry with { Icon = IconUrl }, iconPath, new HttpClient(_stub), [], CancellationToken.None);

        Assert.Empty(outcome.Errors);
        Assert.True(File.Exists(iconPath));
        Assert.NotNull(outcome.Mod!.Icon);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task KeepPrevious_ReportsAnEntryIconThatIsMissingOrNotAPng(bool servedAsText)
    {
        (DatabaseMod previous, byte[] previousZip) = PreviousMod();
        _stub.Serve(PackageUrl, previousZip);
        if (servedAsText)
        {
            _stub.Serve(IconUrl, Encoding.UTF8.GetBytes("not a png"));
        }

        string iconPath = Path.Combine(IconsDirectory, $"{Id}.png");

        BuildOutcome outcome = await BuildCommand.KeepPreviousAsync(
            previous, Entry with { Icon = IconUrl }, iconPath, new HttpClient(_stub), [], CancellationToken.None);

        Assert.Contains(outcome.Errors, e => e.Contains(IconUrl));
        Assert.NotNull(outcome.Mod);
        Assert.Null(outcome.Mod.Icon);
        Assert.False(File.Exists(iconPath));
    }

    [Fact]
    public async Task KeepPrevious_KeepsVersionsWhosePackageIsCarried()
    {
        (DatabaseMod previous, byte[] previousZip) = PreviousMod();
        _stub.Serve(PackageUrl, previousZip);

        BuildOutcome outcome = await BuildCommand.KeepPreviousAsync(
            previous, Entry, Path.Combine(IconsDirectory, $"{Id}.png"), new HttpClient(_stub), [], CancellationToken.None);

        Assert.NotNull(outcome.Mod);
        Assert.Empty(outcome.Errors);
        Assert.True(File.Exists(PackagePath()));
    }

    private Task<BuildCommand.DllReleaseResult> Build(DatabaseMod? previousMod, BuildCache cache, string? commit) =>
        BuildCommand.BuildDllReleaseAsync(
            Entry, Release, Dll, previousMod, IconsDirectory, new HttpClient(_stub), cache, commit, CancellationToken.None);

    private string PackagePath() => Path.Combine(_root, "packages", Id, "1.0.0.zip");

    private void ServeRelease(string manifest)
    {
        _stub.Serve($"{RawBase}/manifest.json", Encoding.UTF8.GetBytes(manifest));
        _stub.Serve(DllUrl, DllBytes);
    }

    private static string Manifest(string id) =>
        $$"""{"id":"{{id}}","name":"Test","author":"me","version":"1.0.0"}""";

    private static (DatabaseMod Mod, byte[] Zip) PreviousMod()
    {
        byte[] zip = DllPackage.BuildZip(Encoding.UTF8.GetBytes(Manifest(Id)), null, "Mod.dll", DllBytes);
        var version = new DatabaseModVersion
        {
            Version = "1.0.0",
            Url = PackageUrl,
            Sha256 = Sha(zip),
            Size = zip.Length,
            PublishedAt = DateTimeOffset.UnixEpoch,
        };

        return (ModWith(version), zip);
    }

    private static DatabaseMod ModWith(DatabaseModVersion version) => new()
    {
        Id = Id,
        Name = "Test",
        Author = "me",
        Repo = "o/r",
        Versions = [version],
    };

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Status, byte[] Body)> _responses = new();

        public List<string> Requests { get; } = [];

        public void Serve(string url, byte[] body, HttpStatusCode status = HttpStatusCode.OK) =>
            _responses[url] = (status, body);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string url = request.RequestUri!.ToString();
            Requests.Add(url);
            (HttpStatusCode status, byte[] body) = _responses.TryGetValue(url, out var found)
                ? found
                : (HttpStatusCode.NotFound, []);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
        }
    }
}
