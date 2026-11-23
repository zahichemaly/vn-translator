namespace Vnt.Cli.Parsing;

/// <summary>
/// An option such as <c>--name &lt;name&gt;</c> (when <see cref="ValueName"/> is set) or a flag such as <c>--all</c>.
/// </summary>
public sealed record OptionSpec(string Name, string Description, string? ValueName = null, char? ShortName = null)
{
    public bool TakesValue => ValueName is not null;

    /// <summary>How the option is shown in help, e.g. <c>--from-folder &lt;dir&gt;</c>.</summary>
    public string Usage =>
        (ShortName is { } shortName ? $"-{shortName}, " : "") + $"--{Name}" + (TakesValue ? $" <{ValueName}>" : "");
}

/// <summary>A positional argument such as <c>&lt;game_dir&gt;</c>.</summary>
/// <param name="Repeats">
/// Optional and may be given any number of times. Only the last argument can repeat; its values are in
/// <see cref="Invocation.RepeatedArguments"/>.
/// </param>
public sealed record ArgumentSpec(string Name, string Description, bool Repeats = false)
{
    /// <summary>How the argument is shown in help, e.g. <c>&lt;game_dir&gt;</c> or <c>[&lt;value&gt;...]</c>.</summary>
    public string Usage => Repeats ? $"[<{Name}>...]" : $"<{Name}>";
}

/// <summary>Everything the parser and the help text need to know about one command.</summary>
public sealed record CommandSpec(
    string Name,
    string Summary,
    string Group,
    IReadOnlyList<ArgumentSpec> Arguments,
    IReadOnlyList<OptionSpec> Options,
    string? Details = null)
{
    /// <summary>The command and its arguments, e.g. <c>init &lt;game_dir&gt;</c>.</summary>
    public string Signature => string.Concat(Arguments.Select(a => " " + a.Usage).Prepend(Name));

    /// <summary>The arguments that must be given.</summary>
    public int RequiredArgumentCount => Arguments.Count(a => !a.Repeats);
}
