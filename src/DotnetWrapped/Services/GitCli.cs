using System.Text;

using CliWrap;
using CliWrap.Buffered;

namespace DotnetWrapped.Services;

public sealed record GitResult(int ExitCode, string StandardOutput, string StandardError);

public static class GitCli
{
    public static async Task<GitResult> RunAsync(
        string workingDirectory,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var result = await CliWrap.Cli.Wrap("git")
            .WithArguments(args =>
            {
                args.Add("-c").Add("core.quotepath=false");
                args.Add("-c").Add("safe.directory=*");
                foreach (var argument in arguments)
                {
                    args.Add(argument);
                }
            })
            .WithWorkingDirectory(workingDirectory)
            .WithEnvironmentVariables(environment => environment
                .Set("GIT_TERMINAL_PROMPT", "0")
                .Set("GIT_OPTIONAL_LOCKS", "0")
                .Set("LC_ALL", "C"))
            .WithValidation(CommandResultValidation.None)
            .ExecuteBufferedAsync(Encoding.UTF8, Encoding.UTF8, cancellationToken);

        return new GitResult(result.ExitCode, result.StandardOutput, result.StandardError);
    }
}
