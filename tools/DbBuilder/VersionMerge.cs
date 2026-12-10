using ModDb.Models;

namespace DbBuilder;

public static class VersionMerge
{
    public static List<DatabaseModVersion> Merge(
        IEnumerable<DatabaseModVersion>? previous,
        IEnumerable<DatabaseModVersion>? fresh)
    {
        var merged = new Dictionary<string, DatabaseModVersion>(StringComparer.Ordinal);

        if (previous is not null)
        {
            foreach (DatabaseModVersion version in previous)
            {
                merged[version.Version] = version;
            }
        }

        if (fresh is not null)
        {
            foreach (DatabaseModVersion version in fresh)
            {
                merged[version.Version] = version;
            }
        }

        var result = merged.Values.ToList();
        result.Sort(static (a, b) => CompareDescending(a, b));
        return result;
    }

    public static IReadOnlyList<DatabaseModVersion> KeepLive(IEnumerable<DatabaseModVersion>? previous, IReadOnlySet<string> liveUrls)
    {
        if (previous is null)
        {
            return [];
        }

        return previous.Where(v => v.Url is not null && liveUrls.Contains(v.Url)).ToList();
    }

    public static int CompareDescending(DatabaseModVersion a, DatabaseModVersion b)
    {
        bool aParses = SemVersion.TryParse(a.Version, out SemVersion? aVersion);
        bool bParses = SemVersion.TryParse(b.Version, out SemVersion? bVersion);

        if (aParses && bParses)
        {
            return bVersion!.CompareTo(aVersion!);
        }

        if (aParses != bParses)
        {
            return aParses ? -1 : 1;
        }

        return string.CompareOrdinal(b.Version, a.Version);
    }
}