using DotnetWrapped.Cli;
using DotnetWrapped.Services;

namespace DotnetWrapped.Tests;

public sealed class InsightsTests
{
    [Fact]
    public void HeatmapGrid_BuildsFullYearAndFiveLevels()
    {
        var calendar = new ActivityCalendar(
            2026,
            [
                new DayStat(new DateOnly(2026, 3, 4), 1),
                new DayStat(new DateOnly(2026, 3, 5), 4),
                new DayStat(new DateOnly(2026, 3, 6), 16),
            ]);

        var grid = HeatmapGridBuilder.Build(calendar);

        Assert.Equal(2026, grid.Year);
        Assert.Equal(365, grid.Cells.Count);
        Assert.Equal(53, grid.WeekCount);
        Assert.Equal(12, grid.Months.Count);

        var quiet = grid.Cells.Single(cell => cell.Date == new DateOnly(2026, 3, 3));
        var low = grid.Cells.Single(cell => cell.Date == new DateOnly(2026, 3, 4));
        var medium = grid.Cells.Single(cell => cell.Date == new DateOnly(2026, 3, 5));
        var high = grid.Cells.Single(cell => cell.Date == new DateOnly(2026, 3, 6));

        Assert.Equal(0, quiet.Level);
        Assert.Equal(1, low.Level);
        Assert.Equal(3, medium.Level);
        Assert.Equal(4, high.Level);
        Assert.Equal(16, grid[high.Week, high.DayOfWeek]?.Commits);
        Assert.Null(grid[0, 0]);
    }

    [Fact]
    public void HeatmapGrid_HandlesLeapYearWithFiftyFourColumns()
    {
        var grid = HeatmapGridBuilder.Build(new ActivityCalendar(2028, []));

        Assert.Equal(366, grid.Cells.Count);
        Assert.Equal(54, grid.WeekCount);
        Assert.All(grid.Cells, cell => Assert.Equal(0, cell.Level));
    }

    [Fact]
    public void ParseBlame_SumsIncrementalLineGroups()
    {
        var sha1 = new string('a', 40);
        var sha2 = new string('b', 64);

        var output = $"""
            {sha1} 1 1 3
            filename a.cs
            {sha1} 4 4 2
            {sha2} 5 5 1
            """;

        var counts = SurvivalAnalyzer.ParseBlame(output);

        Assert.Equal(5, counts[sha1]);
        Assert.Equal(1, counts[sha2]);
    }

    [Fact]
    public async Task Scan_ComputesLineSurvival_AndCardShowsActivityHeatmap()
    {
        using var workspace = new TestWorkspace();
        var repository = workspace.CreateRepository("history", "dev@example.com");

        repository.WriteFile("src/Survives.cs", "line1\nline2\nline3\n");
        repository.Commit("Add surviving file", "2026-01-10T10:00:00+00:00");

        repository.WriteFile("src/Deleted.cs", "gone1\ngone2\n");
        repository.Commit("Add file to delete", "2026-02-10T10:00:00+00:00");

        repository.WriteFile("src/Trimmed.cs", "keep\ndrop1\ndrop2\n");
        repository.Commit("Add file to trim", "2026-03-10T10:00:00+00:00");

        TestWorkspace.Git(repository.Path, "rm", "-q", "src/Deleted.cs");
        repository.Commit("Delete second file", "2026-04-10T10:00:00+00:00");

        repository.WriteFile("src/Trimmed.cs", "keep\n");
        repository.Commit("Trim third file", "2026-05-10T10:00:00+00:00");

        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var scan = await TestCli.RunAsync(provider, "scan", repository.Path, "--author", "dev@example.com");
        Assert.Equal(0, scan.ExitCode);

        var show = await TestCli.RunAsync(provider, "show", "--year", "2026");
        Assert.Equal(0, show.ExitCode);
        Assert.Contains("Code survival", show.Output);
        Assert.Contains("50%", show.Output);
        Assert.Contains("4 of 8", show.Output);
        Assert.DoesNotContain("Activity · 2026", show.Output);
        Assert.DoesNotContain("■", show.Output);

        var cardPath = Path.Combine(workspace.RootPath, "card.svg");
        var card = await TestCli.RunAsync(provider, "card", "--year", "2026", "--out", cardPath);
        Assert.Equal(0, card.ExitCode);
        var svg = await File.ReadAllTextAsync(cardPath);

        Assert.Contains("Activity · 2026", svg);
        Assert.Contains("Code survival", svg);
        Assert.Contains("50%", svg);
        Assert.Contains("4 of 8 lines still in HEAD", svg);
        Assert.DoesNotContain("Re-scan to analyze line history", svg);
        Assert.Equal(365, svg.Split("class=\"heatmap-cell\"").Length - 1);
        Assert.Contains("#1d3554", svg);
        Assert.Contains("#4f9cf9", svg);
    }
}
