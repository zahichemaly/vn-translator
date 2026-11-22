using Vnt.Cli.Parsing;

namespace Vnt.Cli;

/// <summary>Writes the general help and per-command help.</summary>
public static class HelpWriter
{
    private const int MaxLeftColumn = 30;

    private static readonly (string Left, string Right)[] BuiltInOptions =
    [
        ("-h, --help", "Show help"),
        ("--version", "Show the version"),
    ];

    public static void WriteGeneral(
        TextWriter writer, IReadOnlyList<CommandSpec> commands, IReadOnlyList<OptionSpec> globalOptions, string version)
    {
        writer.WriteLine($"vnt {version} - translate Japanese visual novels into English");
        writer.WriteLine();
        writer.WriteLine("Usage: vnt <command> [options]");

        // One column width for all groups, so every command lines up.
        int commandWidth = Math.Min(commands.Max(c => c.Signature.Length), MaxLeftColumn);
        foreach (IGrouping<string, CommandSpec> group in commands.GroupBy(c => c.Group))
        {
            writer.WriteLine();
            writer.WriteLine($"{group.Key}:");
            WriteTable(writer, group.Select(c => (c.Signature, c.Summary)), commandWidth);
        }

        writer.WriteLine();
        writer.WriteLine("Global options:");
        WriteTable(writer, globalOptions.Select(o => (o.Usage, o.Description)).Concat(BuiltInOptions));
        writer.WriteLine();
        writer.WriteLine("Run 'vnt help <command>' for details about a command.");
    }

    public static void WriteCommand(TextWriter writer, CommandSpec command, IReadOnlyList<OptionSpec> globalOptions)
    {
        writer.WriteLine($"Usage: vnt {command.Signature} [options]");
        writer.WriteLine();
        writer.WriteLine($"{command.Summary}.");
        if (command.Details is not null)
        {
            writer.WriteLine();
            writer.WriteLine(command.Details);
        }

        if (command.Arguments.Count > 0)
        {
            writer.WriteLine();
            writer.WriteLine("Arguments:");
            WriteTable(writer, command.Arguments.Select(a => ($"<{a.Name}>", a.Description)));
        }

        if (command.Options.Count > 0)
        {
            writer.WriteLine();
            writer.WriteLine("Options:");
            WriteTable(writer, command.Options.Select(o => (o.Usage, o.Description)));
        }

        writer.WriteLine();
        writer.WriteLine("Global options:");
        WriteTable(writer, globalOptions.Select(o => (o.Usage, o.Description)).Concat([BuiltInOptions[0]]));
    }

    /// <summary>Writes two aligned columns. Left entries longer than the column put their text on the next line.</summary>
    private static void WriteTable(TextWriter writer, IEnumerable<(string Left, string Right)> rows, int? fixedWidth = null)
    {
        List<(string Left, string Right)> list = rows.ToList();
        int width = fixedWidth ?? Math.Min(list.Max(r => r.Left.Length), MaxLeftColumn);

        foreach ((string left, string right) in list)
        {
            if (left.Length > width)
            {
                writer.WriteLine($"  {left}");
                writer.WriteLine($"  {new string(' ', width)}  {right}");
            }
            else
            {
                writer.WriteLine($"  {left.PadRight(width)}  {right}");
            }
        }
    }
}
