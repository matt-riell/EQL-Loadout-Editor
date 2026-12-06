namespace EqlLoadouts.Core;

/// <summary>Reads release tags such as "v1.2.0" and compares them with the running version.</summary>
public static class ReleaseVersion
{
    public static bool TryParseTag(string? tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        var text = tag.Trim();
        if (text.StartsWith('v') || text.StartsWith('V'))
        {
            text = text[1..];
        }

        // "1.2.0-beta" or "1.2.0+abc" compare on the numbers only.
        var end = text.IndexOfAny(['-', '+', ' ']);
        if (end >= 0)
        {
            text = text[..end];
        }

        if (!Version.TryParse(text, out var parsed))
        {
            return false;
        }

        version = Normalize(parsed);
        return true;
    }

    /// <summary>True when the tag names a later major, minor, or patch version than <paramref name="current"/>.</summary>
    public static bool IsNewer(string? tag, Version current)
        => TryParseTag(tag, out var released) && released > Normalize(current);

    private static Version Normalize(Version version)
        => new(version.Major, Math.Max(version.Minor, 0), Math.Max(version.Build, 0));
}
