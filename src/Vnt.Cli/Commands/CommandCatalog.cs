using Vnt.Cli.Parsing;

namespace Vnt.Cli.Commands;

/// <summary>What a command can use while it runs.</summary>
public sealed record CommandContext(TextWriter Out, TextWriter Error);

/// <summary>Runs a command and returns its exit code.</summary>
public delegate Task<int> CommandHandler(Invocation invocation, CommandContext context, CancellationToken cancellationToken);

/// <summary>A command's description together with the code that runs it.</summary>
public sealed record CommandDefinition(CommandSpec Spec, CommandHandler Handler);

/// <summary>Every <c>vnt</c> command. Commands that aren't built yet report that they aren't implemented.</summary>
public static class CommandCatalog
{
    public const string ProjectGroup = "Project commands";
    public const string PipelineGroup = "Pipeline commands";

    public static IReadOnlyList<OptionSpec> GlobalOptions { get; } =
    [
        new("project", "Run on this project instead of the active one", "name"),
    ];

    public static IReadOnlyList<CommandDefinition> CreateDefault() =>
    [
        // Project commands
        NotImplemented(new CommandSpec(
            "init", "Create a project for a game and make it active", ProjectGroup,
            [new("game_dir", "The game's folder")],
            [new("name", "Project name (defaults to the game folder's name)", "name")],
            "Running it again for the same game folder makes the existing project active instead of creating a second one.")),
        NotImplemented(new CommandSpec(
            "projects", "List all projects and mark the active one", ProjectGroup, [], [])),
        NotImplemented(new CommandSpec(
            "use", "Make another project the active one", ProjectGroup,
            [new("name", "Project name, as listed by 'vnt projects'")], [])),
        NotImplemented(new CommandSpec(
            "open", "Open the active project's folder in Explorer", ProjectGroup, [], [])),
        NotImplemented(new CommandSpec(
            "config", "Change a setting", ProjectGroup,
            [new("setting", "'game' or 'workspace'"), new("value", "The new path")], [],
            "game       The active project's game folder, if the game moved.\n" +
            "workspace  Where projects are stored.")),

        // Pipeline commands
        NotImplemented(new CommandSpec(
            "inspect", "Check the game's archives, encryption and script formats", PipelineGroup, [], [])),
        NotImplemented(new CommandSpec(
            "unpack", "Extract the game's scripts and read their text", PipelineGroup, [],
            [
                new("from-folder", "Use files extracted by another tool instead of the game's archives", "dir"),
                new("all", "Extract every file, not just scripts"),
            ])),
        NotImplemented(new CommandSpec(
            "export", "Write translation files for translators", PipelineGroup, [], [])),
        NotImplemented(new CommandSpec(
            "translate", "Fill empty translations using an AI model", PipelineGroup, [],
            [
                new("estimate", "Show the expected cost without translating"),
                new("batch", "Use the provider's cheaper asynchronous batch API"),
                new("retranslate", "Also replace lines a human has reviewed"),
            ])),
        NotImplemented(new CommandSpec(
            "import", "Read translation files back and check them", PipelineGroup, [], [])),
        NotImplemented(new CommandSpec(
            "status", "Show translation progress per file", PipelineGroup, [], [])),
        NotImplemented(new CommandSpec(
            "validate", "Check translations for broken placeholders and other problems", PipelineGroup, [], [])),
        NotImplemented(new CommandSpec(
            "repack", "Put translations into the scripts and build the patch archive", PipelineGroup, [], [])),
        NotImplemented(new CommandSpec(
            "install", "Copy the patch into the game folder, backing up replaced files", PipelineGroup, [], [])),
        NotImplemented(new CommandSpec(
            "uninstall", "Remove the patch and restore the backed-up files", PipelineGroup, [], [])),
    ];

    private static CommandDefinition NotImplemented(CommandSpec spec) =>
        new(spec, (_, context, _) =>
        {
            context.Error.WriteLine($"'vnt {spec.Name}' isn't implemented yet.");
            return Task.FromResult(ExitCodes.Error);
        });
}
