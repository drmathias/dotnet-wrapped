using DotnetWrapped.Cli;

namespace DotnetWrapped.Tests;

public sealed class ShowCommandTests
{
    [Fact]
    public async Task Show_WithRepositoryFilter_OnlyIncludesMatchingRepository()
    {
        using var workspace = new TestWorkspace();
        var alpha = workspace.CreateRepository("alpha", "alpha@example.com");
        alpha.WriteFile("README.md", "# Alpha\n");
        alpha.Commit("Alpha commit", "2026-03-01T10:00:00+00:00");

        var beta = workspace.CreateRepository("beta", "beta@example.com");
        beta.WriteFile("README.md", "# Beta\n");
        beta.Commit("Beta commit", "2026-03-02T10:00:00+00:00");

        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);
        var scan = await TestCli.RunAsync(provider, "scan", workspace.RootPath);
        Assert.Equal(0, scan.ExitCode);

        var all = await TestCli.RunAsync(provider, "show", "--year", "2026");
        Assert.Equal(0, all.ExitCode);
        Assert.Contains("alpha", all.Output);
        Assert.Contains("beta", all.Output);

        var filtered = await TestCli.RunAsync(provider, "show", "--year", "2026", "--repo", "alpha");
        Assert.Equal(0, filtered.ExitCode);
        Assert.Contains("alpha", filtered.Output);
        Assert.DoesNotContain("beta", filtered.Output);
    }

    [Fact]
    public async Task Show_WithAuthorFilter_OnlyIncludesMatchingAuthor()
    {
        using var workspace = new TestWorkspace();
        var repository = workspace.CreateRepository("authors", "owner@example.com");
        repository.WriteFile("alice.txt", "1\n2\n");
        repository.Commit("Alice's commit", "2026-03-01T10:00:00+00:00", authorEmail: "alice@example.com", authorName: "Alice");
        repository.WriteFile("bob.txt", "1\n2\n3\n4\n5\n");
        repository.Commit("Bob's commit", "2026-03-02T10:00:00+00:00", authorEmail: "bob@example.com", authorName: "Bob");

        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);
        var scan = await TestCli.RunAsync(
            provider,
            "scan",
            repository.Path,
            "--author",
            "alice@example.com",
            "--author",
            "bob@example.com");
        Assert.Equal(0, scan.ExitCode);

        var all = await TestCli.RunAsync(provider, "show", "--year", "2026");
        Assert.Equal(0, all.ExitCode);
        Assert.Contains("+7", all.Output);

        var alice = await TestCli.RunAsync(provider, "show", "--year", "2026", "--author", "alice@example.com");
        Assert.Equal(0, alice.ExitCode);
        Assert.Contains("+2", alice.Output);
        Assert.DoesNotContain("+5", alice.Output);
        Assert.DoesNotContain("+7", alice.Output);

        var bob = await TestCli.RunAsync(provider, "show", "--year", "2026", "--author", "bob@example.com");
        Assert.Equal(0, bob.ExitCode);
        Assert.Contains("+5", bob.Output);
        Assert.DoesNotContain("+2", bob.Output);
        Assert.DoesNotContain("+7", bob.Output);
    }

    [Fact]
    public async Task Show_WithAllTime_IncludesCommitsOutsideSelectedYear()
    {
        using var workspace = new TestWorkspace();
        var repository = workspace.CreateRepository("alltime", "time@example.com");
        repository.WriteFile("last-year.txt", "1\n2\n3\n");
        repository.Commit("Last year", "2025-12-31T10:00:00+00:00");
        repository.WriteFile("this-year.txt", "1\n2\n3\n4\n");
        repository.Commit("This year", "2026-01-01T10:00:00+00:00");

        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);
        Assert.Equal(0, (await TestCli.RunAsync(provider, "scan", repository.Path, "--author", "time@example.com")).ExitCode);

        var year = await TestCli.RunAsync(provider, "show", "--year", "2026");
        Assert.Equal(0, year.ExitCode);
        Assert.Contains("Your 2026 in code", year.Output);
        Assert.Contains("+4", year.Output);
        Assert.DoesNotContain("+7", year.Output);

        var allTime = await TestCli.RunAsync(provider, "show", "--all-time");
        Assert.Equal(0, allTime.ExitCode);
        Assert.Contains("Your all-time code", allTime.Output);
        Assert.Contains("+7", allTime.Output);
        Assert.DoesNotContain("Your 2026 in code", allTime.Output);
    }

    [Fact]
    public async Task Show_WithNoMatchingYear_PrintsNoCommitsMessage()
    {
        using var workspace = new TestWorkspace();
        var repository = workspace.CreateRepository("noyear", "noyear@example.com");
        repository.WriteFile("README.md", "# No year\n");
        repository.Commit("Only 2026", "2026-05-01T10:00:00+00:00");

        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);
        Assert.Equal(0, (await TestCli.RunAsync(provider, "scan", repository.Path, "--author", "noyear@example.com")).ExitCode);

        var result = await TestCli.RunAsync(provider, "show", "--year", "2025");

        Assert.Equal((int)DotnetWrappedExitCode.Success, result.ExitCode);
        Assert.Contains("Your 2025 in code", result.Output);
        Assert.Contains("No commits found for this period.", result.Output);
        Assert.Contains("dotnet wrapped scan", result.Output);
    }

    [Fact]
    public async Task Show_WithEmptyIndex_PrintsNoCommitsAndScanGuidance()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var result = await TestCli.RunAsync(provider, "show", "--year", "2026");

        Assert.Equal((int)DotnetWrappedExitCode.Success, result.ExitCode);
        Assert.Contains("No commits found for this period.", result.Output);
        Assert.Contains("dotnet wrapped scan", result.Output);
    }

    [Fact]
    public async Task Show_WithInvalidYear_ReturnsFailure()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var result = await TestCli.RunAsync(provider, "show", "--year", "1999");

        Assert.Equal((int)DotnetWrappedExitCode.Failure, result.ExitCode);
        Assert.Contains("--year must be between 2000 and 2100", result.Error);
    }
}
