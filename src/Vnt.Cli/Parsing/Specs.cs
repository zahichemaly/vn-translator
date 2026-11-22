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

/// <summary>A required positional argument such as <c>&lt;game_dir&gt;</c>.</summary>
public sealed record ArgumentSpec(string Name, string Description);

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
    public string Signature => string.Concat(Arguments.Select(a => $" <{a.Name}>").Prepend(Name));
}
