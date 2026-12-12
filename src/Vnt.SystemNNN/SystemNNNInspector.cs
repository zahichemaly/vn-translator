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

        List<NnnPictures.PackListing> packs = NnnPictures.ReadPacks(gameDirectory);
        if (packs.Count > 0)
        {
            IReadOnlySet<string> named = NnnPictures.NamedByTheInterface(gameDirectory);
            List<NnnPictures.PackPicture> all = [.. packs.SelectMany(p => p.Pictures)];
            List<NnnPictures.PackPicture> ui = [.. all.Where(p => NnnPictures.IsInterface(p.Pack, p.Name, named))];
            int offered = ui.Count(p => p.Offered);
            sections.Add(new InspectionSection("Pictures",
            [
                new InspectionRow("Picture packs", $"{N(packs.Count)} in {NnnPictures.Folder} (.gtb and .gpk), with {N(all.Count)} pictures"),
                new InspectionRow("Kinds", string.Join(", ", all.GroupBy(p => p.Kind).OrderByDescending(g => g.Count()).Select(g => $"{N(g.Count())} {Describe(g.Key)}"))),
                new InspectionRow("Interface", $"{N(ui.Count)} pictures in {string.Join(", ", ui.Select(p => Path.GetFileNameWithoutExtension(p.Pack)).Distinct())}; {N(offered)} to edit"),
            ]));

            int masked = ui.Count(p => p.Kind is Gpk.GpkKind.BmpWithMask or Gpk.GpkKind.PackedBmpWithMask or Gpk.GpkKind.JpegWithMask);
            int bmps = ui.Count(p => p.Kind == Gpk.GpkKind.Bmp);
            if (masked + bmps > 0)
            {
                const string withAMask = "with a mask (a BMP, packed BMP or JPEG with a mask)";
                string asBmps = $"as {(bmps == 1 ? "a plain BMP" : "plain BMPs")}, whose rows and colours the engine reads in its own order";
                string how = masked > 0 && bmps > 0 ? $"in the engine's own ways: {N(masked)} {withAMask}, and {N(bmps)} {asBmps}"
                    : masked > 0 ? withAMask
                    : asBmps;
                findings.Add(
                    $"{N(masked + bmps)} interface {(masked + bmps == 1 ? "picture is" : "pictures are")} stored {how}. " +
                    "'vnt unpack' offers each as a PNG, a mask as its transparency, and the patch stores an edited one so the " +
                    "engine reads it as it is.");
            }

            if (ui.Count > offered)
            {
                int unknown = ui.Count - offered;
                findings.Add(
                    $"{N(unknown)} interface {(unknown == 1 ? "picture is" : "pictures are")} stored in a way vnt doesn't know, " +
                    $"so 'vnt unpack' offers only the other {N(offered)}.");
            }

            foreach (NnnPictures.PackListing pack in packs.Where(p => p.Problem is not null))
            {
                findings.Add($"vnt can't read the picture pack {pack.Path}: {pack.Problem}.");
            }
        }

        if (unreadable.Count > 0)
        {
            findings.Add($"vnt can't read {N(unreadable.Count)} of the scripts: {string.Join(", ", unreadable.Take(5))}.");
        }

        string engine = programs.Count > 0 ? $"SystemNNN ({programs[0]})" : "SystemNNN";
        return new InspectionReport(sections, findings, engine);
    }

    private static string N(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string Describe(Gpk.GpkKind kind) => kind switch
    {
        Gpk.GpkKind.Png => "PNG",
        Gpk.GpkKind.Jpeg => "JPEG",
        Gpk.GpkKind.Bmp => "BMP",
        Gpk.GpkKind.BmpWithMask => "BMP with a mask",
        Gpk.GpkKind.PackedBmpWithMask => "packed BMP with a mask",
        Gpk.GpkKind.JpegWithMask => "JPEG with a mask",
        _ => "of unknown kinds",
    };
}
