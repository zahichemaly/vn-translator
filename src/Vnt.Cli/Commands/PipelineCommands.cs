using Vnt.Cli.Parsing;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;

namespace Vnt.Cli.Commands;

/// <summary>inspect, unpack, export, import, repack, install, uninstall. Each one starts by naming the project it works on.</summary>
internal static class PipelineCommands
{
    public static async Task<int> InspectAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        IEngine engine = services.Engines.Get(project.Config.Engine);
        string gameDirectory = project.Config.GameDirectory;
        if (!Directory.Exists(gameDirectory))
        {
            throw new VntException(
                $"The game folder wasn't found: {gameDirectory}. If the game moved, run 'vnt config game <path>'.");
        }

        InspectionReport report = await engine.InspectAsync(gameDirectory, project.Config.PatchFileName, ct);
        context.Out.WriteLine($"Game: {gameDirectory} ({engine.DisplayName})");
        foreach (InspectionSection section in report.Sections.Where(s => s.Rows.Count > 0))
        {
            context.Out.WriteLine();
            context.Out.WriteLine($"{section.Title}:");
            int width = section.Rows.Max(r => r.Label.Length);
            foreach (InspectionRow row in section.Rows)
            {
                context.Out.WriteLine($"  {row.Label.PadRight(width)}  {row.Value}");
            }
        }

        if (report.Findings.Count > 0)
        {
            context.Out.WriteLine();
            context.Out.WriteLine("Findings:");
            foreach (string finding in report.Findings)
            {
                context.Out.WriteLine($"  - {finding}");
            }
        }

        return ExitCodes.Success;
    }

    public static async Task<int> UnpackAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        string? fromFolder = invocation.Option("from-folder") is { } folder ? Path.GetFullPath(folder) : null;

        UnpackResult result = await new Unpacker(services.Engines)
            .RunAsync(project, new UnpackOptions(fromFolder, invocation.HasOption("all")), ct);

        WriteWarnings(context, result.Warnings);
        string source = fromFolder ?? Count(result.SourceCount, "archive");
        context.Out.WriteLine($"Extracted {Count(result.FileCount, "file")} from {source} into {project.RawDirectory}");
        context.Out.WriteLine($"Found {Count(result.UnitCount, "line")} in {Count(result.ScriptCount, "script")}.");
        if (result.KeptTranslations > 0)
        {
            context.Out.WriteLine($"Kept {Count(result.KeptTranslations, "imported translation")}.");
        }

        context.Out.WriteLine("Next: vnt export");
        return ExitCodes.Success;
    }

    public static async Task<int> ExportAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        ExportResult result = await Exporter.RunAsync(project, ct);

        context.Out.WriteLine(
            $"Wrote {Count(result.FileCount, "translation file")} to {project.TranslationDirectory} " +
            $"({Count(result.UnitCount, "line")}, {result.TranslatedCount:N0} translated).");
        if (result.NewlyRemovedCount > 0)
        {
            context.Out.WriteLine(
                $"{Count(result.NewlyRemovedCount, "translation")} no longer matched the game's text; " +
                "they were kept under \"removed\" in their files.");
        }

        context.Out.WriteLine("Next: translate the files, then run vnt import");
        return ExitCodes.Success;
    }

    public static async Task<int> ImportAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        ImportResult result = await Importer.RunAsync(project, ct);

        WriteWarnings(context, result.Warnings);
        context.Out.WriteLine(
            $"Imported {Count(result.FileCount, "file")}: {result.TranslatedCount:N0} of {Count(result.TotalCount, "line")} translated.");
        context.Out.WriteLine("Next: vnt repack");
        return ExitCodes.Success;
    }

    public static async Task<int> RepackAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        RepackResult result = await new Repacker(services.Engines).RunAsync(project, ct);

        context.Out.WriteLine(
            $"Patched {Count(result.ScriptCount, "script")} with {Count(result.LineCount, "translated line")}.");
        context.Out.WriteLine($"Built {result.PatchPath}");
        context.Out.WriteLine("Next: vnt install");
        return ExitCodes.Success;
    }

    public static async Task<int> InstallAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        InstallResult result = await Installer.InstallAsync(project, ct);

        foreach (string file in result.BackedUp)
        {
            context.Out.WriteLine($"Backed up the game's own {file} to {project.BackupDirectory}");
        }

        context.Out.WriteLine($"Installed {string.Join(", ", result.Installed)} into {result.GameDirectory}");
        context.Out.WriteLine("Run 'vnt uninstall' to remove it again.");
        return ExitCodes.Success;
    }

    public static async Task<int> UninstallAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        UninstallResult result = await Installer.UninstallAsync(project, ct);

        context.Out.WriteLine(result.Removed.Count > 0
            ? $"Removed {string.Join(", ", result.Removed)} from {result.GameDirectory}"
            : $"The patch was already gone from {result.GameDirectory}");
        foreach (string file in result.Restored)
        {
            context.Out.WriteLine($"Restored the game's own {file}");
        }

        return ExitCodes.Success;
    }

    private static async Task<Project> OpenProjectAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Workspace workspace = await Workspace.LoadAsync(services.Paths, ct);
        Project project = await workspace.ResolveProjectAsync(invocation.Option("project"), ct);
        context.Out.WriteLine($"Project: {project.Name}");
        return project;
    }

    private static void WriteWarnings(CommandContext context, IReadOnlyList<string> warnings)
    {
        foreach (string warning in warnings)
        {
            context.Error.WriteLine($"warning: {warning}");
        }
    }

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count:N0} {noun}s";
}
