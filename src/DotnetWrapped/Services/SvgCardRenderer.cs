using System.Globalization;
using System.Security;
using System.Text;

namespace DotnetWrapped.Services;

/// <summary>
/// Renders the wrapped report as a shareable SVG 
/// </summary>
public static class SvgCardRenderer
{
    private const string FontStack =
        "'Cascadia Code', 'Cascadia Mono', ui-monospace, 'SFMono-Regular', Menlo, Consolas, monospace";

    private static readonly string EmbeddedFontStyles = BuildEmbeddedFontStyles();

    private const string Background = WrappedPalette.Background;
    private const string Primary = WrappedPalette.Primary;
    private const string Muted = WrappedPalette.Muted;
    private const string Rule = WrappedPalette.Rule;
    private const string Accent = WrappedPalette.Accent;
    private const string Positive = WrappedPalette.Positive;
    private const string Negative = WrappedPalette.Negative;
    private const string BarEmpty = WrappedPalette.BarEmpty;
    private const string RepositoryUrl = "https://github.com/drmathias/dotnet-wrapped";
    private const double MonospaceCharRatio = 0.6;

    private static readonly string[] HeatmapColors =
    [
        WrappedPalette.BarEmpty,
        "#1d3554",
        "#28527f",
        "#3676bd",
        WrappedPalette.Accent,
    ];

    public static string Render(WrappedReport report)
    {
        var title = report.Year is null ? "All time in code" : $"{report.Year} in code";
        var command = report.Year is null
            ? "dotnet wrapped --all-time"
            : $"dotnet wrapped --year {report.Year}";

        var builder = new StringBuilder();
        builder.AppendLine($"""<svg xmlns="http://www.w3.org/2000/svg" width="1200" height="630" viewBox="0 0 1200 630" role="img" aria-label="{Escape(title)}">""");
        builder.AppendLine("  <defs>");
        builder.AppendLine("    <style type=\"text/css\"><![CDATA[");
        builder.AppendLine(EmbeddedFontStyles);
        builder.AppendLine("    ]]></style>");
        builder.AppendLine("  </defs>");
        builder.AppendLine($"""  <rect width="1200" height="630" fill="{Background}"/>""");

        // Terminal prompt header: install first, then the run command.
        const double promptFontSize = 16;
        const double promptGap = 8;
        const double promptX = 56;
        var commandX = promptX + EstimateWidth("$", promptFontSize) + promptGap;
        const string installCommand = "dotnet tool install --global dotnet-wrapped";

        AddText(builder, promptX, 34, "$", Accent, promptFontSize, bold: true);
        AddText(builder, commandX, 34, installCommand, Muted, promptFontSize);
        AddText(builder, promptX, 56, "$", Accent, promptFontSize, bold: true);
        AddText(builder, commandX, 56, command, Muted, promptFontSize);
        AddHairline(builder, 56, 76, 1144, 76);

        // Title
        AddText(builder, 56, 126, title, Primary, 44, bold: true);

        // Primary numbers
        DrawHero(builder, report);

        // Activity heatmap and line survival
        DrawActivity(builder, report);

        // Main data columns
        DrawRepositories(builder, report);
        DrawHighlights(builder, report);

        // Footer
        AddHairline(builder, 56, 566, 1144, 566);
        AddText(builder, 56, 602, "Built with AnyCLI", Muted, 14);
        AddText(builder, 1144, 602, RepositoryUrl, Muted, 14, anchor: "end");

        builder.AppendLine("</svg>");
        return builder.ToString();
    }

    private static void DrawHero(StringBuilder builder, WrappedReport report)
    {
        const double valueBaseline = 187;
        const double labelBaseline = 211;
        const double valueSize = 36;
        const double labelSize = 15;

        // Commits
        AddText(builder, 56, valueBaseline, Number(report.CommitCount), Primary, valueSize, bold: true);
        AddText(builder, 56, labelBaseline, "commits", Muted, labelSize);

        // Lines added / removed
        const double linesX = 288;
        var added = "+" + Number(report.Additions);
        var separator = " / ";
        var removed = "-" + Number(report.Deletions);
        var x = linesX;

        AddText(builder, x, valueBaseline, added, Positive, valueSize, bold: true);
        x += EstimateWidth(added, valueSize);
        AddText(builder, x, valueBaseline, separator, Muted, valueSize);
        x += EstimateWidth(separator, valueSize);
        AddText(builder, x, valueBaseline, removed, Negative, valueSize, bold: true);
        AddText(builder, linesX, labelBaseline, "lines added / removed", Muted, labelSize);

        // Active days
        AddText(builder, 742, valueBaseline, Number(report.ActiveDays), Primary, valueSize, bold: true);
        AddText(builder, 742, labelBaseline, "active days", Muted, labelSize);

        // Longest streak
        AddText(builder, 938, valueBaseline, $"{report.LongestStreak} days", Primary, valueSize, bold: true);
        AddText(builder, 938, labelBaseline, "longest streak", Muted, labelSize);
    }

    private static void DrawRepositories(StringBuilder builder, WrappedReport report)
    {
        const double columnX = 56;
        const double headerBaseline = 392;
        const double firstRowBaseline = 424;
        const double rowHeight = 26;
        const double barX = 338;
        const double commitsRightX = 690;
        const double rowFontSize = 16;
        const int totalCells = 18;
        var cellWidth = rowFontSize * MonospaceCharRatio;

        AddText(builder, columnX, headerBaseline, "Repositories", Accent, 15, bold: true);

        var repositories = report.TopRepositories.Take(5).ToArray();
        if (repositories.Length == 0)
        {
            AddText(builder, columnX, firstRowBaseline, "No repositories in this period.", Muted, 16);
            return;
        }

        var maximumCommits = Math.Max(1, repositories.Max(repository => repository.Commits));

        for (var index = 0; index < repositories.Length; index++)
        {
            var repository = repositories[index];
            var baseline = firstRowBaseline + index * rowHeight;

            AddText(builder, columnX, baseline, PathTools.Truncate(repository.Name, 24), Primary, rowFontSize, bold: true);

            var filledCells = Math.Clamp(
                (int)Math.Round((double)totalCells * repository.Commits / maximumCommits),
                1,
                totalCells);
            var emptyCells = totalCells - filledCells;
            var filled = new string('█', filledCells);
            var empty = new string('░', emptyCells);

            AddText(builder, barX, baseline, filled, Accent, rowFontSize);
            if (emptyCells > 0)
            {
                AddText(builder, barX + filledCells * cellWidth, baseline, empty, BarEmpty, rowFontSize);
            }

            AddText(builder, commitsRightX, baseline, Number(repository.Commits), Primary, rowFontSize, anchor: "end");
        }
    }

    private static void DrawActivity(StringBuilder builder, WrappedReport report)
    {
        const double headerBaseline = 254;
        const double gridTop = 264;
        const double cellSize = 9;
        const double cellGap = 2;
        const double step = cellSize + cellGap;
        const double gridX = 76;

        if (report.Calendar is null)
        {
            return;
        }

        var grid = HeatmapGridBuilder.Build(report.Calendar);
        var gridHeight = 7 * cellSize + 6 * cellGap;
        var gridRight = gridX + grid.WeekCount * step - cellGap;

        AddText(builder, 56, headerBaseline, $"Activity · {grid.Year}", Accent, 15, bold: true);

        // Month labels
        foreach (var month in grid.Months)
        {
            AddText(
                builder,
                gridX + month.Week * step,
                gridTop + gridHeight + 14,
                month.Label,
                Muted,
                10);
        }

        // Weekday labels
        string[] weekdayLabels = ["", "Mon", "", "Wed", "", "Fri", ""];
        for (var row = 0; row < 7; row++)
        {
            if (weekdayLabels[row].Length == 0)
            {
                continue;
            }

            AddText(builder, 56, gridTop + row * step + 8, weekdayLabels[row], Muted, 10);
        }

        // Heatmap cells
        for (var week = 0; week < grid.WeekCount; week++)
        {
            for (var dayOfWeek = 0; dayOfWeek < 7; dayOfWeek++)
            {
                var cell = grid[week, dayOfWeek];
                if (cell is null)
                {
                    continue;
                }

                var x = gridX + week * step;
                var y = gridTop + dayOfWeek * step;
                builder.AppendLine(
                    $"  <rect class=\"heatmap-cell\" x=\"{F(x)}\" y=\"{F(y)}\" width=\"{F(cellSize)}\" height=\"{F(cellSize)}\" rx=\"1.5\" fill=\"{HeatmapColors[cell.Level]}\"/>");
            }
        }

        // Legend on the activity header row
        const double legendFontSize = 10;
        const double legendSquare = 8;
        const double legendGap = 2;
        var legendSquareWidth = HeatmapColors.Length * legendSquare + (HeatmapColors.Length - 1) * legendGap;
        var legendWidth = EstimateWidth("Less", legendFontSize) + 6 + legendSquareWidth + 6 + EstimateWidth("More", legendFontSize);
        var legendX = gridRight - legendWidth;
        AddText(builder, legendX, headerBaseline, "Less", Muted, legendFontSize);
        legendX += EstimateWidth("Less", legendFontSize) + 6;
        for (var index = 0; index < HeatmapColors.Length; index++)
        {
            builder.AppendLine(
                $"  <rect x=\"{F(legendX + index * (legendSquare + legendGap))}\" y=\"{F(headerBaseline - 8)}\" width=\"{F(legendSquare)}\" height=\"{F(legendSquare)}\" rx=\"1.5\" fill=\"{HeatmapColors[index]}\"/>");
        }

        legendX += legendSquareWidth + 6;
        AddText(builder, legendX, headerBaseline, "More", Muted, legendFontSize);

        DrawSurvival(builder, report, headerBaseline);
    }

    private static void DrawSurvival(StringBuilder builder, WrappedReport report, double headerBaseline)
    {
        const double x = 748;

        AddText(builder, x, headerBaseline, "Code survival", Accent, 15, bold: true);
        if (report.Survival is not { AddedLines: > 0 } survival)
        {
            AddText(builder, x, 302, "—", Primary, 36, bold: true);
            AddText(builder, x, 324, "Re-scan to analyze line history", Muted, 13);
            return;
        }

        AddText(builder, x, 302, $"{survival.RoundedPercentage}%", Primary, 36, bold: true);
        AddText(
            builder,
            x,
            324,
            $"{Number(survival.SurvivingLines)} of {Number(survival.AddedLines)} lines still in HEAD",
            Muted,
            13);
    }

    private static void DrawHighlights(StringBuilder builder, WrappedReport report)
    {
        const double labelX = 748;
        const double valueX = 910;
        const double headerBaseline = 392;
        const double firstRowBaseline = 424;
        const double rowHeight = 26;
        const int maxValueCharacters = 25;

        AddText(builder, labelX, headerBaseline, "Highlights", Accent, 15, bold: true);

        var topFile = report.TopFiles.FirstOrDefault();
        var topFramework = report.Frameworks.FirstOrDefault();
        var highlights = new (string Label, string Value)[]
        {
            ("Most-edited file", topFile is null
                ? "—"
                : $"{Path.GetFileName(topFile.Path)} ({topFile.Edits} edits)"),
            (".NET corner", report.ProjectCount == 0
                ? "—"
                : $"{Number(report.ProjectCount)} projects ({Number(report.TestProjectCount)} test)"),
            ("Top framework", topFramework is null
                ? "—"
                : $"{topFramework.Framework} ×{topFramework.Projects}"),
            ("Favourite hour", report.FavouriteHour is null ? "—" : FormatHour(report.FavouriteHour.Value)),
            ("Busiest day", report.BusiestDay is null
                ? "—"
                : $"{report.BusiestDay.Date:MMM d} · {Number(report.BusiestDay.Commits)} commits"),
        };

        for (var index = 0; index < highlights.Length; index++)
        {
            var baseline = firstRowBaseline + index * rowHeight;
            AddText(builder, labelX, baseline, highlights[index].Label, Muted, 14);
            AddText(builder, valueX, baseline, PathTools.Truncate(highlights[index].Value, maxValueCharacters), Primary, 15);
        }
    }

    private static void AddHairline(StringBuilder builder, double x1, double y1, double x2, double y2)
    {
        builder.AppendLine(
            $"  <line x1=\"{F(x1)}\" y1=\"{F(y1)}\" x2=\"{F(x2)}\" y2=\"{F(y2)}\" stroke=\"{Rule}\" stroke-width=\"1\"/>");
    }

    private static void AddText(
        StringBuilder builder,
        double x,
        double y,
        string text,
        string fill,
        double fontSize,
        bool bold = false,
        string? anchor = null)
    {
        if (text.Length == 0)
        {
            return;
        }

        var weight = bold ? " font-weight=\"700\"" : string.Empty;
        var anchorAttribute = anchor is null ? string.Empty : $" text-anchor=\"{anchor}\"";
        // Terminal cells have a fixed width. Locking each run to the cell grid
        // keeps mixed-colour segments aligned even if a viewer ignores the
        // embedded font and falls back to its own monospace family.
        var textLength = F(EstimateWidth(text, fontSize));
        builder.AppendLine(
            $"  <text x=\"{F(x)}\" y=\"{F(y)}\" fill=\"{fill}\" font-family=\"{FontStack}\" font-size=\"{F(fontSize)}\"{weight}{anchorAttribute} xml:space=\"preserve\" textLength=\"{textLength}\" lengthAdjust=\"spacingAndGlyphs\">{Escape(text)}</text>");
    }

    private static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string BuildEmbeddedFontStyles()
    {
        var regular = EncodeFont("DotnetWrapped.Fonts.CascadiaCode-Regular.woff2");
        var bold = EncodeFont("DotnetWrapped.Fonts.CascadiaCode-Bold.woff2");
        return $$"""
@font-face{font-family:'Cascadia Code';font-style:normal;font-weight:400;font-display:swap;src:url(data:font/woff2;base64,{{regular}}) format('woff2');}
@font-face{font-family:'Cascadia Code';font-style:normal;font-weight:700;font-display:swap;src:url(data:font/woff2;base64,{{bold}}) format('woff2');}
""";
    }

    private static string EncodeFont(string resourceName)
    {
        using var stream = typeof(SvgCardRenderer).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded font resource '{resourceName}' was not found.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Convert.ToBase64String(buffer.ToArray());
    }

    private static double EstimateWidth(string text, double fontSize) =>
        text.Length * fontSize * MonospaceCharRatio;

    private static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

    public static string FormatHour(int hour) =>
        string.Create(CultureInfo.InvariantCulture, $"{hour:00}:00–{(hour + 1) % 24:00}:00");

    private static string Escape(string value) =>
        SecurityElement.Escape(value) ?? string.Empty;
}
