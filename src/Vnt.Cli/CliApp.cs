using System.Diagnostics;
using System.Reflection;
using Vnt.Cli.Commands;
using Vnt.Cli.Parsing;
using Vnt.Core;

namespace Vnt.Cli;

/// <summary>Parses the command line, shows help or runs the chosen command.</summary>
public sealed class CliApp
{
    private readonly Dictionary<string, CommandDefinition> _commands;
    private readonly IReadOnlyList<CommandSpec> _specs;
    private readonly IReadOnlyList<OptionSpec> _globalOptions;
    private readonly ArgParser _parser;

    public CliApp(IReadOnlyList<CommandDefinition> commands, IReadOnlyList<OptionSpec> globalOptions)
    {
        _commands = commands.ToDictionary(c => c.Spec.Name, StringComparer.Ordinal);
        _specs = commands.Select(c => c.Spec).ToList();
        _globalOptions = globalOptions;
        _parser = new ArgParser(_specs, globalOptions);
    }

    public static CliApp CreateDefault() =>
        new(CommandCatalog.Create(CommandServices.CreateDefault()), CommandCatalog.GlobalOptions);

    /// <summary>The version from the build, without the source-revision suffix.</summary>
    public static string Version { get; } = ReadVersion();

    public async Task<int> RunAsync(
        IReadOnlyList<string> args, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        switch (_parser.Parse(args))
        {
            case HelpRequest { Command: null }:
                HelpWriter.WriteGeneral(output, _specs, _globalOptions, Version);
                return ExitCodes.Success;

            case HelpRequest { Command: { } command }:
                HelpWriter.WriteCommand(output, command, _globalOptions);
                return ExitCodes.Success;

            case VersionRequest:
                output.WriteLine(Version);
                return ExitCodes.Success;

            case ParseError parseError:
                error.WriteLine($"error: {parseError.Message}");
                error.WriteLine(parseError.Command is null
                    ? "Run 'vnt --help' to see all commands."
                    : $"Run 'vnt help {parseError.Command.Name}' for usage.");
                return ExitCodes.Usage;

            case Invocation invocation:
                try
                {
                    CommandHandler handler = _commands[invocation.Command.Name].Handler;
                    return await handler(invocation, new CommandContext(output, error), cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    error.WriteLine("Cancelled.");
                    return ExitCodes.Cancelled;
                }
                catch (Exception ex) when (ex is VntException or IOException or UnauthorizedAccessException)
                {
                    error.WriteLine($"error: {ex.Message}");
                    return ExitCodes.Error;
                }

            default:
                throw new UnreachableException();
        }
    }

    private static string ReadVersion()
    {
        string? version = typeof(CliApp).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrEmpty(version))
        {
            return "0.0.0";
        }

        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? version[..plus] : version;
    }
}
