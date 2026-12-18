using System.Text.RegularExpressions;

namespace DotnetWrapped.Services;

public static partial class PathTools
{
    public static string ExpandHome(string path)
    {
        if (path == "~")
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        if (path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal))
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                path[2..]);
        }

        return path;
    }

    /// <summary>
    /// Resolves the on-disk casing of an existing directory. macOS and Windows
    /// filesystems are usually case-insensitive, so /Users/me/projects and
    /// /Users/me/Projects refer to the same folder but Path.GetFullPath keeps
    /// whichever casing the caller typed. Canonical paths keep SQLite keys stable.
    /// </summary>
    public static string CanonicalizeDirectory(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(root))
        {
            return fullPath;
        }

        var current = root;
        foreach (var segment in fullPath[root.Length..]
                     .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(current, segment);
            try
            {
                if (Directory.Exists(current))
                {
                    var entries = Directory.EnumerateFileSystemEntries(current).ToArray();
                    var match = entries.FirstOrDefault(entry =>
                                    string.Equals(Path.GetFileName(entry), segment, StringComparison.Ordinal))
                                ?? entries.FirstOrDefault(entry =>
                                    string.Equals(Path.GetFileName(entry), segment, StringComparison.OrdinalIgnoreCase));
                    if (match is not null)
                    {
                        candidate = match;
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Keep the supplied casing when a component cannot be inspected.
            }

            current = candidate;
        }

        return current;
    }

    public static string CompactHome(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(home))
        {
            return path;
        }

        var fullPath = Path.GetFullPath(path);
        var fullHome = Path.GetFullPath(home).TrimEnd(Path.DirectorySeparatorChar);

        if (fullPath.Equals(fullHome, StringComparison.Ordinal))
        {
            return "~";
        }

        return fullPath.StartsWith(fullHome + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? "~" + fullPath[fullHome.Length..]
            : fullPath;
    }

    public static string Truncate(string value, int maxLength)
    {
        if (value.Length <= maxLength)
        {
            return value;
        }

        return maxLength <= 1 ? value[..maxLength] : value[..(maxLength - 1)] + "…";
    }

    [GeneratedRegex(@"[\\/]+")]
    private static partial Regex SeparatorRegex();

    public static string NormalizeSeparators(string value) =>
        SeparatorRegex().Replace(value, "/");
}

public sealed class GlobMatcher
{
    public static readonly string[] DefaultExcludes =
    [
        "*.lock",
        "package-lock.json",
        "pnpm-lock.yaml",
        "yarn.lock",
        "*.min.js",
        "*.min.css",
        "*.map",
        "*.snap",
        "*.g.cs",
        "*.generated.cs",
        "*.designer.cs",
    ];

    private readonly (Regex Pattern, bool MatchFullPath)[] _patterns;

    public GlobMatcher(IEnumerable<string> extraPatterns)
    {
        _patterns = DefaultExcludes
            .Concat(extraPatterns)
            .Where(pattern => !string.IsNullOrWhiteSpace(pattern))
            .Select(Compile)
            .ToArray();
    }

    public bool IsExcluded(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        var normalized = PathTools.NormalizeSeparators(path);

        foreach (var (pattern, _) in _patterns)
        {
            if (pattern.IsMatch(normalized))
            {
                return true;
            }
        }

        return false;
    }

    private static (Regex Pattern, bool MatchFullPath) Compile(string rawPattern)
    {
        var pattern = PathTools.NormalizeSeparators(rawPattern.Trim());
        while (pattern.StartsWith("./", StringComparison.Ordinal))
        {
            pattern = pattern[2..];
        }

        var matchFullPath = pattern.Contains('/');
        var body = Regex.Escape(pattern)
            .Replace("\\*\\*", ".*", StringComparison.Ordinal)
            .Replace("\\*", "[^/]*", StringComparison.Ordinal)
            .Replace("\\?", "[^/]", StringComparison.Ordinal);

        var regex = matchFullPath
            ? "^" + body + "$"
            : "(^|.*/)" + body + "$";

        return (new Regex(regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), matchFullPath);
    }
}
