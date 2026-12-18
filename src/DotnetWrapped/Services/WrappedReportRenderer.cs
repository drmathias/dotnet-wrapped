using System.Globalization;

using Spectre.Console;

namespace DotnetWrapped.Services;

public static class WrappedReportRenderer
{
    public static void Render(IAnsiConsole output, WrappedReport report)
    {
        var title = report.Year is null ? "Your all-time code" : $"Your {report.Year} in code";
        output.Write(new Rule($"[bold yellow]✨ {Markup.Escape(title)} ✨[/]")
            .RuleStyle("grey")
            .LeftJustified());
        output.WriteLine();

        if (report.CommitCount == 0)
        {
            output.MarkupLine("[yellow]No commits found for this period.[/]");
            output.MarkupLine("[grey]Run [white]dotnet wrapped scan <folder>[/] first, or try a different --year / --author / --repo filter.[/]");
            return;
        }

        var summary = new Grid()
            .AddColumn()
            .AddColumn()
            .AddColumn()
            .AddColumn();

        summary.AddRow(
            Stat("Commits", report.CommitCount.ToString("N0", CultureInfo.InvariantCulture), "bold white"),
            Stat("Repositories", report.ActiveRepositoryCount.ToString("N0", CultureInfo.InvariantCulture), "bold violet"),
            Stat("Active days", report.ActiveDays.ToString("N0", CultureInfo.InvariantCulture), "bold gold1"),
            Stat("Longest streak", $"{report.LongestStreak} days", "bold hotpink"));

        summary.AddRow(
            Stat("Lines added", "+" + report.Additions.ToString("N0", CultureInfo.InvariantCulture), "bold green"),
            Stat("Lines removed", "-" + report.Deletions.ToString("N0", CultureInfo.InvariantCulture), "bold red"),
            Stat("Favourite hour", report.FavouriteHour is null ? "—" : SvgCardRenderer.FormatHour(report.FavouriteHour.Value), "bold aqua"),
            Stat("Busiest day", report.BusiestDay is null ? "—" : $"{report.BusiestDay.Date:MMM d} ({report.BusiestDay.Commits})", "bold orange1"));

        output.Write(new Panel(summary)
            .Header("[bold]The numbers[/]")
            .Border(BoxBorder.Rounded)
            .BorderStyle(new Style(Color.Grey))
            .Expand());
        output.WriteLine();

        if (report.TopRepositories.Count > 0)
        {
            var maxCommits = Math.Max(1, report.TopRepositories[0].Commits);
            var repositoryTable = new Table()
                .Border(TableBorder.None)
                .HideHeaders()
                .AddColumn(new TableColumn("Repo").PadLeft(0))
                .AddColumn(new TableColumn("Commits").RightAligned())
                .AddColumn(new TableColumn("Lines"))
                .AddColumn(new TableColumn("Activity"));

            foreach (var repository in report.TopRepositories)
            {
                var barLength = Math.Max(1, (int)Math.Round(18.0 * repository.Commits / maxCommits));
                var bar = $"[mediumpurple1]{new string('█', barLength)}[/][grey]{new string('░', 18 - barLength)}[/]";
                repositoryTable.AddRow(
                    $"[bold]{Markup.Escape(PathTools.Truncate(repository.Name, 28))}[/]",
                    repository.Commits.ToString("N0", CultureInfo.InvariantCulture),
                    $"[green]+{repository.Additions.ToString("N0", CultureInfo.InvariantCulture)}[/] [red]-{repository.Deletions.ToString("N0", CultureInfo.InvariantCulture)}[/]",
                    bar);
            }

            output.Write(new Panel(repositoryTable)
                .Header("[bold violet]Top repositories[/]")
                .Border(BoxBorder.Rounded)
                .BorderStyle(new Style(Color.Grey))
                .Expand());
            output.WriteLine();
        }

        var highlights = new Grid()
            .AddColumn()
            .AddColumn();

        highlights.AddRow(
            Stat("Most-edited file", report.TopFiles.Count == 0
                ? "—"
                : $"[bold white]{Markup.Escape(PathTools.Truncate(report.TopFiles[0].Path, 46))}[/] [grey]({report.TopFiles[0].Edits} edits)[/]", null),
            Stat(".NET corner", report.ProjectCount == 0
                ? "[grey]No .NET projects indexed[/]"
                : $"[bold aqua]{report.ProjectCount}[/] projects · [bold aqua]{report.TestProjectCount}[/] test projects", null));

        highlights.AddRow(
            Stat("Top frameworks", report.Frameworks.Count == 0
                ? "—"
                : string.Join(" · ", report.Frameworks.Take(4).Select(framework =>
                    $"[bold]{Markup.Escape(framework.Framework)}[/] [grey]×{framework.Projects}[/]")), null),
            Stat("Top files", report.TopFiles.Count == 0
                ? "—"
                : string.Join("\n", report.TopFiles.Take(3).Select(file =>
                    $"[grey]•[/] {Markup.Escape(PathTools.Truncate(file.Path, 42))}")), null));

        output.Write(new Panel(highlights)
            .Header("[bold aqua]Highlights[/]")
            .Border(BoxBorder.Rounded)
            .BorderStyle(new Style(Color.Grey))
            .Expand());
        output.WriteLine();

        var scope = report.Authors.Length switch
        {
            0 => "all indexed identities",
            1 => report.Authors[0],
            _ => string.Join(", ", report.Authors),
        };
        output.MarkupLine($"[grey]Scope: {Markup.Escape(scope)} · Period: {Markup.Escape(report.PeriodLabel)} · Make a shareable card with [white]dotnet wrapped card[/][/]");
    }

    private static string Stat(string label, string value, string? valueStyle)
    {
        var formatted = valueStyle is null ? value : $"[{valueStyle}]{value}[/]";
        return $"[grey]{Markup.Escape(label)}[/]\n{formatted}";
    }
}
