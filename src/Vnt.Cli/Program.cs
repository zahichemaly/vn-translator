using Vnt.Cli;

using var cancellation = new CancellationTokenSource();

// The first Ctrl+C asks the running command to stop cleanly; a second one ends the process immediately.
Console.CancelKeyPress += (_, e) =>
{
    if (!cancellation.IsCancellationRequested)
    {
        e.Cancel = true;
        cancellation.Cancel();
    }
};

return await CliApp.CreateDefault().RunAsync(args, Console.Out, Console.Error, cancellation.Token);
