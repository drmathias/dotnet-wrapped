using System.Globalization;

using Spectre.Console;

namespace DotnetWrapped.Services;

public static class WrappedReportRenderer
{
    public static void Render(IAnsiConsole output, WrappedReport report)
    {
        var title = report.Year is null ? "Your all-time code" : $"Your {report.Year} in code";
        output.Write(new Rule($"[bold {WrappedPalette.Primary}]✨ {Markup.Escape(title)} ✨[/]")
            .RuleStyle(new Style(Color.FromHex(WrappedPalette.Rule)))
            .LeftJustified());
        output.WriteLine();

        if (report.CommitCount == 0)
        {
            output.MarkupLine($"[{WrappedPalette.Accent}]No commits found for this period.[/]");
            output.MarkupLine($"[{WrappedPalette.Muted}]Run [{WrappedPalette.Primary}]dotnet wrapped scan <folder>[/] first, or try a different --year / --author / --repo filter.[/]");
            return;
        }

        var summary = new Grid()
            .AddColumn()
            .AddColumn()
            .AddColumn()
            .AddColumn();

        var primaryBold = $"bold {WrappedPalette.Primary}";
        var positiveBold = $"bold {WrappedPalette.Positive}";
        var negativeBold = $"bold {WrappedPalette.Negative}";

        summary.AddRow(
            Stat("Commits", report.CommitCount.ToString("N0", CultureInfo.InvariantCulture), primaryBold),
            Stat("Repositories", report.ActiveRepositoryCount.ToString("N0", CultureInfo.InvariantCulture), primaryBold),
            Stat("Active days", report.ActiveDays.ToString("N0", CultureInfo.InvariantCulture), primaryBold),
            Stat("Longest streak", $"{report.LongestStreak} days", primaryBold));

        summary.AddRow(
            Stat("Lines added", "+" + report.Additions.ToString("N0", CultureInfo.InvariantCulture), positiveBold),
            Stat("Lines removed", "-" + report.Deletions.ToString("N0", CultureInfo.InvariantCulture), negativeBold),
            Stat("Favourite hour", report.FavouriteHour is null ? "—" : SvgCardRenderer.FormatHour(report.FavouriteHour.Value), primaryBold),
            Stat("Busiest day", report.BusiestDay is null ? "—" : $"{report.BusiestDay.Date:MMM d} ({report.BusiestDay.Commits})", primaryBold));

        summary.AddRow(
            Stat("Code survival", report.Survival is { AddedLines: > 0 } survival
                ? $"{survival.RoundedPercentage}%"
                : "—", primaryBold),
            Stat("Lines still in HEAD", report.Survival is { AddedLines: > 0 } survived
                ? $"{survived.SurvivingLines.ToString("N0", CultureInfo.InvariantCulture)} of {survived.AddedLines.ToString("N0", CultureInfo.InvariantCulture)}"
                : "—", primaryBold),
            string.Empty,
            string.Empty);

        var ruleStyle = new Style(Color.FromHex(WrappedPalette.Rule));
        output.Write(new Panel(summary)
            .Header($"[bold {WrappedPalette.Accent}]The numbers[/]")
            .Border(BoxBorder.Rounded)
            .BorderStyle(ruleStyle)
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
                var bar = $"[{WrappedPalette.Accent}]{new string('█', barLength)}[/][{WrappedPalette.BarEmpty}]{new string('░', 18 - barLength)}[/]";
                repositoryTable.AddRow(
                    $"[bold {WrappedPalette.Primary}]{Markup.Escape(PathTools.Truncate(repository.Name, 28))}[/]",
                    $"[{WrappedPalette.Primary}]{repository.Commits.ToString("N0", CultureInfo.InvariantCulture)}[/]",
                    $"[{WrappedPalette.Positive}]+{repository.Additions.ToString("N0", CultureInfo.InvariantCulture)}[/] [{WrappedPalette.Negative}]-{repository.Deletions.ToString("N0", CultureInfo.InvariantCulture)}[/]",
                    bar);
            }

            output.Write(new Panel(repositoryTable)
                .Header($"[bold {WrappedPalette.Accent}]Top repositories[/]")
                .Border(BoxBorder.Rounded)
                .BorderStyle(ruleStyle)
                .Expand());
            output.WriteLine();
        }

        var highlights = new Grid()
            .AddColumn()
            .AddColumn();

        highlights.AddRow(
            Stat("Most-edited file", report.TopFiles.Count == 0
                ? "—"
                : $"[bold {WrappedPalette.Primary}]{Markup.Escape(PathTools.Truncate(report.TopFiles[0].Path, 46))}[/] [{WrappedPalette.Muted}]({report.TopFiles[0].Edits} edits)[/]", null),
            Stat(".NET corner", report.ProjectCount == 0
                ? $"[{WrappedPalette.Muted}]No .NET projects indexed[/]"
                : $"[bold {WrappedPalette.Primary}]{report.ProjectCount}[/] projects · [bold {WrappedPalette.Primary}]{report.TestProjectCount}[/] test projects", null));

        highlights.AddRow(
            Stat("Top frameworks", report.Frameworks.Count == 0
                ? "—"
                : string.Join(" · ", report.Frameworks.Take(4).Select(framework =>
                    $"[bold {WrappedPalette.Primary}]{Markup.Escape(framework.Framework)}[/] [{WrappedPalette.Muted}]×{framework.Projects}[/]")), null),
            Stat("Top files", report.TopFiles.Count == 0
                ? "—"
                : string.Join("\n", report.TopFiles.Take(3).Select(file =>
                    $"[{WrappedPalette.Muted}]•[/] [{WrappedPalette.Primary}]{Markup.Escape(PathTools.Truncate(file.Path, 42))}[/]")), null));

        output.Write(new Panel(highlights)
            .Header($"[bold {WrappedPalette.Accent}]Highlights[/]")
            .Border(BoxBorder.Rounded)
            .BorderStyle(ruleStyle)
            .Expand());
        output.WriteLine();

        var scope = report.Authors.Length switch
        {
            0 => "all indexed identities",
            1 => report.Authors[0],
            _ => string.Join(", ", report.Authors),
        };
        output.MarkupLine($"[{WrappedPalette.Muted}]Scope: {Markup.Escape(scope)} · Period: {Markup.Escape(report.PeriodLabel)} · Make a shareable card with [{WrappedPalette.Primary}]dotnet wrapped card[/][/]");
    }

    private static string Stat(string label, string value, string? valueStyle)
    {
        var formatted = valueStyle is null ? value : $"[{valueStyle}]{value}[/]";
        return $"[{WrappedPalette.Muted}]{Markup.Escape(label)}[/]\n{formatted}";
    }
}
