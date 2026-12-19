using DotnetWrapped.Data;

using Microsoft.EntityFrameworkCore;

namespace DotnetWrapped.Services;

public sealed record ReportRequest(
    int? Year,
    bool AllTime,
    string[] Authors,
    string? Repository);

public sealed record RepoStat(string Name, int Commits, int Additions, int Deletions);

public sealed record FileStat(string Path, int Edits, int Additions, int Deletions);

public sealed record DayStat(DateOnly Date, int Commits);

public sealed record FrameworkStat(string Framework, int Projects);

public sealed record LineSurvivalStat(int SurvivingLines, int AddedLines)
{
    public double Percentage => AddedLines <= 0
        ? 0
        : Math.Clamp(100.0 * SurvivingLines / AddedLines, 0, 100);

    public int RoundedPercentage => (int)Math.Round(Percentage, MidpointRounding.AwayFromZero);
}

public sealed record WrappedReport(
    string PeriodLabel,
    int? Year,
    string[] Authors,
    string? Repository,
    int CommitCount,
    int ActiveRepositoryCount,
    int Additions,
    int Deletions,
    int ActiveDays,
    int LongestStreak,
    DayStat? BusiestDay,
    int? FavouriteHour,
    IReadOnlyList<RepoStat> TopRepositories,
    IReadOnlyList<FileStat> TopFiles,
    int ProjectCount,
    int TestProjectCount,
    IReadOnlyList<FrameworkStat> Frameworks,
    ActivityCalendar? Calendar,
    LineSurvivalStat? Survival);

public sealed class ReportBuilder(WrappedDbContext database)
{
    private sealed record CommitRow(
        int Id,
        int RepositoryId,
        string RepositoryName,
        string Sha,
        string AuthorEmail,
        DateTime AuthoredAtUtc,
        int UtcOffsetMinutes,
        int Additions,
        int Deletions)
    {
        public DateTimeOffset ToLocalTime()
        {
            var utc = new DateTimeOffset(DateTime.SpecifyKind(AuthoredAtUtc, DateTimeKind.Utc));
            return utc.ToOffset(TimeSpan.FromMinutes(UtcOffsetMinutes));
        }
    }

    private sealed record FileRow(
        int CommitId,
        string Path,
        string RepositoryName,
        string AuthorEmail,
        DateTime AuthoredAtUtc,
        int UtcOffsetMinutes,
        int Additions,
        int Deletions);

    private sealed record ProjectRow(
        int RepositoryId,
        string RepositoryName,
        string TargetFrameworks,
        bool IsTestProject);

    public async Task<WrappedReport> BuildAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        var authors = request.Authors
            .Where(author => !string.IsNullOrWhiteSpace(author))
            .Select(author => author.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var repositoryFilter = string.IsNullOrWhiteSpace(request.Repository) ? null : request.Repository.Trim();
        var year = request.AllTime ? null : request.Year;

        var allCommits = await database.Commits
            .AsNoTracking()
            .Select(commit => new CommitRow(
                commit.Id,
                commit.RepositoryId,
                commit.Repository.Name,
                commit.Sha,
                commit.AuthorEmail,
                commit.AuthoredAtUtc,
                commit.UtcOffsetMinutes,
                commit.Additions,
                commit.Deletions))
            .ToListAsync(cancellationToken);

        var commits = allCommits
            .Where(commit => authors.Length == 0 || authors.Contains(commit.AuthorEmail, StringComparer.OrdinalIgnoreCase))
            .Where(commit => repositoryFilter is null
                || commit.RepositoryName.Contains(repositoryFilter, StringComparison.OrdinalIgnoreCase))
            .Select(commit => new { Commit = commit, LocalTime = commit.ToLocalTime() })
            .Where(item => year is null || item.LocalTime.Year == year.Value)
            .ToArray();

        if (commits.Length == 0)
        {
            var (emptyProjects, emptyFrameworks) = await BuildProjectStatsAsync(repositoryFilter, [], cancellationToken);
            return new WrappedReport(
                FormatPeriodLabel(year),
                year,
                authors,
                repositoryFilter,
                0,
                0,
                0,
                0,
                0,
                0,
                null,
                null,
                [],
                [],
                emptyProjects.Count,
                emptyProjects.Count(project => project.IsTestProject),
                emptyFrameworks,
                null,
                null);
        }

        var activeRepositoryIds = commits.Select(item => item.Commit.RepositoryId).Distinct().ToArray();
        var selectedCommitIds = commits.Select(item => item.Commit.Id).ToHashSet();
        var activeDates = commits
            .Select(item => DateOnly.FromDateTime(item.LocalTime.DateTime))
            .Distinct()
            .OrderBy(date => date)
            .ToArray();

        var longestStreak = 0;
        var currentStreak = 0;
        DateOnly? previousDate = null;

        foreach (var date in activeDates)
        {
            if (previousDate is not null && date.DayNumber == previousDate.Value.DayNumber + 1)
            {
                currentStreak++;
            }
            else
            {
                currentStreak = 1;
            }

            longestStreak = Math.Max(longestStreak, currentStreak);
            previousDate = date;
        }

        var busiestDay = commits
            .GroupBy(item => DateOnly.FromDateTime(item.LocalTime.DateTime))
            .Select(group => new DayStat(group.Key, group.Count()))
            .OrderByDescending(day => day.Commits)
            .ThenBy(day => day.Date)
            .FirstOrDefault();

        var favouriteHour = commits
            .GroupBy(item => item.LocalTime.Hour)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key)
            .Select(group => (int?)group.Key)
            .FirstOrDefault();

        var topRepositories = commits
            .GroupBy(item => item.Commit.RepositoryName, StringComparer.OrdinalIgnoreCase)
            .Select(group => new RepoStat(
                group.First().Commit.RepositoryName,
                group.Count(),
                group.Sum(item => item.Commit.Additions),
                group.Sum(item => item.Commit.Deletions)))
            .OrderByDescending(repository => repository.Commits)
            .ThenByDescending(repository => repository.Additions)
            .ThenBy(repository => repository.Name, StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToArray();

        var topFiles = await BuildTopFileStatsAsync(
            request,
            year,
            authors,
            selectedCommitIds,
            cancellationToken);

        var activeRepositoryIdSet = activeRepositoryIds.ToHashSet();
        var (projects, frameworks) = await BuildProjectStatsAsync(repositoryFilter, activeRepositoryIdSet, cancellationToken);
        var survival = await BuildSurvivalAsync(
            commits.Select(item => item.Commit).ToArray(),
            cancellationToken);

        var calendarYear = year ?? commits.Max(item => item.LocalTime.Year);
        var calendarDays = commits
            .Where(item => item.LocalTime.Year == calendarYear)
            .GroupBy(item => DateOnly.FromDateTime(item.LocalTime.DateTime))
            .Select(group => new DayStat(group.Key, group.Count()))
            .OrderBy(day => day.Date)
            .ToArray();

        return new WrappedReport(
            FormatPeriodLabel(year),
            year,
            authors,
            repositoryFilter,
            commits.Length,
            activeRepositoryIds.Length,
            commits.Sum(item => item.Commit.Additions),
            commits.Sum(item => item.Commit.Deletions),
            activeDates.Length,
            longestStreak,
            busiestDay,
            favouriteHour,
            topRepositories,
            topFiles,
            projects.Count,
            projects.Count(project => project.IsTestProject),
            frameworks,
            new ActivityCalendar(calendarYear, calendarDays),
            survival);
    }

    private async Task<LineSurvivalStat?> BuildSurvivalAsync(
        IReadOnlyCollection<CommitRow> commits,
        CancellationToken cancellationToken)
    {
        var analyzedRepositoryIds = await database.SurvivalSnapshots
            .AsNoTracking()
            .Select(snapshot => snapshot.RepositoryId)
            .ToHashSetAsync(cancellationToken);

        if (analyzedRepositoryIds.Count == 0)
        {
            return null;
        }

        var analyzedCommits = commits
            .Where(commit => analyzedRepositoryIds.Contains(commit.RepositoryId))
            .ToArray();
        var addedLines = analyzedCommits.Sum(commit => commit.Additions);
        if (addedLines <= 0)
        {
            return null;
        }

        var selectedKeys = analyzedCommits
            .Select(commit => (commit.RepositoryId, commit.Sha))
            .ToHashSet();
        var repositoryIds = selectedKeys
            .Select(key => key.RepositoryId)
            .Distinct()
            .ToArray();

        var blameRows = await database.FileBlameLines
            .AsNoTracking()
            .Where(line => repositoryIds.Contains(line.FileBlame.RepositoryId))
            .Select(line => new
            {
                line.FileBlame.RepositoryId,
                line.CommitSha,
                line.Lines,
            })
            .ToListAsync(cancellationToken);

        var survivingLines = blameRows
            .Where(row => selectedKeys.Contains((row.RepositoryId, row.CommitSha)))
            .Sum(row => row.Lines);

        return new LineSurvivalStat(survivingLines, addedLines);
    }

    private async Task<IReadOnlyList<FileStat>> BuildTopFileStatsAsync(
        ReportRequest request,
        int? year,
        string[] authors,
        HashSet<int> selectedCommitIds,
        CancellationToken cancellationToken)
    {
        var query = database.FileChanges.AsNoTracking();

        if (authors.Length > 0)
        {
            query = query.Where(change => authors.Contains(change.Commit.AuthorEmail));
        }

        if (year is not null)
        {
            // Keep a one-day margin around the UTC year so local-time offsets
            // near New Year are not lost before the exact filter is applied.
            var start = new DateTime(year.Value, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(-14);
            var end = new DateTime(year.Value + 1, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(14);
            query = query.Where(change => change.Commit.AuthoredAtUtc >= start && change.Commit.AuthoredAtUtc < end);
        }

        var rows = await query
            .Select(change => new FileRow(
                change.CommitId,
                change.Path,
                change.Commit.Repository.Name,
                change.Commit.AuthorEmail,
                change.Commit.AuthoredAtUtc,
                change.Commit.UtcOffsetMinutes,
                change.Additions,
                change.Deletions))
            .ToListAsync(cancellationToken);
        var repositoryFilter = string.IsNullOrWhiteSpace(request.Repository) ? null : request.Repository.Trim();

        return rows
            .Where(row => selectedCommitIds.Contains(row.CommitId))
            .Where(row => repositoryFilter is null
                || row.RepositoryName.Contains(repositoryFilter, StringComparison.OrdinalIgnoreCase))
            .GroupBy(row => row.Path, StringComparer.Ordinal)
            .Select(group => new FileStat(
                group.Key,
                group.Count(),
                group.Sum(row => row.Additions),
                group.Sum(row => row.Deletions)))
            .OrderByDescending(stat => stat.Edits)
            .ThenBy(stat => stat.Path, StringComparer.Ordinal)
            .Take(5)
            .ToArray();
    }

    private async Task<(IReadOnlyList<ProjectRow> Projects, IReadOnlyList<FrameworkStat> Frameworks)> BuildProjectStatsAsync(
        string? repositoryFilter,
        HashSet<int> activeRepositoryIds,
        CancellationToken cancellationToken)
    {
        var projectRows = await database.DotnetProjects
            .AsNoTracking()
            .Select(project => new ProjectRow(
                project.RepositoryId,
                project.Repository.Name,
                project.TargetFrameworks,
                project.IsTestProject))
            .ToListAsync(cancellationToken);

        var projects = projectRows
            .Where(project => activeRepositoryIds.Contains(project.RepositoryId))
            .Where(project => repositoryFilter is null
                || project.RepositoryName.Contains(repositoryFilter, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        var frameworks = projects
            .SelectMany(project => project.TargetFrameworks.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .GroupBy(framework => framework, StringComparer.OrdinalIgnoreCase)
            .Select(group => new FrameworkStat(group.Key, group.Count()))
            .OrderByDescending(stat => stat.Projects)
            .ThenBy(stat => stat.Framework, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return (projects, frameworks);
    }

    public static string FormatPeriodLabel(int? year) => year is null ? "All time" : year.Value.ToString();
}
