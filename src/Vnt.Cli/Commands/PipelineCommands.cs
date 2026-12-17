using Vnt.Cli.Parsing;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;
using Vnt.Translation;
using Vnt.Workflows.Pipeline;
using Vnt.Workflows.Projects;

namespace Vnt.Cli.Commands;

/// <summary>inspect, unpack, export, import, repack, install, uninstall. Each one starts by naming the project it works on.</summary>
internal static class PipelineCommands
{
    public static async Task<int> InspectAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        IEngine engine = services.Engines.Get(project.Config.Engine);
        InspectionReport report = await PipelineWorkflow.InspectAsync(services.Workflows, project, ct);
        context.Out.WriteLine($"Game:   {project.Config.GameDirectory}");
        context.Out.WriteLine($"Engine: {report.Engine ?? $"{engine.DisplayName} (recognized from the game's files; its version isn't shown in them)"}");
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
        var request = new UnpackRequest(fromFolder, invocation.HasOption("all"), FindKeys: invocation.HasOption("decrypt"));

        // Archives encrypted with keys vnt can work out from the game's own files: the encryption is shown once,
        // before the question or before the search.
        bool encryptionShown = false;
        var progress = new SynchronousProgress<UnpackProgress>(report =>
        {
            switch (report)
            {
                case FindingKeys finding:
                    if (!encryptionShown)
                    {
                        context.Out.WriteLine(finding.Encryption);
                    }

                    context.Out.WriteLine("Working out the keys...");
                    break;
                case KeysFound found:
                    context.Out.WriteLine(found.Message);
                    break;
            }
        });

        UnpackOutcome outcome = await UnpackWorkflow.RunAsync(services.Workflows, project, request, progress, ct);
        if (outcome.NeedsKeys is { } encrypted)
        {
            context.Out.WriteLine(encrypted);
            encryptionShown = true;
            if (!services.Input.IsInteractive)
            {
                throw new VntException(
                    "Run 'vnt unpack --decrypt' to work out the keys, or extract the game's files with another tool and use " +
                    "'vnt unpack --from-folder'.");
            }

            context.Out.Write("Work out the keys now? [Y/n]: ");
            if (services.Input.ReadLine()?.Trim().ToLowerInvariant() is not ("" or "y" or "yes"))
            {
                context.Out.WriteLine(
                    "Nothing was unpacked. To unpack without vnt decrypting the archives, extract the game's files with another " +
                    "tool and use 'vnt unpack --from-folder'.");
                return ExitCodes.Success;
            }

            outcome = await UnpackWorkflow.RunAsync(services.Workflows, project, request with { FindKeys = true }, progress, ct);
        }

        UnpackResult result = outcome.Result!;
        WriteWarnings(context, result.Warnings);
        string source = fromFolder ?? Count(result.SourceCount, "archive");
        context.Out.WriteLine($"Extracted {Count(result.FileCount, "file")} from {source} into {project.RawDirectory}");
        context.Out.WriteLine($"Found {Count(result.UnitCount, "line")} in {Count(result.ScriptCount, "script")}.");
        if (result.KeyLines > 0)
        {
            context.Out.WriteLine(
                $"Left out {Count(result.KeyLines, "interface line")} that the game also uses to look things up: " +
                "translating them would break those lookups.");
        }

        if (result.ImageCount > 0)
        {
            context.Out.WriteLine($"Found {Count(result.ImageCount, "interface image")} to edit; 'vnt export' copies them for editing.");
        }

        if (result.KeptTranslations > 0)
        {
            context.Out.WriteLine($"Kept {Count(result.KeptTranslations, "imported translation")}.");
        }

        if (result.KeptImages > 0)
        {
            context.Out.WriteLine($"Kept {Count(result.KeptImages, "imported image")}.");
        }

        if (result.PatchEncryption is { } encryption)
        {
            if (encryption.Ready)
            {
                context.Out.WriteLine(encryption.Message);
            }
            else
            {
                context.Error.WriteLine($"warning: {encryption.Message}");
            }
        }

        ProjectCommands.WriteWrapSetup(context, outcome.Wrap);
        context.Out.WriteLine("Next: vnt export");
        return ExitCodes.Success;
    }

    public static async Task<int> ExportAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        ExportOutcome outcome = await PipelineWorkflow.ExportAsync(services.Workflows, project, ct);
        ExportResult result = outcome.Result;

        context.Out.WriteLine(
            $"Wrote {Count(result.FileCount, "translation file")} to {project.TranslationDirectory} " +
            $"({Count(result.UnitCount, "line")}, {result.TranslatedCount:N0} translated).");
        if (result.NameCount > 0)
        {
            context.Out.WriteLine($"Speaker names: {result.NamesTranslated:N0} of {result.NameCount:N0} translated in names.json.");
        }

        if (result.ImageCount > 0)
        {
            context.Out.WriteLine(
                $"Interface images: {result.ImagesEdited:N0} of {result.ImageCount:N0} edited in " +
                $"{Path.Combine(project.TranslationDirectory, Vnt.Core.Storage.ImageFiles.FolderName)}. Edit the ones with Japanese " +
                "text, keeping each picture's name, size and format.");
        }

        if (result.NewlyRemovedCount > 0)
        {
            context.Out.WriteLine(
                $"{Count(result.NewlyRemovedCount, "translation")} no longer matched the game's text; " +
                "they were kept under \"removed\" in their files.");
        }

        if (outcome.CreatedPrompt)
        {
            context.Out.WriteLine(
                $"Created {GoldenPrompt.FileName}, the translation brief for 'vnt translate'. Edit it to set the tone and how each character speaks.");
        }

        context.Out.WriteLine("Next: translate the files, then run vnt import");
        return ExitCodes.Success;
    }

    public static async Task<int> ImportAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        ImportResult result = await PipelineWorkflow.ImportAsync(project, ct);

        WriteWarnings(context, result.Warnings);
        context.Out.WriteLine(
            $"Imported {Count(result.FileCount, "file")}: {result.TranslatedCount:N0} of {Count(result.TotalCount, "line")} translated.");
        if (result.NameCount > 0)
        {
            context.Out.WriteLine($"Speaker names: {result.NamesTranslated:N0} of {result.NameCount:N0} translated.");
        }

        if (result.ImageCount > 0)
        {
            context.Out.WriteLine($"Interface images: {result.ImagesEdited:N0} of {result.ImageCount:N0} edited.");
        }

        context.Out.WriteLine("Next: vnt repack");
        return ExitCodes.Success;
    }

    public static async Task<int> StatusAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        StatusResult result = await PipelineWorkflow.StatusAsync(project, ct);

        int nameWidth = Math.Max("SCRIPT".Length, result.Scripts.Select(s => s.Script.Length).DefaultIfEmpty(0).Max());
        context.Out.WriteLine($"{"SCRIPT".PadRight(nameWidth)}  {"LINES",7}  {"TRANSLATED",10}  {"REVIEWED",8}  {"MACHINE",7}");
        foreach (ScriptStatus script in result.Scripts)
        {
            context.Out.WriteLine(
                $"{script.Script.PadRight(nameWidth)}  {script.Lines,7:N0}  {script.Translated,10:N0}  {script.Reviewed,8:N0}  {script.Machine,7:N0}" +
                (script.Unusable > 0 ? $"  ({script.Unusable:N0} refused or failed)" : ""));
        }

        double percent = result.Lines == 0 ? 0 : 100.0 * result.Translated / result.Lines;
        context.Out.WriteLine();
        context.Out.WriteLine($"Total: {result.Translated:N0} of {Count(result.Lines, "line")} translated ({percent:0.0}%).");
        if (result.NameCount > 0)
        {
            context.Out.WriteLine($"Speaker names: {result.NamesTranslated:N0} of {result.NameCount:N0} translated.");
        }

        if (result.ImageCount > 0)
        {
            context.Out.WriteLine($"Interface images: {result.ImagesEdited:N0} of {result.ImageCount:N0} edited.");
        }

        if (!result.FromTranslationFiles)
        {
            context.Out.WriteLine("Counted from the unpacked scripts; run 'vnt export' to create the translation files.");
        }

        return ExitCodes.Success;
    }

    public static async Task<int> ValidateAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        ValidationResult result = await PipelineWorkflow.ValidateAsync(services.Workflows, project, ct);

        foreach (ValidationIssue issue in result.Issues)
        {
            string level = issue.Severity == IssueSeverity.Error ? "error" : "warning";
            context.Out.WriteLine($"{level}: {issue.UnitId ?? issue.Script}: {issue.Message}");
        }

        if (result.Issues.Count > 0)
        {
            context.Out.WriteLine();
        }

        string images = result.CheckedImages > 0 ? $" and {Count(result.CheckedImages, "edited image")}" : "";
        context.Out.WriteLine(
            $"Checked {Count(result.CheckedLines, "translated line")}{images}: {Count(result.Errors, "error")}, {Count(result.Warnings, "warning")}.");
        if (result.Untranslated > 0 || result.NamesUntranslated > 0)
        {
            context.Out.WriteLine(
                $"Not translated yet: {Count(result.Untranslated, "line")}" +
                (result.NamesUntranslated > 0 ? $" and {Count(result.NamesUntranslated, "speaker name")}." : "."));
        }

        if (result.LinesWithErrors > 0)
        {
            context.Out.WriteLine(
                $"{Count(result.LinesWithErrors, "line")} {(result.LinesWithErrors == 1 ? "has an error" : "have errors")} from 'vnt translate', in " +
                $"{(result.LinesWithErrors == 1 ? "its" : "their")} \"error\" field. Run 'vnt translate' to try again, or translate " +
                $"{(result.LinesWithErrors == 1 ? "it" : "them")} yourself and run 'vnt import'.");
        }

        if (result.ShrunkLines > 0)
        {
            context.Out.WriteLine(
                $"{Count(result.ShrunkLines, "line")} too long for the message window at the normal size will be drawn smaller to fit.");
        }

        if (result.SplitLines > 0)
        {
            context.Out.WriteLine(
                $"{Count(result.SplitLines, "line")} too long for the message window will be split into several messages, one click each.");
        }

        return result.Errors > 0 ? ExitCodes.Error : ExitCodes.Success;
    }

    public static async Task<int> RepackAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        bool test = invocation.HasOption("test");
        bool wrapTest = invocation.HasOption("wrap-test");
        if (test && wrapTest)
        {
            context.Error.WriteLine("error: --test and --wrap-test build different test patches. Use one of them.");
            return ExitCodes.Usage;
        }

        bool flagScripts = invocation.HasOption("flag-scripts");
        if (flagScripts && (test || wrapTest))
        {
            context.Error.WriteLine("error: --flag-scripts builds the real patch, not a test patch. Use it without --test or --wrap-test.");
            return ExitCodes.Usage;
        }

        Project project = await OpenProjectAsync(services, invocation, context, ct);
        IReadOnlyList<TestCase>? cases = null;
        if (test)
        {
            TestRun run = await PipelineWorkflow.LoadTestRunAsync(services.Workflows, project, ct);
            if (run.Created)
            {
                context.Out.WriteLine($"Created {TestRunFile.FileName} with the default cases. Edit it to change the test lines.");
            }

            cases = run.Cases;
        }

        RepackResult result = await PipelineWorkflow.RepackAsync(
            services.Workflows, project, new RepackOptions(wrapTest, invocation.Option("script"), cases, flagScripts), ct);

        if (result.Test is { } report)
        {
            WriteTestReport(context, result, report);
            return ExitCodes.Success;
        }

        if (result.WrapTest is { } info)
        {
            WriteWrapTestInstructions(context, result, info);
            return ExitCodes.Success;
        }

        if (result.Flags is { } flags)
        {
            WriteFlags(context, flags);
            if (result.LineCount > 0 || result.NameCount > 0)
            {
                context.Out.WriteLine(
                    $"Also in the patch: {Count(result.LineCount, "translated line")}" +
                    (result.NameCount > 0 ? $" and {Count(result.NameCount, "speaker name")}." : "."));
            }
        }
        else if (result.ScriptCount > 0)
        {
            context.Out.WriteLine(
                $"Patched {Count(result.ScriptCount, "script")} with {Count(result.LineCount, "translated line")}" +
                (result.NameCount > 0 ? $" and {Count(result.NameCount, "speaker name")}." : "."));
        }

        if (result.NameTables is { Count: > 0 } tables)
        {
            context.Out.WriteLine($"Wrote the translated names into {string.Join(", ", tables)} too, where the game looks speakers up by name.");
        }

        if (result.ImageCount > 0)
        {
            context.Out.WriteLine($"Added {Count(result.ImageCount, "edited interface image")}.");
        }
        if (result.ShrunkLines > 0)
        {
            context.Out.WriteLine(
                $"{Count(result.ShrunkLines, "line")} too long for the message window at the normal size " +
                $"{(result.ShrunkLines == 1 ? "is" : "are")} drawn smaller to fit (down to {result.SmallestScale}%).");
        }

        if (result.SplitLines > 0)
        {
            context.Out.WriteLine(
                $"{Count(result.SplitLines, "line")} too long for the message window " +
                $"{(result.SplitLines == 1 ? "is" : "are")} split into several messages, one click each.");
        }

        foreach (string patchPath in result.PatchPaths)
        {
            context.Out.WriteLine($"Built {patchPath}{EncryptionNote(result)}");
        }

        if (result.Flags is not null)
        {
            context.Out.WriteLine("Next: run 'vnt install' and start a new game: the first name you see is the script it opens with.");
            context.Out.WriteLine("When done, run 'vnt repack' and 'vnt install' for the patch without the names, or 'vnt uninstall'.");
            return ExitCodes.Success;
        }

        context.Out.WriteLine("Next: vnt install");
        return ExitCodes.Success;
    }

    private static string EncryptionNote(RepackResult result) => result.Encryption is { } note ? $" ({note})" : "";

    /// <summary><c>repack --flag-scripts</c>: how many scripts show their names, and which don't, and why.</summary>
    private static void WriteFlags(CommandContext context, IReadOnlyList<ScriptFlag> flags)
    {
        static string SuchAs(IEnumerable<string> items)
        {
            List<string> list = [.. items.Take(4)];
            return list.Count < 4 ? string.Join(", ", list) : string.Join(", ", list.Take(3)) + ", …";
        }

        List<ScriptFlag> flagged = [.. flags.Where(f => f.IsFlagged)];
        context.Out.WriteLine(
            $"Flagged {Count(flagged.Count, "script")}: the first dialogue line of each shows the script's name instead, as in the translation folder.");
        List<ScriptFlag> fullWidth = [.. flagged.Where(f => f.Text != f.Script)];
        if (fullWidth.Count > 0)
        {
            context.Out.WriteLine(
                $"{Count(fullWidth.Count, "name")} {(fullWidth.Count == 1 ? "has" : "have")} full-width characters where the game can't show " +
                $"the plain ones: {SuchAs(fullWidth.Select(f => f.Text!))}");
        }

        foreach (IGrouping<string?, ScriptFlag> group in flags.Where(f => !f.IsFlagged).GroupBy(f => f.Problem))
        {
            context.Out.WriteLine($"Not flagged, {group.Key}: {Count(group.Count(), "script")} ({SuchAs(group.Select(f => f.Script))})");
        }
    }

    /// <summary><c>repack --test</c>: where each case went, how it will look, and what to check in the game.</summary>
    private static void WriteTestReport(CommandContext context, RepackResult result, TestPatchReport report)
    {
        foreach (string patchPath in result.PatchPaths)
        {
            context.Out.WriteLine($"Built a test patch: {patchPath}{EncryptionNote(result)}");
        }

        context.Out.WriteLine($"It replaces the real patch until you run 'vnt repack'. The cases are in {TestRunFile.FileName}.");
        if (result.WrapTest is { } wrap)
        {
            context.Out.WriteLine($"Current word wrap: {wrap.Settings.Describe()}.");
        }

        int width = report.Cases.Max(c => Label(c.Case).Length);
        void WriteGroup(string title, IEnumerable<TestCaseReport> cases, Func<TestCaseReport, string> where)
        {
            List<TestCaseReport> list = [.. cases];
            if (list.Count == 0)
            {
                return;
            }

            context.Out.WriteLine();
            context.Out.WriteLine(title);
            foreach (TestCaseReport c in list)
            {
                context.Out.WriteLine($"  {Label(c.Case).PadRight(width)}  {where(c)}");
            }
        }

        WriteGroup(
            $"In {report.Script} (start a new game), from its first line, one after another:",
            report.Cases.Where(c => c.Outcome == TestCaseOutcome.Placed).OrderBy(c => c.Unit!.Context.Order),
            c => $"{c.Unit!.Id[c.Script!.Length..]}  {c.Detail}");
        WriteGroup(
            "Elsewhere (save before it):",
            report.Cases.Where(c => c.Outcome == TestCaseOutcome.Elsewhere),
            c => $"{c.Unit!.Id}  {c.Detail}");
        WriteGroup("Not in this game:", report.Cases.Where(c => c.Outcome == TestCaseOutcome.NotInGame), c => c.Detail);
        WriteGroup(
            "Skipped:",
            report.Cases.Where(c => c.Outcome == TestCaseOutcome.Skipped),
            c => c.Unit is null ? c.Detail : $"{c.Unit.Id}: {c.Detail}");

        if (result.WrapTest is { } ruler)
        {
            context.Out.WriteLine();
            context.Out.WriteLine("The ruler: count the characters on its first row: complete groups x 10 plus the last digit (a final 0 counts as 10).");
            context.Out.WriteLine(
                $"Set the width with 'vnt config wrap-width <n>', where n is that count x {ruler.DigitWidth:0.##} " +
                (ruler.Settings.Mode == WrapMode.Proportional ? "px (the width of one digit)." : "columns."));
        }

        context.Out.WriteLine();
        context.Out.WriteLine("Next: run 'vnt install' and start a new game. Also check the backlog, a save slot, and skip and auto mode.");
        context.Out.WriteLine("When done, run 'vnt repack' and 'vnt install' for the real patch, or 'vnt uninstall'.");

        // The marker a case's text starts with, such as "T1" in "T1: …" or "T13 Menu", in front of its name.
        static string Label(TestCase testCase)
        {
            string text = testCase.Text;
            int end = text.Length > 1 && text[0] == 'T' ? 1 + text.AsSpan(1).IndexOfAnyExcept("0123456789") : 0;
            bool marker = end > 1 && end < text.Length && text[end] is ':' or ' ';
            return marker ? $"{text[..end]} {testCase.Id}" : testCase.Id;
        }
    }

    private static void WriteWrapTestInstructions(CommandContext context, RepackResult result, WrapTestInfo test)
    {
        string unit = test.Settings.Mode == WrapMode.Proportional ? "px" : "columns";
        context.Out.WriteLine($"Built a word-wrap test patch: {result.PatchPath}{EncryptionNote(result)}");
        context.Out.WriteLine($"Current word wrap: {test.Settings.Describe()}.");
        context.Out.WriteLine();
        context.Out.WriteLine($"1. Run 'vnt install' and start a new game: the first lines of {test.Script} are replaced.");
        context.Out.WriteLine("2. The first line is a ruler of repeated \"1234567890\" that the game breaks wherever its window ends.");
        context.Out.WriteLine("   Count the characters on its first row: complete groups x 10 plus the last digit (a final 0 counts as 10).");
        context.Out.WriteLine(
            $"3. Set wrap.width in project.json to that count x {test.DigitWidth:0.##} {unit}" +
            (test.Settings.Mode == WrapMode.Proportional ? " (the width of one digit)." : "."));
        context.Out.WriteLine(
            $"4. The second line is a sample wrapped with the current settings (at most {test.Settings.MaxLines} lines), to check the result.");
        int step = 5;
        if (test.ShrinkScale is { } scale)
        {
            context.Out.WriteLine(
                $"{step++}. The third line is too long for the window at the normal size, so it's drawn at {scale}%: " +
                $"it should fit in {test.Settings.MaxLines} lines.");
        }

        context.Out.WriteLine($"{step}. When done, run 'vnt repack' and 'vnt install' again to build the real patch.");
    }

    public static async Task<int> InstallAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        IEngine engine = services.Engines.Get(project.Config.Engine);
        InstallResult result = await PipelineWorkflow.InstallAsync(services.Workflows, project, ct);

        foreach (string file in result.BackedUp)
        {
            context.Out.WriteLine($"Backed up the game's own {file} to {project.BackupDirectory}");
        }

        foreach (string file in result.RenamedToBak)
        {
            context.Out.WriteLine($"Renamed the game's own {file} to {file}{Installer.BakSuffix}, which keeps the original");
        }

        foreach (string bak in result.KeptBak)
        {
            context.Out.WriteLine($"Kept {bak}, the original from an earlier install");
        }

        context.Out.WriteLine($"Installed {string.Join(", ", result.Installed)} into {result.GameDirectory}");
        context.Out.WriteLine(engine.Patch == PatchKind.ReplacesArchive
            ? "Run 'vnt uninstall' to put the original back. Installing again needs a new 'vnt repack': the patch was moved, not copied."
            : "Run 'vnt uninstall' to remove it again.");
        return ExitCodes.Success;
    }

    public static async Task<int> UninstallAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await OpenProjectAsync(services, invocation, context, ct);
        WriteUninstall(context, await PipelineWorkflow.UninstallAsync(project, ct));
        return ExitCodes.Success;
    }

    /// <summary>What uninstalling removed and put back, for <c>vnt uninstall</c> and <c>vnt delete</c>.</summary>
    internal static void WriteUninstall(CommandContext context, UninstallResult result)
    {
        foreach (string file in result.RestoredFromBak)
        {
            context.Out.WriteLine($"Put the game's own {file} back from {file}{Installer.BakSuffix}, replacing the patch");
        }

        if (result.Removed.Count > 0)
        {
            context.Out.WriteLine($"Removed {string.Join(", ", result.Removed)} from {result.GameDirectory}");
        }
        else if (result.RestoredFromBak.Count == 0 && result.LeftAlone.Count == 0)
        {
            context.Out.WriteLine($"The patch was already gone from {result.GameDirectory}");
        }

        foreach (string file in result.Restored)
        {
            context.Out.WriteLine($"Restored the game's own {file}");
        }

        foreach (string file in result.LeftAlone)
        {
            context.Error.WriteLine(
                $"warning: {file}{Installer.BakSuffix} isn't in {result.GameDirectory}, so {file} was left as it is: it may be the original.");
        }
    }

    internal static async Task<Project> OpenProjectAsync(
        CommandServices services, Invocation invocation, CommandContext context, CancellationToken ct)
    {
        Project project = await ProjectWorkflow.OpenAsync(services.Workflows, invocation.Option("project"), ct);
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
