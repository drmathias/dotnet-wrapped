using AnyCli.Help;
using AnyCli.SpectreConsole;

using Spectre.Console;

namespace DotnetWrapped.Cli;

internal sealed class WrappedHelpRenderer : IHelpRenderer
{
    private const string AnyCliUrl = "https://drmathias.github.io/anycli/";
    private const string AccentColor = "#4f9cf9";

    private readonly SpectreHelpRenderer _inner;

    public WrappedHelpRenderer(HelpRendererContext context)
        : this(new SpectreHelpRenderer(
            context.TextProvider,
            context.ValueFormatter,
            new SpectreHelpOptions()))
    {
    }

    private WrappedHelpRenderer(SpectreHelpRenderer inner)
    {
        _inner = inner;
    }

    public async ValueTask WriteRootHelpAsync(RootHelpContext context, CancellationToken cancellationToken)
    {
        var console = SpectreConsoleAdapter.GetAnsiConsole(context, WritingTo.Output);

        console.Write(new FigletText("dotnet wrapped").Color(Color.FromHex(AccentColor)));
        console.WriteLine();
        console.MarkupLine($"Your local Git history as a year-in-code report and shareable card. Built with [link={AnyCliUrl}]AnyCLI[/].");
        console.WriteLine();

        await _inner.WriteRootHelpAsync(context, cancellationToken);

        console.WriteLine();
    }

    public ValueTask WriteCommandHelpAsync(CommandHelpContext context, CancellationToken cancellationToken) =>
        _inner.WriteCommandHelpAsync(context, cancellationToken);
}
