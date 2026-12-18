using DotnetWrapped.Cli;

namespace DotnetWrapped.Tests;

public sealed class CardCommandTests
{
    [Fact]
    public async Task Card_WithNoCommits_ReturnsFailureWithoutWritingFile()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);
        var cardPath = Path.Combine(workspace.RootPath, "empty-card.svg");

        var result = await TestCli.RunAsync(provider, "card", "--year", "2026", "--out", cardPath);

        Assert.Equal((int)DotnetWrappedExitCode.Failure, result.ExitCode);
        Assert.Contains("No commits found for that period", result.Error);
        Assert.False(File.Exists(cardPath));
    }
}
