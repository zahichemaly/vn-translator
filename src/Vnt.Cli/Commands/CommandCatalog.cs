using Vnt.Cli.Parsing;

namespace Vnt.Cli.Commands;

/// <summary>What a command can use while it runs.</summary>
public sealed record CommandContext(TextWriter Out, TextWriter Error);

/// <summary>Runs a command and returns its exit code.</summary>
public delegate Task<int> CommandHandler(Invocation invocation, CommandContext context, CancellationToken cancellationToken);

/// <summary>A command's description together with the code that runs it.</summary>
public sealed record CommandDefinition(CommandSpec Spec, CommandHandler Handler);

/// <summary>Every <c>vnt</c> command.</summary>
public static class CommandCatalog
{
    public const string ProjectGroup = "Project commands";
    public const string PipelineGroup = "Pipeline commands";

    public static IReadOnlyList<OptionSpec> GlobalOptions { get; } =
    [
        new("project", "Run on this project instead of the active one", "name"),
    ];

    public static IReadOnlyList<CommandDefinition> Create(CommandServices services) =>
        Definitions(services).Select(definition => definition with
        {
            Handler = async (invocation, context, ct) =>
            {
                string command = invocation.Command.Name;
                bool projectOperation = command is "unpack" or "export" or "import" or "repack" or "install"
                    or "uninstall" or "translate" or "context";
                projectOperation |= command == "config" && invocation.Argument("setting").ToLowerInvariant()
                    is "game" or "wrap" or "wrap-width" or "wrap-min-scale" or "model";
                IDisposable? lease = null;
                try
                {
                    if (projectOperation)
                    {
                        var workspace = await Vnt.Core.Projects.Workspace.LoadAsync(services.Paths, ct);
                        var project = await workspace.ResolveProjectAsync(invocation.Option("project"), ct);
                        lease = Vnt.Core.Storage.OperationLock.Acquire(project.Root);
                    }
                    return await definition.Handler(invocation, context, ct);
                }
                finally { lease?.Dispose(); }
            }
        }).ToList();

    private static IReadOnlyList<CommandDefinition> Definitions(CommandServices services) =>
    [
        // Project commands
        new(new CommandSpec(
                "init", "Create a project for a game and make it active", ProjectGroup,
                [new("game_dir", "The game's folder")],
                [new("name", "Project name (defaults to the game folder's name)", "name")],
                "Running it again for the same game folder makes the existing project active instead of creating a second one."),
            (invocation, context, ct) => ProjectCommands.InitAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "projects", "List all projects and mark the active one", ProjectGroup, [], []),
            (invocation, context, ct) => ProjectCommands.ListAsync(services, context, ct)),
        new(new CommandSpec(
                "use", "Make another project the active one", ProjectGroup,
                [new("name", "Project name, as listed by 'vnt projects'")], []),
            (invocation, context, ct) => ProjectCommands.UseAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "open", "Open the active project's folder in Explorer", ProjectGroup, [], []),
            (invocation, context, ct) => ProjectCommands.OpenAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "config", "Change a setting", ProjectGroup,
                [
                    new("setting", "'game', 'workspace', 'wrap', 'wrap-width', 'wrap-min-scale', 'model' or 'api-key'"),
                    new("value", "The new value", Repeats: true),
                ],
                [new("remove", "With api-key: delete the provider's saved key")],
                "game <path>                   The active project's game folder, if the game moved.\n" +
                "workspace <path>              Where projects are stored.\n" +
                "wrap auto|off                 Detect word-wrap settings from the game again, or turn word wrap off.\n" +
                "wrap-width <n>                The message window's text width, as measured with 'vnt repack --wrap-test'.\n" +
                "wrap-min-scale <n>            The smallest size, in percent, for lines too long for the window (100 never shrinks).\n" +
                "model                         Choose the AI model for 'vnt translate': the provider, then a model from its list.\n" +
                "model anthropic|openai <id>   Set the model directly, for scripts.\n" +
                "model local <url> <model>     A model on a local OpenAI-compatible server, such as LM Studio.\n" +
                "api-key [<provider>]          Save a provider's API key (vnt asks for it; it's never typed on the command line).\n" +
                "                              Without a provider, show which keys are set. Add --remove to delete one."),
            (invocation, context, ct) => ProjectCommands.ConfigAsync(services, invocation, context, ct)),

        // Pipeline commands
        new(new CommandSpec(
                "inspect", "Check the game's archives, encryption and script formats", PipelineGroup, [], []),
            (invocation, context, ct) => PipelineCommands.InspectAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "unpack", "Extract the game's scripts and read their text", PipelineGroup, [],
                [
                    new("from-folder", "Use files extracted by another tool instead of the game's archives", "dir"),
                    new("all", "Extract every file, not just scripts"),
                ]),
            (invocation, context, ct) => PipelineCommands.UnpackAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "export", "Write translation files for translators", PipelineGroup, [], []),
            (invocation, context, ct) => PipelineCommands.ExportAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "context", "Get the game's story and characters from VNDB, for the AI model", PipelineGroup,
                [
                    new("action", "'search' or 'fetch'"),
                    new("value", "With search: a title (default: the game folder's name). With fetch: the VNDB ID, such as v17", Repeats: true),
                ],
                [new("replace", "With fetch: replace context files you already have")],
                "search [<title>]   Lists matching VNDB entries; in a terminal, choose one to fetch.\n" +
                "fetch <id>         Writes context/story.md and context/characters.md, and fills speaker names in names.json\n" +
                "                   from the characters' romanized names. Only the title or ID is sent to VNDB."),
            (invocation, context, ct) => ContextCommands.RunAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "translate", "Fill empty translations using an AI model", PipelineGroup, [],
                [
                    new("names", "Translate the speaker names still empty in names.json, to review before any lines"),
                    new("scripts", "Only these scripts (comma-separated; * and ? allowed), for trials", "pattern"),
                    new("limit", "At most this many lines, for trials and comparisons", "lines"),
                    new("model", "Use another model of the same provider for this run", "id"),
                    new("retranslate", "Also redo lines an earlier run translated"),
                    new("include-reviewed", "With --retranslate: also replace lines a person wrote or reviewed"),
                    new("no-cache", "Ask the model again instead of reusing saved answers"),
                    new("show-prompt", "Print the instructions and the first request, and send nothing"),
                    new("batch", "Use the provider's batch API: about half the price, results within 24 hours. Run it again to collect"),
                    new("batch-status", "Show how far the submitted batch is, without collecting it"),
                    new("estimate", "Show the expected tokens and cost (or time, for a local model), without translating"),
                    new("check", "Send one short request to test the provider, the model and the answer format"),
                ],
                "Fills the empty lines of the translation files, a scene at a time, with the model chosen with\n" +
                "'vnt config model'. Translated lines get status \"machine\" until a person edits them. Lines a person\n" +
                "wrote are never replaced unless asked. Results are saved after every request, so running it again\n" +
                "resumes. The instructions sent are prompt.md, context/story.md and context/characters.md, names.json\n" +
                "and glossary.json, plus vnt's own rules."),
            (invocation, context, ct) => TranslationCommands.TranslateAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "import", "Read translation files back and check them", PipelineGroup, [], []),
            (invocation, context, ct) => PipelineCommands.ImportAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "status", "Show translation progress per file", PipelineGroup, [], []),
            (invocation, context, ct) => PipelineCommands.StatusAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "validate", "Check translations for broken placeholders and other problems", PipelineGroup, [], [],
                "Errors: placeholders that don't match the Japanese, and text the game would misread.\n" +
                "Warnings: lines too long for the message window, and glossary terms that weren't used.\n" +
                "Exits with code 1 when there are errors."),
            (invocation, context, ct) => PipelineCommands.ValidateAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "repack", "Put translations into the scripts and build the patch archive", PipelineGroup, [],
                [
                    new("wrap-test", "Build a calibration patch to check the word-wrap width in the game"),
                    new("script", "With --wrap-test: the script to put the test in (default: the first story script)", "path"),
                ]),
            (invocation, context, ct) => PipelineCommands.RepackAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "install", "Copy the patch into the game folder, backing up replaced files", PipelineGroup, [], []),
            (invocation, context, ct) => PipelineCommands.InstallAsync(services, invocation, context, ct)),
        new(new CommandSpec(
                "uninstall", "Remove the patch and restore the backed-up files", PipelineGroup, [], []),
            (invocation, context, ct) => PipelineCommands.UninstallAsync(services, invocation, context, ct)),
    ];
}
