namespace Vnt.Cli.Parsing;

/// <summary>
/// Parses <c>vnt [global options] &lt;command&gt; [arguments] [options]</c>.
/// </summary>
/// <remarks>
/// Supported forms: <c>--name value</c>, <c>--name=value</c>, flags such as <c>--all</c>, <c>-h</c>/<c>--help</c>,
/// <c>--version</c>, <c>vnt help [command]</c>, and <c>--</c> to treat everything after it as arguments.
/// Global options may appear before or after the command.
/// </remarks>
public sealed class ArgParser
{
    private readonly IReadOnlyList<CommandSpec> _commands;
    private readonly IReadOnlyList<OptionSpec> _globalOptions;

    public ArgParser(IReadOnlyList<CommandSpec> commands, IReadOnlyList<OptionSpec> globalOptions)
    {
        _commands = commands;
        _globalOptions = globalOptions;
    }

    public ParseResult Parse(IReadOnlyList<string> args)
    {
        CommandSpec? command = null;
        var positionals = new List<string>();
        var options = new Dictionary<string, string?>(StringComparer.Ordinal);
        bool optionsEnded = false;
        bool helpRequested = false;
        bool versionRequested = false;

        for (int i = 0; i < args.Count; i++)
        {
            string token = args[i];

            if (!optionsEnded && token == "--")
            {
                optionsEnded = true;
                continue;
            }

            if (!optionsEnded && IsOptionToken(token))
            {
                if (token is "-h" or "--help")
                {
                    helpRequested = true;
                    continue;
                }

                if (token == "--version" && command is null)
                {
                    versionRequested = true;
                    continue;
                }

                (string written, string? inlineValue) = SplitInlineValue(token);
                OptionSpec? spec = FindOption(written, command);
                if (spec is null)
                {
                    return new ParseError($"Unknown option '{written}'.", command);
                }

                if (options.ContainsKey(spec.Name))
                {
                    return new ParseError($"Option '--{spec.Name}' was given more than once.", command);
                }

                if (spec.TakesValue)
                {
                    string? value = inlineValue ?? (i + 1 < args.Count ? args[++i] : null);
                    if (string.IsNullOrEmpty(value))
                    {
                        return new ParseError($"Option '--{spec.Name}' needs a value: {spec.Usage}.", command);
                    }

                    options[spec.Name] = value;
                }
                else
                {
                    if (inlineValue is not null)
                    {
                        return new ParseError($"Option '--{spec.Name}' doesn't take a value.", command);
                    }

                    options[spec.Name] = null;
                }

                continue;
            }

            if (command is null)
            {
                if (token.Equals("help", StringComparison.OrdinalIgnoreCase))
                {
                    return ParseHelpCommand(args, i + 1);
                }

                command = FindCommand(token);
                if (command is null)
                {
                    return new ParseError(UnknownCommandMessage(token), null);
                }

                continue;
            }

            positionals.Add(token);
        }

        if (helpRequested)
        {
            return new HelpRequest(command);
        }

        if (versionRequested)
        {
            return new VersionRequest();
        }

        if (command is null)
        {
            return new HelpRequest(null);
        }

        int required = command.RequiredArgumentCount;
        if (positionals.Count < required)
        {
            return new ParseError($"Missing <{command.Arguments[positionals.Count].Name}>.", command);
        }

        bool repeats = command.Arguments.Count > required;
        if (!repeats && positionals.Count > required)
        {
            return new ParseError($"Unexpected argument '{positionals[required]}'.", command);
        }

        var arguments = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < required; i++)
        {
            arguments[command.Arguments[i].Name] = positionals[i];
        }

        return new Invocation(command, arguments, options) { RepeatedArguments = positionals.Skip(required).ToList() };
    }

    private ParseResult ParseHelpCommand(IReadOnlyList<string> args, int start)
    {
        if (start >= args.Count)
        {
            return new HelpRequest(null);
        }

        if (start + 1 < args.Count)
        {
            return new ParseError($"Unexpected argument '{args[start + 1]}'. Usage: vnt help [command].", null);
        }

        CommandSpec? command = FindCommand(args[start]);
        return command is null
            ? new ParseError(UnknownCommandMessage(args[start]), null)
            : new HelpRequest(command);
    }

    private static bool IsOptionToken(string token) => token.Length > 1 && token[0] == '-';

    /// <summary>Splits <c>--name=value</c> into <c>--name</c> and <c>value</c>.</summary>
    private static (string Written, string? InlineValue) SplitInlineValue(string token)
    {
        int equals = token.IndexOf('=', StringComparison.Ordinal);
        return equals > 0 && token.StartsWith("--", StringComparison.Ordinal)
            ? (token[..equals], token[(equals + 1)..])
            : (token, null);
    }

    private OptionSpec? FindOption(string written, CommandSpec? command)
    {
        IEnumerable<OptionSpec> candidates = command is null ? _globalOptions : command.Options.Concat(_globalOptions);

        if (written.StartsWith("--", StringComparison.Ordinal))
        {
            string name = written[2..];
            return candidates.FirstOrDefault(o => o.Name.Equals(name, StringComparison.Ordinal));
        }

        return written.Length == 2
            ? candidates.FirstOrDefault(o => o.ShortName == written[1])
            : null;
    }

    private CommandSpec? FindCommand(string name) =>
        _commands.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private string UnknownCommandMessage(string name)
    {
        string? suggestion = _commands
            .Select(c => (c.Name, Distance: EditDistance(name.ToLowerInvariant(), c.Name)))
            .Where(c => c.Distance <= 2)
            .OrderBy(c => c.Distance)
            .Select(c => c.Name)
            .FirstOrDefault();

        return suggestion is null
            ? $"Unknown command '{name}'."
            : $"Unknown command '{name}'. Did you mean '{suggestion}'?";
    }

    /// <summary>Levenshtein distance, used to suggest a command after a typo.</summary>
    private static int EditDistance(string a, string b)
    {
        int[] previous = new int[b.Length + 1];
        int[] current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }

        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int substitution = previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), substitution);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Length];
    }
}
