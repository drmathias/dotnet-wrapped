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

public sealed partial class ShowCommand(
    ReportBuilder reports,
    WrappedDbContext database,
    TimeProvider clock) : IAsyncCommand<ShowCommand.Parameters, DotnetWrappedExitCode>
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
            WrappedReportRenderer.Render(output, report);
            return DotnetWrappedExitCode.Success;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            error.MarkupLineInterpolated($"[{WrappedPalette.Negative}]Could not build the report:[/] {Markup.Escape(exception.Message)}");
            return DotnetWrappedExitCode.Failure;
        }
    }
}
