using AnyCli.SpectreConsole.Testing;

using DotnetWrapped.Cli;

namespace DotnetWrapped.Tests;

public sealed class CliContractTests
{
    [Fact]
    public void NormalizeArguments_RoutesDefaultAndOptionsToShow()
    {
        Assert.Equal(["show"], CliArguments.Normalize([]));
        Assert.Equal(["show", "--year", "2026"], CliArguments.Normalize(["--year", "2026"]));
        Assert.Equal(["show", "--all-time"], CliArguments.Normalize(["--all-time"]));
        Assert.Equal(["--help"], CliArguments.Normalize(["--help"]));
        Assert.Equal(["--version"], CliArguments.Normalize(["--version"]));
        Assert.Equal(["scan", "."], CliArguments.Normalize(["scan", "."]));
        Assert.Equal(["card", "--year", "2026"], CliArguments.Normalize(["card", "--year", "2026"]));
        Assert.Equal(["show", "--year", "2026"], CliArguments.Normalize(["show", "--year", "2026"]));
    }

    [Fact]
    public async Task UnknownOption_ReturnsCommandLineError()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var result = await TestCli.RunAsync(provider, "show", "--not-a-real-option");

        Assert.Equal((int)DotnetWrappedExitCode.CommandLineError, result.ExitCode);
        Assert.Contains("not-a-real-option", result.Error);
    }

    [Fact]
    public async Task Version_ComesFromGeneratedBuildInfoAndMatchesCliOutput()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var result = await TestCli.RunAsync(provider, "--version");

        Assert.Equal(0, result.ExitCode);
        Assert.Matches(@"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$", global::BuildInfo.Version);
        Assert.Equal(global::BuildInfo.Version, result.Output.Trim());
    }

    [Fact]
    public void ExitCodes_HaveStableProcessValues()
    {
        Assert.Equal(0, (int)DotnetWrappedExitCode.Success);
        Assert.Equal(1, (int)DotnetWrappedExitCode.Failure);
        Assert.Equal(2, (int)DotnetWrappedExitCode.CommandLineError);
        Assert.Equal(130, (int)DotnetWrappedExitCode.Cancelled);
    }

    [Fact]
    public async Task Run_WithCancelledToken_ThrowsOperationCanceledException()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);
        using var harness = new SpectreCliTestHarness { FailOnInputRead = true };
        var app = DotnetWrappedApp.Create(provider, harness.SpectreOptions);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => harness.RunAsync(app, ["show", "--year", "2026"], cancellation.Token));
    }
}
