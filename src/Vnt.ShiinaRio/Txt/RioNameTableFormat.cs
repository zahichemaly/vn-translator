using System.Buffers.Binary;
using System.Text;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Models;

namespace Vnt.ShiinaRio.Txt;

/// <summary>
/// Tables the engine looks speakers up in by the name of the scripts' <c>【名前】</c> lines. A translated name the
/// table doesn't have finds nothing, so <c>repack</c> writes the translated names into the table too:
/// <list type="bullet">
/// <item><b><c>FAUTOTBL.BIN</c>, faces</b> (NUKITASHI, dev-docs/games/nukitashi.md): with <c>$FACE_AUTO,1</c>, a line
/// that no <c>$FACE</c> gave a face shows the face this table maps its speaker to, as seen in the game. Two lists of
/// the same length, each ended by an empty record: face pictures (<c>ASANE</c>, for <c>f\ASANE_01F.s25</c>), then
/// speakers (<c>麻沙音</c>). A record is a 4-byte number counting from 0, then the name: 36 bytes for a face, 44 for a
/// speaker. The file starts with the offsets of the first face's and the first speaker's name (8 and 0x224); the
/// second stands where the first face's number would be.</item>
/// <item><b><c>WINTBL.BIN</c>, standing pictures</b> (BLOODY RONDO, dev-docs/games/bloody-rondo.md): the speakers each
/// standing picture shows. Records of 404 bytes: the picture (<c>ru_01p.s25</c>, 36 bytes), 10 speaker names of 36
/// bytes, unused ones empty, and two 4-byte numbers. An empty record ends the table.</item>
/// </list>
/// Names are Shift-JIS, ended by a zero byte, and the rest of their field is zero. A translated name takes at most its
/// field less the zero byte. A speaker of <c>FAUTOTBL.BIN</c> gets 32 bytes, as a face, since what its last 8 bytes
/// hold isn't known (they're zero).
/// </summary>
internal sealed class RioNameTableFormat : IScriptFormat
{
    private const int FaceRecord = 36;
    private const int SpeakerRecord = 44;
    private const int FaceField = 32;

    private const int PictureRecord = 404;
    private const int PictureField = 36;
    private const int PictureNames = 10;

    /// <summary>A speaker's name in a table: where its field starts, the field's length, and the name.</summary>
    internal readonly record struct NameField(int Offset, int Size, string Name);

    /// <summary>
    /// Each known table, by file name: how to find the speaker names in it (null when it isn't laid out so), and what
    /// the game finds with it.
    /// </summary>
    private static readonly Dictionary<string, (Func<byte[], IReadOnlyList<NameField>?> Read, string Finds)> Layouts =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["FAUTOTBL.BIN"] = (FaceTable, "each speaker's face"),
            ["WINTBL.BIN"] = (PictureTable, "each speaker's standing picture"),
        };

    public string Id => "rio-name-table";

    public bool IsNameTable => true;

    public bool CanHandle(string path) => Layouts.ContainsKey(Path.GetFileName(path));

    /// <summary>
    /// A table holds no lines. Reading it checks its layout, so <c>unpack</c> says when a table can't take the translated
    /// names.
    /// </summary>
    public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile) =>
        Fields(path, data) is null
            ? throw new InvalidDataException(
                "it isn't laid out as vnt knows, so translated speaker names can't be written into it and the game may not " +
                "find what it looks up by speaker name")
            : [];

    /// <summary>
    /// The speaker names of the table <paramref name="data"/>, in order; null when the table isn't laid out as vnt
    /// knows.
    /// </summary>
    internal static IReadOnlyList<NameField>? Fields(string path, byte[] data) =>
        Layouts.TryGetValue(Path.GetFileName(path), out var layout) ? layout.Read(data) : null;

    /// <summary>
    /// The table with each name <see cref="PatchContent.Names"/> translates replaced. A table vnt can't read stays as it
    /// is (<c>unpack</c> warned about it).
    /// </summary>
    public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile)
    {
        byte[]? patched = null;
        foreach (NameField field in Fields(path, data) ?? [])
        {
            if (!content.Names.TryGetValue(field.Name, out string? english) || english == field.Name)
            {
                continue;
            }

            if (Problem(english, field, path) is { } problem)
            {
                throw new VntException($"The speaker name '{english}' (for {field.Name}) can't be used: {problem}.");
            }

            patched ??= (byte[])data.Clone();
            Span<byte> target = patched.AsSpan(field.Offset, field.Size);
            target.Clear();
            RioText.ShiftJis.GetBytes(english, target);
        }

        return patched ?? data;
    }

    public IReadOnlyList<(string Name, string Problem)> CheckNames(string path, byte[] data, IReadOnlyDictionary<string, string> names) =>
        [.. (Fields(path, data) ?? [])
            .Where(f => names.TryGetValue(f.Name, out string? english) && english != f.Name)
            .Select(f => (f.Name, Problem: Problem(names[f.Name], f, path)))
            .Where(p => p.Problem is not null)
            .Select(p => (p.Name, p.Problem!))
            .Distinct()];

    /// <summary>Tables hold no lines to translate.</summary>
    public IReadOnlyList<string> CheckTranslation(string translation) => [];

    /// <summary>Why the English name can't take the place of the field's name, or null when it can.</summary>
    private static string? Problem(string english, NameField field, string path)
    {
        int bytes;
        try
        {
            bytes = RioText.ShiftJis.GetByteCount(english);
        }
        catch (EncoderFallbackException)
        {
            return "it has characters Shift-JIS can't hold";
        }

        int room = field.Size - 1;
        string file = Path.GetFileName(path);
        return bytes > room
            ? $"it's longer than {room} bytes, the room for it in the table where the game finds {Layouts[file].Finds} ({file.ToUpperInvariant()})"
            : null;
    }

    /// <summary>The speakers of <c>FAUTOTBL.BIN</c> (see the class's summary).</summary>
    private static IReadOnlyList<NameField>? FaceTable(byte[] data)
    {
        const int firstFace = 8;
        if (data.Length < firstFace || ReadInt(data, 0) != firstFace)
        {
            return null;
        }

        int faces = 0;
        for (; ; faces++)
        {
            int name = firstFace + (FaceRecord * faces);
            if (name + FaceField > data.Length || (faces > 0 && ReadInt(data, name - 4) != faces) || Name(data, name, FaceField) is not { } face)
            {
                return null;
            }

            if (face.Length == 0)
            {
                break;
            }
        }

        int firstSpeaker = firstFace + (FaceRecord * (faces + 1));
        if (ReadInt(data, 4) != firstSpeaker)
        {
            return null;
        }

        var speakers = new List<NameField>(faces);
        for (int i = 0; ; i++)
        {
            int name = firstSpeaker + (SpeakerRecord * i);
            if (name + FaceField > data.Length || ReadInt(data, name - 4) != i || Name(data, name, FaceField) is not { } speaker)
            {
                return null;
            }

            if (speaker.Length == 0)
            {
                break;
            }

            speakers.Add(new NameField(name, FaceField, speaker));
        }

        return speakers.Count == faces ? speakers : null;
    }

    /// <summary>The speakers of <c>WINTBL.BIN</c> (see the class's summary).</summary>
    private static IReadOnlyList<NameField>? PictureTable(byte[] data)
    {
        if (data.Length == 0 || data.Length % PictureRecord != 0)
        {
            return null;
        }

        var speakers = new List<NameField>();
        int records = data.Length / PictureRecord;
        for (int r = 0; r < records; r++)
        {
            int start = r * PictureRecord;
            bool last = r == records - 1;
            if (Name(data, start, PictureField) is not { } picture
                || last != (picture.Length == 0)
                || (!last && !picture.EndsWith(".s25", StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            for (int n = 1; n <= PictureNames; n++)
            {
                int offset = start + (PictureField * n);
                if (Name(data, offset, PictureField) is not { } speaker)
                {
                    return null;
                }

                if (speaker.Length > 0)
                {
                    speakers.Add(new NameField(offset, PictureField, speaker));
                }
            }
        }

        return speakers;
    }

    /// <summary>The Shift-JIS name ending in a zero byte inside the field; null when there's no zero byte or it isn't Shift-JIS.</summary>
    private static string? Name(byte[] data, int offset, int size)
    {
        int length = data.AsSpan(offset, size).IndexOf((byte)0);
        if (length < 0)
        {
            return null;
        }

        try
        {
            return RioText.ShiftJis.GetString(data, offset, length);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static int ReadInt(byte[] data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
}
