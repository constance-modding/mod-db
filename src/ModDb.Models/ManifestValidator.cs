using System.Text.RegularExpressions;

namespace ModDb.Models;

public static partial class ManifestValidator
{
    public static IReadOnlyList<string> Validate(ModManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(manifest.Id))
        {
            errors.Add("id is required.");
        }
        else if (!IsValidId(manifest.Id))
        {
            errors.Add($"id '{manifest.Id}' is invalid: must match ^[A-Za-z0-9_.-]+$.");
        }

        if (string.IsNullOrWhiteSpace(manifest.Name))
        {
            errors.Add("name is required.");
        }

        if (string.IsNullOrWhiteSpace(manifest.Author))
        {
            errors.Add("author is required.");
        }

        if (string.IsNullOrWhiteSpace(manifest.Version))
        {
            errors.Add("version is required.");
        }
        else if (!SemVersion.TryParse(manifest.Version, out _))
        {
            errors.Add($"version '{manifest.Version}' is not valid SemVer 2.0.0.");
        }

        if (manifest.GameVersion is not null)
        {
            if (string.IsNullOrWhiteSpace(manifest.GameVersion))
            {
                errors.Add("gameVersion must not be empty when present.");
            }
            else if (!VersionRange.TryParse(manifest.GameVersion, out _))
            {
                errors.Add($"gameVersion '{manifest.GameVersion}' is not a valid version range.");
            }
        }

        if (manifest.Dependencies is not null)
        {
            foreach ((string dependencyId, string dependencyRange) in manifest.Dependencies)
            {
                if (!IsValidId(dependencyId))
                {
                    errors.Add($"dependency id '{dependencyId}' is invalid: must match ^[A-Za-z0-9_.-]+$.");
                }

                if (!VersionRange.TryParse(dependencyRange, out _))
                {
                    errors.Add($"dependency range '{dependencyRange}' for '{dependencyId}' is not a valid version range.");
                }
            }
        }

        if (manifest.Conflicts is not null)
        {
            foreach (string conflict in manifest.Conflicts)
            {
                if (!IsValidId(conflict))
                {
                    errors.Add($"conflict id '{conflict}' is invalid: must match ^[A-Za-z0-9_.-]+$.");
                }
            }
        }

        if (manifest.Id is not null)
        {
            if (manifest.Dependencies is not null && manifest.Dependencies.ContainsKey(manifest.Id))
            {
                errors.Add($"mod '{manifest.Id}' cannot depend on itself.");
            }

            if (manifest.Conflicts is not null && manifest.Conflicts.Contains(manifest.Id))
            {
                errors.Add($"mod '{manifest.Id}' cannot conflict with itself.");
            }

            if (manifest.Dependencies is not null && manifest.Conflicts is not null)
            {
                foreach (string conflict in manifest.Conflicts)
                {
                    if (manifest.Dependencies.ContainsKey(conflict))
                    {
                        errors.Add($"mod '{conflict}' is listed in both dependencies and conflicts.");
                    }
                }
            }
        }

        if (manifest.Repo is not null && !IsValidRepo(manifest.Repo))
        {
            errors.Add($"repo '{manifest.Repo}' is invalid: expected a URL or an owner/name shorthand.");
        }

        return errors;
    }

    public static bool IsValidId(string? id) => id is not null && IdRegex().IsMatch(id);

    public static bool IsValidRepoShorthand(string? repo)
    {
        if (repo is null || !RepoShorthandRegex().IsMatch(repo))
        {
            return false;
        }

        string[] segments = repo.Split('/');
        return segments[0] != "." && segments[0] != ".." &&
            segments[1] != "." && segments[1] != "..";
    }

    private static bool IsValidRepo(string repo)
    {
        if (string.IsNullOrWhiteSpace(repo))
        {
            return false;
        }

        if (repo.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            repo.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return Uri.TryCreate(repo, UriKind.Absolute, out _);
        }

        return IsValidRepoShorthand(repo);
    }

    [GeneratedRegex("^[A-Za-z0-9_.-]+$")]
    private static partial Regex IdRegex();

    [GeneratedRegex("^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")]
    private static partial Regex RepoShorthandRegex();
}