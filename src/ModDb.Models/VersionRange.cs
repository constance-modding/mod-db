using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace ModDb.Models;

public sealed partial class VersionRange : IEquatable<VersionRange>
{
    private readonly List<Comparator[]> _orClauses;

    private VersionRange(string range, List<Comparator[]> orClauses)
    {
        Range = range;
        _orClauses = orClauses;
    }

    public string Range { get; }

    public static VersionRange Parse(string range)
    {
        if (!TryParse(range, out var result))
        {
            throw new FormatException($"'{range}' is not a valid version range.");
        }

        return result!;
    }

    public static bool TryParse([NotNullWhen(true)] string? range, out VersionRange? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(range))
        {
            return false;
        }

        var clauses = new List<Comparator[]>();
        foreach (string clauseText in range.Split("||", StringSplitOptions.TrimEntries))
        {
            if (!TryParseClause(clauseText, out Comparator[]? clause))
            {
                return false;
            }

            clauses.Add(clause!);
        }

        if (clauses.Count == 0)
        {
            return false;
        }

        result = new VersionRange(range.Trim(), clauses);
        return true;
    }

    public bool IsSatisfiedBy(SemVersion version) => IsSatisfiedBy(version, includePrerelease: false);

    public bool IsSatisfiedBy(SemVersion version, bool includePrerelease)
    {
        ArgumentNullException.ThrowIfNull(version);

        foreach (Comparator[] clause in _orClauses)
        {
            if (SatisfiesClause(clause, version, includePrerelease))
            {
                return true;
            }
        }

        return false;
    }

    public bool IsSatisfiedBy(string version) =>
        SemVersion.TryParse(version, out var parsed) && parsed is not null && IsSatisfiedBy(parsed);

    public SemVersion? MaxSatisfying(IEnumerable<SemVersion> versions)
    {
        ArgumentNullException.ThrowIfNull(versions);

        SemVersion? best = null;
        foreach (SemVersion version in versions)
        {
            if (IsSatisfiedBy(version) && (best is null || version.CompareTo(best) > 0))
            {
                best = version;
            }
        }

        return best;
    }

    public bool Equals(VersionRange? other) =>
        other is not null && string.Equals(Canonical(), other.Canonical(), StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as VersionRange);

    public override int GetHashCode() => Canonical().GetHashCode(StringComparison.Ordinal);

    public override string ToString() => Range;

    private bool SatisfiesClause(Comparator[] clause, SemVersion version, bool includePrerelease)
    {
        if (!includePrerelease &&
            version.PreRelease is not null &&
            !ClauseMentionsMatchingPreRelease(clause, version))
        {
            return false;
        }

        foreach (Comparator bound in clause)
        {
            int comparison = version.CompareTo(bound.Version);
            bool satisfied = bound.Op switch
            {
                CompareOp.GreaterThan => comparison > 0,
                CompareOp.GreaterThanOrEqual => comparison >= 0,
                CompareOp.LessThan => comparison < 0,
                CompareOp.LessThanOrEqual => comparison <= 0,
                CompareOp.Equal => comparison == 0,
                _ => false,
            };

            if (!satisfied)
            {
                return false;
            }
        }

        return true;
    }

    private static bool ClauseMentionsMatchingPreRelease(Comparator[] clause, SemVersion version)
    {
        foreach (Comparator bound in clause)
        {
            if (bound.Version.PreRelease is not null &&
                bound.Version.Major == version.Major &&
                bound.Version.Minor == version.Minor &&
                bound.Version.Patch == version.Patch)
            {
                return true;
            }
        }

        return false;
    }

    private string Canonical()
    {
        var clauses = new List<string>(_orClauses.Count);
        foreach (Comparator[] clause in _orClauses)
        {
            var sorted = new List<Comparator>(clause);
            sorted.Sort(static (a, b) =>
            {
                int comparison = a.Version.CompareTo(b.Version);
                return comparison != 0 ? comparison : ((int)a.Op).CompareTo((int)b.Op);
            });

            clauses.Add(string.Join(" ", sorted.Select(static c => c.ToString())));
        }

        clauses.Sort(StringComparer.Ordinal);
        return string.Join(" || ", clauses);
    }

    private static bool TryParseClause(string clauseText, out Comparator[]? clause)
    {
        clause = null;
        if (clauseText.Length == 0)
        {
            return false;
        }

        clauseText = OperatorWhitespaceRegex().Replace(clauseText, "$1");

        string[] tokens = clauseText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return false;
        }

        if (tokens.Length == 3 && tokens[1] == "-" &&
            TryParseVersionToken(tokens[0], out VersionToken from) &&
            TryParseVersionToken(tokens[2], out VersionToken to) &&
            !from.IsAny && !to.IsAny)
        {
            clause =
            [
                new Comparator(CompareOp.GreaterThanOrEqual, ZeroFill(from)),
                to.Patch is null
                    ? new Comparator(CompareOp.LessThan, ExclusiveUpper(to))
                    : new Comparator(CompareOp.LessThanOrEqual, ZeroFill(to)),
            ];
            return true;
        }

        var bounds = new List<Comparator>();
        foreach (string token in tokens)
        {
            if (!TryParseComparator(token, out Comparator[]? tokenBounds))
            {
                return false;
            }

            bounds.AddRange(tokenBounds!);
        }

        clause = bounds.ToArray();
        return true;
    }

    private static bool TryParseComparator(string token, out Comparator[]? bounds)
    {
        bounds = null;
        if (token.Length == 0)
        {
            return false;
        }

        if (token[0] == '^')
        {
            return TryParseCaret(StripVersionPrefix(token[1..]), out bounds);
        }

        if (token[0] == '~')
        {
            return TryParseTilde(StripVersionPrefix(token[1..]), out bounds);
        }

        CompareOp op = CompareOp.Equal;
        bool hadOperator = true;
        string rest = token;

        if (token.StartsWith(">=", StringComparison.Ordinal))
        {
            op = CompareOp.GreaterThanOrEqual;
            rest = token[2..];
        }
        else if (token.StartsWith("<=", StringComparison.Ordinal))
        {
            op = CompareOp.LessThanOrEqual;
            rest = token[2..];
        }
        else if (token.StartsWith(">", StringComparison.Ordinal))
        {
            op = CompareOp.GreaterThan;
            rest = token[1..];
        }
        else if (token.StartsWith("<", StringComparison.Ordinal))
        {
            op = CompareOp.LessThan;
            rest = token[1..];
        }
        else if (token.StartsWith("=", StringComparison.Ordinal))
        {
            op = CompareOp.Equal;
            rest = token[1..];
        }
        else
        {
            hadOperator = false;
        }

        if (hadOperator)
        {
            rest = StripVersionPrefix(rest);
        }

        if (!TryParseVersionToken(rest, out VersionToken versionToken))
        {
            return false;
        }

        if (versionToken.IsAny)
        {
            // npm: a bare "*", ">=*" and "<=* all match everything;
            // ">*", "<*" and "=*" are rejected here on purpose.
            if (hadOperator && op is not (CompareOp.GreaterThanOrEqual or CompareOp.LessThanOrEqual))
            {
                return false;
            }

            bounds = [];
            return true;
        }

        if (!hadOperator)
        {
            return TryParseXRange(versionToken, out bounds);
        }

        // npm maps a partial version after an operator onto the x-range bounds
        // ([lo, hi)): ">1.2" means ">=1.3.0", "<=1.2" means "<1.3.0", "=1.2" is an x-range.
        if (versionToken.Minor is null || versionToken.Patch is null)
        {
            return TryParsePartialOperator(op, versionToken, out bounds);
        }

        bounds = [new Comparator(op, ZeroFill(versionToken))];
        return true;
    }

    private static bool TryParsePartialOperator(CompareOp op, VersionToken versionToken, out Comparator[]? bounds)
    {
        bounds = null;

        SemVersion lower = ZeroFill(versionToken);
        SemVersion upper = ExclusiveUpper(versionToken);

        bounds = op switch
        {
            CompareOp.GreaterThan => [new Comparator(CompareOp.GreaterThanOrEqual, upper)],
            CompareOp.GreaterThanOrEqual => [new Comparator(CompareOp.GreaterThanOrEqual, lower)],
            CompareOp.LessThan => [new Comparator(CompareOp.LessThan, lower)],
            CompareOp.LessThanOrEqual => [new Comparator(CompareOp.LessThan, upper)],
            CompareOp.Equal =>
            [
                new Comparator(CompareOp.GreaterThanOrEqual, lower),
                new Comparator(CompareOp.LessThan, upper),
            ],
            _ => null,
        };

        return bounds is not null;
    }

    private static bool TryParseXRange(VersionToken versionToken, out Comparator[]? bounds)
    {
        if (versionToken.Patch is not null)
        {
            bounds = [new Comparator(CompareOp.Equal, ZeroFill(versionToken))];
            return true;
        }

        bounds =
        [
            new Comparator(CompareOp.GreaterThanOrEqual, ZeroFill(versionToken)),
            new Comparator(CompareOp.LessThan, ExclusiveUpper(versionToken)),
        ];
        return true;
    }

    private static bool TryParseCaret(string token, out Comparator[]? bounds)
    {
        bounds = null;
        if (!TryParseVersionToken(token, out VersionToken versionToken))
        {
            return false;
        }

        if (versionToken.IsAny)
        {
            bounds = [];
            return true;
        }

        if (versionToken.Major is null)
        {
            return false;
        }

        int major = versionToken.Major.Value;
        SemVersion lower = ZeroFill(versionToken);
        SemVersion upper;

        if (versionToken.Minor is null)
        {
            upper = major > 0
                ? new SemVersion(major + 1, 0, 0, null, null)
                : new SemVersion(1, 0, 0, null, null);
        }
        else if (versionToken.Patch is null)
        {
            int minor = versionToken.Minor.Value;
            if (major > 0)
            {
                upper = new SemVersion(major + 1, 0, 0, null, null);
            }
            else if (minor > 0)
            {
                upper = new SemVersion(0, minor + 1, 0, null, null);
            }
            else
            {
                upper = new SemVersion(0, 1, 0, null, null);
            }
        }
        else
        {
            int minor = versionToken.Minor.Value;
            int patch = versionToken.Patch.Value;
            if (major > 0)
            {
                upper = new SemVersion(major + 1, 0, 0, null, null);
            }
            else if (minor > 0)
            {
                upper = new SemVersion(0, minor + 1, 0, null, null);
            }
            else
            {
                upper = new SemVersion(0, 0, patch + 1, null, null);
            }
        }

        bounds =
        [
            new Comparator(CompareOp.GreaterThanOrEqual, lower),
            new Comparator(CompareOp.LessThan, upper),
        ];
        return true;
    }

    private static bool TryParseTilde(string token, out Comparator[]? bounds)
    {
        bounds = null;
        if (!TryParseVersionToken(token, out VersionToken versionToken))
        {
            return false;
        }

        if (versionToken.IsAny)
        {
            bounds = [];
            return true;
        }

        if (versionToken.Major is null)
        {
            return false;
        }

        int major = versionToken.Major.Value;
        SemVersion lower = ZeroFill(versionToken);
        SemVersion upper;

        if (versionToken.Minor is null)
        {
            upper = new SemVersion(major + 1, 0, 0, null, null);
        }
        else
        {
            upper = new SemVersion(major, versionToken.Minor.Value + 1, 0, null, null);
        }

        bounds =
        [
            new Comparator(CompareOp.GreaterThanOrEqual, lower),
            new Comparator(CompareOp.LessThan, upper),
        ];
        return true;
    }

    private static SemVersion ZeroFill(VersionToken token) =>
        new(token.Major ?? 0, token.Minor ?? 0, token.Patch ?? 0, token.PreRelease, null);

    private static SemVersion ExclusiveUpper(VersionToken token) =>
        token.Minor is null
            ? new SemVersion(token.Major!.Value + 1, 0, 0, null, null)
            : new SemVersion(token.Major!.Value, token.Minor.Value + 1, 0, null, null);

    private static string StripVersionPrefix(string token) =>
        token.StartsWith('v') ? token[1..] : token;

    private static bool TryParseVersionToken(string token, out VersionToken result)
    {
        result = default;
        if (token.Length == 0)
        {
            return false;
        }

        if (token is "*" or "x" or "X")
        {
            result = new VersionToken(null, null, null, null);
            return true;
        }

        string versionPart = token;
        int plus = token.IndexOf('+');
        if (plus >= 0)
        {
            versionPart = token[..plus];
            string build = token[(plus + 1)..];
            if (build.Length == 0)
            {
                return false;
            }

            foreach (char c in build)
            {
                if (!IsValidBuildChar(c))
                {
                    return false;
                }
            }
        }

        string? preRelease = null;
        int dash = versionPart.IndexOf('-', 1);
        if (dash >= 0)
        {
            preRelease = versionPart[(dash + 1)..];
            versionPart = versionPart[..dash];
            if (preRelease.Length == 0 || !IsValidPreRelease(preRelease))
            {
                return false;
            }
        }

        if (versionPart.Length == 0)
        {
            return false;
        }

        string[] parts = versionPart.Split('.');
        if (parts.Length > 3)
        {
            return false;
        }

        int? major = null;
        int? minor = null;
        int? patch = null;
        bool seenWildcard = false;

        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            if (part is "x" or "X" or "*")
            {
                if (i != parts.Length - 1)
                {
                    return false;
                }

                seenWildcard = true;
                continue;
            }

            if (seenWildcard || !IsValidNumber(part) || !int.TryParse(part, out int value))
            {
                return false;
            }

            switch (i)
            {
                case 0:
                    major = value;
                    break;
                case 1:
                    minor = value;
                    break;
                case 2:
                    patch = value;
                    break;
            }
        }

        if (major is null && (minor is not null || patch is not null))
        {
            return false;
        }

        if (minor is null && patch is not null)
        {
            return false;
        }

        result = new VersionToken(major, minor, patch, preRelease);
        return true;
    }

    private static bool IsValidNumber(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (c < '0' || c > '9')
            {
                return false;
            }
        }

        return value.Length == 1 || value[0] != '0';
    }

    private static bool IsValidPreRelease(string preRelease)
    {
        foreach (string identifier in preRelease.Split('.'))
        {
            if (identifier.Length == 0)
            {
                return false;
            }

            foreach (char c in identifier)
            {
                if (!IsValidPreReleaseChar(c))
                {
                    return false;
                }
            }

            if (IsAllDigits(identifier) && identifier.Length > 1 && identifier[0] == '0')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAllDigits(string value)
    {
        foreach (char c in value)
        {
            if (c < '0' || c > '9')
            {
                return false;
            }
        }

        return value.Length > 0;
    }

    private static bool IsValidPreReleaseChar(char c) =>
        c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '-';

    private static bool IsValidBuildChar(char c) =>
        c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '-' or '.';

    [GeneratedRegex(@"(>=|<=|>|<|=|\^|~)\s+")]
    private static partial Regex OperatorWhitespaceRegex();

    private readonly record struct VersionToken(int? Major, int? Minor, int? Patch, string? PreRelease)
    {
        public bool IsAny => Major is null && Minor is null && Patch is null && PreRelease is null;
    }

    private enum CompareOp
    {
        GreaterThan = 0,
        GreaterThanOrEqual = 1,
        LessThan = 2,
        LessThanOrEqual = 3,
        Equal = 4,
    }

    private readonly record struct Comparator(CompareOp Op, SemVersion Version)
    {
        public override string ToString() => Op switch
        {
            CompareOp.GreaterThan => $">{Version}",
            CompareOp.GreaterThanOrEqual => $">={Version}",
            CompareOp.LessThan => $"<{Version}",
            CompareOp.LessThanOrEqual => $"<={Version}",
            _ => $"={Version}",
        };
    }
}