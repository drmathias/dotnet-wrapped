using DotnetWrapped.Cli;

namespace DotnetWrapped.Tests;

public sealed class EndToEndTests
{
    [Fact]
    public async Task Scan_ThenShowAndCard_PersistsIndexAcrossRuns()
    {
        using var workspace = new TestWorkspace();
        var repository = workspace.CreateRepository("demo", "test@example.com");
        repository.WriteFile("src/Demo.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
        repository.WriteFile("tests/Demo.Tests/Demo.Tests.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject></PropertyGroup></Project>");
        repository.WriteFile("src/Class1.cs", "public sealed class Class1 {}\n");
        repository.Commit("Initial demo", "2026-03-04T22:15:00+00:00");

        repository.WriteFile("src/Class1.cs", "public sealed class Class1 { public int Value => 42; }\n");
        repository.Commit("Add Value", "2026-03-05T09:30:00+00:00");

        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var scan = await TestCli.RunAsync(provider, "scan", repository.Path, "--author", "test@example.com");
        Assert.Equal(0, scan.ExitCode);
        Assert.Contains("Scan complete", scan.Output);
        Assert.Contains("+2", scan.Output);

        var show = await TestCli.RunAsync(provider, "show", "--year", "2026");
        Assert.Equal(0, show.ExitCode);
        Assert.Contains("Your 2026 in code", show.Output);
        Assert.Contains("2 days", show.Output);
        Assert.Contains("net10.0", show.Output);
        Assert.Contains("Class1.cs", show.Output);

        var cardPath = Path.Combine(workspace.RootPath, "card.svg");
        var card = await TestCli.RunAsync(provider, "card", "--year", "2026", "--out", cardPath);
        Assert.Equal(0, card.ExitCode);
        Assert.True(File.Exists(cardPath));
        var svg = await File.ReadAllTextAsync(cardPath);

        Assert.Contains("2026 in code", svg);
        Assert.Contains("dotnet wrapped --year 2026", svg);
        Assert.Contains("dotnet tool install --global dotnet-wrapped", svg);
        Assert.True(
            svg.IndexOf("dotnet tool install --global dotnet-wrapped", StringComparison.Ordinal)
            < svg.IndexOf("dotnet wrapped --year 2026", StringComparison.Ordinal),
            "Install command should appear above the run command in the card header.");
        Assert.DoesNotContain("--version", svg);
        Assert.Contains("Repositories", svg);
        Assert.Contains("Highlights", svg);
        Assert.Contains("Favourite hour", svg);
        Assert.Contains("Most-edited file", svg);
        Assert.Contains(".NET corner", svg);
        Assert.Contains("2 projects (1 test)", svg);
        Assert.Contains("Top framework", svg);
        Assert.Contains("'Cascadia Code'", svg);
        Assert.Contains("data:font/woff2;base64,", svg);
        Assert.Contains("#0e0e0e", svg); // background
        Assert.Contains("#4f9cf9", svg); // single accent
        Assert.Contains("#5fd75f", svg); // positive lines
        Assert.Contains("#ff5f5f", svg); // negative lines
        Assert.Contains("net10.0", svg);
        Assert.Contains("Built with AnyCLI", svg);
        Assert.Contains("https://github.com/drmathias/dotnet-wrapped", svg);
        Assert.DoesNotContain("Scope:", svg);
        Assert.DoesNotContain("The numbers", svg);
        Assert.DoesNotContain("✨", svg);
        Assert.DoesNotContain("#d787ff", svg);
        Assert.DoesNotContain("#ffd700", svg);
        Assert.DoesNotContain("#ff5faf", svg);
        Assert.DoesNotContain("#ffaf00", svg);
        Assert.DoesNotContain("No cloud. No tokens. Just commits.", svg);
    }
}
