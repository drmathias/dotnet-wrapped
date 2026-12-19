using System.Globalization;
using System.Text.RegularExpressions;

using DotnetWrapped.Data;
using DotnetWrapped.Data.Entities;

using Microsoft.EntityFrameworkCore;

namespace DotnetWrapped.Services;

public sealed record ScanOptions(
    int MaxDepth = 4,
    string[]? Authors = null,
    string[]? Excludes = null,
    bool FullRescan = false);

public sealed record RepoScanResult(
    string Name,
    string Path,
    int AddedCommits,
    int TotalCommits,
    int AddedFileChanges,
    int ProjectCount,
    string? Warning = null);

public sealed record ScanProgress(int Completed, int Total, string CurrentRepository);

public sealed record ScanSummary(
    int Repositories,
    int NewCommits,
    int IndexedCommits,
    int NewFileChanges,
    int Projects,
    IReadOnlyList<RepoScanResult> Results,
    IReadOnlyList<string> Warnings);

public sealed class GitIndexer(
    WrappedDbContext database,
    RepoDiscovery discovery,
    ProjectScanner projectScanner,
    SurvivalAnalyzer survivalAnalyzer,
    TimeProvider clock)
{
    private const string RecordSeparator = "\u001e";
    private const string FieldSeparator = "\u001f";

    public async Task<ScanSummary> ScanAsync(
        string root,
        ScanOptions options,
        Action<ScanProgress>? onProgress,
        CancellationToken cancellationToken)
    {
        var repositoryPaths = await discovery.FindRepositoriesAsync(root, options.MaxDepth, cancellationToken);
        var globalEmail = await ReadGlobalEmailAsync(root, cancellationToken);
        var matcher = new GlobMatcher(options.Excludes ?? []);
        var extraAuthors = (options.Authors ?? [])
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => email.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var results = new List<RepoScanResult>();
        var warnings = new List<string>();

        for (var index = 0; index < repositoryPaths.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var repositoryPath = repositoryPaths[index];
            var repositoryName = GetRepositoryName(repositoryPath);

            onProgress?.Invoke(new ScanProgress(index, repositoryPaths.Count, repositoryName));

            var (result, warning) = await IndexRepositoryAsync(
                repositoryPath,
                repositoryName,
                globalEmail,
                extraAuthors,
                matcher,
                options.FullRescan,
                cancellationToken);

            results.Add(result);
            if (warning is not null)
            {
                warnings.Add(warning);
            }

            onProgress?.Invoke(new ScanProgress(index + 1, repositoryPaths.Count, repositoryName));
        }

        var indexedCommits = await database.Commits.CountAsync(cancellationToken);
        var effectiveResults = results.Where(result => result.Warning is null).ToArray();

        return new ScanSummary(
            repositoryPaths.Count,
            effectiveResults.Sum(result => result.AddedCommits),
            indexedCommits,
            effectiveResults.Sum(result => result.AddedFileChanges),
            effectiveResults.Sum(result => result.ProjectCount),
            results,
            warnings);
    }

    private async Task<(RepoScanResult Result, string? Warning)> IndexRepositoryAsync(
        string repositoryPath,
        string repositoryName,
        string? globalEmail,
        string[] extraAuthors,
        GlobMatcher matcher,
        bool fullRescan,
        CancellationToken cancellationToken)
    {
        var localEmail = GitConfigReader.TryReadLocalEmail(repositoryPath);

        var emails = extraAuthors.Length > 0
            ? extraAuthors
            : new[] { globalEmail, localEmail }
                .Where(email => !string.IsNullOrWhiteSpace(email))
                .Select(email => email!.Trim().ToLowerInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

        if (emails.Length == 0)
        {
            return (
                new RepoScanResult(repositoryName, repositoryPath, 0, 0, 0, 0, "No git author email configured"),
                $"{repositoryName}: no git author email configured, so it was skipped. Pass --author <email> to index it.");
        }

        var repository = await database.Repositories
            .FirstOrDefaultAsync(item => item.Path == repositoryPath, cancellationToken);
        var previousScanAtUtc = repository?.LastScannedAtUtc;
        var existingCommitCount = repository is null
            ? 0
            : await database.Commits.CountAsync(commit => commit.RepositoryId == repository.Id, cancellationToken);
        var emailSummary = string.Join(", ", emails);
        var identityChanged = repository is not null
            && !string.Equals(repository.GitEmail, emailSummary, StringComparison.OrdinalIgnoreCase);

        if (repository is null)
        {
            repository = new Repository
            {
                Path = repositoryPath,
                Name = repositoryName,
            };
            database.Repositories.Add(repository);
            await database.SaveChangesAsync(cancellationToken);
        }

        repository.GitEmail = emailSummary;
        repository.LastScannedAtUtc = clock.GetUtcNow().UtcDateTime;

        var arguments = new List<string>
        {
            "log",
            "--all",
            "--no-merges",
            "--no-renames",
            "--date=iso-strict",
            "--numstat",
            $"--pretty=format:{RecordSeparator}%H{FieldSeparator}%an{FieldSeparator}%ae{FieldSeparator}%aI{FieldSeparator}%s",
        };

        // Incremental scans only need commits created since the previous scan.
        // Git filters this by committer date; a two-day margin protects against
        // clock skew and commits authored earlier but committed after the scan.
        if (!fullRescan && previousScanAtUtc is not null && existingCommitCount > 0 && !identityChanged)
        {
            var cutoff = DateTime.SpecifyKind(previousScanAtUtc.Value, DateTimeKind.Utc).AddDays(-2);
            arguments.Add($"--since={cutoff.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)}");
        }

        foreach (var email in emails)
        {
            arguments.Add($"--author=^.*<{Regex.Escape(email)}>$");
        }

        var log = await GitCli.RunAsync(repositoryPath, arguments, cancellationToken);
        if (log.ExitCode != 0)
        {
            var message = log.StandardError.Trim();
            if (message.Length == 0)
            {
                message = "git log failed";
            }

            await database.SaveChangesAsync(cancellationToken);
            var warning = $"{repositoryName}: {CompactGitError(message)}";
            return (
                new RepoScanResult(repositoryName, repositoryPath, 0, 0, 0, 0, warning),
                warning);
        }

        var knownShas = await database.Commits
            .Where(commit => commit.RepositoryId == repository.Id)
            .Select(commit => commit.Sha)
            .ToHashSetAsync(StringComparer.Ordinal, cancellationToken);

        var newCommits = new List<Commit>();
        var newFileChanges = 0;

        foreach (var chunk in log.StandardOutput.Split(RecordSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var content = chunk.TrimStart('\r', '\n');
            if (content.Length == 0)
            {
                continue;
            }

            var newlineIndex = content.IndexOf('\n');
            var header = newlineIndex < 0 ? content : content[..newlineIndex];
            var body = newlineIndex < 0 ? string.Empty : content[(newlineIndex + 1)..];

            var fields = header.TrimEnd('\r').Split(FieldSeparator);
            if (fields.Length < 5)
            {
                continue;
            }

            var sha = fields[0].Trim();
            if (sha.Length == 0 || !knownShas.Add(sha))
            {
                continue;
            }

            if (!DateTimeOffset.TryParse(
                    fields[3],
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var authoredAt))
            {
                continue;
            }

            var fileChanges = new List<FileChange>();
            var additions = 0;
            var deletions = 0;

            foreach (var line in body.Split('\n'))
            {
                var row = line.TrimEnd('\r');
                if (row.Length == 0)
                {
                    continue;
                }

                var firstTab = row.IndexOf('\t');
                if (firstTab < 0)
                {
                    continue;
                }

                var secondTab = row.IndexOf('\t', firstTab + 1);
                if (secondTab < 0)
                {
                    continue;
                }

                var addedText = row[..firstTab];
                var deletedText = row[(firstTab + 1)..secondTab];
                var path = row[(secondTab + 1)..];

                // Binary files are reported as "-" and do not contribute line counts.
                if (addedText == "-" || deletedText == "-" || path.Length == 0)
                {
                    continue;
                }

                if (matcher.IsExcluded(path))
                {
                    continue;
                }

                if (!int.TryParse(addedText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var added)
                    || !int.TryParse(deletedText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var deleted))
                {
                    continue;
                }

                fileChanges.Add(new FileChange
                {
                    Path = path,
                    Additions = added,
                    Deletions = deleted,
                });
                additions += added;
                deletions += deleted;
            }

            newCommits.Add(new Commit
            {
                RepositoryId = repository.Id,
                Sha = sha,
                AuthorName = fields[1].Trim(),
                AuthorEmail = fields[2].Trim().ToLowerInvariant(),
                AuthoredAtUtc = authoredAt.UtcDateTime,
                UtcOffsetMinutes = (int)authoredAt.Offset.TotalMinutes,
                Subject = fields[4].Trim(),
                Additions = additions,
                Deletions = deletions,
                FileChanges = fileChanges,
            });
            newFileChanges += fileChanges.Count;
        }

        database.Commits.AddRange(newCommits);

        var existingProjects = await database.DotnetProjects
            .Where(project => project.RepositoryId == repository.Id)
            .ToListAsync(cancellationToken);
        database.DotnetProjects.RemoveRange(existingProjects);

        // Projects are only reported for repositories where you have commits,
        // so skip the extra git call for third-party repos you've never touched.
        var projects = existingCommitCount + newCommits.Count > 0
            ? await projectScanner.ScanAsync(repositoryPath, cancellationToken)
            : [];
        database.DotnetProjects.AddRange(projects.Select(project => new DotnetProject
        {
            RepositoryId = repository.Id,
            Name = project.Name,
            RelativePath = project.RelativePath,
            TargetFrameworks = project.TargetFrameworks,
            IsTestProject = project.IsTestProject,
        }));

        await database.SaveChangesAsync(cancellationToken);

        await survivalAnalyzer.RefreshAsync(database, repository, fullRescan || identityChanged, cancellationToken);

        return (
            new RepoScanResult(
                repositoryName,
                repositoryPath,
                newCommits.Count,
                knownShas.Count,
                newFileChanges,
                projects.Count),
            null);
    }

    private async Task<string?> ReadGlobalEmailAsync(string workingDirectory, CancellationToken cancellationToken)
    {
        var result = await GitCli.RunAsync(workingDirectory, ["config", "--global", "--get", "user.email"], cancellationToken);
        return result.ExitCode == 0 ? result.StandardOutput.Trim() : null;
    }

    private static string GetRepositoryName(string repositoryPath)
    {
        var name = Path.GetFileName(repositoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.IsNullOrWhiteSpace(name) ? repositoryPath : name;
    }

    private static string CompactGitError(string message)
    {
        var firstLine = message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return string.IsNullOrWhiteSpace(firstLine) ? "git log failed" : PathTools.Truncate(firstLine.Trim(), 180);
    }
}
