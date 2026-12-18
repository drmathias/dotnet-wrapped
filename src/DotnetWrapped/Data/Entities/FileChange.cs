namespace DotnetWrapped.Data.Entities;

public sealed class FileChange
{
    public int Id { get; init; }

    public int CommitId { get; init; }

    public Commit Commit { get; init; } = null!;

    public required string Path { get; init; }

    public int Additions { get; init; }

    public int Deletions { get; init; }
}
