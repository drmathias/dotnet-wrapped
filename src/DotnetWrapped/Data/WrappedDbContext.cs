using DotnetWrapped.Data.Entities;

using Microsoft.EntityFrameworkCore;

namespace DotnetWrapped.Data;

public sealed class WrappedDbContext(DbContextOptions<WrappedDbContext> options) : DbContext(options)
{
    public DbSet<Repository> Repositories => Set<Repository>();

    public DbSet<Commit> Commits => Set<Commit>();

    public DbSet<FileChange> FileChanges => Set<FileChange>();

    public DbSet<DotnetProject> DotnetProjects => Set<DotnetProject>();

    public DbSet<SurvivalSnapshot> SurvivalSnapshots => Set<SurvivalSnapshot>();

    public DbSet<FileBlame> FileBlames => Set<FileBlame>();

    public DbSet<FileBlameLine> FileBlameLines => Set<FileBlameLine>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Repository>(entity =>
        {
            entity.HasKey(repository => repository.Id);
            entity.Property(repository => repository.Path).HasMaxLength(2048).IsRequired();
            entity.Property(repository => repository.Name).HasMaxLength(512).IsRequired();
            entity.Property(repository => repository.GitEmail).HasMaxLength(512);
            entity.HasIndex(repository => repository.Path).IsUnique();
        });

        modelBuilder.Entity<Commit>(entity =>
        {
            entity.HasKey(commit => commit.Id);
            entity.Property(commit => commit.Sha).HasMaxLength(64).IsRequired();
            entity.Property(commit => commit.AuthorName).HasMaxLength(512).IsRequired();
            entity.Property(commit => commit.AuthorEmail).HasMaxLength(512).IsRequired();
            entity.Property(commit => commit.Subject).HasMaxLength(2048).IsRequired();
            entity.HasIndex(commit => new { commit.RepositoryId, commit.Sha }).IsUnique();
            entity.HasIndex(commit => commit.AuthoredAtUtc);
            entity.HasIndex(commit => commit.AuthorEmail);
            entity.HasOne(commit => commit.Repository)
                .WithMany(repository => repository.Commits)
                .HasForeignKey(commit => commit.RepositoryId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FileChange>(entity =>
        {
            entity.HasKey(change => change.Id);
            entity.Property(change => change.Path).HasMaxLength(2048).IsRequired();
            entity.HasIndex(change => change.Path);
            entity.HasOne(change => change.Commit)
                .WithMany(commit => commit.FileChanges)
                .HasForeignKey(change => change.CommitId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DotnetProject>(entity =>
        {
            entity.HasKey(project => project.Id);
            entity.Property(project => project.Name).HasMaxLength(512).IsRequired();
            entity.Property(project => project.RelativePath).HasMaxLength(2048).IsRequired();
            entity.Property(project => project.TargetFrameworks).HasMaxLength(512).IsRequired();
            entity.HasIndex(project => new { project.RepositoryId, project.RelativePath }).IsUnique();
            entity.HasOne(project => project.Repository)
                .WithMany(repository => repository.Projects)
                .HasForeignKey(project => project.RepositoryId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SurvivalSnapshot>(entity =>
        {
            entity.HasKey(snapshot => snapshot.RepositoryId);
            entity.Property(snapshot => snapshot.HeadSha).HasMaxLength(64).IsRequired();
            entity.HasOne(snapshot => snapshot.Repository)
                .WithOne()
                .HasForeignKey<SurvivalSnapshot>(snapshot => snapshot.RepositoryId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FileBlame>(entity =>
        {
            entity.HasKey(blame => blame.Id);
            entity.Property(blame => blame.Path).HasMaxLength(2048).IsRequired();
            entity.Property(blame => blame.BlobSha).HasMaxLength(64).IsRequired();
            entity.HasIndex(blame => new { blame.RepositoryId, blame.Path, blame.BlobSha }).IsUnique();
            entity.HasOne(blame => blame.Repository)
                .WithMany()
                .HasForeignKey(blame => blame.RepositoryId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FileBlameLine>(entity =>
        {
            entity.HasKey(line => line.Id);
            entity.Property(line => line.CommitSha).HasMaxLength(64).IsRequired();
            entity.HasIndex(line => line.CommitSha);
            entity.HasOne(line => line.FileBlame)
                .WithMany(blame => blame.Lines)
                .HasForeignKey(line => line.FileBlameId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
