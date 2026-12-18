using System.Globalization;

using DotnetWrapped.Cli;
using DotnetWrapped.Resources;

var databasePath = DotnetWrappedOptions.ResolveDatabasePath();

using var provider = DotnetWrappedApp.BuildServices(databasePath);
var app = DotnetWrappedApp.Create(provider);

using var cancellationTokenSource = new CancellationTokenSource();

void cancelKeyPressHandler(object? _, ConsoleCancelEventArgs eventArgs)
{
    eventArgs.Cancel = true;
    cancellationTokenSource.Cancel();
}
Console.CancelKeyPress += cancelKeyPressHandler;

try
{
    return await app.RunAsync(CliArguments.Normalize(args), cancellationTokenSource.Token);
}
catch (OperationCanceledException)
{
    var message = HelpDescriptions.ResourceManager.GetString(
        nameof(HelpDescriptions.OperationCancelled),
        CultureInfo.CurrentUICulture) ?? "Operation cancelled";
    Console.Error.WriteLine(message);
    return (int)DotnetWrappedExitCode.Cancelled;
}
finally
{
    Console.CancelKeyPress -= cancelKeyPressHandler;
}
