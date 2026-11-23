namespace Vnt.Cli.Parsing;

/// <summary>The outcome of parsing a command line.</summary>
public abstract record ParseResult;

/// <summary>Show help: general help when <see cref="Command"/> is null, otherwise help for that command.</summary>
public sealed record HelpRequest(CommandSpec? Command) : ParseResult;

/// <summary>Show the version.</summary>
public sealed record VersionRequest : ParseResult;

/// <summary>The command line is invalid. <see cref="Command"/> is set when the error is about a known command.</summary>
public sealed record ParseError(string Message, CommandSpec? Command) : ParseResult;

/// <summary>A valid call of a command, with its arguments and options.</summary>
public sealed record Invocation(
    CommandSpec Command,
    IReadOnlyDictionary<string, string> Arguments,
    IReadOnlyDictionary<string, string?> Options) : ParseResult
{
    /// <summary>The values of the command's repeating last argument, if it has one; empty when none were given.</summary>
    public IReadOnlyList<string> RepeatedArguments { get; init; } = [];

    /// <summary>The value of a positional argument. Every declared argument is present after a successful parse.</summary>
    public string Argument(string name) => Arguments[name];

    /// <summary>The value of an option that takes a value, or null when it wasn't given.</summary>
    public string? Option(string name) => Options.GetValueOrDefault(name);

    /// <summary>Whether an option or flag was given.</summary>
    public bool HasOption(string name) => Options.ContainsKey(name);
}
