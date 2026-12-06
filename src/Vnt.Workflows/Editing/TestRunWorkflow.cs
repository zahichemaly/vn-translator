using System.Text.Json;
using Vnt.Core;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Workflows.Editing;

/// <summary>The test patch's cases.</summary>
/// <param name="Exists">test-run.json exists. Without it, these are the default cases, which saving writes into it.</param>
public sealed record TestRunData(IReadOnlyList<TestCase> Cases, bool Exists);

/// <summary>
/// The test patch editor: <c>test-run.json</c> in the project folder, fixed English that <c>vnt repack --test</c> puts
/// into the game to see how text looks there.
/// </summary>
public static class TestRunWorkflow
{
    public static string PathOf(Project project) => TestRunFile.PathFor(project.Root);

    /// <summary>The cases in test-run.json, or the default ones when it doesn't exist yet. Reading never creates it.</summary>
    public static async Task<TestRunData> LoadAsync(VntServices services, Project project, CancellationToken cancellationToken)
    {
        string path = PathOf(project);
        if (!File.Exists(path))
        {
            return new TestRunData(await DefaultCasesAsync(services, cancellationToken), false);
        }

        TestRunFile file = await JsonFiles.ReadAsync(path, VntJson.Context.TestRunFile, cancellationToken);
        return new TestRunData(file.Cases ?? [], true);
    }

    /// <summary>The cases new projects get: the personal template's in the tool folder, otherwise vnt's own.</summary>
    public static async Task<IReadOnlyList<TestCase>> DefaultCasesAsync(VntServices services, CancellationToken cancellationToken)
    {
        string template = await TestRunFile.ReadTemplateAsync(services.Paths.ToolDirectory, cancellationToken);
        try
        {
            return JsonSerializer.Deserialize(template, VntJson.Context.TestRunFile)?.Cases ?? [];
        }
        catch (JsonException ex)
        {
            string personal = Path.Combine(services.Paths.ToolDirectory, TestRunFile.TemplateFileName);
            throw new VntException($"{personal} isn't valid: {ex.Message}", ex);
        }
    }

    /// <summary>What's wrong with one case: errors stop the test patch from being built, warnings don't.</summary>
    /// <param name="index">The case's position in <paramref name="cases"/>.</param>
    public static IReadOnlyList<LineProblem> Check(IReadOnlyList<TestCase> cases, int index)
    {
        TestCase test = cases[index];
        var problems = new List<LineProblem>();
        if (string.IsNullOrWhiteSpace(test.Id))
        {
            problems.Add(new LineProblem(IssueSeverity.Error, "Give it an ID: the test patch's report names each case by it."));
        }
        else if (cases.Take(index).Any(c => string.Equals(c.Id.Trim(), test.Id.Trim(), StringComparison.Ordinal)))
        {
            problems.Add(new LineProblem(IssueSeverity.Warning, $"Another case above is also called '{test.Id.Trim()}'."));
        }

        if (string.IsNullOrWhiteSpace(test.Text))
        {
            problems.Add(new LineProblem(IssueSeverity.Error, "Add its text: it goes into the game exactly as written."));
        }

        if (test.Speaker is "none" or "any")
        {
            problems.Add(new LineProblem(IssueSeverity.Error,
                $"\"{test.Speaker}\" would show as the speaker's name. Leave the speaker empty for narration."));
        }
        else if (!string.IsNullOrEmpty(test.Speaker) && test.Kind != TextKind.Dialogue)
        {
            problems.Add(new LineProblem(IssueSeverity.Warning, "Only dialogue shows a speaker; this one is ignored."));
        }

        if (!string.IsNullOrEmpty(test.Note) && test.Kind != TextKind.System)
        {
            problems.Add(new LineProblem(IssueSeverity.Warning, "Only interface text uses the note; this one is ignored."));
        }

        return problems;
    }

    /// <summary>Writes the cases into test-run.json, refusing cases the test patch can't be built from.</summary>
    public static async Task SaveAsync(Project project, IReadOnlyList<TestCase> cases, CancellationToken cancellationToken)
    {
        if (cases.Count == 0)
        {
            throw new VntException("Add at least one case: the test patch needs something to show.");
        }

        for (int i = 0; i < cases.Count; i++)
        {
            if (Check(cases, i).FirstOrDefault(p => p.Severity == IssueSeverity.Error) is { } error)
            {
                throw new VntException($"Case {i + 1} can't be saved yet. {error.Message}");
            }
        }

        string path = PathOf(project);
        TestRunFile file = File.Exists(path)
            ? await JsonFiles.ReadAsync(path, VntJson.Context.TestRunFile, cancellationToken)
            : new TestRunFile();
        List<TestCase> tidy = cases.Select(Tidy).ToList();
        await JsonFiles.WriteAsync(path, file with { Cases = tidy }, VntJson.Context.TestRunFile, cancellationToken);
    }

    /// <summary>The case without the spaces around its ID and the fields its kind doesn't use left empty.</summary>
    private static TestCase Tidy(TestCase test) => new()
    {
        Id = test.Id.Trim(),
        Kind = test.Kind,
        Speaker = string.IsNullOrWhiteSpace(test.Speaker) ? null : test.Speaker.Trim(),
        Text = test.Text,
        Wrap = test.Wrap,
        Note = string.IsNullOrWhiteSpace(test.Note) ? null : test.Note.Trim(),
    };
}
