using DotnetWrapped.Cli;
using DotnetWrapped.Data;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DotnetWrapped.Tests;

public sealed class ScanCommandTests
{
    [Fact]
    public async Task Rescan_DoesNotDuplicateCommits_AndKeepsScopedDatabaseConsistent()
    {
        using var workspace = new TestWorkspace();
        var repository = workspace.CreateRepository("repeat", "repeat@example.com");
        repository.WriteFile("README.md", "# Repeat\n");
        repository.Commit("First", "2026-01-10T10:00:00+00:00");

        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        Assert.Equal(0, (await TestCli.RunAsync(provider, "scan", repository.Path, "--author", "repeat@example.com")).ExitCode);
        Assert.Equal(0, (await TestCli.RunAsync(provider, "scan", repository.Path, "--author", "repeat@example.com")).ExitCode);

        using var scope = provider.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<WrappedDbContext>();
        Assert.Equal(1, await database.Repositories.CountAsync());
        Assert.Equal(1, await database.Commits.CountAsync());
    }

    [Fact]
    public async Task Scan_WithDifferentPathCasing_DoesNotCreateDuplicateRepository()
    {
        using var workspace = new TestWorkspace();
        var repository = workspace.CreateRepository("CaseRepo", "case@example.com");
        repository.WriteFile("README.md", "# Case\n");
        repository.Commit("Initial", "2026-02-01T12:00:00+00:00");

        // On case-sensitive filesystems the lowercased path does not exist.
        var alternatePath = repository.Path.ToLowerInvariant();
        if (!Directory.Exists(alternatePath))
        {
            return;
        }

        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        Assert.Equal(0, (await TestCli.RunAsync(provider, "scan", alternatePath, "--author", "case@example.com")).ExitCode);
        Assert.Equal(0, (await TestCli.RunAsync(provider, "scan", repository.Path, "--author", "case@example.com")).ExitCode);

        using var scope = provider.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<WrappedDbContext>();
        Assert.Equal(1, await database.Repositories.CountAsync());
        Assert.Equal(1, await database.Commits.CountAsync());
    }

    [Fact]
    public async Task Scan_WithInvalidFolder_ReturnsFailure()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);
        var missingFolder = Path.Combine(workspace.RootPath, "does-not-exist");

        var result = await TestCli.RunAsync(provider, "scan", missingFolder);

        Assert.Equal((int)DotnetWrappedExitCode.Failure, result.ExitCode);
        Assert.Contains("Folder not found", result.Error);
    }

    [Fact]
    public async Task Scan_WithInvalidMaxDepth_ReturnsFailure()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var result = await TestCli.RunAsync(provider, "scan", workspace.RootPath, "--max-depth", "0");

        Assert.Equal((int)DotnetWrappedExitCode.Failure, result.ExitCode);
        Assert.Contains("--max-depth must be between 1 and 12", result.Error);
    }

    [Fact]
    public async Task Scan_Sha256Repository_IndexesFullCommitHash()
    {
        using var workspace = new TestWorkspace();
        var repository = workspace.TryCreateRepository("sha-repo", "sha@example.com", "sha256");
        if (repository is null)
        {
            return; // Git build without SHA-256 repository support.
        }

        repository.WriteFile("README.md", "# SHA-256\n");
        repository.Commit("SHA-256 commit", "2026-04-01T10:00:00+00:00");
        Assert.Equal("sha256", TestWorkspace.ObjectFormat(repository));

        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var scan = await TestCli.RunAsync(provider, "scan", repository.Path, "--author", "sha@example.com");
        Assert.Equal((int)DotnetWrappedExitCode.Success, scan.ExitCode);
        Assert.Contains("Scan complete", scan.Output);

        using var scope = provider.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<WrappedDbContext>();
        var commit = await database.Commits.SingleAsync();

        Assert.Equal(TestWorkspace.HeadSha(repository), commit.Sha);
        Assert.Equal(64, commit.Sha.Length);
    }
}
