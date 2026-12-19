using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;

using DotnetWrapped.Cli;
using DotnetWrapped.Resources;

namespace DotnetWrapped.Tests;

public sealed class HelpAndLocalizationTests
{
    [Fact]
    public async Task Help_ResolvesDescriptionsFromHelpDescriptionsResource()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var show = await TestCli.RunAsync(provider, "show", "--help");
        Assert.Equal(0, show.ExitCode);
        Assert.Contains("Show your year in code", show.Output);
        Assert.Contains("Year to show (defaults to the current year)", show.Output);
        Assert.Contains("Only include repositories whose name contains this text", show.Output);

        var scan = await TestCli.RunAsync(provider, "scan", "--help");
        Assert.Equal(0, scan.ExitCode);
        Assert.Contains("Index local git repositories into SQLite", scan.Output);
        Assert.Contains("Folder to scan for git repositories (defaults to the current directory)", scan.Output);
        Assert.Contains("Re-read the full git history instead of only commits since the last scan", scan.Output);

        var card = await TestCli.RunAsync(provider, "card", "--help");
        Assert.Equal(0, card.ExitCode);
        Assert.Contains("Output SVG path (defaults to dotnetwrapped-<year>.svg in the current directory)", card.Output);

        var repos = await TestCli.RunAsync(provider, "repos", "--help");
        Assert.Equal(0, repos.ExitCode);
        Assert.Contains("Show full repository paths instead of compact ~/ paths", repos.Output);
    }

    [Fact]
    public async Task RootHelp_ShowsFigletBannerDescriptionAndAnyCliLink()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var result = await TestCli.RunAsync(provider, "--help");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("__| |   ___   | |_", result.Output);

        // Help text wraps at the test console width, which can split the paragraph between words.
        var singleLineOutput = Regex.Replace(result.Output, @"\s+", " ");
        Assert.Contains(
            "Your local Git history as a year-in-code report and shareable card. Built with AnyCLI.",
            singleLineOutput);
        Assert.Matches(
            @"\x1B\]8;[^;]*;https://drmathias\.github\.io/anycli/(?:\x07|\x1B\\)",
            result.RawOutput);
    }

    [Fact]
    public async Task CommandHelp_DoesNotRepeatRootBannerOrFooter()
    {
        using var workspace = new TestWorkspace();
        using var provider = DotnetWrappedApp.BuildServices(workspace.DatabasePath);

        var result = await TestCli.RunAsync(provider, "card", "--help");

        Assert.Equal(0, result.ExitCode);
        Assert.DoesNotContain("__| |   ___   | |_", result.Output);
        Assert.DoesNotContain("Your local Git history as a year-in-code report and shareable card.", result.Output);
        Assert.DoesNotContain("Built with AnyCLI.", result.Output);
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

            var help = await TestCli.RunAsync(provider, "show", "--help");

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
}
