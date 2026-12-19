using System.Text;
using System.Text.RegularExpressions;

using AnyCli.SpectreConsole.Testing;

using CliWrap;
using CliWrap.Buffered;

using DotnetWrapped.Cli;

namespace DotnetWrapped.Tests;

internal sealed class TestWorkspace : IDisposable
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
        return TryCreateRepository(name, email, "sha1")
            ?? throw new InvalidOperationException("git init failed");
    }

    public TestRepository? TryCreateRepository(string name, string email, string objectFormat)
    {
        var path = Path.Combine(RootPath, name);
        Directory.CreateDirectory(path);

        var initArguments = objectFormat == "sha256"
            ? new[] { "init", "-q", "--object-format=sha256" }
            : new[] { "init", "-q" };
        if (TryGit(path, out _, initArguments) != 0)
        {
            return null;
        }

        Git(path, "config", "user.name", "Test Dev");
        Git(path, "config", "user.email", email);
        Git(path, "config", "commit.gpgsign", "false");
        return new TestRepository(path);
    }

    public static string Git(string workingDirectory, params string[] arguments)
    {
        if (TryGit(workingDirectory, out var error, arguments) != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {error}");
        }

        return LastStandardOutput;
    }

    public static string HeadSha(TestRepository repository) =>
        Git(repository.Path, "rev-parse", "HEAD").Trim();

    public static string ObjectFormat(TestRepository repository) =>
        Git(repository.Path, "rev-parse", "--show-object-format").Trim();

    public static int TryGit(string workingDirectory, out string error, params string[] arguments)
    {
        var result = RunGitAsync(workingDirectory, arguments).GetAwaiter().GetResult();
        LastStandardOutput = result.StandardOutput;
        error = result.StandardError;
        return result.ExitCode;
    }

    internal static async Task<BufferedCommandResult> RunGitAsync(
        string workingDirectory,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        var command = CliWrap.Cli.Wrap("git")
            .WithArguments(arguments)
            .WithWorkingDirectory(workingDirectory)
            .WithValidation(CommandResultValidation.None);

        if (environment is not null)
        {
            command = command.WithEnvironmentVariables(variables =>
            {
                foreach (var (key, value) in environment)
                {
                    variables.Set(key, value);
                }
            });
        }

        return await command.ExecuteBufferedAsync(Encoding.UTF8, Encoding.UTF8);
    }

    private static string LastStandardOutput { get; set; } = string.Empty;

    public void Dispose()
    {
        try
        {
            if (!Directory.Exists(RootPath))
            {
                return;
            }

            // Git marks object files read-only on Windows, which blocks recursive delete.
            foreach (var file in Directory.EnumerateFiles(RootPath, "*", SearchOption.AllDirectories))
            {
                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Continue clearing the remaining files before attempting deletion.
                }
            }

            Directory.Delete(RootPath, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best effort cleanup for temp files still held by SQLite.
        }
    }
}

internal sealed class TestRepository(string path)
{
    public string Path { get; } = path;

    public void WriteFile(string relativePath, string content)
    {
        var fullPath = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
        TestWorkspace.Git(Path, "add", relativePath);
    }

    public void Commit(
        string message,
        string timestamp,
        string? authorEmail = null,
        string? authorName = null)
    {
        var environment = new Dictionary<string, string>
        {
            ["GIT_AUTHOR_DATE"] = timestamp,
            ["GIT_COMMITTER_DATE"] = timestamp,
        };
        if (authorEmail is not null)
        {
            environment["GIT_AUTHOR_EMAIL"] = authorEmail;
        }

        if (authorName is not null)
        {
            environment["GIT_AUTHOR_NAME"] = authorName;
        }

        var result = TestWorkspace
            .RunGitAsync(Path, ["commit", "-q", "-m", message], environment)
            .GetAwaiter()
            .GetResult();
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"git commit failed: {result.StandardError}");
        }
    }
}

internal static partial class TestCli
{
    private static readonly Regex AnsiRegex = GetAnsiRegex();
    private static readonly Regex OscRegex = GetOscRegex();

    public static async Task<CliRunResult> RunAsync(IServiceProvider provider, params string[] arguments)
    {
        using var harness = new SpectreCliTestHarness { FailOnInputRead = true };
        var app = DotnetWrappedApp.Create(provider, harness.SpectreOptions);
        var exitCode = await harness.RunAsync(app, arguments);
        return new CliRunResult(
            exitCode,
            StripAnsi(harness.OutputText),
            StripAnsi(harness.ErrorText),
            harness.OutputText);
    }

    public static string StripAnsi(string value) =>
        OscRegex.Replace(AnsiRegex.Replace(value, string.Empty), string.Empty);

    [GeneratedRegex(@"\x1B\[[0-9;?]*[ -/]*[@-~]", RegexOptions.Compiled)]
    private static partial Regex GetAnsiRegex();

    // OSC sequences carry terminal hyperlinks; strip them so visible text stays contiguous.
    [GeneratedRegex(@"\x1B\][^\x07\x1B]*(?:\x07|\x1B\\)", RegexOptions.Compiled)]
    private static partial Regex GetOscRegex();
}

internal sealed record CliRunResult(int ExitCode, string Output, string Error, string RawOutput = "");
