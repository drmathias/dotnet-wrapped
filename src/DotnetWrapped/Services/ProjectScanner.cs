using System.Xml.Linq;

namespace DotnetWrapped.Services;

public sealed record ProjectInfo(
    string Name,
    string RelativePath,
    string TargetFrameworks,
    bool IsTestProject);

public sealed class ProjectScanner
{
    private const int MaxProjectsPerRepository = 500;

    public async Task<IReadOnlyList<ProjectInfo>> ScanAsync(
        string repositoryPath,
        CancellationToken cancellationToken)
    {
        // Ask git for tracked project files instead of walking the working tree.
        // This is dramatically faster on large repositories and ignores bin/obj,
        // node_modules and other untracked artifacts automatically.
        var result = await GitCli.RunAsync(
            repositoryPath,
            ["ls-files", "-z", "--", "*.csproj"],
            cancellationToken);

        if (result.ExitCode != 0)
        {
            return [];
        }

        var propsCache = new Dictionary<string, string?>(StringComparer.Ordinal);
        var projects = new List<ProjectInfo>();

        foreach (var relativePath in result.StandardOutput
                     .Split('\0', StringSplitOptions.RemoveEmptyEntries)
                     .Take(MaxProjectsPerRepository))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var projectFile = Path.Combine(
                repositoryPath,
                relativePath.Replace('/', Path.DirectorySeparatorChar));

            if (File.Exists(projectFile))
            {
                projects.Add(ReadProject(repositoryPath, projectFile, relativePath, propsCache));
            }
        }

        projects.Sort((left, right) => string.Compare(left.RelativePath, right.RelativePath, StringComparison.Ordinal));
        return projects;
    }

    private static ProjectInfo ReadProject(
        string repositoryPath,
        string projectFile,
        string relativePath,
        Dictionary<string, string?> propsCache)
    {
        var name = Path.GetFileNameWithoutExtension(projectFile);
        var normalizedPath = PathTools.NormalizeSeparators(relativePath);
        var frameworks = new List<string>();
        var isTestProject = LooksLikeTestProject(name);

        try
        {
            var document = XDocument.Load(projectFile);
            var root = document.Root;
            if (root is not null)
            {
                AddFrameworks(frameworks, root
                    .Descendants()
                    .Where(element => element.Name.LocalName is "TargetFramework" or "TargetFrameworks")
                    .Select(element => element.Value));

                if (frameworks.Count == 0)
                {
                    AddFrameworks(frameworks, root.Descendants()
                        .Where(element => element.Name.LocalName == "TargetFrameworkVersion")
                        .Select(element => NormalizeFrameworkVersion(element.Value)));
                }

                var testFlag = root.Descendants()
                    .FirstOrDefault(element => element.Name.LocalName == "IsTestProject")?.Value;
                if (bool.TryParse(testFlag, out var explicitlyTest))
                {
                    isTestProject = explicitlyTest;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            // Fall through to Directory.Build.props lookup below.
        }

        if (frameworks.Count == 0)
        {
            var imported = ReadDirectoryBuildFrameworks(
                Path.GetDirectoryName(projectFile)!,
                repositoryPath,
                propsCache);
            if (imported is not null)
            {
                AddFrameworks(frameworks, [imported]);
            }
        }

        if (frameworks.Count == 0)
        {
            frameworks.Add("unknown");
        }

        return new ProjectInfo(
            name,
            normalizedPath,
            string.Join(';', frameworks.Distinct(StringComparer.OrdinalIgnoreCase)),
            isTestProject);
    }

    private static string? ReadDirectoryBuildFrameworks(
        string projectDirectory,
        string repositoryPath,
        Dictionary<string, string?> cache)
    {
        var repositoryFullPath = Path.GetFullPath(repositoryPath);
        var directory = Path.GetFullPath(projectDirectory);

        while (directory is not null)
        {
            if (!cache.TryGetValue(directory, out var frameworks))
            {
                frameworks = null;
                var propsFile = Path.Combine(directory, "Directory.Build.props");
                if (File.Exists(propsFile))
                {
                    try
                    {
                        var document = XDocument.Load(propsFile);
                        if (document.Root is not null)
                        {
                            var values = new List<string>();
                            AddFrameworks(values, document.Root
                                .Descendants()
                                .Where(element => element.Name.LocalName is "TargetFramework" or "TargetFrameworks")
                                .Select(element => element.Value));
                            if (values.Count > 0)
                            {
                                frameworks = string.Join(';', values);
                            }
                        }
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Xml.XmlException)
                    {
                        // Ignore unreadable props files.
                    }
                }

                cache[directory] = frameworks;
            }

            if (frameworks is not null)
            {
                return frameworks;
            }

            if (directory.Equals(repositoryFullPath, StringComparison.Ordinal))
            {
                break;
            }

            directory = Path.GetDirectoryName(directory);
        }

        return null;
    }

    private static void AddFrameworks(ICollection<string> frameworks, IEnumerable<string> values)
    {
        foreach (var value in values)
        {
            foreach (var framework in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (framework.Length > 0 && !framework.Contains("$(", StringComparison.Ordinal))
                {
                    frameworks.Add(framework);
                }
            }
        }
    }

    private static string NormalizeFrameworkVersion(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
        {
            trimmed = trimmed[1..];
        }

        return "net" + trimmed.Replace(".", string.Empty, StringComparison.Ordinal);
    }

    private static bool LooksLikeTestProject(string name) =>
        name.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".Test", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith("Tests", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith("TestProject", StringComparison.OrdinalIgnoreCase);
}
