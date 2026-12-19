using System.Globalization;
using System.Text.RegularExpressions;

using DotnetWrapped.Data;
using DotnetWrapped.Data.Entities;

using Microsoft.EntityFrameworkCore;

namespace DotnetWrapped.Services;

public sealed partial class SurvivalAnalyzer(TimeProvider clock)
{
    private const int MaxParallelBlames = 4;

    private static readonly Regex BlameHeader = GetBlameHeader();

    public async Task RefreshAsync(
        WrappedDbContext database,
        Repository repository,
        bool force,
        CancellationToken cancellationToken)
    {
        var headResult = await GitCli.RunAsync(
            repository.Path,
            ["rev-parse", "--verify", "HEAD"],
            cancellationToken);
        if (headResult.ExitCode != 0)
        {
            return;
        }

        var headSha = headResult.StandardOutput.Trim();
        if (headSha.Length == 0)
        {
            return;
        }

        var snapshot = await database.SurvivalSnapshots
            .FirstOrDefaultAsync(item => item.RepositoryId == repository.Id, cancellationToken);
        if (!force && snapshot is not null && string.Equals(snapshot.HeadSha, headSha, StringComparison.Ordinal))
        {
            return;
        }

        var canReuseCache = false;
        if (!force && snapshot is not null)
        {
            var ancestorResult = await GitCli.RunAsync(
                repository.Path,
                ["merge-base", "--is-ancestor", snapshot.HeadSha, headSha],
                cancellationToken);
            canReuseCache = ancestorResult.ExitCode == 0;
        }

        var existingBlames = await database.FileBlames
            .Include(blame => blame.Lines)
            .Where(blame => blame.RepositoryId == repository.Id)
            .ToListAsync(cancellationToken);

        if (!canReuseCache && existingBlames.Count > 0)
        {
            database.FileBlames.RemoveRange(existingBlames);
            existingBlames.Clear();
            await database.SaveChangesAsync(cancellationToken);
        }

        var touchedPaths = (await database.FileChanges
                .AsNoTracking()
                .Where(change => change.Commit.RepositoryId == repository.Id)
                .Select(change => change.Path)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        var candidates = new List<TrackedFile>();
        if (touchedPaths.Count > 0)
        {
            var treeResult = await GitCli.RunAsync(
                repository.Path,
                ["ls-tree", "-r", "-z", "HEAD"],
                cancellationToken);

            if (treeResult.ExitCode == 0)
            {
                foreach (var trackedFile in ParseTree(treeResult.StandardOutput))
                {
                    if (touchedPaths.Contains(trackedFile.Path))
                    {
                        candidates.Add(trackedFile);
                    }
                }
            }
        }

        var candidateKeys = candidates
            .Select(file => (file.Path, file.BlobSha))
            .ToHashSet();

        var cachedKeys = new HashSet<(string Path, string BlobSha)>();
        foreach (var blame in existingBlames)
        {
            var key = (blame.Path, blame.BlobSha);
            if (candidateKeys.Contains(key))
            {
                cachedKeys.Add(key);
            }
            else
            {
                database.FileBlames.Remove(blame);
            }
        }

        var missing = candidates
            .Where(file => !cachedKeys.Contains((file.Path, file.BlobSha)))
            .OrderBy(file => file.Path, StringComparer.Ordinal)
            .ToArray();

        if (missing.Length > 0)
        {
            using var gate = new SemaphoreSlim(MaxParallelBlames);
            var tasks = missing.Select(async file =>
            {
                await gate.WaitAsync(cancellationToken);
                try
                {
                    var blameResult = await GitCli.RunAsync(
                        repository.Path,
                        ["blame", "--incremental", "HEAD", "--", file.Path],
                        cancellationToken);

                    return blameResult.ExitCode == 0
                        ? (File: file, Counts: ParseBlame(blameResult.StandardOutput))
                        : (File: file, Counts: null);
                }
                finally
                {
                    gate.Release();
                }
            }).ToArray();

            var analyzedFiles = await Task.WhenAll(tasks);
            foreach (var (file, counts) in analyzedFiles)
            {
                if (counts is null)
                {
                    continue;
                }

                var blame = new FileBlame
                {
                    RepositoryId = repository.Id,
                    Path = file.Path,
                    BlobSha = file.BlobSha,
                };

                blame.Lines.AddRange(counts
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => new FileBlameLine
                    {
                        CommitSha = pair.Key,
                        Lines = pair.Value,
                    }));
                database.FileBlames.Add(blame);
            }
        }

        if (snapshot is null)
        {
            snapshot = new SurvivalSnapshot
            {
                RepositoryId = repository.Id,
                HeadSha = headSha,
                AnalyzedAtUtc = clock.GetUtcNow().UtcDateTime,
            };
            database.SurvivalSnapshots.Add(snapshot);
        }
        else
        {
            snapshot.HeadSha = headSha;
            snapshot.AnalyzedAtUtc = clock.GetUtcNow().UtcDateTime;
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    internal static IReadOnlyDictionary<string, int> ParseBlame(string output)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            var match = BlameHeader.Match(line);
            if (!match.Success)
            {
                continue;
            }

            var sha = match.Groups["sha"].Value;
            var count = match.Groups["count"].Success
                ? int.Parse(match.Groups["count"].Value, CultureInfo.InvariantCulture)
                : 1;
            counts[sha] = counts.GetValueOrDefault(sha) + count;
        }

        return counts;
    }

    private static IEnumerable<TrackedFile> ParseTree(string output)
    {
        foreach (var entry in output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var tabIndex = entry.IndexOf('\t');
            if (tabIndex < 0)
            {
                continue;
            }

            var metadata = entry[..tabIndex].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (metadata.Length < 3 || !string.Equals(metadata[1], "blob", StringComparison.Ordinal))
            {
                continue;
            }

            yield return new TrackedFile(entry[(tabIndex + 1)..], metadata[2]);
        }
    }

    private sealed record TrackedFile(string Path, string BlobSha);

    [GeneratedRegex(@"^(?<sha>[0-9a-f]{40}|[0-9a-f]{64}) \d+ \d+(?: (?<count>\d+))?$", RegexOptions.Compiled | RegexOptions.CultureInvariant)]
    private static partial Regex GetBlameHeader();
}
