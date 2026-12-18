namespace DotnetWrapped.Data.Entities;

public sealed class DotnetProject
{
    public int Id { get; init; }

    public int RepositoryId { get; init; }

    public Repository Repository { get; init; } = null!;

    public required string Name { get; init; }

    public required string RelativePath { get; init; }

    public required string TargetFrameworks { get; init; }

    public bool IsTestProject { get; init; }
}
