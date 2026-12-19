namespace DotnetWrapped.Data.Entities;

public sealed class SurvivalSnapshot
{
    public int RepositoryId { get; init; }

    public Repository Repository { get; init; } = null!;

    public required string HeadSha { get; set; }

    public DateTime AnalyzedAtUtc { get; set; }
}
