using Vnt.Core.Engines;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;
using Vnt.Workflows.Pipeline;
using Vnt.Workflows.Projects;

namespace Vnt.App.ViewModels;

/// <summary>
/// What the pipeline steps did, in the CLI's sentences, with buttons instead of commands: the app's pages name the
/// next step as a button, not as a command to type.
/// </summary>
internal static class PipelineText
{
    public static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count:N0} {noun}s";

    public static string Lines(IEnumerable<string> lines) => string.Join("\n", lines);

    /// <summary>What unpacking found; the warnings are shown apart.</summary>
    public static IEnumerable<string> Unpacked(Project project, UnpackResult result, string? fromFolder)
    {
        string source = fromFolder ?? Count(result.SourceCount, "archive");
        yield return $"Found {Count(result.UnitCount, "line")} in {Count(result.ScriptCount, "script")}, " +
            $"from {Count(result.FileCount, "file")} extracted from {source} into {project.RawDirectory}.";
        if (result.KeyLines > 0)
        {
            yield return $"Left out {Count(result.KeyLines, "interface line")} that the game also uses to look things up: " +
                "translating them would break those lookups.";
        }

        if (result.ImageCount > 0)
        {
            yield return $"Found {Count(result.ImageCount, "interface image")} to edit; exporting copies them for editing.";
        }

        if (result.KeptTranslations > 0)
        {
            yield return $"Kept {Count(result.KeptTranslations, "imported translation")}.";
        }

        if (result.KeptImages > 0)
        {
            yield return $"Kept {Count(result.KeptImages, "imported image")}.";
        }

        if (result.PatchEncryption is { Ready: true } encryption)
        {
            yield return encryption.Message;
        }
    }

    /// <summary>Word-wrap settings detected while unpacking; null when nothing was detected.</summary>
    public static string? WrapDetected(WrapSetup? setup) => setup switch
    {
        null => null,
        { Settings: { } wrap } => $"Word wrap: {wrap.Describe()}, detected from the game. Check it with the word-wrap calibration on the Build and install page.",
        { Problem: { } problem } => $"Word wrap couldn't be detected: {problem}",
        _ => "Word wrap wasn't detected. Set it up in Project settings.",
    };

    public static IEnumerable<string> Exported(Project project, ExportOutcome outcome)
    {
        ExportResult result = outcome.Result;
        yield return $"Wrote {Count(result.FileCount, "translation file")} to {project.TranslationDirectory} " +
            $"({Count(result.UnitCount, "line")}, {result.TranslatedCount:N0} translated).";
        if (result.NameCount > 0)
        {
            yield return $"Speaker names: {result.NamesTranslated:N0} of {result.NameCount:N0} translated in names.json.";
        }

        if (result.ImageCount > 0)
        {
            yield return $"Interface images: {result.ImagesEdited:N0} of {result.ImageCount:N0} edited in " +
                $"{Path.Combine(project.TranslationDirectory, ImageFiles.FolderName)}. Edit the ones with Japanese text, " +
                "keeping each picture's name, size and format.";
        }

        if (result.NewlyRemovedCount > 0)
        {
            yield return $"{Count(result.NewlyRemovedCount, "translation")} no longer matched the game's text; " +
                "they were kept under \"removed\" in their files.";
        }

        if (outcome.CreatedPrompt)
        {
            yield return $"Created {Vnt.Translation.GoldenPrompt.FileName}, the translation brief for AI translation. " +
                "Edit it to set the tone and how each character speaks.";
        }
    }

    public static IEnumerable<string> Imported(ImportResult result)
    {
        yield return $"Imported {Count(result.FileCount, "file")}: {result.TranslatedCount:N0} of {Count(result.TotalCount, "line")} translated.";
        if (result.NameCount > 0)
        {
            yield return $"Speaker names: {result.NamesTranslated:N0} of {result.NameCount:N0} translated.";
        }

        if (result.ImageCount > 0)
        {
            yield return $"Interface images: {result.ImagesEdited:N0} of {result.ImageCount:N0} edited.";
        }
    }

    /// <summary>The real patch, or the real patch with the scripts' names.</summary>
    public static IEnumerable<string> Built(RepackResult result)
    {
        if (result.Flags is { } flags)
        {
            foreach (string line in Flagged(flags))
            {
                yield return line;
            }

            if (result.LineCount > 0 || result.NameCount > 0)
            {
                yield return $"Also in the patch: {Count(result.LineCount, "translated line")}" +
                    (result.NameCount > 0 ? $" and {Count(result.NameCount, "speaker name")}." : ".");
            }
        }
        else if (result.ScriptCount > 0)
        {
            yield return $"Patched {Count(result.ScriptCount, "script")} with {Count(result.LineCount, "translated line")}" +
                (result.NameCount > 0 ? $" and {Count(result.NameCount, "speaker name")}." : ".");
        }

        if (result.NameTables is { Count: > 0 } tables)
        {
            yield return $"Wrote the translated names into {string.Join(", ", tables)} too, where the game looks speakers up by name.";
        }

        if (result.ImageCount > 0)
        {
            yield return $"Added {Count(result.ImageCount, "edited interface image")}.";
        }

        if (result.ShrunkLines > 0)
        {
            yield return $"{Count(result.ShrunkLines, "line")} too long for the message window at the normal size " +
                $"{(result.ShrunkLines == 1 ? "is" : "are")} drawn smaller to fit (down to {result.SmallestScale}%).";
        }

        if (result.SplitLines > 0)
        {
            yield return $"{Count(result.SplitLines, "line")} too long for the message window " +
                $"{(result.SplitLines == 1 ? "is" : "are")} split into several messages, one click each.";
        }

        foreach (string path in result.PatchPaths)
        {
            yield return $"Built {path}{EncryptionNote(result)}";
        }
    }

    public static string EncryptionNote(RepackResult result) => result.Encryption is { } note ? $" ({note})" : "";

    /// <summary>Which scripts show their names, and which don't, and why.</summary>
    private static IEnumerable<string> Flagged(IReadOnlyList<ScriptFlag> flags)
    {
        static string SuchAs(IEnumerable<string> items)
        {
            List<string> list = items.Take(4).ToList();
            return list.Count < 4 ? string.Join(", ", list) : string.Join(", ", list.Take(3)) + ", …";
        }

        List<ScriptFlag> flagged = flags.Where(f => f.IsFlagged).ToList();
        yield return $"Flagged {Count(flagged.Count, "script")}: the first dialogue line of each shows the script's name instead, as in the translation folder.";
        List<ScriptFlag> fullWidth = flagged.Where(f => f.Text != f.Script).ToList();
        if (fullWidth.Count > 0)
        {
            yield return $"{Count(fullWidth.Count, "name")} {(fullWidth.Count == 1 ? "has" : "have")} full-width characters where the game can't show " +
                $"the plain ones: {SuchAs(fullWidth.Select(f => f.Text!))}";
        }

        foreach (IGrouping<string?, ScriptFlag> group in flags.Where(f => !f.IsFlagged).GroupBy(f => f.Problem))
        {
            yield return $"Not flagged, {group.Key}: {Count(group.Count(), "script")} ({SuchAs(group.Select(f => f.Script))})";
        }
    }

    public static IEnumerable<string> Installed(Project project, InstallResult result, PatchKind kind)
    {
        foreach (string file in result.BackedUp)
        {
            yield return $"Backed up the game's own {file} to {project.BackupDirectory}.";
        }

        foreach (string file in result.RenamedToBak)
        {
            yield return $"Renamed the game's own {file} to {file}{Installer.BakSuffix}, which keeps the original.";
        }

        foreach (string bak in result.KeptBak)
        {
            yield return $"Kept {bak}, the original from an earlier install.";
        }

        yield return $"Installed {string.Join(", ", result.Installed)} into {result.GameDirectory}.";
        yield return kind == PatchKind.ReplacesArchive
            ? "Uninstall puts the original back. Installing again needs the patch built again: it was moved, not copied."
            : "Uninstall removes it again.";
    }

    /// <summary>What uninstalling did; the replaced archives left alone are warnings, shown apart.</summary>
    public static IEnumerable<string> Uninstalled(UninstallResult result)
    {
        foreach (string file in result.RestoredFromBak)
        {
            yield return $"Put the game's own {file} back from {file}{Installer.BakSuffix}, replacing the patch.";
        }

        if (result.Removed.Count > 0)
        {
            yield return $"Removed {string.Join(", ", result.Removed)} from {result.GameDirectory}.";
        }
        else if (result.RestoredFromBak.Count == 0 && result.LeftAlone.Count == 0)
        {
            yield return $"The patch was already gone from {result.GameDirectory}.";
        }

        foreach (string file in result.Restored)
        {
            yield return $"Restored the game's own {file}.";
        }
    }

    public static IEnumerable<string> LeftAlone(UninstallResult result) =>
        result.LeftAlone.Select(file =>
            $"{file}{Installer.BakSuffix} isn't in {result.GameDirectory}, so {file} was left as it is: it may be the original.");

    /// <summary>What validation found, for the review page and the one-click build.</summary>
    public static IEnumerable<string> Validated(ValidationResult result)
    {
        string images = result.CheckedImages > 0 ? $" and {Count(result.CheckedImages, "edited image")}" : "";
        yield return $"Checked {Count(result.CheckedLines, "translated line")}{images}: {Count(result.Errors, "error")}, {Count(result.Warnings, "warning")}.";
        if (result.Untranslated > 0 || result.NamesUntranslated > 0)
        {
            yield return $"Not translated yet: {Count(result.Untranslated, "line")}" +
                (result.NamesUntranslated > 0 ? $" and {Count(result.NamesUntranslated, "speaker name")}." : ".");
        }

        if (result.LinesWithErrors > 0)
        {
            yield return $"{Count(result.LinesWithErrors, "line")} {(result.LinesWithErrors == 1 ? "has an error" : "have errors")} from the last " +
                $"translation run; the Lines page shows why. Translate again to try {(result.LinesWithErrors == 1 ? "it" : "them")} again, " +
                "or write the English yourself.";
        }

        if (result.ShrunkLines > 0)
        {
            yield return $"{Count(result.ShrunkLines, "line")} too long for the message window at the normal size will be drawn smaller to fit.";
        }

        if (result.SplitLines > 0)
        {
            yield return $"{Count(result.SplitLines, "line")} too long for the message window will be split into several messages, one click each.";
        }
    }

    /// <summary>Where the ruler's width goes, for the calibration.</summary>
    public static string RulerUnit(WrapSettings settings) => settings.Mode == WrapMode.Proportional ? "px" : "columns";
}
