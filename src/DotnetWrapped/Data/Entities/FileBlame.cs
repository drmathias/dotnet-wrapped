namespace DotnetWrapped.Data.Entities;

public sealed class FileBlame
{
    public int Id { get; init; }

    public int RepositoryId { get; init; }

    public Repository Repository { get; init; } = null!;

    public required string Path { get; init; }

    public required string BlobSha { get; init; }

    public List<FileBlameLine> Lines { get; init; } = [];
}
