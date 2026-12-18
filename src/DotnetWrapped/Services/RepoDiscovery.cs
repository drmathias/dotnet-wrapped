namespace DotnetWrapped.Services;

public sealed class RepoDiscovery
{
    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules",
        "vendor",
        "bin",
        "obj",
        "target",
        "dist",
        "build",
        "Library",
        "Pods",
        "DerivedData",
        "TestResults",
        "coverage",
        "__pycache__",
        "site-packages",
        ".venv",
        "venv",
    };

    public async Task<IReadOnlyList<string>> FindRepositoriesAsync(
        string root,
        int maxDepth,
        CancellationToken cancellationToken)
    {
        var fullRoot = PathTools.CanonicalizeDirectory(root);

        // If the path is inside a repository, index that repository instead of
        // walking its subdirectories (which would find submodules and fixtures).
        var topLevel = await GitCli.RunAsync(fullRoot, ["rev-parse", "--show-toplevel"], cancellationToken);
        if (topLevel.ExitCode == 0)
        {
            var repositoryRoot = topLevel.StandardOutput.Trim();
            if (repositoryRoot.Length > 0 && Directory.Exists(repositoryRoot))
            {
                return [PathTools.CanonicalizeDirectory(repositoryRoot)];
            }
        }

        var found = new List<string>();
        var pending = new Stack<(string Path, int Depth)>();
        pending.Push((fullRoot, 0));

        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (directory, depth) = pending.Pop();

            IEnumerable<string> children;
            try
            {
                children = Directory.EnumerateDirectories(directory);
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
            {
                continue;
            }

            foreach (var child in children)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var name = Path.GetFileName(child);
                if (name.Length == 0 || name[0] == '.' || SkippedDirectories.Contains(name))
                {
                    continue;
                }

                string[] attributes;
                try
                {
                    attributes = Directory.GetFileSystemEntries(child, ".git");
                }
                catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
                {
                    continue;
                }

                if (attributes.Length > 0)
                {
                    found.Add(Path.GetFullPath(child));
                    continue;
                }

                if (depth + 1 >= maxDepth)
                {
                    continue;
                }

                try
                {
                    if (File.GetAttributes(child).HasFlag(FileAttributes.ReparsePoint))
                    {
                        continue;
                    }
                }
                catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
                {
                    continue;
                }

                pending.Push((child, depth + 1));
            }
        }

        found.Sort(StringComparer.Ordinal);
        return found;
    }
}
