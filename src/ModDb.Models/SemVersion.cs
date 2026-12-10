using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace ModDb.Models;

public sealed class SemVersion : IComparable<SemVersion>, IEquatable<SemVersion>
{
    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }

    public string? PreRelease { get; }

    public string? BuildMetadata { get; }

    internal SemVersion(int major, int minor, int patch, string? preRelease, string? buildMetadata)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        PreRelease = preRelease;
        BuildMetadata = buildMetadata;
    }

    public static SemVersion Parse(string version)
    {
        if (!TryParse(version, out var result))
        {
            throw new FormatException($"'{version}' is not a valid SemVer 2.0.0 version.");
        }

        return result!;
    }

    public static bool TryParse([NotNullWhen(true)] string? version, out SemVersion? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(version))
        {
            return false;
        }

        version = version.Trim();
        int index = 0;

        if (!TryParseNumber(version, ref index, out int major) ||
            !TryParseLiteral(version, ref index, ".") ||
            !TryParseNumber(version, ref index, out int minor) ||
            !TryParseLiteral(version, ref index, ".") ||
            !TryParseNumber(version, ref index, out int patch))
        {
            return false;
        }

        string? preRelease = null;
        string? buildMetadata = null;

        if (index < version.Length && version[index] == '-')
        {
            index++;
            if (!TryParsePreRelease(version, ref index, out preRelease))
            {
                return false;
            }
        }

        if (index < version.Length && version[index] == '+')
        {
            index++;
            if (!TryParseBuildMetadata(version, ref index, out buildMetadata))
            {
                return false;
            }
        }

        if (index != version.Length)
        {
            return false;
        }

        result = new SemVersion(major, minor, patch, preRelease, buildMetadata);
        return true;
    }

    public int CompareTo(SemVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        int comparison = Major.CompareTo(other.Major);
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = Minor.CompareTo(other.Minor);
        if (comparison != 0)
        {
            return comparison;
        }

        comparison = Patch.CompareTo(other.Patch);
        if (comparison != 0)
        {
            return comparison;
        }

        return ComparePreRelease(PreRelease, other.PreRelease);
    }

    public bool Equals(SemVersion? other) =>
        other is not null &&
        Major == other.Major &&
        Minor == other.Minor &&
        Patch == other.Patch &&
        string.Equals(PreRelease, other.PreRelease, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as SemVersion);

    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch, PreRelease);

    public override string ToString()
    {
        var builder = new StringBuilder();
        builder.Append(Major).Append('.').Append(Minor).Append('.').Append(Patch);
        if (PreRelease is not null)
        {
            builder.Append('-').Append(PreRelease);
        }

        if (BuildMetadata is not null)
        {
            builder.Append('+').Append(BuildMetadata);
        }

        return builder.ToString();
    }

    public static bool operator ==(SemVersion? left, SemVersion? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(SemVersion? left, SemVersion? right) => !(left == right);

    public static bool operator <(SemVersion left, SemVersion right) => left.CompareTo(right) < 0;
    public static bool operator >(SemVersion left, SemVersion right) => left.CompareTo(right) > 0;
    public static bool operator <=(SemVersion left, SemVersion right) => left.CompareTo(right) <= 0;
    public static bool operator >=(SemVersion left, SemVersion right) => left.CompareTo(right) >= 0;

    private static int ComparePreRelease(string? left, string? right)
    {
        if (left is null && right is null)
        {
            return 0;
        }

        if (left is null)
        {
            return 1;
        }

        if (right is null)
        {
            return -1;
        }

        string[] leftIds = left.Split('.');
        string[] rightIds = right.Split('.');
        int shared = Math.Min(leftIds.Length, rightIds.Length);

        for (int i = 0; i < shared; i++)
        {
            int comparison = ComparePreReleaseIdentifier(leftIds[i], rightIds[i]);
            if (comparison != 0)
            {
                return comparison;
            }
        }

        return leftIds.Length.CompareTo(rightIds.Length);
    }

    private static int ComparePreReleaseIdentifier(string left, string right)
    {
        bool leftNumeric = IsNumericIdentifier(left);
        bool rightNumeric = IsNumericIdentifier(right);

        if (leftNumeric && rightNumeric)
        {
            // Identifiers have no leading zeroes, so length then ordinal order is numeric order.
            return CompareNumericIdentifiers(left, right);
        }

        if (leftNumeric)
        {
            return -1;
        }

        if (rightNumeric)
        {
            return 1;
        }

        return string.Compare(left, right, StringComparison.Ordinal);
    }

    private static int CompareNumericIdentifiers(string left, string right)
    {
        if (left.Length != right.Length)
        {
            return left.Length.CompareTo(right.Length);
        }

        return string.Compare(left, right, StringComparison.Ordinal);
    }

    private static bool IsNumericIdentifier(string identifier)
    {
        if (identifier.Length == 0)
        {
            return false;
        }

        foreach (char c in identifier)
        {
            if (c < '0' || c > '9')
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryParseNumber(string version, ref int index, out int value)
    {
        value = 0;
        int start = index;
        while (index < version.Length && version[index] >= '0' && version[index] <= '9')
        {
            index++;
        }

        if (index == start)
        {
            return false;
        }

        if (version[start] == '0' && index - start > 1)
        {
            return false;
        }

        return int.TryParse(version[start..index], out value);
    }

    private static bool TryParseLiteral(string version, ref int index, string literal)
    {
        if (index + literal.Length > version.Length ||
            !string.Equals(version.Substring(index, literal.Length), literal, StringComparison.Ordinal))
        {
            return false;
        }

        index += literal.Length;
        return true;
    }

    private static bool TryParsePreRelease(string version, ref int index, out string? preRelease)
    {
        preRelease = null;
        int start = index;
        while (index < version.Length && version[index] != '+' && IsValidPreReleaseChar(version[index]))
        {
            index++;
        }

        string? candidate = index > start ? version[start..index] : null;
        if (candidate is null || !IsValidPreRelease(candidate))
        {
            index = start;
            return false;
        }

        preRelease = candidate;
        return true;
    }

    private static bool TryParseBuildMetadata(string version, ref int index, out string? buildMetadata)
    {
        buildMetadata = null;
        int start = index;
        while (index < version.Length && IsValidBuildChar(version[index]))
        {
            index++;
        }

        if (index == start)
        {
            return false;
        }

        string candidate = version[start..index];
        foreach (string identifier in candidate.Split('.'))
        {
            if (identifier.Length == 0)
            {
                return false;
            }
        }

        buildMetadata = candidate;
        return true;
    }

    private static bool IsValidPreRelease(string preRelease)
    {
        foreach (string identifier in preRelease.Split('.'))
        {
            if (identifier.Length == 0)
            {
                return false;
            }

            if (IsNumericIdentifier(identifier) && identifier.Length > 1 && identifier[0] == '0')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidPreReleaseChar(char c) =>
        c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '-' or '.';

    private static bool IsValidBuildChar(char c) =>
        c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '-' or '.';
}
