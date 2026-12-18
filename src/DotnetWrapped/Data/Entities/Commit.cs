namespace DotnetWrapped.Data.Entities;

public sealed class Commit
{
    public int Id { get; init; }

    public int RepositoryId { get; init; }

    public Repository Repository { get; init; } = null!;

    public required string Sha { get; init; }

    public required string AuthorName { get; init; }

    public required string AuthorEmail { get; init; }

    public DateTime AuthoredAtUtc { get; init; }

    public int UtcOffsetMinutes { get; init; }

    public required string Subject { get; init; }

    public int Additions { get; init; }

    public int Deletions { get; init; }

    public List<FileChange> FileChanges { get; init; } = [];
}
