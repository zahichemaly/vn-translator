using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Testing;
using static Vnt.Testing.TestProjects;

namespace Vnt.Translation.Tests;

[TestClass]
public sealed class TranslationRunnerTests
{
    private const string Script = "scenario/ch01.ks";

    private static TranslationRunner Runner(
        Project project,
        FakeTranslationProvider provider,
        TranslationSettings? settings = null,
        Func<string, TextUnit, string, bool>? fits = null,
        bool useCache = true,
        List<string>? progress = null)
    {
        settings ??= new TranslationSettings { Provider = provider.Id, Model = "fake-model", Concurrency = 1 };
        var prompt = new PromptBuilder(new PromptInputs("Translate well.", null, null, [], []), [], 20, 3);
        var setup = new TranslateSetup(project, settings, settings.Model!, provider, new ProviderConnection(null, "sk-test"), prompt, _ => null, fits);
        return new TranslationRunner(setup, useCache, new SynchronousProgress<TranslationProgress>(p => progress?.Add(p.Message)));
    }

    [TestMethod]
    public async Task EmptyLinesAreFilled_AndPeoplesWorkIsLeftAlone()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script,
            Unit("ch01#0", "おはよう{[l]}！", "春香", order: 1),
            Unit("ch01#1", "うん。", order: 2, translation: "Yeah.", status: TranslationStatus.Reviewed),
            Unit("ch01#2", "行こう。", order: 3, translation: "Typed, not imported yet."),
            Unit("ch01#3", "またね。", order: 4, translation: "See you.", status: TranslationStatus.Machine));
        var provider = new FakeTranslationProvider();

        TranslateResult result = await Runner(project, provider).RunAsync(new TranslateOptions(), CancellationToken.None);

        Assert.AreEqual(1, result.Selected);
        Assert.AreEqual(1, result.Translated);
        Assert.AreEqual(1, provider.RequestCount);
        Assert.AreEqual("sk-test", provider.Keys.Single());
        TranslationFile file = ReadTranslationFile(project, Script);
        TextUnit filled = file.Units[0];
        Assert.AreEqual("EN10 {[l]}", filled.Translation);
        Assert.AreEqual(TranslationStatus.Machine, filled.Status);
        Assert.AreEqual("fake", filled.Origin?.Provider);
        Assert.AreEqual("fake-model", filled.Origin?.Model);
        Assert.AreEqual(8, filled.Origin?.PromptHash?.Length);
        Assert.AreEqual("Yeah.", file.Units[1].Translation);
        Assert.AreEqual("Typed, not imported yet.", file.Units[2].Translation, "Text a person typed is never replaced.");
        Assert.AreEqual("See you.", file.Units[3].Translation);
    }

    [TestMethod]
    public async Task Retranslate_RedoesMachineLines_AndReviewedOnesOnlyWhenAsked()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script,
            Unit("ch01#0", "うん。", order: 1, translation: "Yeah.", status: TranslationStatus.Reviewed),
            Unit("ch01#1", "またね。", order: 2, translation: "See you.", status: TranslationStatus.Machine));

        TranslateResult machineOnly = await Runner(project, new FakeTranslationProvider())
            .RunAsync(new TranslateOptions(Retranslate: true), CancellationToken.None);
        TranslateResult everything = await Runner(project, new FakeTranslationProvider())
            .RunAsync(new TranslateOptions(Retranslate: true, IncludeReviewed: true), CancellationToken.None);

        Assert.AreEqual(1, machineOnly.Selected);
        Assert.AreEqual(2, everything.Selected);
        Assert.AreEqual("EN3", ReadTranslationFile(project, Script).Units[0].Translation, "Answers are trimmed.");
    }

    [TestMethod]
    public async Task LinesWithReviewedText_AreSentOnlyWhenReviewedOnesAre_AndKeepIt()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script,
            Unit("ch01#0", "うん。", order: 1) with { Reviewed = "Yeah." },
            Unit("ch01#1", "またね。", order: 2, translation: "See you.", status: TranslationStatus.Machine) with { Reviewed = "Bye!" },
            Unit("ch01#2", "行こう。", order: 3));

        TranslateResult empty = await Runner(project, new FakeTranslationProvider()).RunAsync(new TranslateOptions(), CancellationToken.None);
        TranslateResult machine = await Runner(project, new FakeTranslationProvider())
            .RunAsync(new TranslateOptions(Retranslate: true), CancellationToken.None);
        TranslateResult everything = await Runner(project, new FakeTranslationProvider())
            .RunAsync(new TranslateOptions(Retranslate: true, IncludeReviewed: true), CancellationToken.None);

        Assert.AreEqual(1, empty.Selected, "Reviewed text alone is English for the game: only the empty line is sent.");
        Assert.AreEqual(1, machine.Selected, "A machine line with reviewed text counts as reviewed.");
        Assert.AreEqual(3, everything.Selected);
        TranslationFile file = ReadTranslationFile(project, Script);
        CollectionAssert.AreEqual(new[] { "Yeah.", "Bye!", "" }, file.Units.Select(u => u.Reviewed).ToList(), "Reviewed text is never replaced.");
        Assert.AreNotEqual("See you.", file.Units[1].Translation, "The translation beside it was redone.");
        Assert.AreEqual("Bye!", file.Units[1].FinalText);
    }

    [TestMethod]
    public async Task RefusedRequests_AreSplit_SoOnlyTheTriggeringLineIsLeftEmpty()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script,
            Unit("ch01#0", "一", order: 1), Unit("ch01#1", "二", order: 2), Unit("ch01#2", "拒否", order: 3), Unit("ch01#3", "四", order: 4));
        var provider = new FakeTranslationProvider
        {
            Answer = (lines, _) => lines.Any(l => l.Source == "拒否") ? new ProviderReply(null, "refused (policy)", TokenUsage.None) : null,
        };

        TranslateResult result = await Runner(project, provider).RunAsync(new TranslateOptions(), CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "ch01#2" }, result.Refused.ToArray());
        Assert.AreEqual(3, result.Translated);
        Assert.AreEqual(5, provider.RequestCount, "All 4, then halves [1,2] and [3,4], then [3] and [4].");
        TranslationFile file = ReadTranslationFile(project, Script);
        TextUnit refused = file.Units[2];
        Assert.AreEqual(TranslationStatus.Refused, refused.Status);
        Assert.AreEqual("", refused.Translation);
        Assert.AreEqual("The model refused (policy).", refused.Error);
        Assert.IsTrue(file.Units.Where(u => u != refused).All(u => u.Error is null));
    }

    [TestMethod]
    public async Task AnAnswerOfNotesInPlaceOfTheEnglish_IsARefusal_LeftEmptyWithAnError()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script,
            Unit("ch01#0", "一", order: 1), Unit("ch01#1", "二", order: 2), Unit("ch01#2", "三", order: 3), Unit("ch01#3", "四", order: 4));
        var provider = new FakeTranslationProvider
        {
            Answer = (lines, _) => FakeTranslationProvider.Reply(lines.Select(l => (l.N, "[Not translated]"))),
        };

        TranslateResult result = await Runner(project, provider).RunAsync(new TranslateOptions(), CancellationToken.None);

        Assert.AreEqual(0, result.Translated);
        Assert.AreEqual(4, result.Refused.Count);
        Assert.AreEqual(7, provider.RequestCount, "All 4, then the halves, then each line alone, as for a refusal.");
        foreach (TextUnit unit in ReadTranslationFile(project, Script).Units)
        {
            Assert.AreEqual(TranslationStatus.Refused, unit.Status);
            Assert.AreEqual("", unit.Translation, "The note is never stored as English.");
            Assert.AreEqual("The model answered \"[Not translated]\" in place of a translation.", unit.Error);
        }
    }

    [TestMethod]
    public async Task ANoteInPlaceOfOneLine_RefusesThatLine_AndRealBracketedEnglishPasses()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script,
            Unit("ch01#0", "一", order: 1),
            Unit("ch01#1", "プルルル", order: 2),
            Unit("ch01#2", "（訳されてない、か？）", order: 3),
            Unit("ch01#3", "看板", order: 4));
        var english = new Dictionary<string, string>
        {
            ["一"] = "[Omitted]",
            ["プルルル"] = "[Phone rings]",
            ["（訳されてない、か？）"] = "(Not translated, huh?)",
            ["看板"] = "The sign says [Omitted].",
        };
        var provider = new FakeTranslationProvider { Answer = (lines, _) => FakeTranslationProvider.Reply(lines.Select(l => (l.N, english[l.Source]))) };

        TranslateResult result = await Runner(project, provider).RunAsync(new TranslateOptions(), CancellationToken.None);

        Assert.AreEqual(1, provider.RequestCount, "One note in four lines isn't a refusal of the whole request.");
        CollectionAssert.AreEqual(new[] { "ch01#0" }, result.Refused.ToArray());
        Assert.AreEqual(3, result.Translated);
        TranslationFile file = ReadTranslationFile(project, Script);
        Assert.AreEqual("", file.Units[0].Translation);
        Assert.AreEqual(TranslationStatus.Refused, file.Units[0].Status);
        Assert.AreEqual("The model answered \"[Omitted]\" in place of a translation.", file.Units[0].Error);
        CollectionAssert.AreEqual(
            new[] { "[Phone rings]", "(Not translated, huh?)", "The sign says [Omitted]." }, file.Units.Skip(1).Select(u => u.Translation).ToArray());
        Assert.IsTrue(file.Units.Skip(1).All(u => u.Status == TranslationStatus.Machine && u.Error is null));
    }

    [TestMethod]
    public async Task NotesAnEarlierRunStored_AreTranslatedAgain_AndNeverSentAsEnglish()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script,
            Unit("ch01#0", "一", order: 1, translation: "[Omitted]", status: TranslationStatus.Reviewed),
            Unit("ch01#1", "二", order: 2),
            Unit("ch01#2", "三", order: 3, translation: "[Not translated]", status: TranslationStatus.Machine),
            Unit("ch01#3", "四", order: 4, translation: "Four.", status: TranslationStatus.Machine));
        var provider = new FakeTranslationProvider();

        TranslateResult result = await Runner(project, provider).RunAsync(new TranslateOptions(), CancellationToken.None);

        Assert.AreEqual(2, result.Selected, "The empty line, and the model's note; not a person's text, nor a real translation.");
        TranslationFile file = ReadTranslationFile(project, Script);
        Assert.AreEqual("EN1", file.Units[2].Translation);
        Assert.AreEqual("[Omitted]", file.Units[0].Translation, "A person's text is left alone.");
        Assert.AreEqual("Four.", file.Units[3].Translation);
        StringAssert.Contains(provider.Requests[0].User, "Earlier lines, for context only");
        Assert.IsFalse(provider.Requests[0].User.Contains("[Omitted]", StringComparison.Ordinal), "A note isn't sent as an earlier line's English.");
        Assert.IsFalse(provider.Requests[0].User.Contains("[Not translated]", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task ALaterTranslation_ClearsTheError_AndARefusedRetranslationKeepsAPersonsText()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script,
            Unit("ch01#0", "一", order: 1, status: TranslationStatus.Refused) with { Error = "The model refused (policy)." },
            Unit("ch01#1", "拒否", order: 2, translation: "Typed by a person.", status: TranslationStatus.Reviewed));
        var provider = new FakeTranslationProvider
        {
            Answer = (lines, _) => lines.Any(l => l.Source == "拒否") ? new ProviderReply(null, "refused (cyber)", TokenUsage.None) : null,
        };

        await Runner(project, provider).RunAsync(new TranslateOptions(Retranslate: true, IncludeReviewed: true), CancellationToken.None);

        TranslationFile file = ReadTranslationFile(project, Script);
        Assert.AreEqual("EN1", file.Units[0].Translation);
        Assert.AreEqual(TranslationStatus.Machine, file.Units[0].Status);
        Assert.IsNull(file.Units[0].Error, "Translated now: the old error goes.");
        Assert.AreEqual("Typed by a person.", file.Units[1].Translation, "A person's translation stays when the model refuses to redo it.");
        Assert.AreEqual(TranslationStatus.Reviewed, file.Units[1].Status);
        Assert.AreEqual("The model refused (cyber).", file.Units[1].Error);
    }

    [TestMethod]
    public async Task AnUnreadableAnswer_IsAskedAgainWithTheReason()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Unit("ch01#0", "おはよう。", order: 1));
        var provider = new FakeTranslationProvider();
        provider.Answer = (_, request) => provider.RequestCount == 1 ? new ProviderReply("Sure! Here it is.", null, TokenUsage.None) : null;

        TranslateResult result = await Runner(project, provider).RunAsync(new TranslateOptions(), CancellationToken.None);

        Assert.AreEqual(1, result.Translated);
        Assert.AreEqual(2, provider.RequestCount);
        StringAssert.Contains(provider.Requests[1].User, "Line 1: the answer wasn't JSON.");
    }

    [TestMethod]
    public async Task ADroppedPlaceholder_IsRetriedTwice_ThenMarkedFailed()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Unit("ch01#0", "待って{[l]}！", order: 1), Unit("ch01#1", "うん。", order: 2));
        var provider = new FakeTranslationProvider
        {
            Answer = (lines, _) => FakeTranslationProvider.Reply(lines.Select(l => (l.N, l.Source.Contains('{') ? "Wait!" : "Yeah."))),
        };

        TranslateResult result = await Runner(project, provider).RunAsync(new TranslateOptions(), CancellationToken.None);

        Assert.AreEqual(3, provider.RequestCount, "The batch, then two retries of the broken line.");
        Assert.AreEqual(1, result.Translated);
        StringAssert.StartsWith(result.Failed.Single(), "ch01#0 (its placeholders don't match the Japanese");
        StringAssert.Contains(provider.Requests[1].User, "Line 1: its placeholders don't match");
        Assert.AreEqual(1, FakeTranslationProvider.ReadLines(provider.Requests[1].User).Count, "Only the broken line is asked again.");
        TextUnit failed = ReadTranslationFile(project, Script).Units[0];
        Assert.AreEqual(TranslationStatus.Failed, failed.Status);
        Assert.AreEqual("", failed.Translation);
        StringAssert.StartsWith(failed.Error, "Failed the checks after retries: its placeholders don't match the Japanese (");
        StringAssert.EndsWith(failed.Error, ").");
    }

    [TestMethod]
    public async Task LinesTooLongForTheWindow_GetOneRetryForAShorterVersion()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Unit("ch01#0", "長い", order: 1), Unit("ch01#1", "もっと長い", order: 2));
        var provider = new FakeTranslationProvider
        {
            Answer = (lines, request) => FakeTranslationProvider.Reply(lines.Select(l =>
                (l.N, request.User.Contains("too long", StringComparison.Ordinal) && l.Source == "長い" ? "Long." : "A line far too long to fit."))),
        };

        TranslateResult result = await Runner(project, provider, fits: (_, _, text) => text.Length <= 10)
            .RunAsync(new TranslateOptions(), CancellationToken.None);

        Assert.AreEqual(2, provider.RequestCount);
        StringAssert.Contains(provider.Requests[1].User, "Write a shorter version, within about 20 characters.");
        TranslationFile file = ReadTranslationFile(project, Script);
        Assert.AreEqual("Long.", file.Units[0].Translation);
        Assert.AreEqual("A line far too long to fit.", file.Units[1].Translation, "Still too long: kept, and validate reports it.");
        Assert.AreEqual(1, result.TooLong);
    }

    [TestMethod]
    public async Task RateLimits_AreWaitedOut_AndOtherErrorsStopTheRunWithWorkSaved()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Unit("ch01#0", "一", order: 1), Unit("ch01#1", "二", order: 2), Unit("ch01#2", "三", order: 3));
        var provider = new FakeTranslationProvider();
        provider.Errors.Enqueue(new ProviderException("rate limited", retryable: true, retryAfter: TimeSpan.Zero));
        var settings = new TranslationSettings { Provider = "fake", Model = "fake-model", Concurrency = 1, BatchLines = 1 };
        var progress = new List<string>();

        TranslationRunner runner = Runner(project, provider, settings, progress: progress);
        provider.Answer = (_, _) => provider.RequestCount == 3 ? throw new ProviderException("invalid key") : null;
        VntException error = await Assert.ThrowsExactlyAsync<VntException>(() => runner.RunAsync(new TranslateOptions(), CancellationToken.None));

        StringAssert.Contains(error.Message, "Fake AI (tests): invalid key");
        StringAssert.Contains(error.Message, "Everything translated so far is saved");
        Assert.IsTrue(progress.Any(p => p.Contains("trying again", StringComparison.Ordinal)), string.Join('\n', progress));
        TranslationFile saved = ReadTranslationFile(project, Script);
        Assert.AreEqual(TranslationStatus.Machine, saved.Units[0].Status, "The first batch was saved before the error.");
        Assert.AreEqual("", saved.Units[1].Translation);
        Assert.AreEqual(TranslationStatus.Untranslated, saved.Units[1].Status);
        Assert.AreEqual("The request failed: Fake AI (tests): invalid key.", saved.Units[1].Error, "The failed request's line says why.");
        Assert.IsNull(saved.Units[2].Error, "A request never sent has no error.");

        provider.Answer = null;
        TranslateResult resumed = await Runner(project, provider, settings).RunAsync(new TranslateOptions(), CancellationToken.None);
        Assert.AreEqual(2, resumed.Selected, "Running again resumes with the lines still empty.");
        Assert.IsTrue(ReadTranslationFile(project, Script).Units.All(u => u.Status == TranslationStatus.Machine && u.Error is null));
        Assert.AreEqual(VntFixAction.Translate, error.Fix?.Action);
    }

    [TestMethod]
    public async Task ARejectedKey_OffersAnotherKey_NotTranslatingAgain()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Unit("ch01#0", "一", order: 1));
        var provider = new FakeTranslationProvider();
        var fix = new VntFix(VntFixAction.SetApiKey, "Save a valid one with 'vnt config api-key fake'.") { Value = "fake" };
        provider.Errors.Enqueue(new ProviderException("The API key was rejected.", fix));

        VntException error = await Assert.ThrowsExactlyAsync<VntException>(() => Runner(project, provider).RunAsync(new TranslateOptions(), CancellationToken.None));

        Assert.AreEqual(fix, error.Fix);
        Assert.AreEqual("Fake AI (tests): The API key was rejected. Everything translated so far is saved.", error.Problem);
        StringAssert.EndsWith(error.Message, "Save a valid one with 'vnt config api-key fake'.");
    }

    [TestMethod]
    public async Task RepeatedRequests_AreAnsweredFromTheCache()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Unit("ch01#0", "おはよう。", order: 1));
        var provider = new FakeTranslationProvider();
        await Runner(project, provider).RunAsync(new TranslateOptions(), CancellationToken.None);
        WriteTranslationFile(project, Script, Unit("ch01#0", "おはよう。", order: 1));

        TranslateResult cached = await Runner(project, provider).RunAsync(new TranslateOptions(), CancellationToken.None);
        WriteTranslationFile(project, Script, Unit("ch01#0", "おはよう。", order: 1));
        TranslateResult fresh = await Runner(project, provider, useCache: false).RunAsync(new TranslateOptions(), CancellationToken.None);

        Assert.AreEqual(1, cached.CacheHits);
        Assert.AreEqual(0, cached.Requests);
        Assert.AreEqual(1, cached.Translated);
        Assert.AreEqual(0, fresh.CacheHits);
        Assert.AreEqual(2, provider.RequestCount, "The first run and the run without the cache.");
    }

    [TestMethod]
    public async Task ARunStopsBeforeGoingOverItsMaximumCost()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Unit("ch01#0", "一", order: 1), Unit("ch01#1", "二", order: 2), Unit("ch01#2", "三", order: 3));
        var provider = new FakeTranslationProvider();
        var settings = new TranslationSettings
        {
            Provider = "fake", Model = "fake-model", Concurrency = 1, BatchLines = 1, MaxCost = 1.5m,
            Prices = new ModelPrices(1000m, 0m), // $1 for each request's 1,000 input tokens
        };

        TranslateResult result = await Runner(project, provider, settings).RunAsync(new TranslateOptions(), CancellationToken.None);

        Assert.IsTrue(result.StoppedAtMaxCost);
        Assert.AreEqual(2, result.Translated);
        Assert.AreEqual(2m, result.Cost);
    }

    [TestMethod]
    public async Task OnlyMatchingScripts_AreTranslated_UpToTheLimit()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Unit("ch01#0", "一", order: 1), Unit("ch01#1", "二", order: 2));
        WriteTranslationFile(project, "scenario/ch02.ks", Unit("ch02#0", "三", order: 1));

        TranslateResult result = await Runner(project, new FakeTranslationProvider())
            .RunAsync(new TranslateOptions(Limit: 1, Scripts: "ch01*"), CancellationToken.None);

        Assert.AreEqual(1, result.Translated);
        CollectionAssert.AreEqual(new[] { Script }, result.TranslatedPerScript.Keys.ToArray());
        await Assert.ThrowsExactlyAsync<VntException>(() =>
            Runner(project, new FakeTranslationProvider()).RunAsync(new TranslateOptions(Scripts: "nothing*"), CancellationToken.None));
    }

    [TestMethod]
    public async Task Names_AreTranslatedOnce_AndExistingOnesKept()
    {
        using var temp = new TempDirectory();
        Project project = await CreateAsync(temp);
        WriteTranslationFile(project, Script, Unit("ch01#0", "一", order: 1));
        WriteNames(project, new NameEntry("春香", "", 812), new NameEntry("夏樹", "Natsuki", 300), new NameEntry("謎の男", "", 3));
        var provider = new FakeTranslationProvider();

        NamesResult result = await Runner(project, provider).TranslateNamesAsync(CancellationToken.None);

        Assert.AreEqual(2, result.Selected);
        Assert.AreEqual(2, result.Translated);
        CollectionAssert.AreEqual(
            new[] { "Name1", "Natsuki", "Name2" },
            ReadNames(project).Names.Select(n => n.Translation).ToArray());
        StringAssert.Contains(provider.Requests.Single().User, "\"name\":\"謎の男\"");
    }
}
