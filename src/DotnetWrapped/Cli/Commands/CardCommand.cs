using System.Globalization;
using System.Text;

using AnyCli.Commands.Execution;
using AnyCli.Help;
using AnyCli.Parameters.Options;
using AnyCli.SpectreConsole;

using DotnetWrapped.Data;
using DotnetWrapped.Resources;
using DotnetWrapped.Services;

using Microsoft.EntityFrameworkCore;

using Spectre.Console;

namespace DotnetWrapped.Cli;

public sealed partial class CardCommand(
    ReportBuilder reports,
    WrappedDbContext database,
    TimeProvider clock) : IAsyncCommand<CardCommand.Parameters, DotnetWrappedExitCode>
{
    public sealed partial record Parameters
    {
        [Option("--year", "-y")]
        [HelpDescription(ResourceKey = nameof(HelpDescriptions.ReportYearDescription))]
        public int Year { get; init; }

        [Option("--all-time")]
        [HelpDescription(ResourceKey = nameof(HelpDescriptions.ReportAllTimeDescription))]
        public bool AllTime { get; init; }

        [Option("--author", "-a")]
        [HelpDescription(ResourceKey = nameof(HelpDescriptions.ReportAuthorDescription))]
        public string[] Authors { get; init; } = [];

        [Option("--repo", "-r")]
        [HelpDescription(ResourceKey = nameof(HelpDescriptions.ReportRepositoryDescription))]
        public string? Repository { get; init; }

        [Option("--out", "-o")]
        [HelpDescription(ResourceKey = nameof(HelpDescriptions.CardOutputDescription))]
        public string Output { get; init; } = "";
    }

    public async Task<DotnetWrappedExitCode> ExecuteAsync(
        CommandContext context,
        Parameters parameters,
        CancellationToken cancellationToken)
    {
        var output = context.GetAnsiConsole(WritingTo.Output);
        var error = context.GetAnsiConsole(WritingTo.Error);

        var request = ReportRequestFactory.TryCreate(
            parameters.Year,
            parameters.AllTime,
            parameters.Authors,
            parameters.Repository,
            clock,
            error);

        if (request is null)
        {
            return DotnetWrappedExitCode.Failure;
        }

        try
        {
            await DatabaseSchema.EnsureCreatedAsync(database, cancellationToken);
            var report = await reports.BuildAsync(request, cancellationToken);

            if (report.CommitCount == 0)
            {
                error.MarkupLine($"[{WrappedPalette.Negative}]No commits found for that period, so there is nothing to put on a card.[/]");
                return DotnetWrappedExitCode.Failure;
            }

            var defaultName = report.Year is null ? "dotnetwrapped-all-time.svg" : $"dotnetwrapped-{report.Year}.svg";
            var outputPath = Path.GetFullPath(PathTools.ExpandHome(
                string.IsNullOrWhiteSpace(parameters.Output) ? defaultName : parameters.Output));
            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var svg = SvgCardRenderer.Render(report);
            await File.WriteAllTextAsync(outputPath, svg, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken);

            output.MarkupLineInterpolated($"[{WrappedPalette.Positive}]Wrote[/] [{WrappedPalette.Primary}]{Markup.Escape(PathTools.CompactHome(outputPath))}[/]");
            output.MarkupLine($"[{WrappedPalette.Muted}]{report.CommitCount.ToString("N0", CultureInfo.InvariantCulture)} commits · {report.ActiveRepositoryCount} repos · {report.ActiveDays} active days[/]");
            return DotnetWrappedExitCode.Success;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            error.MarkupLineInterpolated($"[{WrappedPalette.Negative}]Could not write the card:[/] {Markup.Escape(exception.Message)}");
            return DotnetWrappedExitCode.Failure;
        }
    }
}
