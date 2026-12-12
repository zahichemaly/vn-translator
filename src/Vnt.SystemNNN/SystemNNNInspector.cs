using System.Globalization;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.SystemNNN.Spt;

namespace Vnt.SystemNNN;

/// <summary>What <c>vnt inspect</c> reports for a SystemNNN game: its program, text mode, scripts, message window and pictures.</summary>
internal static class SystemNNNInspector
{
    public static InspectionReport Inspect(string gameDirectory, CancellationToken cancellationToken)
    {
        var sections = new List<InspectionSection>();
        var findings = new List<string>();

        List<string> programs = [.. Directory.EnumerateFiles(gameDirectory, "*.exe")
            .Select(f => Path.GetFileName(f))
            .Where(n => !n.StartsWith("nnnConfig", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)];
        bool init2 = Directory.Exists(Path.Combine(gameDirectory, "init2"));
        NnnSettings? game = SystemNNNEngine.ReadSettings(gameDirectory, "game");
        int codeByte = game?.GetNumber("codeByte") ?? 2;
        sections.Add(new InspectionSection("Game",
        [
            new InspectionRow("Program", programs.Count > 0 ? string.Join(", ", programs) : "none found"),
            new InspectionRow("Settings", init2 ? "init2 (.fxf files, scrambled)" : "init (.xtx files)"),
            new InspectionRow("Text mode", codeByte == 1 ? "single-byte (codeByte 1)" : "full-width cells (codeByte 2, the default)"),
        ]));

        int scripts = 0, withText = 0, messages = 0, choices = 0;
        var speakers = new HashSet<string>(StringComparer.Ordinal);
        var unreadable = new List<string>();
        var format = new SptScriptFormat();
        var profile = new GameProfile(new System.Text.Json.Nodes.JsonObject());
        foreach (NnnFiles.FileEntry entry in NnnFiles.List(gameDirectory).Where(e => format.CanHandle(e.Path)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            scripts++;
            try
            {
                IReadOnlyList<TextUnit> units = format.Extract(entry.Path, File.ReadAllBytes(entry.Source), profile);
                withText += units.Count > 0 ? 1 : 0;
                messages += units.Count(u => u.Kind == TextKind.Dialogue);
                choices += units.Count(u => u.Kind == TextKind.Choice);
                speakers.UnionWith(units.Select(u => u.Speaker).OfType<string>());
            }
            catch (Vnt.Core.VntException)
            {
                unreadable.Add(entry.Path);
            }
        }

        sections.Add(new InspectionSection("Scripts",
        [
            new InspectionRow("Scripts", $"{N(scripts)} in {SystemNNNEngine.ScriptFolder}, {N(withText)} with text"),
            new InspectionRow("Messages", $"{N(messages)}, with {N(speakers.Count)} speaker names"),
            new InspectionRow("Choices", $"{N(choices)} options and questions"),
        ]));

        if (SystemNNNEngine.ReadSettings(gameDirectory, "printmessage") is { } window)
        {
            string path = SystemNNNEngine.SettingsPath(gameDirectory, "printmessage");
            sections.Add(new InspectionSection($"Message window ({path})",
            [
                new InspectionRow("Font size", window.Get("fontSize") ?? "not set"),
                new InspectionRow("Letter spacing", window.Get("space") ?? "not set"),
                new InspectionRow("Rows", window.Get("windowMessageNumber") ?? "not set"),
                new InspectionRow("Name", $"at most {window.Get("nameLengthMax") ?? "?"} characters"),
            ]));

        }
        else
        {
            findings.Add("No message window settings (printmessage) were found, so the word wrap width is a guess: check it with 'vnt repack --test'.");
        }

        if (game is null)
        {
            findings.Add($"No game settings ({SystemNNNEngine.SettingsPath(gameDirectory, "game")}) were found, so the patch can't set the text mode for English.");
        }
        else if (codeByte != SystemNNNEngine.SingleByteMode)
        {
            findings.Add(
                "The game draws every character in a full-width cell, so English looks spread out. The patch switches it to " +
                $"single-byte mode ('codeByte {SystemNNNEngine.SingleByteMode}' in {SystemNNNEngine.SettingsPath(gameDirectory, "game")}), " +
                "which draws narrow English letters but shows any Japanese left untranslated as garbage.");
        }

        string pictures = Path.Combine(gameDirectory, "dwq");
        int packs = Directory.Exists(pictures) ? Directory.EnumerateFiles(pictures, "*.gtb").Count() : 0;
        sections.Add(new InspectionSection("Pictures",
        [
            new InspectionRow("Picture packs", $"{N(packs)} in dwq (.gtb and .gpk)"),
        ]));
        if (packs > 0)
        {
            findings.Add("Interface pictures (dwq\\*.gpk) can't be edited yet: vnt translates the scripts' text only.");
        }

        if (unreadable.Count > 0)
        {
            findings.Add($"vnt can't read {N(unreadable.Count)} of the scripts: {string.Join(", ", unreadable.Take(5))}.");
        }

        string engine = programs.Count > 0 ? $"SystemNNN ({programs[0]})" : "SystemNNN";
        return new InspectionReport(sections, findings, engine);
    }

    private static string N(int value) => value.ToString("N0", CultureInfo.InvariantCulture);
}
