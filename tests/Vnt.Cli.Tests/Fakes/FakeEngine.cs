using System.Globalization;
using System.IO.Compression;
using System.Text;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Text;

namespace Vnt.Cli.Tests.Fakes;

/// <summary>
/// A tiny engine for testing the pipeline: games are folders with a <c>fakegame.txt</c> marker, archives are zip
/// files named <c>data.fakearc</c>, <c>patch.fakearc</c>, <c>patch2.fakearc</c>, …, and scripts are
/// <c>.fakescript</c> text files.
/// </summary>
internal sealed class FakeEngine : IEngine
{
    public const string MarkerFile = "fakegame.txt";
    private const string Extension = ".fakearc";

    public string Id => "fake";

    public string DisplayName => "Fake";

    public IArchiveFormat? Archive { get; } = new FakeArchiveFormat();

    /// <summary>
    /// When set, building an archive also writes a file of this name beside it, which changes with it, like the index of
    /// a SystemNNN picture pack (see <see cref="ArchiveBuildResult.Companions"/>).
    /// </summary>
    public string? ArchiveCompanion
    {
        get => ((FakeArchiveFormat)Archive!).Companion;
        init => ((FakeArchiveFormat)Archive!).Companion = value;
    }

    /// <summary>The engine's script format, so tests can change how it behaves.</summary>
    public FakeScriptFormat Format { get; } = new();

    /// <summary>Tables the game looks speakers up in by name (see <see cref="FakeNameTableFormat"/>).</summary>
    public FakeNameTableFormat NameTables { get; } = new();

    /// <summary>Names the game looks sprites up by and a viewer shows (see <see cref="FakeKeyListFormat"/>).</summary>
    public FakeKeyListFormat KeyLists { get; } = new();

    public IReadOnlyList<IScriptFormat> ScriptFormats => [Format, NameTables, KeyLists];

    public double Detect(string gameDirectory) => File.Exists(Path.Combine(gameDirectory, MarkerFile)) ? 1 : 0;

    /// <summary>
    /// When set, the patch replaces data.fakearc, like Shiina Rio's: it's built from the original, installed after
    /// renaming the original to data.fakearc.BAK, and the .BAK is read instead while it's there.
    /// </summary>
    public bool ReplacesArchive { get; init; }

    public PatchKind Patch => ReplacesArchive ? PatchKind.ReplacesArchive : PatchKind.NewArchive;

    /// <summary>What CheckGameFolder returns.</summary>
    public string? GameFolderProblem { get; set; }

    public string? CheckGameFolder(string gameDirectory) => GameFolderProblem;

    public IReadOnlyList<string> FindArchives(string gameDirectory, string? ownPatchFileName) =>
        Directory.EnumerateFiles(gameDirectory, "*" + Extension)
            .Where(p => Path.GetExtension(p) == Extension)
            .Where(p => ReplacesArchive || !string.Equals(Path.GetFileName(p), ownPatchFileName, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => PatchNumber(Path.GetFileNameWithoutExtension(p)))
            .Select(p => ReplacesArchive && File.Exists(p + ".BAK") ? p + ".BAK" : p)
            .ToList();

    /// <summary>For a patch that replaces archives: each file goes into the last archive holding it, as Shiina Rio's do.</summary>
    public IReadOnlyDictionary<string, string> AssignPatchArchives(string gameDirectory, IReadOnlyCollection<string> entryPaths)
    {
        var holders = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in FindArchives(gameDirectory, null))
        {
            foreach (string entry in FakeGame.ReadArchive(path).Keys)
            {
                holders[GetOverrideKey(entry)] = Path.GetFileName(path).Replace(".BAK", "", StringComparison.Ordinal);
            }
        }

        return entryPaths.ToDictionary(p => p, p => holders[GetOverrideKey(p)], StringComparer.OrdinalIgnoreCase);
    }

    public string ChoosePatchFileName(string gameDirectory)
    {
        if (ReplacesArchive)
        {
            return "data" + Extension;
        }

        int highest = Directory.EnumerateFiles(gameDirectory, "*" + Extension)
            .Select(p => PatchNumber(Path.GetFileNameWithoutExtension(p)))
            .DefaultIfEmpty(0)
            .Max();
        return highest == 0 ? "patch" + Extension : $"patch{highest + 1}{Extension}";
    }

    /// <summary>When set, files replace each other by file name alone, like KiriKiri's.</summary>
    public bool OverrideByFileName { get; init; }

    public string GetOverrideKey(string entryPath) =>
        (OverrideByFileName ? Path.GetFileName(entryPath) : entryPath).ToLowerInvariant();

    /// <summary>When set, patch entries keep only their file name, like KiriKiri's.</summary>
    public bool FlattenPatchPaths { get; init; }

    /// <summary>When set, files at the root of data.fakearc can't be replaced, like those of KiriKiri's data.xp3.</summary>
    public bool ProtectDataRoot { get; init; }

    public bool IsReplaceable(string archivePath, string entryPath) =>
        !(ProtectDataRoot && Path.GetFileName(archivePath) == "data" + Extension && !entryPath.Contains('/', StringComparison.Ordinal));

    public string GetPatchEntryPath(string scriptPath) => FlattenPatchPaths ? Path.GetFileName(scriptPath) : scriptPath;

    /// <summary>When set, images whose first copy is in this folder are interface images, to edit.</summary>
    public string? UiImageFolder { get; init; }

    public bool IsUiImage(string? archivePath, string entryPath) =>
        UiImageFolder is not null
        && entryPath.StartsWith(UiImageFolder + "/", StringComparison.Ordinal)
        && (Vnt.Core.Images.ImageInfo.HasImageExtension(entryPath) || Sheets.CanHandle(entryPath));

    /// <summary>The engine's own image format, <c>.fakesheet</c> (see <see cref="FakeSheetFormat"/>).</summary>
    public FakeSheetFormat Sheets { get; } = new();

    public IReadOnlyList<Vnt.Core.Images.IImageContainerFormat> ImageContainers => [Sheets];

    /// <summary>What SuggestWrapAsync returns.</summary>
    public WrapSettings? SuggestedWrap { get; set; }

    /// <summary>The extracted folder SuggestWrapAsync was last given.</summary>
    public string? LastWrapFolder { get; private set; }

    public Task<WrapSettings?> SuggestWrapAsync(
        string gameDirectory, string projectDirectory, string? extractedFolder, CancellationToken cancellationToken)
    {
        LastWrapFolder = extractedFolder;
        return Task.FromResult(SuggestedWrap);
    }

    public IFontMetrics? LoadFont(string fileName, byte[] data) => null;

    /// <summary>What LearnPatchEncryptionAsync returns; when ready, it also writes the fake key file.</summary>
    public PatchEncryptionResult? PatchEncryption { get; set; }

    /// <summary>The extracted folder the last LearnPatchEncryptionAsync was given (null after a normal unpack).</summary>
    public string? LastEncryptionFolder { get; private set; }

    /// <summary>What CheckArchiveKeysAsync says about encrypted archives; null for none. Finding the keys clears it.</summary>
    public string? ArchiveKeysQuestion { get; set; }

    /// <summary>How many times FindArchiveKeysAsync ran.</summary>
    public int KeySearches { get; private set; }

    public Task<string?> CheckArchiveKeysAsync(
        string gameDirectory, string? ownPatchFileName, string projectDirectory, CancellationToken cancellationToken) =>
        Task.FromResult(ArchiveKeysQuestion);

    public Task<string> FindArchiveKeysAsync(
        string gameDirectory, string? ownPatchFileName, string projectDirectory, CancellationToken cancellationToken)
    {
        KeySearches++;
        ArchiveKeysQuestion = null;
        return Task.FromResult("Found the fake keys.");
    }

    public async Task<PatchEncryptionResult?> LearnPatchEncryptionAsync(
        string gameDirectory, string? ownPatchFileName, string? extractedFolder, string projectDirectory, CancellationToken cancellationToken)
    {
        LastEncryptionFolder = extractedFolder;
        if (PatchEncryption is { Ready: true })
        {
            await File.WriteAllTextAsync(Path.Combine(projectDirectory, FakeArchiveFormat.KeyFile), "key", cancellationToken);
        }

        return PatchEncryption;
    }

    public Task<InspectionReport> InspectAsync(string gameDirectory, string? ownPatchFileName, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> archives = FindArchives(gameDirectory, ownPatchFileName);
        var rows = archives.Select(a => new InspectionRow(Path.GetFileName(a), $"{new FileInfo(a).Length} bytes")).ToList();
        return Task.FromResult(new InspectionReport(
            [new InspectionSection("Archives (load order)", rows)],
            [$"Our patch will be named {ChoosePatchFileName(gameDirectory)}."]));
    }

    private static int PatchNumber(string name) =>
        name == "patch" ? 1
        : name.StartsWith("patch", StringComparison.Ordinal) && int.TryParse(name[5..], CultureInfo.InvariantCulture, out int n) ? n
        : 0;
}

/// <summary>
/// A file of named pictures standing in for an engine's own image format, such as Shiina Rio's <c>.S25</c>:
/// <c>SHEET</c>, the number of pictures, then for each its name's length and name, width, height (4 bytes each) and
/// RGBA pixels. A picture named <c>damaged</c> can't be decoded. A <c>.fakepic</c> file is the same, holding one
/// picture, which is offered beside it as a PNG of its name, as SystemNNN offers a picture with a mask.
/// </summary>
internal sealed class FakeSheetFormat : Vnt.Core.Images.IImageContainerFormat
{
    public bool CanHandle(string path) =>
        path.EndsWith(".fakesheet", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".fakepic", StringComparison.OrdinalIgnoreCase);

    public string PicturePath(string path, string picture) =>
        path.EndsWith(".fakepic", StringComparison.OrdinalIgnoreCase)
            ? Path.ChangeExtension(path, ".png")
            : Vnt.Core.Storage.ImageEntry.PicturePath(path, picture);

    public Vnt.Core.Images.IImageContainer Open(byte[] data) => new Sheet(Read(data));

    /// <summary>A sheet file holding these pictures, in this order.</summary>
    public static byte[] Write(IReadOnlyList<(string Name, Vnt.Core.Images.RgbaImage Picture)> pictures)
    {
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write("SHEET"u8);
        writer.Write(pictures.Count);
        foreach ((string name, Vnt.Core.Images.RgbaImage picture) in pictures)
        {
            writer.Write((byte)name.Length);
            writer.Write(Encoding.ASCII.GetBytes(name));
            writer.Write(picture.Width);
            writer.Write(picture.Height);
            writer.Write(picture.Pixels);
        }

        writer.Flush();
        return output.ToArray();
    }

    /// <summary>The pictures of a sheet file, in order.</summary>
    public static List<(string Name, Vnt.Core.Images.RgbaImage Picture)> Read(byte[] data)
    {
        if (!data.AsSpan().StartsWith("SHEET"u8))
        {
            throw new InvalidDataException("it isn't a sheet");
        }

        using var reader = new BinaryReader(new MemoryStream(data, 5, data.Length - 5));
        int count = reader.ReadInt32();
        var pictures = new List<(string, Vnt.Core.Images.RgbaImage)>();
        for (int i = 0; i < count; i++)
        {
            string name = Encoding.ASCII.GetString(reader.ReadBytes(reader.ReadByte()));
            int width = reader.ReadInt32();
            int height = reader.ReadInt32();
            pictures.Add((name, new Vnt.Core.Images.RgbaImage(width, height, reader.ReadBytes(width * height * 4))));
        }

        return pictures;
    }

    /// <summary>A picture of one colour.</summary>
    public static Vnt.Core.Images.RgbaImage Solid(int width, int height, byte red, byte alpha = 255)
    {
        var picture = new Vnt.Core.Images.RgbaImage(width, height);
        for (int i = 0; i < picture.Pixels.Length; i += 4)
        {
            (picture.Pixels[i], picture.Pixels[i + 3]) = (red, alpha);
        }

        return picture;
    }

    private sealed class Sheet(List<(string Name, Vnt.Core.Images.RgbaImage Picture)> pictures) : Vnt.Core.Images.IImageContainer
    {
        public IReadOnlyList<string> Pictures => [.. pictures.Select(p => p.Name)];

        public Vnt.Core.Images.RgbaImage Decode(string name) =>
            name == "damaged" ? throw new InvalidDataException("its picture 'damaged' is damaged") : pictures.Single(p => p.Name == name).Picture;

        public byte[] Replace(IReadOnlyDictionary<string, Vnt.Core.Images.RgbaImage> replaced) =>
            Write([.. pictures.Select(p => (p.Name, replaced.TryGetValue(p.Name, out Vnt.Core.Images.RgbaImage? picture) ? picture : p.Picture))]);
    }
}

/// <summary>Zip files standing in for game archives.</summary>
internal sealed class FakeArchiveFormat : IArchiveFormat
{
    public IArchiveReader Open(string archivePath) => new Reader(ZipFile.OpenRead(archivePath));

    /// <summary>A file in the project's folder named <see cref="KeyFile"/> stands in for a learned patch key.</summary>
    public const string KeyFile = "fake-patch.key";

    /// <summary>With an original, the patch is a copy of it with the files swapped in.</summary>
    public Task<ArchiveBuildResult> BuildAsync(
        string outputPath, IReadOnlyList<PackFile> files, string? originalArchive, string projectDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        File.Delete(outputPath);
        using ZipArchive zip = ZipFile.Open(outputPath, ZipArchiveMode.Create);
        if (originalArchive is not null)
        {
            using ZipArchive original = ZipFile.OpenRead(originalArchive);
            foreach (ZipArchiveEntry entry in original.Entries.Where(e => files.All(f => f.EntryPath != e.FullName)))
            {
                using Stream source = entry.Open();
                using Stream target = zip.CreateEntry(entry.FullName).Open();
                source.CopyTo(target);
            }
        }

        foreach (PackFile file in files)
        {
            zip.CreateEntryFromFile(file.SourcePath, file.EntryPath);
        }

        if (Companion is not null)
        {
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(outputPath)!, Companion), $"the index of {Path.GetFileName(outputPath)}");
        }

        return Task.FromResult(new ArchiveBuildResult(
            File.Exists(Path.Combine(projectDirectory, KeyFile)) ? "encrypted with the fake key" : null,
            Companion is null ? null : [Companion]));
    }

    /// <summary>A file every build writes beside the archive, which changes with it (see <see cref="FakeEngine.ArchiveCompanion"/>).</summary>
    public string? Companion { get; set; }

    private sealed class Reader : IArchiveReader
    {
        private readonly ZipArchive _zip;

        public Reader(ZipArchive zip)
        {
            _zip = zip;
            Entries = zip.Entries
                .Where(e => e.Name.Length > 0)
                .Select(e => new ArchiveEntry(e.FullName, e.Length))
                .ToList();
        }

        public IReadOnlyList<ArchiveEntry> Entries { get; }

        public async Task ExtractAsync(ArchiveEntry entry, Stream destination, CancellationToken cancellationToken)
        {
            await using Stream source = _zip.GetEntry(entry.Path)!.Open();
            await source.CopyToAsync(destination, cancellationToken);
        }

        public void Dispose() => _zip.Dispose();
    }
}

/// <summary>
/// A table the game looks speakers up in by name, standing in for Shiina Rio's face table: <c>*.fakenames</c>, a
/// <c>name=picture</c> line for each speaker. It has room for names of up to <see cref="Room"/> characters.
/// </summary>
internal sealed class FakeNameTableFormat : IScriptFormat
{
    public const int Room = 8;

    public string Id => "fakenames";

    public bool IsNameTable => true;

    public bool CanHandle(string path) => path.EndsWith(".fakenames", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile) => [];

    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        string[] lines = Encoding.UTF8.GetString(data).Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string[] parts = lines[i].Split('=', 2);
            if (parts.Length == 2 && content.Names.TryGetValue(parts[0], out string? english))
            {
                lines[i] = english.Length <= Room ? $"{english}={parts[1]}" : throw new Vnt.Core.VntException($"No room for '{english}'.");
            }
        }

        return Encoding.UTF8.GetBytes(string.Join('\n', lines));
    }

    public IReadOnlyList<(string Name, string Problem)> CheckNames(string path, byte[] data, IReadOnlyDictionary<string, string> names) =>
        [.. Encoding.UTF8.GetString(data).Split('\n')
            .Select(line => line.Split('=', 2)[0])
            .Where(name => names.TryGetValue(name, out string? english) && english.Length > Room)
            .Select(name => (name, $"longer than {Room} characters, the room in {Path.GetFileName(path)}"))];

    public IReadOnlyList<string> CheckTranslation(string translation) => [];
}

/// <summary>
/// Names the game looks sprites up by and a sprite viewer shows, standing in for KAGEX's sprite information files:
/// <c>*.fakekeys</c>, a name on each line. A script with a <c># shows keys</c> line draws them.
/// </summary>
internal sealed class FakeKeyListFormat : IScriptFormat
{
    public string Id => "fakekeys";

    public bool HasShownKeys => true;

    public bool CanHandle(string path) => path.EndsWith(".fakekeys", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile) =>
        [.. Encoding.UTF8.GetString(data).Split('\n')
            .Select((name, i) => (Name: name.TrimEnd('\r'), Line: i + 1))
            .Where(l => l.Name.Length > 0)
            .Select(l => new TextUnit
            {
                Id = $"{path}#{l.Line}",
                Kind = TextKind.System,
                Source = l.Name,
                Context = new TextContext(l.Line, Line: l.Line, Note: "sprite viewer button"),
            })];

    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile) => data;

    public IReadOnlyList<string> CheckTranslation(string translation) => [];
}

/// <summary>
/// UTF-8 text scripts: <c>*label</c> lines, <c># comments</c>, <c>Speaker: text</c> dialogue and plain narration,
/// <c>&gt; text</c> choices, and <c>@key text</c> lines that use the text as a lookup key. A script with a
/// <c># shows keys</c> line draws the names of <see cref="FakeKeyListFormat"/>: it's given their translations as a
/// <c># keys: name=English, …</c> line at its end.
/// </summary>
internal sealed class FakeScriptFormat : IScriptFormat
{
    private const string KeyLine = "@key ";
    private const string ChoiceLine = "> ";
    private const string ShowsKeysLine = "# shows keys";

    public string Id => "fakescript";

    public bool CanShowKeys => true;

    public bool ShowsKeys(string path, byte[] data) =>
        Encoding.UTF8.GetString(data).Split('\n').Any(line => line.TrimEnd('\r') == ShowsKeysLine);

    public bool UsesLookupKeys => true;

    public IReadOnlyCollection<string> FindLookupKeys(string path, byte[] data) =>
        Encoding.UTF8.GetString(data).Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.StartsWith(KeyLine, StringComparison.Ordinal))
            .Select(line => line[KeyLine.Length..])
            .ToList();

    /// <summary>When set, a translation too long for the window is split into messages, written " || " apart.</summary>
    public bool CanSplitMessages { get; set; }

    /// <summary>A name with '#' would start a comment.</summary>
    public IReadOnlyList<string> CheckName(string name) => name.Contains('#') ? ["'#' would start a comment"] : [];

    /// <summary>Whether a line can show another speaker (see <see cref="PatchContent.Speakers"/>); on by default.</summary>
    public bool SetsSpeakers { get; set; } = true;

    public bool CanSetSpeakers(string path, byte[] data) => SetsSpeakers;

    public bool CanHandle(string path) => path.EndsWith(".fakescript", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile) =>
        Parse(path, data).Select(l => l.Unit).ToList();

    /// <summary>Line breaks in translations are written as " / ", since a line can't hold a newline.</summary>
    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        string[] lines = Encoding.UTF8.GetString(data).Split('\n');
        foreach ((int index, TextUnit unit) in Parse(path, data))
        {
            bool translated = content.Translations.TryGetValue(unit.Id, out string? translation);
            string? speaker = unit.Speaker is { } s && content.Names.TryGetValue(s, out string? name) ? name : unit.Speaker;
            if (translated && content.Speakers?.TryGetValue(unit.Id, out string? shown) == true)
            {
                speaker = shown.Length == 0 ? null : shown;
            }

            if (translated || speaker != unit.Speaker)
            {
                string lineEnd = lines[index].EndsWith('\r') ? "\r" : "";
                string text = translated
                    ? translation!.Replace("\n", " / ", StringComparison.Ordinal).Replace("\f", " || ", StringComparison.Ordinal)
                    : unit.Source;
                string prefix = unit.Kind == TextKind.Choice ? ChoiceLine : speaker is not null ? $"{speaker}: " : "";
                lines[index] = prefix + text + lineEnd;
            }
        }

        string script = string.Join('\n', lines);
        if (content.ShownKeys is { Count: > 0 } keys && ShowsKeys(path, data))
        {
            script += "# keys: " + string.Join(", ", keys.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key}={k.Value}")) + "\n";
        }

        return Encoding.UTF8.GetBytes(script);
    }

    /// <summary>A translation starting with '#' would become a comment line.</summary>
    public IReadOnlyList<string> CheckTranslation(string translation) =>
        translation.StartsWith('#') ? ["starts with '#', which makes the line a comment"] : [];

    /// <summary>A size marker like <c>{size 90%}</c> in front of the line.</summary>
    public string? ScaleText(string translation, int percent, double fontSize) => $"{{size {percent}%}}{translation}";

    private static List<(int Index, TextUnit Unit)> Parse(string path, byte[] data)
    {
        string[] lines = Encoding.UTF8.GetString(data).Split('\n');
        var result = new List<(int, TextUnit)>();
        string? label = null;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r');
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(KeyLine, StringComparison.Ordinal))
            {
                continue;
            }

            if (line.StartsWith('*'))
            {
                label = line;
                continue;
            }

            int order = result.Count + 1;
            if (line.StartsWith(ChoiceLine, StringComparison.Ordinal))
            {
                result.Add((i, new TextUnit
                {
                    Id = $"{path}#{order:D4}",
                    Kind = TextKind.Choice,
                    Source = line[ChoiceLine.Length..],
                    Context = new TextContext(order, label, i + 1),
                }));
                continue;
            }

            int colon = line.IndexOf(": ", StringComparison.Ordinal);
            result.Add((i, new TextUnit
            {
                Id = $"{path}#{order:D4}",
                Speaker = colon > 0 ? line[..colon] : null,
                Source = colon > 0 ? line[(colon + 2)..] : line,
                Context = new TextContext(order, label, i + 1),
            }));
        }

        return result;
    }
}
