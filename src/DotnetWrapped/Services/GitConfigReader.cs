namespace DotnetWrapped.Services;

/// <summary>
/// Reads user.email straight from the repository config. Spawning git once per
/// repository just to read one config value is noticeably slow on macOS, so the
/// common case is handled without a child process.
/// </summary>
public static class GitConfigReader
{
    public static string? TryReadLocalEmail(string repositoryPath)
    {
        var gitDirectory = ResolveGitDirectory(repositoryPath);
        if (gitDirectory is null)
        {
            return null;
        }

        var configDirectory = gitDirectory;
        var commonDirectoryFile = Path.Combine(gitDirectory, "commondir");
        if (File.Exists(commonDirectoryFile))
        {
            try
            {
                var common = File.ReadAllText(commonDirectoryFile).Trim();
                if (common.Length > 0)
                {
                    configDirectory = Path.GetFullPath(Path.Combine(gitDirectory, common));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Fall back to the worktree's git directory.
            }
        }

        var configFile = Path.Combine(configDirectory, "config");
        if (!File.Exists(configFile))
        {
            return null;
        }

        try
        {
            return ReadEmail(File.ReadLines(configFile));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? ResolveGitDirectory(string repositoryPath)
    {
        var dotGit = Path.Combine(repositoryPath, ".git");
        if (Directory.Exists(dotGit))
        {
            return dotGit;
        }

        if (!File.Exists(dotGit))
        {
            return null;
        }

        try
        {
            foreach (var line in File.ReadLines(dotGit))
            {
                if (line.StartsWith("gitdir:", StringComparison.OrdinalIgnoreCase))
                {
                    var path = line["gitdir:".Length..].Trim();
                    return path.Length == 0 ? null : Path.GetFullPath(Path.Combine(repositoryPath, path));
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }

    private static string? ReadEmail(IEnumerable<string> lines)
    {
        var inUserSection = false;
        string? email = null;

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#' || line[0] == ';')
            {
                continue;
            }

            if (line[0] == '[')
            {
                inUserSection = line.StartsWith("[user]", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("[user ", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inUserSection)
            {
                continue;
            }

            var separator = line.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var key = line[..separator].Trim();
            if (!key.Equals("email", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = StripComment(line[(separator + 1)..]).Trim();
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            {
                value = value[1..^1];
            }

            email = value.Length == 0 ? null : value;
        }

        return email;
    }

    private static string StripComment(string value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] is '#' or ';')
            {
                return value[..index];
            }
        }

        return value;
    }
}
