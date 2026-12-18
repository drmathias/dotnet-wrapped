namespace DotnetWrapped.Data.Entities;

public sealed class Repository
{
    public int Id { get; init; }

    public required string Path { get; init; }

    public required string Name { get; init; }

    public string? GitEmail { get; set; }

    public DateTime LastScannedAtUtc { get; set; }

    public List<Commit> Commits { get; init; } = [];

    public List<DotnetProject> Projects { get; init; } = [];
}
