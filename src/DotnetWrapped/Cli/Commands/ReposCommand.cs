using System.Globalization;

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

public sealed partial class ReposCommand(
    WrappedDbContext database) : IAsyncCommand<ReposCommand.Parameters, DotnetWrappedExitCode>
{
    public sealed partial record Parameters
    {
        [Option("--full-paths", "-p")]
        [HelpDescription(ResourceKey = nameof(HelpDescriptions.ReposFullPathsDescription))]
        public bool FullPaths { get; init; }
    }

    public async Task<DotnetWrappedExitCode> ExecuteAsync(
        CommandContext context,
        Parameters parameters,
        CancellationToken cancellationToken)
    {
        var output = context.GetAnsiConsole(WritingTo.Output);
        var error = context.GetAnsiConsole(WritingTo.Error);

        try
        {
            await database.Database.EnsureCreatedAsync(cancellationToken);

            var repositories = await database.Repositories
                .AsNoTracking()
                .OrderBy(repository => repository.Name)
                .Select(repository => new
                {
                    repository.Name,
                    repository.Path,
                    Commits = repository.Commits.Count,
                    Projects = repository.Projects.Count,
                    repository.LastScannedAtUtc,
                })
                .ToListAsync(cancellationToken);

            if (repositories.Count == 0)
            {
                output.MarkupLine("[yellow]No repositories indexed yet.[/]");
                output.MarkupLine("[grey]Run [white]dotnet wrapped scan <folder>[/] to build the index.[/]");
                return DotnetWrappedExitCode.Success;
            }

            var table = new Table()
                .Border(TableBorder.Rounded)
                .BorderStyle(new Style(Color.Grey))
                .AddColumn("Repository")
                .AddColumn(new TableColumn("Commits").RightAligned())
                .AddColumn(new TableColumn("Projects").RightAligned())
                .AddColumn("Last scanned");

            foreach (var repository in repositories)
            {
                var displayPath = parameters.FullPaths
                    ? repository.Path
                    : PathTools.CompactHome(repository.Path);
                table.AddRow(
                    $"[bold]{Markup.Escape(repository.Name)}[/]\n[grey]{Markup.Escape(PathTools.Truncate(displayPath, 44))}[/]",
                    repository.Commits.ToString("N0", CultureInfo.InvariantCulture),
                    repository.Projects == 0 ? "[grey]0[/]" : repository.Projects.ToString("N0", CultureInfo.InvariantCulture),
                    $"[grey]{repository.LastScannedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}[/]");
            }

            output.Write(table);
            output.MarkupLineInterpolated($"[grey]{repositories.Count} repositories · {repositories.Sum(repository => repository.Commits).ToString("N0", CultureInfo.InvariantCulture)} indexed commits · {repositories.Sum(repository => repository.Projects).ToString("N0", CultureInfo.InvariantCulture)} .NET projects[/]");
            return DotnetWrappedExitCode.Success;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            error.MarkupLineInterpolated($"[red]Could not list repositories:[/] {Markup.Escape(exception.Message)}");
            return DotnetWrappedExitCode.Failure;
        }
    }
}
