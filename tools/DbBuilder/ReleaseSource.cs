using ModDb.Models;

namespace DbBuilder;

internal sealed record ReleaseSource(GitHubAsset? Zip, GitHubAsset? Dll, string? Error)
{
    public const string SiteBaseUrl = "https://constance-modding.github.io/mod-db";

    public static ReleaseSource Select(GitHubRelease release)
    {
        GitHubAsset? zip = release.Assets
            .FirstOrDefault(a => a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));

        if (zip is not null)
        {
            return new ReleaseSource(zip, null, null);
        }

        List<GitHubAsset> dlls = release.Assets
            .Where(a => a.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .ToList();

        return dlls.Count switch
        {
            0 => new ReleaseSource(null, null, null),
            1 => new ReleaseSource(null, dlls[0], null),
            _ => new ReleaseSource(null, null,
                $"has {dlls.Count} .dll assets and no .zip asset; a dll-only release must have exactly one .dll."),
        };
    }

    public static string VersionFromTag(string tag) => tag.StartsWith('v') ? tag[1..] : tag;

    public static string PackageUrl(string id, string version) => $"{SiteBaseUrl}/packages/{id}/{version}.zip";

    public static bool IsPackageUrl(string? url) =>
        url is not null && url.StartsWith($"{SiteBaseUrl}/packages/", StringComparison.OrdinalIgnoreCase);

    public static List<string> Validate(ModManifest manifest, string entryId, string tag, bool prerelease)
    {
        var errors = new List<string>();
        string expectedVersion = VersionFromTag(tag);

        if (!string.Equals(manifest.Id, entryId, StringComparison.Ordinal))
        {
            errors.Add($"manifest id '{manifest.Id}' does not match entry id '{entryId}'.");
        }

        if (!string.Equals(manifest.Version, expectedVersion, StringComparison.Ordinal))
        {
            errors.Add($"manifest version '{manifest.Version}' does not match the tag (expected '{expectedVersion}').");
        }

        if (prerelease &&
            SemVersion.TryParse(manifest.Version, out SemVersion? manifestVersion) &&
            manifestVersion is { PreRelease: null })
        {
            errors.Add($"GitHub prerelease flag is set but manifest version '{manifest.Version}' has no prerelease suffix.");
        }

        errors.AddRange(ManifestValidator.Validate(manifest));
        return errors;
    }
}
