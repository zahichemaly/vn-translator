using System.Buffers.Binary;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.ShiinaRio.Txt;

namespace Vnt.ShiinaRio.Tests;

/// <summary>
/// The tables the engine looks speakers up in by name (<see cref="RioNameTableFormat"/>), on made-up tables laid out
/// like the test games': NUKITASHI's faces (FAUTOTBL.BIN) and BLOODY RONDO's standing pictures (WINTBL.BIN).
/// </summary>
[TestClass]
public sealed class RioNameTableFormatTests
{
    private const string Faces = "FAUTOTBL.BIN";
    private const string Pictures = "WINTBL.BIN";
    private static readonly GameProfile Profile = new(new System.Text.Json.Nodes.JsonObject());
    private readonly RioNameTableFormat _format = new();

    /// <summary>
    /// A face table: the offsets of the first face's and the first speaker's name, the faces (a number and a 32-byte
    /// name, the first number left out), an empty face, the speakers (a number and a 40-byte name), an empty speaker and
    /// 4 zero bytes. With the game's 14 names it's 1,208 bytes, as the game's.
    /// </summary>
    internal static byte[] FaceTable(string[] faces, string[] speakers)
    {
        int firstSpeaker = 8 + (36 * (faces.Length + 1));
        var data = new byte[firstSpeaker + (44 * (speakers.Length + 1))];
        BinaryPrimitives.WriteInt32LittleEndian(data, 8);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), firstSpeaker);
        for (int i = 0; i <= faces.Length; i++)
        {
            if (i > 0)
            {
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4 + (36 * i)), i);
            }

            Write(data, 8 + (36 * i), i < faces.Length ? faces[i] : "");
        }

        for (int i = 0; i <= speakers.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(firstSpeaker - 4 + (44 * i)), i);
            Write(data, firstSpeaker + (44 * i), i < speakers.Length ? speakers[i] : "");
        }

        return data;
    }

    /// <summary>A standing picture table: records of 404 bytes, a picture and 10 speaker names of 36 bytes, two numbers, and an empty record.</summary>
    private static byte[] PictureTable(params (string Picture, string[] Speakers)[] records)
    {
        var data = new byte[404 * (records.Length + 1)];
        for (int r = 0; r < records.Length; r++)
        {
            Write(data, 404 * r, records[r].Picture);
            for (int n = 0; n < records[r].Speakers.Length; n++)
            {
                Write(data, (404 * r) + (36 * (n + 1)), records[r].Speakers[n]);
            }

            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan((404 * r) + 396), 348);
        }

        return data;
    }

    private static void Write(byte[] data, int offset, string name) => RioText.ShiftJis.GetBytes(name, data.AsSpan(offset));

    private static string[] Speakers(string path, byte[] data) =>
        [.. RioNameTableFormat.Fields(path, data)?.Select(f => f.Name) ?? throw new AssertFailedException("The table isn't read.")];

    private byte[] Inject(string path, byte[] data, Dictionary<string, string> names) =>
        _format.Inject(path, data, new PatchContent(new Dictionary<string, string>(), names), Profile);

    [TestMethod]
    public void OnlyTheKnownTables_AreNameTables()
    {
        Assert.IsTrue(_format.IsNameTable);
        Assert.IsTrue(_format.CanHandle(Faces));
        Assert.IsTrue(_format.CanHandle("wintbl.bin"));
        Assert.IsFalse(_format.CanHandle("VOITBL.BIN"), "Voices are found by the commands' file names.");
        Assert.IsFalse(_format.CanHandle("FAUTOTBL.TXT"));

        IScriptFormat[] formats = [.. new ShiinaRioEngine().ScriptFormats];
        Assert.IsInstanceOfType<RioNameTableFormat>(formats.Single(f => f.CanHandle(Faces)));
        Assert.IsInstanceOfType<RioTxtScriptFormat>(formats.Single(f => f.CanHandle("01_C_00.TXT")));
    }

    [TestMethod]
    public void TheFaceTable_GivesItsSpeakers_AndTakesTheirTranslatedNames()
    {
        byte[] table = FaceTable(["ASANE", "FUMINO", "SAKIMORI"], ["麻沙音", "文乃", "防人老人"]);

        Assert.AreEqual(0, _format.Extract(Faces, table, Profile).Count, "A table holds no lines.");
        CollectionAssert.AreEqual(new[] { "麻沙音", "文乃", "防人老人" }, Speakers(Faces, table));

        byte[] patched = Inject(Faces, table, new() { ["防人老人"] = "Old", ["麻沙音"] = "Asane", ["ナレーション"] = "Narrator" });

        CollectionAssert.AreEqual(new[] { "Asane", "文乃", "Old" }, Speakers(Faces, patched));
        Assert.AreEqual(table.Length, patched.Length);
        int[] changed = [.. Enumerable.Range(0, table.Length).Where(i => table[i] != patched[i])];
        int asane = BinaryPrimitives.ReadInt32LittleEndian(table.AsSpan(4));
        int old = asane + (44 * 2);
        Assert.IsTrue(changed.All(i => (i >= asane && i < asane + 32) || (i >= old && i < old + 32)), "Only the two names change.");
        Assert.IsTrue(patched.AsSpan(old + 3, 29).IndexOfAnyExcept((byte)0) < 0, "The rest of the shorter name's field is zero.");
    }

    [TestMethod]
    public void NoTranslatedNameOfTheTable_LeavesItAsItIs()
    {
        byte[] table = FaceTable(["ASANE"], ["麻沙音"]);

        Assert.AreSame(table, Inject(Faces, table, new() { ["文乃"] = "Fumino", ["麻沙音"] = "麻沙音" }));
        Assert.AreSame(table, Inject(Faces, table, []));
    }

    /// <summary>A face table's name takes 31 bytes and its zero byte; a standing picture table's 35.</summary>
    [TestMethod]
    public void ANameWithoutRoomInTheTable_IsReported_AndRefused()
    {
        byte[] faces = FaceTable(["ASANE", "FUMINO"], ["麻沙音", "文乃"]);
        string fits = new('a', 31);
        string tooLong = new('b', 32);
        var names = new Dictionary<string, string> { ["麻沙音"] = fits, ["文乃"] = tooLong };

        (string Name, string Problem)[] problems = [.. _format.CheckNames(Faces, faces, names)];

        Assert.AreEqual(1, problems.Length);
        Assert.AreEqual("文乃", problems[0].Name);
        Assert.AreEqual("it's longer than 31 bytes, the room for it in the table where the game finds each speaker's face (FAUTOTBL.BIN)", problems[0].Problem);
        VntException refused = Assert.ThrowsExactly<VntException>(() => Inject(Faces, faces, names));
        StringAssert.Contains(refused.Message, $"The speaker name '{tooLong}' (for 文乃) can't be used: it's longer than 31 bytes");
        CollectionAssert.AreEqual(new[] { fits, "文乃" }, Speakers(Faces, Inject(Faces, faces, new() { ["麻沙音"] = fits })));

        byte[] pictures = PictureTable(("ru_01p.s25", ["ルナ"]));
        Assert.AreEqual(0, _format.CheckNames(Pictures, pictures, new Dictionary<string, string> { ["ルナ"] = new('c', 35) }).Count);
        StringAssert.Contains(
            _format.CheckNames(Pictures, pictures, new Dictionary<string, string> { ["ルナ"] = new('c', 36) }).Single().Problem,
            "longer than 35 bytes, the room for it in the table where the game finds each speaker's standing picture (WINTBL.BIN)");

        StringAssert.Contains(
            _format.CheckNames(Faces, faces, new Dictionary<string, string> { ["麻沙音"] = "Asane \U0001F600" }).Single().Problem,
            "Shift-JIS can't hold");
    }

    /// <summary>A name in several records, such as a speaker every picture of a character shows, changes in each.</summary>
    [TestMethod]
    public void ThePictureTable_GivesTheSpeakersOfEveryPicture_AndTakesTheirNames()
    {
        byte[] table = PictureTable(("ru_01p.s25", ["ルナ", "少女"]), ("hu_01.s25", ["フランシスカ", "少女", "ツィスカ"]));

        Assert.AreEqual(0, _format.Extract(Pictures, table, Profile).Count);
        CollectionAssert.AreEqual(new[] { "ルナ", "少女", "フランシスカ", "少女", "ツィスカ" }, Speakers(Pictures, table));

        byte[] patched = Inject(Pictures, table, new() { ["少女"] = "Girl", ["ルナ"] = "Luna" });

        CollectionAssert.AreEqual(new[] { "Luna", "Girl", "フランシスカ", "Girl", "ツィスカ" }, Speakers(Pictures, patched));
        CollectionAssert.AreEqual(table[(404 + 396)..], patched[(404 + 396)..], "The numbers and the empty record stay.");
        Assert.AreEqual("ru_01p.s25", RioText.ShiftJis.GetString(patched, 0, 10));
    }

    /// <summary>
    /// A table that isn't laid out as vnt knows: unpack reports it (reading its lines fails), and repack leaves it as it
    /// is rather than writing names where they may not belong.
    /// </summary>
    [TestMethod]
    public void ATableLaidOutOtherwise_IsReported_AndLeftAsItIs()
    {
        byte[] faces = FaceTable(["ASANE", "FUMINO"], ["麻沙音", "文乃"]);
        byte[] firstOffset = [.. faces];
        firstOffset[0] = 9;
        byte[] numbers = [.. faces];
        numbers[4 + 36] = 5;
        byte[] lists = FaceTable(["ASANE", "FUMINO"], ["麻沙音"]);
        byte[] noEnd = faces[..^44];
        byte[] pictures = PictureTable(("ru_01p.s25", ["ルナ"]));

        foreach ((string path, byte[] table) in new[]
                 {
                     (Faces, firstOffset), (Faces, numbers), (Faces, lists), (Faces, noEnd), (Faces, []),
                     (Pictures, pictures[..^1]), (Pictures, pictures[..404]), (Pictures, [.. "ru_01p.bmp"u8, .. pictures[10..]]),
                 })
        {
            Assert.IsNull(RioNameTableFormat.Fields(path, table), $"{path} of {table.Length} bytes");
            StringAssert.Contains(
                Assert.ThrowsExactly<InvalidDataException>(() => _format.Extract(path, table, Profile)).Message,
                "isn't laid out as vnt knows");
            Assert.AreSame(table, Inject(path, table, new() { ["麻沙音"] = "Asane", ["ルナ"] = "Luna" }));
        }
    }
}
