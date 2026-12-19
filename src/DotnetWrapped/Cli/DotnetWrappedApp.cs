using AnyCli.Commands.Execution;
using AnyCli.Commands.Registration;
using AnyCli.Help;
using AnyCli.SpectreConsole;

using DotnetWrapped.Data;
using DotnetWrapped.Resources;
using DotnetWrapped.Services;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DotnetWrapped.Cli;

public sealed record DotnetWrappedOptions(string DatabasePath)
{
    public static string ResolveDatabasePath()
    {
        var configured = Environment.GetEnvironmentVariable("DOTNETWRAPPED_DB");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(PathTools.ExpandHome(configured));
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".dotnetwrapped",
            "dotnetwrapped.db");
    }
}

public static class DotnetWrappedApp
{
    public static ConsoleApp Create(IServiceProvider provider, SpectreConsoleOptions? spectreOptions = null)
    {
        return ConsoleAppBuilder.Create()
            .UseServiceProvider(provider)
            .WithName("dotnet wrapped")
            .WithVersion(BuildInfo.Version)
            .ConfigureSpectreConsole(spectreOptions ?? new SpectreConsoleOptions())
            .ConfigureHelp(help => help
                .UseLocalizedTextResources(HelpDescriptions.ResourceManager)
                .UseRenderer(context => new WrappedHelpRenderer(context)))
            .ConfigureErrorHandling(errors => errors
                .UseSpectreErrorWriter()
                .UseExitCode(DotnetWrappedExitCode.CommandLineError))
            .ConfigureCommands<DotnetWrappedExitCode>(commands => commands
                .AddAsyncCommand<ScanCommand, ScanCommand.Parameters>(
                    "scan", HelpText.FromResource(nameof(HelpDescriptions.ScanCommandDescription)))
                .AddAsyncCommand<ShowCommand, ShowCommand.Parameters>(
                    "show", HelpText.FromResource(nameof(HelpDescriptions.ShowCommandDescription)))
                .AddAsyncCommand<CardCommand, CardCommand.Parameters>(
                    "card", HelpText.FromResource(nameof(HelpDescriptions.CardCommandDescription)))
                .AddAsyncCommand<ReposCommand, ReposCommand.Parameters>(
                    "repos", HelpText.FromResource(nameof(HelpDescriptions.ReposCommandDescription))))
            .Build();
    }

    public static ServiceProvider BuildServices(string databasePath)
    {
        var fullPath = Path.GetFullPath(PathTools.ExpandHome(databasePath));
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var services = new ServiceCollection();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new DotnetWrappedOptions(fullPath));
        services.AddDbContext<WrappedDbContext>(options =>
            options.UseSqlite($"Data Source={fullPath}"));

        // Scoped services live for exactly one AnyCLI command run.
        services.AddScoped<RepoDiscovery>();
        services.AddScoped<ProjectScanner>();
        services.AddScoped<SurvivalAnalyzer>();
        services.AddScoped<GitIndexer>();
        services.AddScoped<ReportBuilder>();

        services.AddTransient<ScanCommand>();
        services.AddTransient<ShowCommand>();
        services.AddTransient<CardCommand>();
        services.AddTransient<ReposCommand>();

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true,
        });
    }
}
