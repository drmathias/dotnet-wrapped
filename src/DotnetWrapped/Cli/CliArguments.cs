namespace DotnetWrapped.Cli;

public static class CliArguments
{
    /// <summary>
    /// Makes `dotnet wrapped` a shortcut for the `show` report. Arguments that
    /// start with an option (for example `--year 2026`) are routed to the
    /// `show` command; explicit subcommands such as `scan`, `card`, `repos`,
    /// and `show` are passed through unchanged.
    /// </summary>
    public static string[] Normalize(string[] arguments)
    {
        if (arguments.Length == 0)
        {
            return ["show"];
        }

        var first = arguments[0];
        if (first.StartsWith('-')
            && first is not ("-h" or "--help" or "-v" or "--version"))
        {
            return ["show", .. arguments];
        }

        return arguments;
    }
}
