using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;
using Vnt.Core.Models;

namespace Vnt.Core.Storage;

/// <summary>
/// How the word-wrap test (<c>--wrap-test</c>) sizes its own lines. Not in test-run.json, whose texts go into the patch
/// exactly as written.
/// </summary>
internal enum TestLength
{
    /// <summary>The text as written.</summary>
    AsIs,

    /// <summary>The text repeated to 100 characters and not wrapped, so the game breaks it where its window ends.</summary>
    Ruler,

    /// <summary>The words repeated until they fill exactly the window's rows at the normal size.</summary>
    Window,

    /// <summary>Longer than the window holds at the normal size, so it's drawn smaller.</summary>
    Overflow,
}

/// <summary>
/// One line of the test patch: fixed English for a line of the game. Dialogue cases replace the test script's first
/// lines, in order; other kinds the first line of their kind.
/// </summary>
public sealed record TestCase
{
    /// <summary>The case's name in vnt's output.</summary>
    public required string Id { get; init; }

    public TextKind Kind { get; init; } = TextKind.Dialogue;

    /// <summary>
    /// Dialogue only: the name the line's name plate shows, whoever spoke the game's line; left out, the line is
    /// narration.
    /// </summary>
    public string? Speaker { get; init; }

    /// <summary>The English, put into the patch exactly as written.</summary>
    public required string Text { get; init; }

    /// <summary>
    /// False: the text isn't word-wrapped, so the game breaks it where its window ends, as for the ruler. True (the
    /// default): it's wrapped like any translation.
    /// </summary>
    /// <remarks>
    /// Settable rather than init-only: the generated JSON code gives init-only properties missing from the file their
    /// type's default (false), not this one.
    /// </remarks>
    public bool Wrap { get; set; } = true;

    /// <summary>How <c>--wrap-test</c> sizes its own lines; always as written for test-run.json.</summary>
    [JsonIgnore]
    internal TestLength Length { get; init; } = TestLength.AsIs;

    /// <summary>Interface text: prefer a line whose note contains this, such as <c>menu</c>.</summary>
    public string? Note { get; init; }

    /// <summary>
    /// Whether the case is a ruler: a line of digits that isn't wrapped, which the output explains how to count.
    /// </summary>
    [JsonIgnore]
    internal bool IsRuler => Length == TestLength.Ruler || (!Wrap && Text.Length >= 10 && Text.All(char.IsAsciiDigit));
}

/// <summary>
/// <c>test-run.json</c> in the project folder: the cases of the test patch that <c>vnt repack --test</c> builds. It's
/// created from a template: <c>test-run-template.json</c> in the tool folder when there is one, otherwise the template
/// built into vnt.
/// </summary>
public sealed record TestRunFile : IVersionedFile
{
    public const string FileName = "test-run.json";

    /// <summary>A personal template in the tool folder that replaces the built-in one for new projects.</summary>
    public const string TemplateFileName = "test-run-template.json";

    private static readonly Lazy<string> BuiltIn = new(() =>
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Vnt.Core.TestRun.json")
            ?? throw new InvalidOperationException("The built-in test cases are missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    });

    public int FormatVersion { get; init; } = JsonFiles.CurrentFormatVersion;

    public IReadOnlyList<TestCase> Cases { get; init; } = [];

    /// <summary>The template built into vnt.</summary>
    public static string BuiltInTemplate => BuiltIn.Value;

    public static string PathFor(string projectRoot) => Path.Combine(projectRoot, FileName);

    /// <summary>Creates test-run.json from the template when the project has none. Returns true when it was created.</summary>
    public static async Task<bool> EnsureAsync(string projectRoot, string toolDirectory, CancellationToken cancellationToken)
    {
        string path = PathFor(projectRoot);
        if (File.Exists(path))
        {
            return false;
        }

        string template = await ReadTemplateAsync(toolDirectory, cancellationToken);
        await File.WriteAllTextAsync(path, template.ReplaceLineEndings("\r\n"), new UTF8Encoding(false), cancellationToken);
        return true;
    }

    /// <summary>The template new projects get: the personal one in the tool folder, otherwise the built-in one.</summary>
    public static async Task<string> ReadTemplateAsync(string toolDirectory, CancellationToken cancellationToken)
    {
        string personal = Path.Combine(toolDirectory, TemplateFileName);
        return File.Exists(personal)
            ? await File.ReadAllTextAsync(personal, cancellationToken)
            : BuiltInTemplate;
    }

    public static async Task<TestRunFile> ReadAsync(string projectRoot, CancellationToken cancellationToken)
    {
        TestRunFile file = await JsonFiles.ReadAsync(PathFor(projectRoot), VntJson.Context.TestRunFile, cancellationToken);
        if (file.Cases is not { Count: > 0 })
        {
            throw new VntException($"{PathFor(projectRoot)} has no cases. Add some, or delete the file to get the default ones back.");
        }

        if (file.Cases.FirstOrDefault(c => string.IsNullOrWhiteSpace(c.Text)) is { } empty)
        {
            throw new VntException($"The case '{empty.Id}' in {PathFor(projectRoot)} has no text.");
        }

        // Before speakers came from this file, "none" and "any" chose a line; now "speaker" is the name shown.
        if (file.Cases.FirstOrDefault(c => c.Speaker is "none" or "any") is { } old)
        {
            throw new VntException(
                $"The case '{old.Id}' in {PathFor(projectRoot)} has \"speaker\": \"{old.Speaker}\", from an earlier version of " +
                "vnt. \"speaker\" is now the name the line shows, and a line without one is narration. Delete the file to " +
                "get the current default cases, or edit it.");
        }

        return file;
    }
}
