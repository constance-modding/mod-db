using ModDb.Models;

namespace DbBuilder;

internal sealed record LoadedEntry(ModEntry Entry, string FilePath);

internal sealed record EntryError(string? FileName, string Message);

internal sealed record EntryLoadResult(List<LoadedEntry> Entries, List<EntryError> Errors);

internal static class EntryLoader
{
    public static EntryLoadResult Load(string entriesDirectory)
    {
        var entries = new List<LoadedEntry>();
        var errors = new List<EntryError>();

        if (!Directory.Exists(entriesDirectory))
        {
            errors.Add(new EntryError(null, $"Entries directory not found: {entriesDirectory}."));
            return new EntryLoadResult(entries, errors);
        }

        string[] files = Directory.GetFiles(entriesDirectory, "*.json")
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();

        if (files.Length == 0)
        {
            errors.Add(new EntryError(null, $"No entry files (*.json) found in {entriesDirectory}."));
            return new EntryLoadResult(entries, errors);
        }

        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string file in files)
        {
            string fileName = Path.GetFileName(file);
            string expectedId = Path.GetFileNameWithoutExtension(fileName);

            try
            {
                ModEntry entry = ModDbJson.DeserializeModEntry(File.ReadAllText(file));

                if (entry.Id is null || entry.Repo is null)
                {
                    errors.Add(new EntryError(fileName, "entry id and repo are required."));
                    continue;
                }

                entry = entry with { Tags = entry.Tags ?? [] };

                if (!string.Equals(entry.Id, expectedId, StringComparison.Ordinal))
                {
                    errors.Add(new EntryError(fileName, $"entry id '{entry.Id}' does not match the file name ('{expectedId}')."));
                    continue;
                }

                if (!ManifestValidator.IsValidId(entry.Id))
                {
                    errors.Add(new EntryError(fileName, $"entry id '{entry.Id}' is invalid: must match ^[A-Za-z0-9_.-]+$."));
                    continue;
                }

                if (!seenIds.Add(entry.Id))
                {
                    errors.Add(new EntryError(fileName, $"duplicate mod id '{entry.Id}'."));
                    continue;
                }

                if (!ManifestValidator.IsValidRepoShorthand(entry.Repo))
                {
                    errors.Add(new EntryError(fileName, $"repo '{entry.Repo}' is not in owner/name format."));
                    continue;
                }

                if (!IsValidIcon(entry.Icon))
                {
                    errors.Add(new EntryError(fileName, $"icon '{entry.Icon}' is not an absolute https URL."));
                    continue;
                }

                if (entry.Pinned is not null)
                {
                    string? pinnedError = ValidatePinned(entry.Pinned);
                    if (pinnedError is not null)
                    {
                        errors.Add(new EntryError(fileName, pinnedError));
                        continue;
                    }
                }

                entries.Add(new LoadedEntry(entry, file));
            }
            catch (ModDbJsonException ex)
            {
                errors.Add(new EntryError(fileName, ex.Message));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Add(new EntryError(fileName, $"cannot read the file ({ex.Message})."));
            }
            catch (Exception ex)
            {
                errors.Add(new EntryError(fileName, $"unexpected failure ({ex.Message})."));
            }
        }

        return new EntryLoadResult(entries, errors);
    }

    private static bool IsValidIcon(string? icon) =>
        icon is null ||
        (Uri.TryCreate(icon, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps);

    private static string? ValidatePinned(PinnedSource pinned)
    {
        if (string.IsNullOrWhiteSpace(pinned.Name))
        {
            return "pinned.name is required.";
        }

        if (string.IsNullOrWhiteSpace(pinned.Author))
        {
            return "pinned.author is required.";
        }

        if (string.IsNullOrWhiteSpace(pinned.Version))
        {
            return "pinned.version is required.";
        }

        if (string.IsNullOrWhiteSpace(pinned.Description))
        {
            return "pinned.description is required.";
        }

        if (!IsValidIcon(pinned.Icon))
        {
            return $"pinned.icon '{pinned.Icon}' is not an absolute https URL.";
        }

        if (string.IsNullOrWhiteSpace(pinned.Url) ||
            !Uri.TryCreate(pinned.Url, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return $"pinned.url '{pinned.Url}' is not an absolute http(s) URL.";
        }

        return null;
    }
}