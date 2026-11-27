using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Storage;

namespace Vnt.Core.Tests;

/// <summary>Which line of each script shows its name, and how (<see cref="ScriptFlags"/>).</summary>
[TestClass]
public sealed class ScriptFlagsTests
{
    private static (StoreFile Store, string Script) Script(string path, params (TextKind Kind, string Source)[] lines) =>
        (new StoreFile
        {
            Script = path,
            Format = "refusing",
            Units = [.. lines.Select((line, i) => new TextUnit
            {
                Id = $"{path}#{i + 1}",
                Kind = line.Kind,
                Source = line.Source,
                Context = new TextContext(i + 1),
            })],
        }, path);

    [TestMethod]
    public void EachScript_FlagsItsFirstDialogueLine_WithItsPath()
    {
        IReadOnlyList<ScriptFlag> flags = ScriptFlags.Build(
            [
                Script("scenario/OP001.TXT", (TextKind.Choice, "右"), (TextKind.Dialogue, "一。"), (TextKind.Dialogue, "二。")),
                Script("menu.tjs", (TextKind.System, "設定")),
            ],
            [new RefusingFormat("")]);

        Assert.AreEqual("scenario/OP001.TXT#2", flags[0].Unit!.Id, "The first dialogue line, after a choice.");
        Assert.AreEqual("scenario/OP001.TXT", flags[0].Text, "The path as the translation folder has it, without .json.");
        Assert.IsTrue(flags[0].IsFlagged);
        Assert.IsFalse(flags[1].IsFlagged);
        Assert.IsNull(flags[1].Unit);
        Assert.AreEqual("no dialogue line", flags[1].Problem);
    }

    [TestMethod]
    public void CharactersTheGameRefuses_BecomeFullWidth_OnlyThose()
    {
        IReadOnlyList<ScriptFlag> flags = ScriptFlags.Build(
            [Script("E-KYO01_01.TXT", (TextKind.Dialogue, "一。"))], [new RefusingFormat("_")]);

        Assert.AreEqual("E-KYO01＿01.TXT", flags[0].Text, "'_' as '＿'; '-' and '.' stay.");
    }

    [TestMethod]
    public void WhenOnlyEveryCharacterFullWidthWorks_TheWholeNameIsFullWidth()
    {
        // ASCII letters are refused, so neither the refused symbols nor all symbols full-width are enough.
        IReadOnlyList<ScriptFlag> flags = ScriptFlags.Build(
            [Script("ab/c", (TextKind.Dialogue, "一。"))], [new RefusingFormat("abc")]);

        Assert.AreEqual("ａｂ／ｃ", flags[0].Text);
    }

    [TestMethod]
    public void ANameNoFormOfWhichTheGameShows_IsNotFlagged_WithWhy()
    {
        IReadOnlyList<ScriptFlag> flags = ScriptFlags.Build(
            [Script("a.txt", (TextKind.Dialogue, "一。"))], [new RefusingFormat("", refuseAll: true)]);

        Assert.IsFalse(flags[0].IsFlagged);
        Assert.IsNotNull(flags[0].Unit, "The line it would have taken.");
        Assert.AreEqual("the game can't show the name: refused", flags[0].Problem);
    }

    /// <summary>Refuses translations with any of <paramref name="refused"/> in them, or every translation.</summary>
    private sealed class RefusingFormat(string refused, bool refuseAll = false) : IScriptFormat
    {
        public string Id => "refusing";

        public bool CanHandle(string path) => true;

        public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile) => throw new NotSupportedException();

        public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile) => throw new NotSupportedException();

        public IReadOnlyList<string> CheckTranslation(string translation) =>
            refuseAll || translation.IndexOfAny(refused.ToCharArray()) >= 0 ? ["refused"] : [];
    }
}
