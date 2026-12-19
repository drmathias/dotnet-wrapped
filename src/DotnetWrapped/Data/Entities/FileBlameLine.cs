namespace DotnetWrapped.Data.Entities;

public sealed class FileBlameLine
{
    public int Id { get; init; }

    public int FileBlameId { get; init; }

    public FileBlame FileBlame { get; init; } = null!;

    public required string CommitSha { get; init; }

    public int Lines { get; init; }
}
