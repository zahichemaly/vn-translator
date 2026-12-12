using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Storage;
using Vnt.Core.Text;
using Vnt.Testing;

namespace Vnt.Core.Tests;

/// <summary>How the cases of a test patch find their lines, speakers and text (<see cref="TestPatch"/>).</summary>
[TestClass]
public sealed class TestPatchTests
{
    private static readonly WrapSettings Wrap = new() { Mode = WrapMode.Fixed, Width = 20, MaxLines = 2, MinScale = 80 };

    private static readonly TextFitter Fitter = new(Wrap, "unused");

    private static readonly LineFormat Lines = new();

    /// <summary>A script of dialogue lines: "Speaker: text", the text alone for narration, or "&gt; text" for a choice.</summary>
    private static (StoreFile Store, string Script) Script(string path, params string[] lines) =>
        (new StoreFile
        {
            Script = path,
            Format = Lines.Id,
            Units = [.. lines.Select((line, i) =>
            {
                int colon = line.IndexOf(": ", StringComparison.Ordinal);
                bool choice = line.StartsWith("> ", StringComparison.Ordinal);
                return new TextUnit
                {
                    Id = $"{path}#{i + 1}",
                    Kind = choice ? TextKind.Choice : TextKind.Dialogue,
                    Speaker = !choice && colon > 0 ? line[..colon] : null,
                    Source = choice ? line[2..] : colon > 0 ? line[(colon + 2)..] : line,
                    Context = new TextContext(i + 1, Note: choice ? "menu 1" : null),
                };
            })],
        }, path);

    private static readonly (StoreFile Store, string Script) Story = Script(
        "story.txt", "ハル: 一。", "地の文。", "ナツ: 三。", "アキ: {v}四。", "地の文二。", "ハル: 六。", "> 右", "> 左");

    private static TestPatchContent Build(
        IReadOnlyList<TestCase> cases, IScriptFormat? format = null, IReadOnlyList<(StoreFile Store, string Script)>? stores = null,
        bool canSetSpeakers = true) =>
        TestPatch.Build(stores ?? [Story], [format ?? Lines], Wrap, Fitter, cases, null, "the test patch", _ => canSetSpeakers);

    private static TestCaseReport Only(TestPatchContent content) => content.Report.Cases.Single();

    [TestMethod]
    public void DialogueCases_TakeTheFirstLinesInOrder_WithTheirOwnSpeakers()
    {
        TestPatchContent content = Build(
        [
            new() { Id = "narration", Text = "N." },
            new() { Id = "named", Speaker = "Testa", Text = "S." },
            new() { Id = "renamed", Speaker = "Maxi", Text = "M." },
            new() { Id = "plain", Text = "P." },
        ]);

        CollectionAssert.AreEqual(
            new[] { "story.txt#1", "story.txt#2", "story.txt#3", "story.txt#4" },
            content.Report.Cases.Select(c => c.Unit!.Id).ToArray(), "Whatever the lines were: spoken, narration, with codes.");
        Assert.IsTrue(content.Report.Cases.All(c => c.Outcome == TestCaseOutcome.Placed));
        CollectionAssert.AreEquivalent(
            new Dictionary<string, string> { ["story.txt#1"] = "", ["story.txt#2"] = "Testa", ["story.txt#3"] = "Maxi", ["story.txt#4"] = "" },
            content.Speakers.ToDictionary(), "Each line shows its case's speaker, or none.");
        StringAssert.StartsWith(content.Report.Cases[0].Detail, "narration");
        StringAssert.StartsWith(content.Report.Cases[1].Detail, "name plate \"Testa\"");
        Assert.AreEqual("P.", content.Lines[3].Text, "Exactly as written: the line's code {v} is dropped.");
    }

    [TestMethod]
    public void WhereTheScriptCantSetSpeakers_TheLinesKeepTheirOwn_AndTheReportSaysSo()
    {
        TestPatchContent content = Build(
            [new() { Id = "narration", Text = "N." }, new() { Id = "named", Speaker = "Testa", Text = "S." }], canSetSpeakers: false);

        Assert.AreEqual(0, content.Speakers.Count);
        StringAssert.StartsWith(content.Report.Cases[0].Detail, "spoken by ハル: this script can't change a line's speaker, so their name plate shows");
        StringAssert.StartsWith(content.Report.Cases[1].Detail, "narration: this script can't give a line a speaker, so \"Testa\" doesn't show");
    }

    [TestMethod]
    public void SpeakerNamesTheFormatsRefuse_SkipTheCase_AndTakeNoLine()
    {
        TestPatchContent content = Build(
            [new() { Id = "long", Speaker = "A very long name", Text = "A." }, new() { Id = "next", Text = "B." }]);

        Assert.AreEqual(TestCaseOutcome.Skipped, content.Report.Cases[0].Outcome);
        Assert.AreEqual("the name 'A very long name': longer than 10 characters", content.Report.Cases[0].Detail);
        Assert.AreEqual("story.txt#1", content.Report.Cases[1].Unit!.Id, "The next case takes the line.");
    }

    [TestMethod]
    public void Text_GoesInExactlyAsWritten_AndTheReportSaysHowItFits()
    {
        const string Long = "This text is far longer than two rows of twenty columns can hold.";
        Assert.AreEqual(Long, Build([new() { Id = "long", Text = Long }]).Lines.Single().Text, "Not repeated, not shortened.");

        StringAssert.Contains(Only(Build([new() { Id = "long", Text = Long }])).Detail, "4 rows, more than the window's 2: it runs past the window");
        StringAssert.Contains(Only(Build([new() { Id = "long", Text = Long }], new LineFormat { CanSplitMessages = true })).Detail, "4 rows, split into 2 messages");
        Assert.AreEqual("narration, 1 row", Only(Build([new() { Id = "short", Text = "Short." }])).Detail);
    }

    [TestMethod]
    public void Ruler_IsNotWrapped()
    {
        string digits = string.Concat(Enumerable.Repeat("1234567890", 10));
        TestPatchContent written = Build([new() { Id = "ruler", Wrap = false, Text = digits }]);
        Assert.AreEqual(digits, written.Lines.Single().Text, "Exactly as written.");
        Assert.IsFalse(written.Lines.Single().Wrap);
        Assert.IsTrue(written.HasRuler);
        StringAssert.Contains(Only(written).Detail, "not wrapped: the game breaks it where its window ends");

        TestPatchContent plain = Build([new() { Id = "unwrapped", Wrap = false, Text = "Left as one row." }]);
        Assert.IsFalse(plain.HasRuler, "Only digits make a ruler.");
        StringAssert.Contains(Only(plain).Detail, "not wrapped");

        // The word-wrap test's own ruler is repeated to 100 digits, and its lines keep their speakers.
        Assert.AreEqual(new string('7', 100), TestPatch.Ruler("7"));
        TestPatchContent wrapTest = TestPatch.Build([Story], [Lines], Wrap, Fitter, TestPatch.WrapTestCases, null, "the word-wrap test", null);
        Assert.AreEqual(digits, wrapTest.Lines[0].Text);
        Assert.AreEqual(0, wrapTest.Speakers.Count);
        StringAssert.StartsWith(wrapTest.Report.Cases[1].Detail, "narration");
    }

    [TestMethod]
    public void WrapTestsOwnLines_FillTheWindow_AndShrink()
    {
        string sample = Build([new() { Id = "wrap", Length = TestLength.Window, Text = "one two three" }]).Lines.Single().Text;
        Assert.AreEqual(2, Fitter.Fit(sample, canShrink: false).Lines);
        Assert.AreEqual(3, Fitter.Fit(sample + " word", canShrink: false).Lines, "One word more takes a row more.");

        TestPatchContent shrinking = Build([new() { Id = "overflow", Length = TestLength.Overflow, Text = "one two three" }], new LineFormat { Shrinks = true });
        TextFit fit = Fitter.Fit(shrinking.Lines.Single().Text, canShrink: true);
        Assert.IsTrue(fit.Scale is < 100 and >= 80 && fit.Lines <= 2, $"{fit.Scale}% in {fit.Lines} rows");
        Assert.AreEqual(fit.Scale, shrinking.ShrinkScale);
        StringAssert.Contains(Only(shrinking).Detail, $"drawn at {fit.Scale}% to fit");
    }

    [TestMethod]
    public void WrapTestsShrunkLine_IsLeftOut_WhenLinesDontShrink()
    {
        TestPatchContent content = TestPatch.Build([Story], [Lines], Wrap, Fitter, TestPatch.WrapTestCases, null, "the word-wrap test", null);

        CollectionAssert.AreEqual(new[] { "story.txt#1", "story.txt#2", "story.txt#3" }, content.Lines.Select(l => l.Unit.Id).ToArray());
        Assert.AreEqual(TestCaseOutcome.NotInGame, content.Report.Cases[2].Outcome);
        Assert.IsNull(content.ShrinkScale);
    }

    [TestMethod]
    public void TextTheFormatHasNoRoomFor_IsSkipped_NotShortened()
    {
        TestPatchContent content = Build(
            [new() { Id = "choice", Kind = TextKind.Choice, Text = "A choice far too long" }, new() { Id = "line", Text = "Fine." }],
            new LineFormat { Room = 10 });

        Assert.AreEqual(TestCaseOutcome.Skipped, content.Report.Cases[0].Outcome);
        Assert.AreEqual("story.txt#7: longer than 10", $"{content.Report.Cases[0].Unit!.Id}: {content.Report.Cases[0].Detail}");
    }

    [TestMethod]
    public void OtherKinds_ComeFromAnyScript_AndAreReportedWhenMissing()
    {
        (StoreFile Store, string Script) menu = Script("menu.txt", "> 一", "> 二");
        (StoreFile Store, string Script) story = Script("story.txt", "ハル: 一。", "地の文。", "ナツ: 三。");
        TestPatchContent content = Build(
        [
            new() { Id = "choice", Kind = TextKind.Choice, Text = "First" },
            new() { Id = "choice 2", Kind = TextKind.Choice, Text = "Second" },
            new() { Id = "title", Kind = TextKind.Title, Text = "Title" },
            new() { Id = "names", Kind = TextKind.Name, Text = "Name" },
        ], stores: [menu, story]);

        Assert.AreEqual("story.txt", content.Report.Script, "The menu script has no speakers.");
        Assert.AreEqual(TestCaseOutcome.Elsewhere, content.Report.Cases[0].Outcome);
        CollectionAssert.AreEqual(new[] { "menu.txt#1", "menu.txt#2" }, content.Lines.Select(l => l.Unit.Id).ToArray());
        Assert.AreEqual("no scene titles", content.Report.Cases[2].Detail);
        Assert.AreEqual(TestCaseOutcome.Skipped, content.Report.Cases[3].Outcome);
    }

    [TestMethod]
    public void InPlayOrder_TheFirstScriptTheGamePlays_IsChosen()
    {
        (StoreFile Store, string Script) a01 = Script("spt/a01.txt", "ハル: 一。", "地の文。", "ナツ: 三。");
        (StoreFile Store, string Script) menu = Script("spt/menu.txt", "ハル: 一。", "地の文。", "ナツ: 三。");
        (StoreFile Store, string Script) op = Script("spt/op.txt", "ハル: 一。", "地の文。", "ナツ: 三。");

        List<(StoreFile Store, string Script)> ordered = [.. TestPatch.InPlayOrder([a01, menu, op], ["spt/sys.txt", "spt/OP.txt", "spt/a01.txt"])];

        CollectionAssert.AreEqual(new[] { "spt/op.txt", "spt/a01.txt", "spt/menu.txt" }, ordered.Select(s => s.Script).ToArray());
        Assert.AreEqual("spt/op.txt", TestPatch.ChooseScript(ordered, null, "the test patch").Script);
        CollectionAssert.AreEqual(new[] { "spt/a01.txt", "spt/menu.txt", "spt/op.txt" }, TestPatch.InPlayOrder([a01, menu, op], []).Select(s => s.Script).ToArray());
    }

    [TestMethod]
    public void ScriptTooShort_LeavesTheLastCasesOut()
    {
        (StoreFile Store, string Script) story = Script("short.txt", "一。", "二。", "三。");
        TestPatchContent content = Build([.. Enumerable.Range(1, 4).Select(i => new TestCase { Id = $"c{i}", Text = $"T{i}." })], stores: [story]);

        Assert.AreEqual(3, content.Lines.Count);
        Assert.AreEqual("short.txt ends before it; choose a longer script with --script", content.Report.Cases[3].Detail);
    }

    [TestMethod]
    public void FailingChecks_SkipTheCase_AndNoLineAtAllStops()
    {
        TestPatchContent content = Build([new() { Id = "bad", Text = "#comment" }, new() { Id = "good", Text = "Fine." }]);
        Assert.AreEqual(TestCaseOutcome.Skipped, content.Report.Cases[0].Outcome);
        Assert.AreEqual("no '#'", content.Report.Cases[0].Detail);
        Assert.AreEqual("story.txt#1", content.Report.Cases[1].Unit!.Id, "A skipped case leaves its line to the next one.");

        var error = Assert.ThrowsExactly<VntException>(() => Build([new() { Id = "bad", Text = "#comment" }]));
        StringAssert.Contains(error.Message, "None of the test cases found a line to replace");
        StringAssert.Contains(error.Message, "bad: no '#'");
    }

    [TestMethod]
    public void BuiltInCases_Parse()
    {
        TestRunFile file = JsonSerializer.Deserialize(TestRunFile.BuiltInTemplate, VntJson.Context.TestRunFile)!;

        Assert.AreEqual(13, file.Cases.Count);
        Assert.AreEqual(string.Concat(Enumerable.Repeat("1234567890", 10)), file.Cases[0].Text, "The ruler, written out.");
        Assert.IsFalse(file.Cases[0].Wrap);
        Assert.IsTrue(file.Cases.Skip(1).All(c => c.Wrap && !c.IsRuler), "A case without \"wrap\" is wrapped.");
        Assert.IsTrue(file.Cases.All(c => c.Length == TestLength.AsIs), "test-run.json has no sizing.");
        Assert.AreEqual(file.Cases.Count, file.Cases.Select(c => c.Id).Distinct().Count(), "Every case has its own name.");
        CollectionAssert.AreEqual(new[] { "Testa", "Maximilian Testa" }, file.Cases.Where(c => c.Speaker is not null).Select(c => c.Speaker).ToArray());
        Assert.AreEqual(TextKind.Choice, file.Cases.Single(c => c.Id == "choice").Kind);
    }

    [TestMethod]
    public async Task Ensure_TakesTheTemplateNextToVnt_OverTheBuiltInOne()
    {
        using var temp = new TempDirectory();
        string project = temp.CreateDirectory("project");
        string tool = temp.CreateDirectory("tool");

        Assert.IsTrue(await TestRunFile.EnsureAsync(project, tool, CancellationToken.None));
        Assert.AreEqual(TestRunFile.BuiltInTemplate.ReplaceLineEndings("\r\n"), File.ReadAllText(TestRunFile.PathFor(project)));
        Assert.IsFalse(await TestRunFile.EnsureAsync(project, tool, CancellationToken.None), "An existing file is kept.");

        File.Delete(TestRunFile.PathFor(project));
        temp.WriteFile(Path.Combine("tool", TestRunFile.TemplateFileName), """{ "cases": [ { "id": "mine", "text": "Mine." } ] }""");
        await TestRunFile.EnsureAsync(project, tool, CancellationToken.None);
        Assert.AreEqual("mine", (await TestRunFile.ReadAsync(project, CancellationToken.None)).Cases.Single().Id);
    }

    [TestMethod]
    public async Task AFileFromAnEarlierVersion_IsRefusedWithWhatToDo()
    {
        using var temp = new TempDirectory();
        temp.WriteFile(TestRunFile.FileName, """{ "cases": [ { "id": "speaker", "speaker": "any", "name": "Testa", "text": "T2." } ] }""");

        var error = await Assert.ThrowsExactlyAsync<VntException>(() => TestRunFile.ReadAsync(temp.Root, CancellationToken.None));

        StringAssert.Contains(error.Message, "\"speaker\": \"any\", from an earlier version of vnt");
        StringAssert.Contains(error.Message, "Delete the file to get the current default cases");
    }

    /// <summary>
    /// A script format for these tests: '#' is refused, names longer than 10 characters too; it can draw lines smaller,
    /// split them into messages, or limit choices to <see cref="Room"/> characters when asked.
    /// </summary>
    private sealed class LineFormat : IScriptFormat
    {
        public string Id => "lines";

        public bool Shrinks { get; init; }

        public bool CanSplitMessages { get; init; }

        public int? Room { get; init; }

        public bool CanHandle(string path) => true;

        public IReadOnlyList<TextUnit> Extract(string path, byte[] data, GameProfile profile) => throw new NotSupportedException();

        public byte[] Inject(string path, byte[] data, PatchContent content, GameProfile profile) => throw new NotSupportedException();

        public IReadOnlyList<string> CheckTranslation(string translation) => translation.Contains('#') ? ["no '#'"] : [];

        public IReadOnlyList<string> CheckTranslation(TextUnit unit, string translation) =>
            Room is { } room && unit.Kind == TextKind.Choice && translation.Length > room ? [$"longer than {room}"] : CheckTranslation(translation);

        public string? ScaleText(string translation, int percent, double fontSize) => Shrinks ? $"{{size {percent}}}{translation}" : null;

        public IReadOnlyList<string> CheckName(string name) => name.Length > 10 ? ["longer than 10 characters"] : [];
    }
}
