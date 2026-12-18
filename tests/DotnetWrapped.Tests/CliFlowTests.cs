using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

using AnyCli.SpectreConsole.Testing;

using DotnetWrapped.Cli;
using DotnetWrapped.Data;
using DotnetWrapped.Resources;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DotnetWrapped.Tests;

public sealed partial class CliFlowTests
{
    private static readonly Regex AnsiRegex = GetAnsiRegex();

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

        var scan = await RunAsync(provider, "scan", repository.Path, "--author", "test@example.com");
        Assert.Equal(0, scan.ExitCode);
        Assert.Contains("Scan complete", scan.Output);
        Assert.Contains("+2", scan.Output);

        var show = await RunAsync(provider, "show", "--year", "2026");
        Assert.Equal(0, show.ExitCode);
        Assert.Contains("Your 2026 in code", show.Output);
        Assert.Contains("2 days", show.Output);
        Assert.Contains("net10.0", show.Output);
        Assert.Contains("Class1.cs", show.Output);

        var cardPath = Path.Combine(workspace.RootPath, "card.svg");
        var card = await RunAsync(provider, "card", "--year", "2026", "--out", cardPath);
        Assert.Equal(0, card.ExitCode);
        Assert.True(File.Exists(cardPath));
        var svg = await File.ReadAllTextAsync(cardPath);
        // The card uses the restrained TUI style: prompt header, embedded
        // Cascadia Code, one accent colour, and green/red only for +/- lines.
        Assert.Contains("2026 in code", svg);
        Assert.Contains("dotnet wrapped --year 2026", svg);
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

    [Fact]
    public async Task Rescan_DoesNotDuplicateCommits_AndKeepsScopedDatabaseConsistent()
    {
        using var workspace = new TestWorkspace();
        var repository = workspace.CreateRepository("repeat", "repeat@example.com");
        repository.WriteFile("README.md", "# Repeat\n");
        repository.Commit("First", "2026-01-10T10:00:00+00:00");

        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        Assert.Equal(0, (await RunAsync(provider, "scan", repository.Path, "--author", "repeat@example.com")).ExitCode);
        Assert.Equal(0, (await RunAsync(provider, "scan", repository.Path, "--author", "repeat@example.com")).ExitCode);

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

        Assert.Equal(0, (await RunAsync(provider, "scan", alternatePath, "--author", "case@example.com")).ExitCode);
        Assert.Equal(0, (await RunAsync(provider, "scan", repository.Path, "--author", "case@example.com")).ExitCode);

        using var scope = provider.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<WrappedDbContext>();
        Assert.Equal(1, await database.Repositories.CountAsync());
        Assert.Equal(1, await database.Commits.CountAsync());
    }

    [Fact]
    public async Task Help_ResolvesDescriptionsFromHelpDescriptionsResource()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var show = await RunAsync(provider, "show", "--help");
        Assert.Equal(0, show.ExitCode);
        Assert.Contains("Show your year in code", show.Output);
        Assert.Contains("Year to show (defaults to the current year)", show.Output);
        Assert.Contains("Only include repositories whose name contains this text", show.Output);

        var scan = await RunAsync(provider, "scan", "--help");
        Assert.Equal(0, scan.ExitCode);
        Assert.Contains("Index local git repositories into SQLite", scan.Output);
        Assert.Contains("Folder to scan for git repositories (defaults to the current directory)", scan.Output);
        Assert.Contains("Re-read the full git history instead of only commits since the last scan", scan.Output);

        var card = await RunAsync(provider, "card", "--help");
        Assert.Equal(0, card.ExitCode);
        Assert.Contains("Output SVG path (defaults to dotnetwrapped-<year>.svg in the current directory)", card.Output);

        var repos = await RunAsync(provider, "repos", "--help");
        Assert.Equal(0, repos.ExitCode);
        Assert.Contains("Show full repository paths instead of compact ~/ paths", repos.Output);
    }

    [Fact]
    public void HelpDescriptions_CultureFiles_HaveMatchingKeysAndPlaceholders()
    {
        string[] cultures = ["fr", "de", "es", "pt-BR", "it", "nl"];
        var placeholderPattern = new Regex(@"<[^>]+>|\{[^}]+\}", RegexOptions.Compiled);

        var neutralSet = HelpDescriptions.ResourceManager.GetResourceSet(
            CultureInfo.InvariantCulture,
            createIfNotExists: true,
            tryParents: false);
        Assert.NotNull(neutralSet);
        var neutral = neutralSet!
            .Cast<DictionaryEntry>()
            .ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
        Assert.Equal(16, neutral.Count);

        foreach (var cultureName in cultures)
        {
            var culture = new CultureInfo(cultureName);
            var set = HelpDescriptions.ResourceManager.GetResourceSet(
                culture,
                createIfNotExists: true,
                tryParents: false);
            Assert.NotNull(set);

            var values = set!
                .Cast<DictionaryEntry>()
                .ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);

            Assert.Equal(neutral.Keys.OrderBy(key => key), values.Keys.OrderBy(key => key));

            foreach (var (key, english) in neutral)
            {
                Assert.False(string.IsNullOrWhiteSpace(values[key]), $"{cultureName}:{key} is empty");
                Assert.NotEqual(english, values[key]);
                Assert.Equal(
                    placeholderPattern.Matches(english).Select(match => match.Value).OrderBy(value => value),
                    placeholderPattern.Matches(values[key]).Select(match => match.Value).OrderBy(value => value));
            }
        }
    }

    [Fact]
    public async Task Help_UsesFrenchDescriptionsWhenUiCultureIsFrench()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var previousUiCulture = CultureInfo.CurrentUICulture;
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("fr");
            CultureInfo.CurrentCulture = new CultureInfo("fr");

            var help = await RunAsync(provider, "show", "--help");

            Assert.Equal(0, help.ExitCode);
            Assert.Contains("Afficher votre année en code", help.Output);
            Assert.Contains("Année à afficher (par défaut, l'année en cours)", help.Output);
            Assert.Contains("N'inclure que les dépôts dont le nom contient ce texte", help.Output);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousUiCulture;
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [InlineData("", "Operation cancelled")]
    [InlineData("fr", "Opération annulée")]
    [InlineData("de", "Vorgang abgebrochen")]
    [InlineData("es", "Operación cancelada")]
    [InlineData("pt-BR", "Operação cancelada")]
    [InlineData("it", "Operazione annullata")]
    [InlineData("nl", "Bewerking geannuleerd")]
    public void OperationCancelled_IsLocalized(string cultureName, string expected)
    {
        var culture = cultureName.Length == 0 ? CultureInfo.InvariantCulture : new CultureInfo(cultureName);

        Assert.Equal(
            expected,
            HelpDescriptions.ResourceManager.GetString(nameof(HelpDescriptions.OperationCancelled), culture));
    }

    [Fact]
    public async Task UnknownOption_ReturnsCommandLineError()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var result = await RunAsync(provider, "show", "--not-a-real-option");

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("not-a-real-option", result.Error);
    }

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
    public async Task Version_ComesFromGeneratedBuildInfoAndMatchesCliOutput()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var result = await RunAsync(provider, "--version");

        Assert.Equal(0, result.ExitCode);
        Assert.Matches(@"^\d+\.\d+\.\d+$", global::BuildInfo.Version);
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

    [Fact]
    public async Task InvalidYear_ReturnsOneWithHelpfulMessage()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var result = await RunAsync(provider, "show", "--year", "1999");

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("--year must be between 2000 and 2100", result.Error);
    }

    private static async Task<CliRunResult> RunAsync(IServiceProvider provider, params string[] arguments)
    {
        var harness = new SpectreCliTestHarness { FailOnInputRead = true };
        using (harness)
        {
            var app = DotnetWrappedApp.Create(provider, harness.SpectreOptions);
            var exitCode = await harness.RunAsync(app, arguments);
            return new CliRunResult(
                exitCode,
                StripAnsi(harness.OutputText),
                StripAnsi(harness.ErrorText));
        }
    }

    private static string StripAnsi(string value) => AnsiRegex.Replace(value, string.Empty);

    private sealed record CliRunResult(int ExitCode, string Output, string Error);

    private sealed class TestWorkspace : IDisposable
    {
        public TestWorkspace()
        {
            RootPath = Path.Combine(
                Path.GetTempPath(),
                "dotnetwrapped-tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(RootPath);
            DatabasePath = Path.Combine(RootPath, "test.db");
        }

        public string RootPath { get; }

        public string DatabasePath { get; }

        public TestRepository CreateRepository(string name, string email)
        {
            var path = Path.Combine(RootPath, name);
            Directory.CreateDirectory(path);
            Git(path, "init", "-q");
            Git(path, "config", "user.name", "Test Dev");
            Git(path, "config", "user.email", email);
            Git(path, "config", "commit.gpgsign", "false");
            return new TestRepository(path);
        }

        public static string Git(string workingDirectory, params string[] arguments)
        {
            var startInfo = new ProcessStartInfo("git")
            {
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo)!;
            var output = process.StandardOutput.ReadToEnd();
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {error}");
            }

            return output;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(RootPath, recursive: true);
            }
            catch (IOException)
            {
                // Best effort cleanup for temp files still held by SQLite.
            }
        }
    }

    private sealed class TestRepository(string path)
    {
        public string Path { get; } = path;

        public void WriteFile(string relativePath, string content)
        {
            var fullPath = System.IO.Path.Combine(Path, relativePath);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
            File.WriteAllText(fullPath, content);
            TestWorkspace.Git(Path, "add", relativePath);
        }

        public void Commit(string message, string timestamp)
        {
            var startInfo = new ProcessStartInfo("git")
            {
                WorkingDirectory = Path,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            startInfo.ArgumentList.Add("commit");
            startInfo.ArgumentList.Add("-q");
            startInfo.ArgumentList.Add("-m");
            startInfo.ArgumentList.Add(message);
            startInfo.Environment["GIT_AUTHOR_DATE"] = timestamp;
            startInfo.Environment["GIT_COMMITTER_DATE"] = timestamp;

            using var process = Process.Start(startInfo)!;
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"git commit failed: {error}");
            }
        }
    }

    [GeneratedRegex(@"\x1B\[[0-9;?]*[ -/]*[@-~]", RegexOptions.Compiled)]
    private static partial Regex GetAnsiRegex();
}
