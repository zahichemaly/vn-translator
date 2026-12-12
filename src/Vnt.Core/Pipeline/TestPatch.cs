using System.Globalization;
using Vnt.Core.Engines;
using Vnt.Core.Models;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Core.Pipeline;

/// <summary>What became of a test case.</summary>
public enum TestCaseOutcome
{
    /// <summary>In the script the test went into.</summary>
    Placed,

    /// <summary>In another script: the first line of its kind is there.</summary>
    Elsewhere,

    /// <summary>The game has no line the case can take.</summary>
    NotInGame,

    /// <summary>The text or the speaker's name fails the script format's checks.</summary>
    Skipped,
}

/// <param name="Script">The script of the line the case took; null when it took none.</param>
/// <param name="Unit">The line the case took; null when it took none.</param>
/// <param name="Detail">For people: how the line will look, or why the case took no line.</param>
public sealed record TestCaseReport(TestCase Case, TestCaseOutcome Outcome, string? Script, TextUnit? Unit, string Detail);

/// <param name="Script">The script the dialogue cases went into, from its first line.</param>
public sealed record TestPatchReport(string Script, IReadOnlyList<TestCaseReport> Cases);

/// <summary>A line of the test patch.</summary>
/// <param name="Text">The English, before word wrap.</param>
/// <param name="Wrap">False for the ruler, which the game must break itself.</param>
internal sealed record TestLine(string Script, TextUnit Unit, string Text, bool Wrap);

/// <param name="Speakers">Line ID → the speaker the line shows instead of its own, or empty for none.</param>
/// <param name="HasRuler">Whether a ruler was placed, so the output explains how to calibrate.</param>
/// <param name="ShrinkScale">The size the word-wrap test's line is drawn at, when it's drawn smaller.</param>
internal sealed record TestPatchContent(
    TestPatchReport Report, IReadOnlyList<TestLine> Lines, IReadOnlyDictionary<string, string> Speakers, bool HasRuler, int? ShrinkScale);

/// <summary>
/// The lines of a test patch (<c>vnt repack --test</c> and <c>--wrap-test</c>), from the cases of <c>test-run.json</c>:
/// <list type="bullet">
/// <item><b>Dialogue cases</b> replace the test's script's first dialogue lines, one each, in the order of the file,
/// whatever those lines were: a new game shows them one after another before the game's own lines. Each line shows the
/// case's speaker (or none, for narration) instead of its own, where the script format can set it
/// (<see cref="IScriptFormat.CanSetSpeakers"/>); where it can't, the report says which name plate shows.</item>
/// <item><b>Choices, titles and interface text</b> take the first line of their kind: in the test's script, else in the
/// first script that has one.</item>
/// </list>
/// Each text goes in exactly as written, without the line's own codes, then through word wrap like a real translation
/// (unless its <c>wrap</c> is false); only <c>--wrap-test</c> sizes its own lines. Nothing is written back to the
/// project; repack puts the lines straight into the patch.
/// </summary>
internal static class TestPatch
{
    /// <summary>Characters in the ruler: more than any message window holds in one row.</summary>
    public const int RulerLength = 100;

    private const string WrapSample =
        "This line shows how vnt wraps English text with the current settings. Words should never be split, " +
        "and each line should end close to the right edge of the window without running past it. If lines stop " +
        "well before the edge, increase wrap.width; if words run off the edge, decrease it.";

    private const string ShrinkSample =
        "This line is too long for the window at the normal size, so vnt draws it smaller to keep it inside the " +
        "window instead of letting it run past the bottom edge and over the buttons.";

    /// <summary>How many times the word-wrap test's words may repeat while its text is grown to fill the window.</summary>
    private const int MaxRepeats = 20;

    /// <summary>
    /// <c>--wrap-test</c>: a ruler, a sample that fills the window, a line drawn smaller when lines may shrink, and a
    /// closing line. Unlike test-run.json's, these keep the speakers of the lines they replace.
    /// </summary>
    public static IReadOnlyList<TestCase> WrapTestCases { get; } =
    [
        new() { Id = "ruler", Length = TestLength.Ruler, Wrap = false, Text = "1234567890" },
        new() { Id = "sample", Length = TestLength.Window, Text = WrapSample },
        new() { Id = "shrunk", Length = TestLength.Overflow, Text = ShrinkSample },
        new() { Id = "end", Text = "End of the word-wrap test. Run 'vnt repack' again to build the real patch." },
    ];

    /// <param name="stores">The project's scripts, in order.</param>
    /// <param name="formats">The engine's script formats.</param>
    /// <param name="wantedScript">The script for the dialogue cases, by path or file name; null for the first story script.</param>
    /// <param name="testName">What the error messages call the test, such as "the test patch".</param>
    /// <param name="canSetSpeakers">
    /// Whether a script's format can give its lines another speaker (<see cref="IScriptFormat.CanSetSpeakers"/>); null to
    /// keep every line's own speaker, as <c>--wrap-test</c> does.
    /// </param>
    public static TestPatchContent Build(
        IReadOnlyList<(StoreFile Store, string Script)> stores,
        IReadOnlyList<IScriptFormat> formats,
        WrapSettings wrap,
        TextFitter? fitter,
        IReadOnlyList<TestCase> cases,
        string? wantedScript,
        string testName,
        Func<string, bool>? canSetSpeakers)
    {
        (StoreFile testStore, string testScript) = ChooseScript(stores, wantedScript, testName);
        var builder = new Builder(stores, formats, wrap, fitter, testStore, testScript, canSetSpeakers);
        var reports = cases.Select(builder.Add).ToList();

        if (builder.Lines.Count == 0)
        {
            throw new VntException(
                "None of the test cases found a line to replace:\n" + string.Join('\n', reports.Select(r => $"  {r.Case.Id}: {r.Detail}")));
        }

        return new TestPatchContent(
            new TestPatchReport(testStore.Script, reports), builder.Lines, builder.Speakers, builder.HasRuler, builder.ShrinkScale);
    }

    /// <summary>
    /// The script for the dialogue cases: the one asked for, or else the first story script, one with speakers and at
    /// least three lines (first in the game's play order when it lists one: <see cref="InPlayOrder"/>). Games also have
    /// menu, help and demo scripts the player may never see when starting a new game.
    /// </summary>
    public static (StoreFile Store, string Script) ChooseScript(
        IReadOnlyList<(StoreFile Store, string Script)> stores, string? wanted, string testName)
    {
        static bool HasThreeLines(StoreFile store) => store.Units.Count(u => u.Kind == TextKind.Dialogue) >= 3;

        if (wanted is not null)
        {
            string normalized = SafePaths.Normalize(wanted) ?? wanted;
            (StoreFile Store, string Script) match = stores.FirstOrDefault(s =>
                string.Equals(s.Script, normalized, StringComparison.OrdinalIgnoreCase)
                || string.Equals(Path.GetFileName(s.Script), normalized, StringComparison.OrdinalIgnoreCase));
            if (match.Store is null)
            {
                throw new VntException($"No script named '{wanted}' was unpacked. 'vnt status' lists the scripts.");
            }

            return HasThreeLines(match.Store)
                ? match
                : throw new VntException($"{match.Script} has fewer than three dialogue lines, which {testName} needs.");
        }

        (StoreFile Store, string Script) chosen = stores.FirstOrDefault(s => HasThreeLines(s.Store) && s.Store.Units.Any(u => u.Speaker is not null));
        if (chosen.Store is null)
        {
            chosen = stores.FirstOrDefault(s => HasThreeLines(s.Store));
        }

        return chosen.Store is not null
            ? chosen
            : throw new VntException(
                $"No script has three dialogue lines to use for {testName}.", new VntFix(VntFixAction.Unpack, "Run 'vnt unpack' first."));
    }

    /// <summary>
    /// The scripts with those the game lists in its play order (<see cref="IEngine.PlayOrder"/>) first, in that order,
    /// so <see cref="ChooseScript"/> takes the first a new game plays; the others keep their order after them.
    /// </summary>
    public static IEnumerable<(StoreFile Store, string Script)> InPlayOrder(
        IEnumerable<(StoreFile Store, string Script)> stores, IReadOnlyList<string> playOrder)
    {
        var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string script in playOrder)
        {
            rank.TryAdd(SafePaths.Normalize(script) ?? script, rank.Count);
        }

        return stores.OrderBy(s => rank.TryGetValue(s.Script, out int index) ? index : int.MaxValue);
    }

    /// <summary>The text repeated to exactly <see cref="RulerLength"/> characters.</summary>
    public static string Ruler(string text) =>
        string.Concat(Enumerable.Repeat(text, RulerLength / text.Length + 1))[..RulerLength];

    private sealed class Builder(
        IReadOnlyList<(StoreFile Store, string Script)> stores,
        IReadOnlyList<IScriptFormat> formats,
        WrapSettings wrap,
        TextFitter? fitter,
        StoreFile testStore,
        string testScript,
        Func<string, bool>? canSetSpeakers)
    {
        private readonly HashSet<string> _used = new(StringComparer.Ordinal);
        private readonly List<TextUnit> _dialogue = [.. testStore.Units.Where(u => u.Kind == TextKind.Dialogue)];
        private readonly Dictionary<string, string> _speakers = new(StringComparer.Ordinal);
        private int _next;

        public List<TestLine> Lines { get; } = [];

        public IReadOnlyDictionary<string, string> Speakers => _speakers;

        public bool HasRuler { get; private set; }

        public int? ShrinkScale { get; private set; }

        /// <summary>Puts a case on its line: the next first line of the test's script, or the first of its kind.</summary>
        public TestCaseReport Add(TestCase testCase)
        {
            if (testCase.Kind == TextKind.Name)
            {
                return Report(testCase, TestCaseOutcome.Skipped, null, null,
                    "\"kind\": \"name\" isn't a kind of line; give a dialogue case a \"speaker\" instead");
            }

            if (testCase.Kind != TextKind.Dialogue)
            {
                return FindFirst(testCase) is { } found
                    ? Place(testCase, found.Store, found.Script, found.Unit)
                    : Report(testCase, TestCaseOutcome.NotInGame, null, null, testCase.Kind switch
                    {
                        TextKind.Choice => "no choices",
                        TextKind.Title => "no scene titles",
                        _ => "no interface text",
                    });
            }

            if (testCase.Speaker is { } name && formats.SelectMany(f => f.CheckName(name)).Distinct(StringComparer.Ordinal).ToList() is { Count: > 0 } refused)
            {
                return Report(testCase, TestCaseOutcome.Skipped, null, null, $"the name '{name}': {string.Join("; ", refused)}");
            }

            if (_next >= _dialogue.Count)
            {
                return Report(testCase, TestCaseOutcome.NotInGame, null, null, $"{testScript} ends before it; choose a longer script with --script");
            }

            // A case the game can't take leaves its line to the next case, so the test lines stay one after another.
            TestCaseReport report = Place(testCase, testStore, testScript, _dialogue[_next]);
            _next += report.Outcome is TestCaseOutcome.Placed or TestCaseOutcome.Elsewhere ? 1 : 0;
            return report;
        }

        private TestCaseReport Place(TestCase testCase, StoreFile store, string script, TextUnit unit)
        {
            IScriptFormat? format = formats.FirstOrDefault(f => f.Id == store.Format);
            if (Size(testCase, format, unit, out string? leftOut) is not { } sized)
            {
                return Report(testCase, TestCaseOutcome.NotInGame, null, null, leftOut!);
            }

            List<string> problems = [.. format?.CheckTranslation(unit, sized.Text) ?? []];
            if (problems.Count > 0)
            {
                return Report(testCase, TestCaseOutcome.Skipped, script, unit, string.Join("; ", problems.Distinct(StringComparer.Ordinal)));
            }

            _used.Add(unit.Id);
            bool wraps = testCase.Wrap && testCase.Length != TestLength.Ruler;
            Lines.Add(new TestLine(script, unit, sized.Text, wraps));
            HasRuler |= testCase.IsRuler;

            var detail = new List<string>();
            if (unit.Kind == TextKind.Dialogue)
            {
                detail.Add(Speaker(testCase, script, unit));
            }
            else if ((unit.Context.Note ?? unit.Context.Label) is { } where)
            {
                detail.Add(where);
            }

            TextFit? fit = fitter is not null && wrap.Applies(unit.Kind) && wraps
                ? fitter.Fit(format?.PrepareTranslation(sized.Text) ?? sized.Text, CanShrink(format))
                : null;
            if (fit is { Scale: < 100 } && testCase.Length == TestLength.Overflow)
            {
                ShrinkScale ??= fit.Scale;
            }

            if (testCase.IsRuler)
            {
                detail.Add("not wrapped: the game breaks it where its window ends");
            }
            else if (!testCase.Wrap)
            {
                detail.Add("not wrapped");
            }
            else if (fit is not null)
            {
                detail.Add(DescribeFit(fit, format));
            }

            detail.AddRange(sized.Notes);
            return Report(testCase, script == testScript ? TestCaseOutcome.Placed : TestCaseOutcome.Elsewhere, script, unit, string.Join(", ", detail));
        }

        /// <summary>
        /// Gives the line the case's speaker (or none) where the format can, and says what the name plate shows.
        /// </summary>
        private string Speaker(TestCase testCase, string script, TextUnit unit)
        {
            if (canSetSpeakers is null)
            {
                return unit.Speaker is null ? "narration" : $"spoken by {unit.Speaker}";
            }

            string wanted = testCase.Speaker ?? "";
            string shown = wanted.Length == 0 ? "narration" : $"name plate \"{wanted}\"";
            if (wanted == (unit.Speaker ?? ""))
            {
                return shown;
            }

            if (canSetSpeakers(script))
            {
                _speakers[unit.Id] = wanted;
                return shown;
            }

            return unit.Speaker is null
                ? $"narration: this script can't give a line a speaker, so \"{wanted}\" doesn't show"
                : $"spoken by {unit.Speaker}: this script can't change a line's speaker, so their name plate shows";
        }

        /// <summary>
        /// The case's text for this line. Cases of test-run.json keep their text exactly as written; only
        /// <c>--wrap-test</c>'s own lines are sized (<see cref="TestCase.Length"/>). Null when the case has no place in this
        /// game: the word-wrap test's line drawn smaller, where lines don't shrink.
        /// </summary>
        private Sized? Size(TestCase testCase, IScriptFormat? format, TextUnit unit, out string? leftOut)
        {
            leftOut = null;
            bool sized = fitter is not null && wrap.Applies(unit.Kind);
            string[] words = testCase.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string Grown(int count) => string.Join(' ', Enumerable.Range(0, count).Select(i => words[i % words.Length]));
            int RowsAtFullSize(string text) => fitter!.Fit(format?.PrepareTranslation(text) ?? text, canShrink: false).Lines;

            var notes = new List<string>();
            string text = testCase.Text;
            switch (testCase.Length)
            {
                case TestLength.Ruler:
                    text = Ruler(testCase.Text);
                    break;

                case TestLength.Window when sized:
                    int fits = 0;
                    for (int count = 1; count <= words.Length * MaxRepeats && RowsAtFullSize(Grown(count)) <= wrap.MaxLines; count++)
                    {
                        fits = count;
                    }

                    text = fits > 0 ? Grown(fits) : testCase.Text;
                    break;

                case TestLength.Window:
                    notes.Add(fitter is null
                        ? "word wrap is off, so the text is used once"
                        : "lines of this kind aren't wrapped, so the text is used once");
                    break;

                case TestLength.Overflow:
                    string? shrunk = sized && CanShrink(format) ? Shrinking(format, words) : null;
                    if (shrunk is null)
                    {
                        leftOut = "lines aren't drawn smaller in this game";
                        return null;
                    }

                    text = shrunk;
                    break;
            }

            return new Sized(text, notes);
        }

        private bool CanShrink(IScriptFormat? format) => fitter is not null && Repacker.CanShrink(fitter, format);

        /// <summary>
        /// A text just long enough to need drawing smaller, at about 90% (or the smallest allowed size, if larger), or
        /// null if no length of it fits even when shrunk.
        /// </summary>
        private string? Shrinking(IScriptFormat? format, string[] words)
        {
            int target = Math.Max(fitter!.MinScale, 90);
            string? best = null;
            for (int count = 1; count <= words.Length * MaxRepeats; count++)
            {
                string text = string.Join(' ', Enumerable.Range(0, count).Select(i => words[i % words.Length]));
                TextFit fit = fitter.Fit(format?.PrepareTranslation(text) ?? text, canShrink: true);
                if (fit.Lines > wrap.MaxLines)
                {
                    break; // Too long even at the smallest size.
                }

                if (fit.Scale < 100)
                {
                    best = text;
                    if (fit.Scale <= target)
                    {
                        break;
                    }
                }
            }

            return best;
        }

        private string DescribeFit(TextFit fit, IScriptFormat? format)
        {
            string rows = fit.Lines == 1 ? "1 row" : $"{fit.Lines.ToString(CultureInfo.InvariantCulture)} rows";
            int max = wrap.MaxLines;
            if (fit.Lines > max && format is { CanSplitMessages: true })
            {
                int messages = (fit.Lines + max - 1) / max;
                return $"{rows}, split into {messages.ToString(CultureInfo.InvariantCulture)} messages";
            }

            return fit.Lines > max ? $"{rows}, more than the window's {max.ToString(CultureInfo.InvariantCulture)}: it runs past the window"
                : fit.Scale < 100 ? $"drawn at {fit.Scale.ToString(CultureInfo.InvariantCulture)}% to fit {rows}"
                : fit.Lines == max ? $"{rows}, the window's limit"
                : rows;
        }

        /// <summary>The first free line of the case's kind: in the test's script, else in the first script with one.</summary>
        private (StoreFile Store, string Script, TextUnit Unit)? FindFirst(TestCase testCase)
        {
            List<(StoreFile Store, string Script, TextUnit Unit)> candidates =
                [.. All().Where(x => x.Unit.Kind == testCase.Kind && !_used.Contains(x.Unit.Id))];
            if (candidates.Count == 0)
            {
                return null;
            }

            return testCase.Note is { } note
                && candidates.FirstOrDefault(x => x.Unit.Context.Note?.Contains(note, StringComparison.OrdinalIgnoreCase) == true) is { Store: not null } noted
                ? noted
                : candidates[0];
        }

        /// <summary>Every line, the test's script first.</summary>
        private IEnumerable<(StoreFile Store, string Script, TextUnit Unit)> All() =>
            stores.OrderBy(s => s.Script == testScript ? 0 : 1).SelectMany(s => s.Store.Units.Select(u => (s.Store, s.Script, u)));

        private static TestCaseReport Report(TestCase testCase, TestCaseOutcome outcome, string? script, TextUnit? unit, string detail) =>
            new(testCase, outcome, script, unit, detail);
    }

    /// <summary>A case's text for a line, with notes for the report.</summary>
    private sealed record Sized(string Text, List<string> Notes);
}
