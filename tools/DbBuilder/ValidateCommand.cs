using System.IO.Compression;
using ModDb.Models;

namespace DbBuilder;

internal sealed record ValidateOptions
{
    public string EntriesDirectory { get; init; } = "mods";
    public List<string> Files { get; init; } = [];
    public string? SummaryPath { get; init; }
    public string? Token { get; init; }
}

internal sealed record EntryValidationResult(string EntryId, string Repo, bool Pinned, List<string> Errors, List<string>? Info = null);

internal static class ValidateCommand
{
    public static async Task<int> RunAsync(ValidateOptions options, CancellationToken cancellationToken)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        using var downloadHttp = ModZip.CreateDownloadClient();
        var github = new GitHubClient(http, options.Token);

        EntryLoadResult loaded = EntryLoader.Load(options.EntriesDirectory);

        List<LoadedEntry> selected = loaded.Entries;
        List<EntryError> errors = new(loaded.Errors);

        if (options.Files.Count > 0)
        {
            var changedFileNames = new HashSet<string>(
                options.Files.Select(f => Path.GetFileName(f.Replace('\\', '/'))),
                StringComparer.OrdinalIgnoreCase);

            selected = selected
                .Where(e => changedFileNames.Contains(Path.GetFileName(e.FilePath)))
                .ToList();

            errors = errors
                .Where(e => e.FileName is null || changedFileNames.Contains(e.FileName))
                .ToList();
        }

        var results = new List<EntryValidationResult>();
        foreach (LoadedEntry entry in selected)
        {
            results.Add(await ValidateEntryAsync(entry, github, downloadHttp, cancellationToken));
        }

        foreach (EntryValidationResult result in results)
        {
            errors.AddRange(result.Errors.Select(e => new EntryError(result.EntryId, e)));
        }

        string summary = BuildSummary(selected.Count, options.Files.Count, results, errors);
        Console.WriteLine(summary);

        if (options.SummaryPath is not null)
        {
            string? directory = Path.GetDirectoryName(Path.GetFullPath(options.SummaryPath));
            if (directory is not null)
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllTextAsync(options.SummaryPath, summary, cancellationToken);
        }

        return errors.Count == 0 ? 0 : 1;
    }

    private static async Task<EntryValidationResult> ValidateEntryAsync(
        LoadedEntry loaded,
        GitHubClient github,
        HttpClient http,
        CancellationToken cancellationToken)
    {
        ModEntry entry = loaded.Entry;
        var errors = new List<string>();

        try
        {
            if (!await github.RepoExistsAsync(entry.Repo, cancellationToken))
            {
                errors.Add($"repository {entry.Repo} does not exist.");
                return new EntryValidationResult(entry.Id, entry.Repo, entry.Pinned is not null, errors);
            }
        }
        catch (Exception ex)
        {
            errors.Add($"repository check failed for {entry.Repo} ({ex.Message}).");
            return new EntryValidationResult(entry.Id, entry.Repo, entry.Pinned is not null, errors);
        }

        if (entry.Pinned is not null)
        {
            var info = new List<string>();
            string pinnedTemp = Path.Combine(Path.GetTempPath(), $"moddb-validate-pin-{Guid.NewGuid():N}.zip");
            try
            {
                await ModZip.DownloadAsync(http, entry.Pinned.Url, pinnedTemp, cancellationToken);

                using (ZipArchive archive = ZipFile.OpenRead(pinnedTemp))
                {
                    ModZip.ValidateLayout(archive);
                }

                info.Add($"pinned asset: sha256 {ModZip.ComputeSha256(pinnedTemp)}, size {new FileInfo(pinnedTemp).Length} bytes.");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or
                UnauthorizedAccessException or InvalidOperationException or InvalidDataException)
            {
                errors.Add($"pinned download failed for {entry.Pinned.Url} ({ex.Message}).");
            }
            finally
            {
                ModZip.TryDelete(pinnedTemp);
            }

            return new EntryValidationResult(entry.Id, entry.Repo, true, errors, info);
        }

        List<GitHubRelease> releases;
        try
        {
            releases = await github.ListReleasesAsync(entry.Repo, cancellationToken);
        }
        catch (Exception ex)
        {
            errors.Add($"releases lookup failed for {entry.Repo} ({ex.Message}).");
            return new EntryValidationResult(entry.Id, entry.Repo, false, errors);
        }

        GitHubRelease? latest = releases
            .Where(r => !r.Draft)
            .OrderByDescending(r => r.PublishedAt ?? DateTimeOffset.MinValue)
            .ThenByDescending(r => r.TagName, StringComparer.Ordinal)
            .FirstOrDefault();

        if (latest is null)
        {
            errors.Add($"repository {entry.Repo} has no non-draft release.");
            return new EntryValidationResult(entry.Id, entry.Repo, false, errors);
        }

        ReleaseSource source = ReleaseSource.Select(latest);

        if (source.Error is not null)
        {
            errors.Add($"latest release {latest.TagName} {source.Error}");
            return new EntryValidationResult(entry.Id, entry.Repo, false, errors);
        }

        if (source.Dll is not null)
        {
            return await ValidateDllReleaseAsync(entry, latest, source.Dll, http, cancellationToken);
        }

        GitHubAsset? asset = source.Zip;

        if (asset is null)
        {
            errors.Add($"latest release {latest.TagName} has no .zip asset and no single .dll asset.");
            return new EntryValidationResult(entry.Id, entry.Repo, false, errors);
        }

        string temp = Path.Combine(Path.GetTempPath(), $"moddb-validate-{Guid.NewGuid():N}.zip");
        try
        {
            await ModZip.DownloadAsync(http, asset.DownloadUrl, temp, cancellationToken);

            ModManifest manifest;
            try
            {
                manifest = ModZip.ReadManifest(temp);
            }
            catch (Exception ex)
            {
                errors.Add($"latest release {latest.TagName}: {ex.Message}");
                return new EntryValidationResult(entry.Id, entry.Repo, false, errors);
            }

            string expectedVersion = latest.TagName.StartsWith('v') ? latest.TagName[1..] : latest.TagName;

            if (!string.Equals(manifest.Id, entry.Id, StringComparison.Ordinal))
            {
                errors.Add($"latest release {latest.TagName}: manifest id '{manifest.Id}' does not match entry id '{entry.Id}'.");
            }

            if (!string.Equals(manifest.Version, expectedVersion, StringComparison.Ordinal))
            {
                errors.Add($"latest release {latest.TagName}: manifest version '{manifest.Version}' does not match the tag (expected '{expectedVersion}').");
            }

            errors.AddRange(ManifestValidator.Validate(manifest));
        }
        catch (Exception ex)
        {
            errors.Add($"latest release {latest.TagName}: download failed ({ex.Message}).");
        }
        finally
        {
            ModZip.TryDelete(temp);
        }

        return new EntryValidationResult(entry.Id, entry.Repo, false, errors);
    }

    private static async Task<EntryValidationResult> ValidateDllReleaseAsync(
        ModEntry entry,
        GitHubRelease release,
        GitHubAsset dll,
        HttpClient http,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var info = new List<string>();

        try
        {
            if (!SemVersion.TryParse(ReleaseSource.VersionFromTag(release.TagName), out _))
            {
                errors.Add($"latest release {release.TagName}: the tag is not a valid SemVer version.");
            }
            else
            {
                DllPackageContent content = await DllPackage.LoadAsync(http, entry.Repo, release.TagName, dll, cancellationToken);
                errors.AddRange(ReleaseSource.Validate(content.Manifest, entry.Id, release.TagName, release.Prerelease)
                    .Select(e => $"latest release {release.TagName}: {e}"));
                info.Add($"dll-only release {release.TagName}: built package sha256 {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content.Zip)).ToLowerInvariant()}, size {content.Zip.Length} bytes{(content.IconStatus == IconStatus.Ok ? "" : $", icon.png {content.IconStatus.ToString().ToLowerInvariant()}")}.");
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            errors.Add($"latest release {release.TagName}: {ex.Message}");
        }

        return new EntryValidationResult(entry.Id, entry.Repo, false, errors, info);
    }

    private static string BuildSummary(int checkedCount, int changedFilesCount, List<EntryValidationResult> results, List<EntryError> errors)
    {
        var lines = new List<string>
        {
            "# Mod entry validation",
            "",
            $"- Entries checked: {checkedCount}{(changedFilesCount > 0 ? $" (from {changedFilesCount} changed file(s))" : " (all)")}",
        };

        if (results.Count > 0)
        {
            lines.Add("");
            lines.Add("| Entry | Repo | Type | Status |");
            lines.Add("| --- | --- | --- | --- |");
            foreach (EntryValidationResult result in results)
            {
                string status = result.Errors.Count == 0 ? "ok" : $"{result.Errors.Count} error(s)";
                lines.Add($"| {result.EntryId} | {result.Repo} | {(result.Pinned ? "pinned" : "GitHub")} | {status} |");
            }
        }

        foreach (EntryValidationResult result in results.Where(r => r.Info is { Count: > 0 }))
        {
            foreach (string infoLine in result.Info!)
            {
                lines.Add($"- {result.EntryId}: {infoLine}");
            }
        }

        if (errors.Count > 0)
        {
            lines.Add("");
            lines.Add("## Errors");
            lines.Add("");
            foreach (EntryError error in errors)
            {
                lines.Add(error.FileName is null
                    ? $"- {error.Message}"
                    : $"- {error.FileName}: {error.Message}");
            }
        }
        else
        {
            lines.Add("");
            lines.Add("All checks passed.");
        }

        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }
}
