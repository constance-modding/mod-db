using System.IO.Compression;
using System.Net;
using System.Text.Json;
using ModDb.Models;

namespace DbBuilder;

internal sealed record BuildOptions
{
    public string EntriesDirectory { get; init; } = "mods";
    public required string OutputDirectory { get; init; }
    public string? Previous { get; init; }
    public string? Token { get; init; }
}

internal sealed record BuildOutcome(DatabaseMod? Mod, List<string> Errors);

internal static class BuildCommand
{
    private const string IconBaseUrl = "https://constance-modding.github.io/mod-db";
    private static readonly int[] PreviousLoadRetryDelaySeconds = [2, 5, 10];

    public static async Task<int> RunAsync(BuildOptions options, CancellationToken cancellationToken)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        using var downloadHttp = ModZip.CreateDownloadClient();
        var github = new GitHubClient(http, options.Token);

        EntryLoadResult loaded = EntryLoader.Load(options.EntriesDirectory);
        if (loaded.Entries.Count == 0)
        {
            foreach (EntryError error in loaded.Errors)
            {
                Console.Error.WriteLine(error.FileName is null ? error.Message : $"{error.FileName}: {error.Message}");
            }

            return 1;
        }

        (ModDatabase? previous, List<string> notes, bool failed) =
            await LoadPreviousAsync(options.Previous, downloadHttp, cancellationToken);

        if (failed)
        {
            Console.Error.WriteLine(
                "error: the previous database could not be loaded after 3 retries; aborting so the live index stays untouched.");
            return 1;
        }

        var previousById = previous?.Mods
            .GroupBy(m => m.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal)
            ?? new Dictionary<string, DatabaseMod>(StringComparer.Ordinal);

        string iconsDirectory = Path.Combine(options.OutputDirectory, "icons");
        Directory.CreateDirectory(options.OutputDirectory);
        Directory.CreateDirectory(iconsDirectory);

        BuildCache cache = await BuildCache.LoadAsync(options.Previous, downloadHttp, cancellationToken);

        var mods = new List<DatabaseMod>();
        var summaryErrors = new List<string>(loaded.Errors.Select(FormatError));
        bool rateLimited = false;

        foreach (LoadedEntry loadedEntry in loaded.Entries)
        {
            ModEntry entry = loadedEntry.Entry;
            previousById.TryGetValue(entry.Id, out DatabaseMod? previousMod);
            string iconPath = Path.Combine(iconsDirectory, $"{entry.Id}.png");

            BuildOutcome outcome;
            if (rateLimited)
            {
                outcome = previousMod is not null
                    ? new BuildOutcome(await KeepPreviousAsync(previousMod, entry, iconPath, downloadHttp, cancellationToken), [])
                    : new BuildOutcome(null, [$"skipped: GitHub API rate limit is exhausted and there is no previous data for '{entry.Id}'."]);
            }
            else
            {
                try
                {
                    outcome = entry.Pinned is null
                        ? await BuildFromReleasesAsync(entry, previousMod, iconsDirectory, github, downloadHttp, cache, cancellationToken)
                        : await BuildPinnedAsync(entry, previousMod, iconsDirectory, downloadHttp, cancellationToken);
                }
                catch (GitHubApiLimitException ex)
                {
                    rateLimited = true;
                    summaryErrors.Add($"{entry.Id}: {ex.Message}");
                    outcome = previousMod is not null
                        ? new BuildOutcome(await KeepPreviousAsync(previousMod, entry, iconPath, downloadHttp, cancellationToken), [])
                        : new BuildOutcome(null, []);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    summaryErrors.Add($"{entry.Id}: unexpected failure ({ex.Message})");
                    outcome = previousMod is not null
                        ? new BuildOutcome(await KeepPreviousAsync(previousMod, entry, iconPath, downloadHttp, cancellationToken), [])
                        : new BuildOutcome(null, []);
                }
            }

            foreach (string error in outcome.Errors)
            {
                summaryErrors.Add($"{entry.Id}: {error}");
            }

            if (outcome.Mod is not null)
            {
                mods.Add(outcome.Mod);
            }
        }

        var database = new ModDatabase
        {
            SchemaVersion = ModDatabase.CurrentSchemaVersion,
            GeneratedAt = DateTimeOffset.UtcNow,
            Mods = mods,
        };

        await File.WriteAllTextAsync(
            Path.Combine(options.OutputDirectory, "database.json"),
            ModDbJson.SerializeModDatabase(database),
            cancellationToken);

        await cache.SaveAsync(Path.Combine(options.OutputDirectory, "build-cache.json"), cancellationToken);

        WriteSummary(BuildSummary(options, loaded, previous, notes, database, summaryErrors));

        foreach (string error in summaryErrors)
        {
            Console.Error.WriteLine($"error: {error}");
        }

        return 0;
    }

    private static async Task<(ModDatabase? Database, List<string> Notes, bool Failed)> LoadPreviousAsync(
        string? previousSource,
        HttpClient http,
        CancellationToken cancellationToken)
    {
        var notes = new List<string>();
        if (string.IsNullOrWhiteSpace(previousSource))
        {
            notes.Add("No previous database given, starting fresh.");
            return (null, notes, false);
        }

        for (int attempt = 0; ; attempt++)
        {
            try
            {
                if (Uri.TryCreate(previousSource, UriKind.Absolute, out Uri? uri) &&
                    (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                {
                    using HttpResponseMessage response = await http.GetAsync(uri, cancellationToken);
                    if (response.StatusCode == HttpStatusCode.NotFound)
                    {
                        notes.Add($"Previous database not published yet (404 on {previousSource}), starting fresh.");
                        return (null, notes, false);
                    }

                    response.EnsureSuccessStatusCode();
                    await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                    return (ModDbJson.DeserializeModDatabase(stream), notes, false);
                }

                if (!File.Exists(previousSource))
                {
                    notes.Add($"Previous database file not found ({previousSource}), starting fresh.");
                    return (null, notes, false);
                }

                return (ModDbJson.DeserializeModDatabase(File.ReadAllText(previousSource)), notes, false);
            }
            catch (Exception ex) when (
                (ex is HttpRequestException or ModDbJsonException or IOException or UnauthorizedAccessException ||
                 ex is TaskCanceledException) &&
                !cancellationToken.IsCancellationRequested)
            {
                if (attempt >= PreviousLoadRetryDelaySeconds.Length)
                {
                    notes.Add($"Could not load the previous database ({ex.Message}); giving up after {attempt + 1} attempts.");
                    return (null, notes, true);
                }

                notes.Add($"Could not load the previous database ({ex.Message}); retrying in {PreviousLoadRetryDelaySeconds[attempt]}s.");
                await Task.Delay(TimeSpan.FromSeconds(PreviousLoadRetryDelaySeconds[attempt]), cancellationToken);
            }
        }
    }

    private static async Task<BuildOutcome> BuildPinnedAsync(
        ModEntry entry,
        DatabaseMod? previousMod,
        string iconsDirectory,
        HttpClient http,
        CancellationToken cancellationToken)
    {
        PinnedSource pinned = entry.Pinned!;
        var errors = new List<string>();
        string iconPath = Path.Combine(iconsDirectory, $"{entry.Id}.png");

        DatabaseModVersion? previousVersion = previousMod?.Versions.FirstOrDefault(v =>
            string.Equals(v.Url, pinned.Url, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(v.Version, pinned.Version, StringComparison.Ordinal));

        DatabaseModVersion version;
        if (previousVersion is not null)
        {
            version = previousVersion;
        }
        else
        {
            string temp = Path.Combine(Path.GetTempPath(), $"moddb-pin-{Guid.NewGuid():N}.zip");
            try
            {
                await ModZip.DownloadAsync(http, pinned.Url, temp, cancellationToken);

                using (ZipArchive archive = ZipFile.OpenRead(temp))
                {
                    ModZip.ValidateLayout(archive);
                }

                ModZip.TryExtractIcon(temp, iconPath);

                version = new DatabaseModVersion
                {
                    Version = pinned.Version,
                    Url = pinned.Url,
                    Sha256 = ModZip.ComputeSha256(temp),
                    Size = new FileInfo(temp).Length,
                    GameVersion = pinned.GameVersion,
                    Dependencies = new Dictionary<string, string>(),
                    Conflicts = [],
                    PublishedAt = DateTimeOffset.UtcNow,
                };
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or
                InvalidOperationException or InvalidDataException)
            {
                errors.Add($"pinned download failed ({ex.Message}).");
                return previousMod is not null
                    ? new BuildOutcome(await KeepPreviousAsync(previousMod, entry, iconPath, http, cancellationToken), errors)
                    : new BuildOutcome(null, errors);
            }
            finally
            {
                ModZip.TryDelete(temp);
            }
        }

        await RefreshIconAsync(previousMod, iconPath, http, cancellationToken);

        return new BuildOutcome(new DatabaseMod
        {
            Id = entry.Id,
            Name = pinned.Name,
            Author = pinned.Author,
            Description = pinned.Description,
            Repo = entry.Repo,
            Icon = File.Exists(iconPath) ? $"{IconBaseUrl}/icons/{entry.Id}.png" : null,
            Tags = entry.Tags,
            Required = entry.Required,
            Hidden = entry.Hidden,
            Pinned = true,
            Downloads = 0,
            Versions = [version],
        }, errors);
    }

    private static async Task<BuildOutcome> BuildFromReleasesAsync(
        ModEntry entry,
        DatabaseMod? previousMod,
        string iconsDirectory,
        GitHubClient github,
        HttpClient http,
        BuildCache cache,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        string iconPath = Path.Combine(iconsDirectory, $"{entry.Id}.png");

        List<GitHubRelease> releases;
        try
        {
            releases = await github.ListReleasesAsync(entry.Repo, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or GitHubApiLimitException or JsonException)
        {
            errors.Add($"GitHub releases lookup failed for {entry.Repo} ({ex.Message}).");
            return previousMod is not null
                ? new BuildOutcome(await KeepPreviousAsync(previousMod, entry, iconPath, http, cancellationToken), errors)
                : new BuildOutcome(null, errors);
        }

        if (releases.Count == 0)
        {
            errors.Add($"no releases found for {entry.Repo} (the repository may not exist yet).");
            return previousMod is not null
                ? new BuildOutcome(await KeepPreviousAsync(previousMod, entry, iconPath, http, cancellationToken), errors)
                : new BuildOutcome(null, errors);
        }

        long downloads = releases.Where(r => !r.Draft).Sum(r => r.Assets.Sum(a => a.DownloadCount));

        var liveUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var freshVersions = new List<DatabaseModVersion>();
        var manifestsByVersion = new Dictionary<string, ModManifest>(StringComparer.Ordinal);
        var iconTmpByVersion = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (GitHubRelease release in releases.Where(r => !r.Draft))
        {
            GitHubAsset? asset = release.Assets
                .FirstOrDefault(a => a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));

            if (asset is null)
            {
                continue;
            }

            liveUrls.Add(asset.DownloadUrl);

            DatabaseModVersion? previousVersion = previousMod?.Versions
                .FirstOrDefault(v => string.Equals(v.Url, asset.DownloadUrl, StringComparison.OrdinalIgnoreCase));

            if (cache.TryGet(asset.DownloadUrl, out BuildCacheEntry? cached))
            {
                bool unchanged = cached.AssetId == asset.Id && cached.UpdatedAt == asset.UpdatedAt;

                if (unchanged && cached.Error is not null)
                {
                    errors.Add($"release {release.TagName}: {cached.Error}");
                    continue;
                }

                if (unchanged && cached.Error is null && previousVersion is not null)
                {
                    freshVersions.Add(previousVersion);
                    continue;
                }
            }
            else if (previousVersion is not null && previousVersion.Size == asset.Size)
            {
                freshVersions.Add(previousVersion);
                continue;
            }

            string temp = Path.Combine(Path.GetTempPath(), $"moddb-{Guid.NewGuid():N}.zip");
            try
            {
                await ModZip.DownloadAsync(http, asset.DownloadUrl, temp, cancellationToken);

                ModManifest manifest;
                try
                {
                    using (ZipArchive archive = ZipFile.OpenRead(temp))
                    {
                        ModZip.ValidateLayout(archive);
                    }

                    manifest = ModZip.ReadManifest(temp);
                }
                catch (Exception ex) when (ex is InvalidDataException or ModDbJsonException or IOException or UnauthorizedAccessException)
                {
                    cache.Set(asset.DownloadUrl, new BuildCacheEntry
                    {
                        AssetId = asset.Id,
                        UpdatedAt = asset.UpdatedAt,
                        Error = ex.Message,
                    });
                    errors.Add($"release {release.TagName}: {ex.Message}");
                    continue;
                }

                string expectedVersion = release.TagName.StartsWith('v') ? release.TagName[1..] : release.TagName;
                var releaseErrors = new List<string>();

                if (!string.Equals(manifest.Id, entry.Id, StringComparison.Ordinal))
                {
                    releaseErrors.Add($"release {release.TagName}: manifest id '{manifest.Id}' does not match entry id '{entry.Id}'.");
                }

                if (!string.Equals(manifest.Version, expectedVersion, StringComparison.Ordinal))
                {
                    releaseErrors.Add($"release {release.TagName}: manifest version '{manifest.Version}' does not match the tag (expected '{expectedVersion}').");
                }

                if (release.Prerelease &&
                    SemVersion.TryParse(manifest.Version, out SemVersion? manifestVersion) &&
                    manifestVersion is { PreRelease: null })
                {
                    releaseErrors.Add($"release {release.TagName}: GitHub prerelease flag is set but manifest version '{manifest.Version}' has no prerelease suffix.");
                }

                releaseErrors.AddRange(ManifestValidator.Validate(manifest).Select(error => $"release {release.TagName}: {error}"));

                if (releaseErrors.Count > 0)
                {
                    cache.Set(asset.DownloadUrl, new BuildCacheEntry
                    {
                        AssetId = asset.Id,
                        UpdatedAt = asset.UpdatedAt,
                        Error = string.Join("; ", releaseErrors),
                    });
                    errors.AddRange(releaseErrors);
                    continue;
                }

                string sha256 = ModZip.ComputeSha256(temp);
                long size = new FileInfo(temp).Length;

                cache.Set(asset.DownloadUrl, new BuildCacheEntry
                {
                    AssetId = asset.Id,
                    UpdatedAt = asset.UpdatedAt,
                    Sha256 = sha256,
                    Size = size,
                });

                freshVersions.Add(new DatabaseModVersion
                {
                    Version = manifest.Version,
                    Url = asset.DownloadUrl,
                    Sha256 = sha256,
                    Size = size,
                    GameVersion = manifest.GameVersion,
                    Dependencies = manifest.Dependencies ?? new Dictionary<string, string>(),
                    Conflicts = manifest.Conflicts ?? [],
                    PublishedAt = release.PublishedAt ?? DateTimeOffset.UtcNow,
                });
                manifestsByVersion[manifest.Version] = manifest;

                string iconTmp = Path.Combine(iconsDirectory, $"{entry.Id}.{manifest.Version}.tmp");
                try
                {
                    if (ModZip.TryExtractIcon(temp, iconTmp))
                    {
                        iconTmpByVersion[manifest.Version] = iconTmp;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    errors.Add($"release {release.TagName}: icon extraction failed ({ex.Message}).");
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or
                InvalidOperationException or InvalidDataException)
            {
                // Download and I/O failures are not cached: a transient error must not freeze a release out.
                errors.Add($"release {release.TagName}: download or processing failed ({ex.Message}).");
            }
            finally
            {
                ModZip.TryDelete(temp);
            }
        }

        List<DatabaseModVersion> versions = VersionMerge.Merge(
            VersionMerge.KeepLive(previousMod?.Versions, liveUrls),
            freshVersions);

        if (versions.Count == 0)
        {
            errors.Add("no valid version found.");
            return new BuildOutcome(null, errors);
        }

        DatabaseModVersion latest = versions[0];
        string name;
        string author;
        string? description;
        if (manifestsByVersion.TryGetValue(latest.Version, out ModManifest? latestManifest))
        {
            name = latestManifest.Name;
            author = latestManifest.Author;
            description = latestManifest.Description;
        }
        else if (previousMod is not null)
        {
            name = previousMod.Name;
            author = previousMod.Author;
            description = previousMod.Description;
        }
        else
        {
            errors.Add($"no manifest available for the latest version '{latest.Version}'.");
            return new BuildOutcome(null, errors);
        }

        if (iconTmpByVersion.TryGetValue(latest.Version, out string? latestIconTmp) && File.Exists(latestIconTmp))
        {
            File.Move(latestIconTmp, iconPath, overwrite: true);
        }

        foreach ((string versionKey, string iconTmp) in iconTmpByVersion)
        {
            if (!string.Equals(versionKey, latest.Version, StringComparison.Ordinal))
            {
                ModZip.TryDelete(iconTmp);
            }
        }

        if (!File.Exists(iconPath))
        {
            await RefreshIconAsync(previousMod, iconPath, http, cancellationToken);

            if (previousMod is not null)
            {
                errors.Add("icon could not be refreshed.");
            }
        }

        return new BuildOutcome(new DatabaseMod
        {
            Id = entry.Id,
            Name = name,
            Author = author,
            Description = description,
            Repo = entry.Repo,
            Icon = File.Exists(iconPath) ? $"{IconBaseUrl}/icons/{entry.Id}.png" : null,
            Tags = entry.Tags,
            Required = entry.Required,
            Hidden = entry.Hidden,
            Downloads = downloads,
            Versions = versions,
        }, errors);
    }

    private static async Task<DatabaseMod> KeepPreviousAsync(
        DatabaseMod previous,
        ModEntry entry,
        string iconPath,
        HttpClient http,
        CancellationToken cancellationToken)
    {
        await RefreshIconAsync(previous, iconPath, http, cancellationToken);

        return previous with
        {
            Repo = entry.Repo,
            Tags = entry.Tags,
            Required = entry.Required,
            Hidden = entry.Hidden,
            Icon = File.Exists(iconPath) ? $"{IconBaseUrl}/icons/{entry.Id}.png" : null,
        };
    }

    private static async Task RefreshIconAsync(
        DatabaseMod? previousMod,
        string iconPath,
        HttpClient http,
        CancellationToken cancellationToken)
    {
        if (File.Exists(iconPath))
        {
            return;
        }

        if (previousMod?.Icon is not null &&
            await ModZip.TryDownloadAsync(http, previousMod.Icon, iconPath, cancellationToken))
        {
            return;
        }

        if (previousMod is { Versions.Count: > 0 })
        {
            DatabaseModVersion latest = previousMod.Versions[0];
            string temp = Path.Combine(Path.GetTempPath(), $"moddb-icon-{Guid.NewGuid():N}.zip");
            try
            {
                if (await ModZip.TryDownloadAsync(http, latest.Url, temp, cancellationToken) &&
                    string.Equals(ModZip.ComputeSha256(temp), latest.Sha256, StringComparison.Ordinal) &&
                    ModZip.TryExtractIcon(temp, iconPath))
                {
                    return;
                }
            }
            finally
            {
                ModZip.TryDelete(temp);
            }
        }
    }

    private static string BuildSummary(
        BuildOptions options,
        EntryLoadResult loaded,
        ModDatabase? previous,
        List<string> notes,
        ModDatabase database,
        List<string> errors)
    {
        var lines = new List<string>
        {
            "# Mod database build",
            "",
            $"- Entries loaded: {loaded.Entries.Count}",
            $"- Previous database: {(previous is null ? "none (fresh build)" : $"{previous.Mods.Count} mods")}",
            $"- Output: {Path.Combine(options.OutputDirectory, "database.json")} ({database.Mods.Count} mods, {database.Mods.Sum(m => m.Versions.Count)} versions)",
        };

        foreach (string note in notes)
        {
            lines.Add($"- {note}");
        }

        lines.Add("");
        lines.Add("| Mod | Versions | Downloads | Required |");
        lines.Add("| --- | --- | --- | --- |");
        foreach (DatabaseMod mod in database.Mods)
        {
            lines.Add($"| {mod.Id} | {mod.Versions.Count} | {mod.Downloads} | {(mod.Required ? "yes" : "no")} |");
        }

        if (errors.Count > 0)
        {
            lines.Add("");
            lines.Add("## Errors");
            lines.Add("");
            foreach (string error in errors)
            {
                lines.Add($"- {error}");
            }
        }

        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private static void WriteSummary(string summary)
    {
        string? stepSummary = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");
        if (string.IsNullOrWhiteSpace(stepSummary))
        {
            Console.WriteLine(summary);
            return;
        }

        try
        {
            File.AppendAllText(stepSummary, summary);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine(summary);
        }
    }

    private static string FormatError(EntryError error) =>
        error.FileName is null ? error.Message : $"{error.FileName}: {error.Message}";
}