using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Testing;
using Vnt.Workflows.Editing;
using Vnt.Workflows.Pipeline;
using TestRun = Vnt.Workflows.Pipeline.TestRun;

namespace Vnt.Workflows.Tests;

/// <summary>The editors' workflows: lines, names, glossary, the text files, the test patch's cases and the images.</summary>
[TestClass]
public sealed class EditingWorkflowTests
{
    private const string Good = "scenario/ch01.fakescript#0001";
    private const string Weather = "scenario/ch01.fakescript#0002";
    private const string Go = "scenario/ch01.fakescript#0003";
    private const string Chapter1 = "scenario/ch01.fakescript";

    private static readonly CancellationToken None = CancellationToken.None;

    [TestMethod]
    public async Task Lines_LoadEveryScript_WithItsSpeakersAndProblems()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        FakeGame.Translate(TestWorkspace.Chapter1File(project), new() { [Good] = "#Morning", [Weather] = "Nice weather." });

        LinesData data = await LinesWorkflow.LoadAsync(workspace.Services, project, None);

        Assert.AreEqual(5, data.LineCount);
        CollectionAssert.AreEqual(new[] { Chapter1, "scenario/ch02.fakescript" }, data.Scripts.Select(s => s.Script).ToList());
        Assert.AreEqual("ハル", data.Speakers[0].Source, "The speaker with the most lines comes first.");
        Assert.AreEqual(2, data.Speakers[0].Lines);
        ScriptLines chapter1 = data.Scripts[0];
        CollectionAssert.AreEqual(
            new[] { "starts with '#', which makes the line a comment" },
            chapter1.Checks[0].Problems.Select(p => p.Message).ToList(),
            "Each line carries validate's problems.");
        Assert.AreSame(LineCheck.None, chapter1.Checks[1]);
        Assert.AreEqual(1, data.Checker.Check(Chapter1, chapter1.Units[2], "{x} Let's go.").Problems.Count, "The checker checks an edit again.");
    }

    [TestMethod]
    public async Task Lines_WithoutTranslationFiles_OfferTheExport()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.UnpackedAsync();

        VntFix fix = await TestWorkspace.FixOfAsync(() => LinesWorkflow.LoadAsync(workspace.Services, project, None));
        Assert.AreEqual(VntFixAction.Export, fix.Action);
    }

    [TestMethod]
    public void Edit_SettlesTheStatus_AsImportWould()
    {
        TextUnit machine = new()
        {
            Id = "a#1", Source = "おはよう", Translation = "Morning", Status = TranslationStatus.Machine,
            Origin = new TranslationOrigin("fake", "fake-model", DateTimeOffset.UnixEpoch), Context = new TextContext(1),
        };

        TextUnit changed = LinesWorkflow.Edit(machine, "Good morning");
        Assert.AreEqual(TranslationStatus.Reviewed, changed.Status, "Text a person changed is reviewed.");
        Assert.AreEqual(machine.Origin, changed.Origin, "The model that wrote the first version is still named.");

        Assert.AreSame(machine, LinesWorkflow.Edit(machine, "Morning"), "Typing the saved text again undoes the change.");
        Assert.AreEqual(TranslationStatus.Reviewed, LinesWorkflow.MarkReviewed(machine).Status);
        Assert.AreEqual(TranslationStatus.Reviewed, LinesWorkflow.Edit(machine, "Morning", approved: true).Status, "An approved line stays approved.");

        TextUnit cleared = LinesWorkflow.Edit(machine, "");
        Assert.AreEqual(TranslationStatus.Untranslated, cleared.Status);
        Assert.IsNull(cleared.Origin);

        TextUnit refused = machine with { Translation = "", Status = TranslationStatus.Refused, Origin = null };
        Assert.AreSame(refused, LinesWorkflow.Edit(refused, ""));
        Assert.AreEqual(TranslationStatus.Reviewed, LinesWorkflow.Edit(refused, "Morning").Status);
        Assert.AreSame(refused, LinesWorkflow.MarkReviewed(refused), "A line without a translation can't be approved.");
    }

    [TestMethod]
    public void Edit_APersonsEnglish_ClearsTheErrorTheAIStepLeft()
    {
        TextUnit refused = new()
        {
            Id = "a#1", Source = "おはよう", Status = TranslationStatus.Refused, Error = "The model refused (policy).", Context = new TextContext(1),
        };
        TextUnit stopped = refused with { Translation = "Morning", Status = TranslationStatus.Machine, Error = "The request failed: Fake AI: overloaded." };

        Assert.IsNull(LinesWorkflow.Edit(refused, "Good morning").Error, "Written by a person.");
        Assert.IsNull(LinesWorkflow.Edit(refused, "", reviewed: "Good morning!").Error, "Reviewed by a person.");
        Assert.IsNull(LinesWorkflow.MarkReviewed(stopped).Error, "Approved by a person.");
        Assert.AreSame(refused, LinesWorkflow.Edit(refused, ""), "Nothing written: the error stays.");
        Assert.AreSame(stopped, LinesWorkflow.Edit(stopped, "Morning"));
    }

    [TestMethod]
    public async Task SavedLines_KeepOrClearTheirError()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        FakeGame.SetErrors(TestWorkspace.Chapter1File(project), new() { [Good] = "The model refused (policy).", [Go] = "The model refused (policy)." });
        IReadOnlyList<TextUnit> units = (await LinesWorkflow.LoadAsync(workspace.Services, project, None)).Scripts[0].Units;
        TextUnit good = units.Single(u => u.Id == Good), go = units.Single(u => u.Id == Go);

        await LinesWorkflow.SaveAsync(
            project, [new LineEdit(Chapter1, LinesWorkflow.Edit(good, "Good morning!")), new LineEdit(Chapter1, LinesWorkflow.Edit(go, ""))], None);

        IReadOnlyList<TextUnit> saved = (await LinesWorkflow.LoadAsync(workspace.Services, project, None)).Scripts[0].Units;
        Assert.IsNull(saved.Single(u => u.Id == Good).Error);
        Assert.AreEqual("The model refused (policy).", saved.Single(u => u.Id == Go).Error);
    }

    [TestMethod]
    public void Edit_ReviewedText_IsKeptBesideTheTranslation()
    {
        TextUnit machine = new()
        {
            Id = "a#1", Source = "おはよう", Translation = "Morning", Status = TranslationStatus.Machine, Context = new TextContext(1),
        };

        TextUnit reviewed = LinesWorkflow.Edit(machine, "Morning", reviewed: "Good morning!");
        Assert.AreEqual("Morning", reviewed.Translation);
        Assert.AreEqual(TranslationStatus.Machine, reviewed.Status, "The translation's status stays.");
        Assert.AreEqual(TranslationStatus.Reviewed, reviewed.EffectiveStatus);
        Assert.AreEqual("Good morning!", reviewed.FinalText);

        Assert.AreSame(machine, LinesWorkflow.Edit(machine, "Morning", reviewed: ""), "Emptying the reviewed text undoes it.");
        Assert.AreEqual("Good morning!", LinesWorkflow.Edit(reviewed, "Morn").Reviewed, "Editing the translation keeps the reviewed text.");
        Assert.AreEqual(
            TranslationStatus.Machine, LinesWorkflow.MarkReviewed(reviewed with { Translation = "" }).Status, "Approving needs a translation.");
    }

    [TestMethod]
    public async Task SavedReviewedText_IsImported_AndBuiltIntoThePatch()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        FakeGame.Translate(TestWorkspace.Chapter1File(project), new() { [Good] = "Morning." });
        TextUnit good = (await LinesWorkflow.LoadAsync(workspace.Services, project, None)).Scripts[0].Units[0];

        await LinesWorkflow.SaveAsync(project, [new LineEdit(Chapter1, LinesWorkflow.Edit(good, good.Translation, reviewed: "Good morning!"))], None);

        JsonNode file = JsonNode.Parse(File.ReadAllText(TestWorkspace.Chapter1File(project)))!;
        Assert.AreEqual("Morning.", file["units"]![0]!["translation"]!.GetValue<string>());
        Assert.AreEqual("Good morning!", file["units"]![0]!["reviewed"]!.GetValue<string>());
        await PipelineWorkflow.ImportAsync(project, None);
        JsonNode store = JsonNode.Parse(File.ReadAllText(ScriptFiles.PathFor(project.StoreDirectory, Chapter1)))!;
        Assert.AreEqual("Good morning!", store["units"]![0]!["reviewed"]!.GetValue<string>());
        Assert.AreEqual(1, (await StatusReporter.RunAsync(project, None)).Scripts[0].Reviewed, "Status counts it as reviewed.");
    }

    [TestMethod]
    public async Task SavedLines_AreImportedAsReviewed()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        LinesData data = await LinesWorkflow.LoadAsync(workspace.Services, project, None);
        TextUnit good = data.Scripts[0].Units[0];

        LinesSaveResult saved = await LinesWorkflow.SaveAsync(project, [new LineEdit(Chapter1, LinesWorkflow.Edit(good, "Good morning!"))], None);

        Assert.AreEqual(1, saved.Saved);
        Assert.AreEqual(1, saved.Files);
        Assert.AreEqual(0, saved.Skipped.Count);
        ImportResult imported = await PipelineWorkflow.ImportAsync(project, None);
        Assert.AreEqual(1, imported.TranslatedCount);
        JsonNode store = JsonNode.Parse(File.ReadAllText(ScriptFiles.PathFor(project.StoreDirectory, Chapter1)))!;
        Assert.AreEqual("Good morning!", store["units"]![0]!["translation"]!.GetValue<string>());
        Assert.AreEqual("reviewed", store["units"]![0]!["status"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task SavingLines_KeepsLinesTranslatedMeanwhile_AndSkipsLinesThatChanged()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        LinesData data = await LinesWorkflow.LoadAsync(workspace.Services, project, None);
        TextUnit good = data.Scripts[0].Units[0], weather = data.Scripts[0].Units[1];

        // An AI run translates another line after the editor read the file, and the game changes one of the lines.
        FakeGame.Translate(TestWorkspace.Chapter1File(project), new() { [Go] = "Let's go." });
        TextUnit changedInGame = weather with { Source = "明日も晴れ。" };

        LinesSaveResult saved = await LinesWorkflow.SaveAsync(
            project,
            [new LineEdit(Chapter1, LinesWorkflow.Edit(good, "Morning!")), new LineEdit(Chapter1, LinesWorkflow.Edit(changedInGame, "Sunny again."))],
            None);

        Assert.AreEqual(1, saved.Saved);
        Assert.AreEqual(Weather, saved.Skipped.Single().Line.Id);
        IReadOnlyList<TextUnit> units = (await LinesWorkflow.LoadAsync(workspace.Services, project, None)).Scripts[0].Units;
        CollectionAssert.AreEqual(new[] { "Morning!", "", "Let's go." }, units.Select(u => u.Translation).ToList());
    }

    [TestMethod]
    public void LineFilter_MatchesScriptSpeakerStatusAndText()
    {
        TextUnit line = new() { Id = "ch01#1", Speaker = "ハル", Source = "おはよう", Translation = "Morning", Status = TranslationStatus.Machine, Context = new TextContext(1) };
        LineCheck problem = new([new LineProblem(IssueSeverity.Warning, "too long")]);

        Assert.IsTrue(new LineFilter().Matches("ch01", line, LineCheck.None, false, "Haru"));
        Assert.IsFalse(new LineFilter(Script: "ch02").Matches("ch01", line, LineCheck.None, false, "Haru"));
        Assert.IsTrue(new LineFilter(Speaker: "ハル").Matches("ch01", line, LineCheck.None, false, "Haru"));
        Assert.IsFalse(new LineFilter(Speaker: "").Matches("ch01", line, LineCheck.None, false, "Haru"), "\"\" is lines nobody speaks.");
        Assert.IsTrue(new LineFilter(Status: LineStatusFilter.Machine).Matches("ch01", line, LineCheck.None, false, null));
        Assert.IsFalse(new LineFilter(Status: LineStatusFilter.Reviewed).Matches("ch01", line, LineCheck.None, false, null));
        Assert.IsTrue(new LineFilter(Status: LineStatusFilter.WithProblems).Matches("ch01", line, problem, false, null));
        Assert.IsFalse(new LineFilter(Status: LineStatusFilter.Unsaved).Matches("ch01", line, LineCheck.None, false, null));
        foreach (string text in new[] { " morn ", "おは", "CH01#", "ハル", "haru" })
        {
            Assert.IsTrue(new LineFilter(Text: text).Matches("ch01", line, LineCheck.None, false, "Haru"), text);
        }

        Assert.IsFalse(new LineFilter(Text: "evening").Matches("ch01", line, LineCheck.None, false, "Haru"));

        TextUnit reviewed = line with { Reviewed = "Good morning!" };
        Assert.IsTrue(new LineFilter(Status: LineStatusFilter.Reviewed).Matches("ch01", reviewed, LineCheck.None, false, null), "Reviewed text makes it reviewed.");
        Assert.IsFalse(new LineFilter(Status: LineStatusFilter.Machine).Matches("ch01", reviewed, LineCheck.None, false, null));
        Assert.IsTrue(new LineFilter(Text: "good morning").Matches("ch01", reviewed, LineCheck.None, false, null), "The search finds the reviewed text.");
    }

    [TestMethod]
    public async Task Names_SaveTheirEnglish_KeepingTheFilesOrder_AndAreChecked()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        NamesData names = await NamesWorkflow.LoadAsync(project, None);
        Assert.IsTrue(names.Exists);
        CollectionAssert.AreEqual(new[] { "ハル", "ナツ" }, names.Names.Select(n => n.Source).ToList());

        NamesSaveResult saved = await NamesWorkflow.SaveAsync(
            project, [names.Names[1] with { Translation = " Natsu " }, new NameEntry("アキ", "Aki", 3)], None);

        Assert.AreEqual(1, saved.Saved);
        Assert.AreEqual("アキ", saved.Skipped.Single().Source, "A name export no longer lists isn't added.");
        NamesData reread = await NamesWorkflow.LoadAsync(project, None);
        CollectionAssert.AreEqual(new[] { "", "Natsu" }, reread.Names.Select(n => n.Translation).ToList());
        CollectionAssert.AreEqual(names.Names.Select(n => n.Lines).ToList(), reread.Names.Select(n => n.Lines).ToList());

        Func<string, IReadOnlyList<string>> rules = NamesWorkflow.Rules(workspace.Services, project);
        CollectionAssert.AreEqual(new[] { "'#' would start a comment" }, rules("Haru #1").ToList());
        IReadOnlyDictionary<string, IReadOnlyList<string>> problems = await NamesWorkflow.CheckAsync(
            workspace.Services, project, [names.Names[0] with { Translation = "#Haru" }], None);
        Assert.AreEqual("'#' would start a comment", problems["ハル"].Single());
    }

    [TestMethod]
    public async Task Glossary_IsCreatedOnSave_WithoutEmptyRows_AndCountsItsUses()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.ExportedAsync();
        FakeGame.Translate(TestWorkspace.Chapter1File(project), new() { [Weather] = "Nice weather today." });
        File.Delete(GlossaryWorkflow.PathOf(project));
        Assert.IsFalse((await GlossaryWorkflow.LoadAsync(project, None)).Exists);

        GlossaryTerm[] terms = [new(" 天気 ", "sunshine", " "), new("", "", null), new("天気", "", null), new("", "weather", null)];
        CollectionAssert.AreEqual(new[] { "Add the English: lines aren't checked against a term until it has one.", "'天気' is already in the glossary above; lines are checked against both." }, GlossaryWorkflow.Check(terms, 2).ToList());
        Assert.AreEqual(0, GlossaryWorkflow.Check(terms, 1).Count, "An empty row is left out when saving.");
        StringAssert.StartsWith(GlossaryWorkflow.Check(terms, 3).Single(), "Add the Japanese term");

        IReadOnlyList<TermUse> uses = await GlossaryWorkflow.CountUsesAsync(project, terms, None);
        Assert.AreEqual(new TermUse(1, 1), uses[0], "One line has 天気, and its English doesn't say sunshine.");
        GlossaryLines lines = await GlossaryWorkflow.ReadLinesAsync(project, None);
        Assert.AreEqual(new TermUse(1, 0), lines.CountUse(new GlossaryTerm("天気", "weather", null)), "Counted again as the English is typed.");

        Assert.AreEqual(3, await GlossaryWorkflow.SaveAsync(project, terms, None));
        GlossaryData saved = await GlossaryWorkflow.LoadAsync(project, None);
        Assert.AreEqual(new GlossaryTerm("天気", "sunshine", null), saved.Terms[0]);
        Assert.AreEqual(1, (await PipelineWorkflow.ValidateAsync(workspace.Services, project, None)).Warnings, "Validate checks lines against the saved glossary.");
    }

    [TestMethod]
    public async Task TextFiles_KeepTheirLineEndings_AndReadingCreatesNothing()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.UnpackedAsync();

        TextFileData prompt = await TextFilesWorkflow.LoadAsync(project, ProjectTextFile.Prompt, None);
        Assert.IsFalse(prompt.Exists);
        Assert.IsFalse(File.Exists(prompt.Path), "Opening the editor doesn't create prompt.md.");
        StringAssert.Contains(await TextFilesWorkflow.PromptTemplateAsync(workspace.Services, None), "<!--");

        // A text box breaks lines with "\r"; the file keeps its own line endings.
        await TextFilesWorkflow.SaveAsync(project, ProjectTextFile.Story, "Line one\rLine two", "\n", None);
        string story = Path.Combine(project.Root, "context", "story.md");
        Assert.AreEqual("Line one\nLine two", File.ReadAllText(story));
        TextFileData reread = await TextFilesWorkflow.LoadAsync(project, ProjectTextFile.Story, None);
        Assert.AreEqual("\n", reread.NewLine);
        Assert.AreNotEqual((byte)0xEF, File.ReadAllBytes(story)[0], "No byte-order mark.");
    }

    [TestMethod]
    public async Task TestRun_ShowsTheDefaultCasesUntilSaved_AndRefusesCasesWithoutText()
    {
        using var workspace = new TestWorkspace();
        Project project = await workspace.UnpackedAsync();

        TestRunData run = await TestRunWorkflow.LoadAsync(workspace.Services, project, None);
        Assert.IsFalse(run.Exists);
        Assert.IsFalse(File.Exists(TestRunWorkflow.PathOf(project)), "Reading doesn't create test-run.json.");
        Assert.AreEqual("ruler", run.Cases[0].Id);

        TestCase[] cases = [new() { Id = " one ", Text = "Hello", Speaker = " " }, new() { Id = "one", Kind = TextKind.Choice, Text = " ", Speaker = "Haru" }];
        CollectionAssert.AreEqual(
            new[] { IssueSeverity.Warning, IssueSeverity.Error, IssueSeverity.Warning },
            TestRunWorkflow.Check(cases, 1).Select(p => p.Severity).ToList(),
            "The same ID, no text, and a speaker a choice doesn't show.");
        VntException refused = await Assert.ThrowsExactlyAsync<VntException>(() => TestRunWorkflow.SaveAsync(project, cases, None));
        StringAssert.StartsWith(refused.Message, "Case 2 can't be saved yet.");

        cases[1] = new TestCase { Id = "two", Kind = TextKind.Choice, Text = "A choice" };
        await TestRunWorkflow.SaveAsync(project, cases, None);
        TestRun saved = await PipelineWorkflow.LoadTestRunAsync(workspace.Services, project, None);
        Assert.AreEqual("one", saved.Cases[0].Id);
        Assert.IsNull(saved.Cases[0].Speaker, "An empty speaker is narration.");
        Assert.AreEqual(TextKind.Choice, saved.Cases[1].Kind);
    }

    [TestMethod]
    public async Task Images_ShowWhichCopiesWereEdited_AndCanBeReplacedOrRestored()
    {
        using var workspace = new TestWorkspace(new FakeEngine { UiImageFolder = "ui" });
        Project project = await workspace.CreateProjectAsync();
        FakeGame.AddToArchive(Path.Combine(project.Config.GameDirectory, "data.fakearc"), new()
        {
            ["ui/title.png"] = TestImages.Png(91, 91, 1),
            ["ui/dialog.png"] = TestImages.Png(337, 43, 2),
        });
        await UnpackWorkflow.RunAsync(workspace.Services, project, new UnpackRequest(), null, None);
        await PipelineWorkflow.ExportAsync(workspace.Services, project, None);

        IReadOnlyList<ImageItem> images = await ImagesWorkflow.LoadAsync(project, None);
        CollectionAssert.AreEqual(new[] { ImageEditState.NotEdited, ImageEditState.NotEdited }, images.Select(i => i.State).ToList());
        ImageItem title = images.Single(i => i.Image.Path == "ui/title.png");
        Assert.AreEqual("images/ui/title.png", title.Name);

        using var temp = new TempDirectory();
        string english = temp.Combine("title-en.png");
        File.WriteAllBytes(english, TestImages.Png(91, 91, 9));
        ImageItem replaced = await ImagesWorkflow.ReplaceAsync(project, title.Image, english, None);
        Assert.AreEqual(ImageEditState.Edited, replaced.State);
        Assert.IsNull(replaced.Error);

        string wrongFormat = temp.Combine("title.jpg");
        File.WriteAllBytes(wrongFormat, TestImages.Jpeg(91, 91));
        VntException refused = await Assert.ThrowsExactlyAsync<VntException>(() => ImagesWorkflow.ReplaceAsync(project, title.Image, wrongFormat, None));
        StringAssert.StartsWith(refused.Message, "title.jpg can't replace ui/title.png:");
        CollectionAssert.AreEqual(TestImages.Png(91, 91, 9), File.ReadAllBytes(title.CopyPath), "A refused picture leaves the copy alone.");

        Assert.AreEqual(ImageEditState.NotEdited, ImagesWorkflow.Restore(project, title.Image).State);
        File.Delete(title.CopyPath);
        Assert.AreEqual(ImageEditState.NoCopy, ImagesWorkflow.Inspect(project, title.Image).State);
    }
}
