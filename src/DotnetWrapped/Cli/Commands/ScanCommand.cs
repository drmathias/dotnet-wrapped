using System.Globalization;

using AnyCli.Commands.Execution;
using AnyCli.Help;
using AnyCli.Parameters.Arguments;
using AnyCli.Parameters.Options;
using AnyCli.SpectreConsole;

using DotnetWrapped.Data;
using DotnetWrapped.Resources;
using DotnetWrapped.Services;

using Microsoft.EntityFrameworkCore;

using Spectre.Console;

namespace DotnetWrapped.Cli;

public sealed partial class ScanCommand(
    GitIndexer indexer,
    WrappedDbContext database,
    DotnetWrappedOptions options) : IAsyncCommand<ScanCommand.Parameters, DotnetWrappedExitCode>
{
    public sealed partial record Parameters
    {
        [OptionalArgument(0)]
        [HelpDescription(ResourceKey = nameof(HelpDescriptions.ScanPathDescription))]
        public string? Path { get; init; }

        [Option("--max-depth", "-d")]
        [HelpDescription(ResourceKey = nameof(HelpDescriptions.ScanMaxDepthDescription))]
        public int MaxDepth { get; init; } = 4;

        [Option("--author", "-a")]
        [HelpDescription(ResourceKey = nameof(HelpDescriptions.ScanAuthorsDescription))]
        public string[] Authors { get; init; } = [];

        [Option("--exclude", "-x")]
        [HelpDescription(ResourceKey = nameof(HelpDescriptions.ScanExcludesDescription))]
        public string[] Excludes { get; init; } = [];

        [Option("--full")]
        [HelpDescription(ResourceKey = nameof(HelpDescriptions.ScanFullDescription))]
        public bool Full { get; init; }
    }

    public async Task<DotnetWrappedExitCode> ExecuteAsync(
        CommandContext context,
        Parameters parameters,
        CancellationToken cancellationToken)
    {
        var output = context.GetAnsiConsole(WritingTo.Output);
        var error = context.GetAnsiConsole(WritingTo.Error);

        if (parameters.MaxDepth < 1 || parameters.MaxDepth > 12)
        {
            error.MarkupLine($"[{WrappedPalette.Negative}]--max-depth must be between 1 and 12.[/]");
            return DotnetWrappedExitCode.Failure;
        }

        var root = Path.GetFullPath(PathTools.ExpandHome(parameters.Path ?? Directory.GetCurrentDirectory()));
        if (!Directory.Exists(root))
        {
            error.MarkupLineInterpolated($"[{WrappedPalette.Negative}]Folder not found:[/] {Markup.Escape(root)}");
            return DotnetWrappedExitCode.Failure;
        }

        try
        {
            await DatabaseSchema.EnsureCreatedAsync(database, cancellationToken);

            ScanSummary? summary = null;
            await output.Status()
                .Spinner(Spinner.Known.Dots)
                .SpinnerStyle(new Style(Color.FromHex(WrappedPalette.Accent)))
                .StartAsync($"[{WrappedPalette.Accent}]Scanning[/] {Markup.Escape(PathTools.CompactHome(root))}", async statusContext =>
                {
                    summary = await indexer.ScanAsync(
                        root,
                        new ScanOptions(parameters.MaxDepth, parameters.Authors, parameters.Excludes, parameters.Full),
                        progress =>
                        {
                            statusContext.Status(
                                $"[{WrappedPalette.Accent}]Scanning[/] {progress.Completed}/{progress.Total} · {Markup.Escape(PathTools.Truncate(progress.CurrentRepository, 40))}");
                        },
                        cancellationToken);
                });

            if (summary is null || summary.Repositories == 0)
            {
                error.MarkupLineInterpolated($"[{WrappedPalette.Negative}]No git repositories found under[/] {Markup.Escape(PathTools.CompactHome(root))}");
                error.MarkupLine($"[{WrappedPalette.Muted}]Try passing a different folder or increasing --max-depth.[/]");
                return DotnetWrappedExitCode.Failure;
            }

            var grid = new Grid()
                .AddColumn()
                .AddColumn()
                .AddColumn()
                .AddColumn();

            grid.AddRow(
                $"[{WrappedPalette.Muted}]Repositories scanned[/]\n[bold {WrappedPalette.Primary}]{summary.Repositories}[/]",
                $"[{WrappedPalette.Muted}]New commits[/]\n[bold {WrappedPalette.Positive}]+{summary.NewCommits.ToString("N0", CultureInfo.InvariantCulture)}[/]",
                $"[{WrappedPalette.Muted}]Indexed commits[/]\n[bold {WrappedPalette.Primary}]{summary.IndexedCommits.ToString("N0", CultureInfo.InvariantCulture)}[/]",
                $"[{WrappedPalette.Muted}]New file changes[/]\n[bold {WrappedPalette.Primary}]+{summary.NewFileChanges.ToString("N0", CultureInfo.InvariantCulture)}[/]");

            grid.AddRow(
                $"[{WrappedPalette.Muted}].NET projects seen[/]\n[bold {WrappedPalette.Primary}]{summary.Projects.ToString("N0", CultureInfo.InvariantCulture)}[/]",
                $"[{WrappedPalette.Muted}]Database[/]\n[{WrappedPalette.Primary}]{Markup.Escape(PathTools.CompactHome(options.DatabasePath))}[/]",
                string.Empty,
                string.Empty);

            output.Write(new Panel(grid)
                .Header($"[bold {WrappedPalette.Accent}]Scan complete[/]")
                .Border(BoxBorder.Rounded)
                .BorderStyle(new Style(Color.FromHex(WrappedPalette.Rule)))
                .Expand());

            if (summary.Warnings.Count > 0)
            {
                error.MarkupLineInterpolated($"[{WrappedPalette.Negative}]{summary.Warnings.Count} repo(s) had warnings:[/]");
                foreach (var warning in summary.Warnings)
                {
                    error.MarkupLineInterpolated($"[{WrappedPalette.Negative}]  •[/] {Markup.Escape(warning)}");
                }
            }

            output.MarkupLine($"[{WrappedPalette.Muted}]Next: [{WrappedPalette.Primary}]dotnet wrapped --year " + DateTime.Now.Year + $"[/] or [{WrappedPalette.Primary}]dotnet wrapped repos[/][/]");
            return DotnetWrappedExitCode.Success;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            error.MarkupLineInterpolated($"[{WrappedPalette.Negative}]Scan failed:[/] {Markup.Escape(exception.Message)}");
            return DotnetWrappedExitCode.Failure;
        }
    }
}
