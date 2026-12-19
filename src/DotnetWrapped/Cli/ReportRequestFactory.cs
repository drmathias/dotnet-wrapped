using DotnetWrapped.Services;

using Spectre.Console;

namespace DotnetWrapped.Cli;

internal static class ReportRequestFactory
{
    public static ReportRequest? TryCreate(
        int year,
        bool allTime,
        string[] authors,
        string? repository,
        TimeProvider clock,
        IAnsiConsole error)
    {
        if (!allTime)
        {
            if (year == 0)
            {
                year = clock.GetLocalNow().Year;
            }

            if (year < 2000 || year > 2100)
            {
                error.MarkupLine($"[{WrappedPalette.Negative}]--year must be between 2000 and 2100, or use --all-time.[/]");
                return null;
            }
        }

        return new ReportRequest(
            allTime ? null : year,
            allTime,
            authors ?? [],
            string.IsNullOrWhiteSpace(repository) ? null : repository.Trim());
    }
}
