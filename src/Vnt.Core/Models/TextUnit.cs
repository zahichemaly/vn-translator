using System.Text.Json.Serialization;

namespace Vnt.Core.Models;

/// <summary>What a piece of text is used for in the game.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TextKind>))]
public enum TextKind
{
    [JsonStringEnumMemberName("dialogue")] Dialogue,
    [JsonStringEnumMemberName("name")] Name,
    [JsonStringEnumMemberName("choice")] Choice,
    [JsonStringEnumMemberName("title")] Title,
    [JsonStringEnumMemberName("system")] System,
}

/// <summary>Where a translation stands.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TranslationStatus>))]
public enum TranslationStatus
{
    /// <summary>No translation yet.</summary>
    [JsonStringEnumMemberName("untranslated")] Untranslated,

    /// <summary>Written by an AI model and not checked by a human.</summary>
    [JsonStringEnumMemberName("machine")] Machine,

    /// <summary>Written or checked by a human.</summary>
    [JsonStringEnumMemberName("reviewed")] Reviewed,

    /// <summary>The AI model declined to translate it.</summary>
    [JsonStringEnumMemberName("refused")] Refused,

    /// <summary>The AI step couldn't produce a usable translation.</summary>
    [JsonStringEnumMemberName("failed")] Failed,
}

/// <summary>Which AI provider and model wrote a translation, and when.</summary>
/// <param name="PromptHash">A short hash of the instructions sent with it, so a change of <c>prompt.md</c> shows.</param>
public sealed record TranslationOrigin(string Provider, string Model, DateTimeOffset Date, string? PromptHash = null);

/// <summary>Where a line sits in its script. <see cref="Order"/> is its position among the script's lines.</summary>
/// <param name="Note">
/// Where the game shows the line, for interface text that isn't part of a scene: for example <c>menu item</c> or
/// <c>message box</c>. For a line whose speaker the game doesn't name, who speaks. Shown to translators and sent to
/// the AI model.
/// </param>
public sealed record TextContext(int Order, string? Label = null, int? Line = null, string? Note = null);

/// <summary>One translatable piece of text, as stored in the project and shown to translators.</summary>
public sealed record TextUnit
{
    /// <summary>Stable ID, unique within its script, e.g. <c>ch01.ks#0042</c>.</summary>
    public required string Id { get; init; }

    public TextKind Kind { get; init; } = TextKind.Dialogue;

    public string? Speaker { get; init; }

    /// <summary>The original Japanese, with inline tags turned into <c>{placeholders}</c>.</summary>
    public required string Source { get; init; }

    /// <summary>The English text; empty until translated.</summary>
    public string Translation { get; init; } = "";

    /// <summary>
    /// The English as a person reviewed it, after the translation; empty until then. When it's set, the game shows it
    /// in place of <see cref="Translation"/>. Files written before it existed don't have it, and read as empty: the
    /// JSON reader sets a missing property to null, which is stored as "", so the next write adds the empty field.
    /// </summary>
    public string Reviewed
    {
        get => _reviewed;
        init => _reviewed = value ?? "";
    }

    private readonly string _reviewed = "";

    /// <summary>Where <see cref="Translation"/> stands. A line with <see cref="Reviewed"/> text counts as reviewed (<see cref="EffectiveStatus"/>).</summary>
    public TranslationStatus Status { get; init; } = TranslationStatus.Untranslated;

    /// <summary>
    /// Why the last <c>vnt translate</c> left the line without a translation: the check it failed, the model's
    /// refusal, or the request's error. Never put in <see cref="Translation"/>, and never shown in the game. Null when
    /// there's none, and then left out of the file; files written before it existed don't have it. Cleared when a
    /// later run translates the line, or when a person writes or reviews it.
    /// </summary>
    public string? Error
    {
        get => _error;
        init => _error = string.IsNullOrEmpty(value) ? null : value;
    }

    private readonly string? _error;

    /// <summary>Set for lines written by an AI model.</summary>
    public TranslationOrigin? Origin { get; init; }

    public required TextContext Context { get; init; }

    [JsonIgnore]
    public bool HasReviewed => !string.IsNullOrEmpty(Reviewed);

    /// <summary>The last <c>vnt translate</c> left an <see cref="Error"/> on the line.</summary>
    [JsonIgnore]
    public bool HasError => Error is not null;

    /// <summary>The English the game shows: the reviewed text when there is one, otherwise the translation.</summary>
    [JsonIgnore]
    public string FinalText => HasReviewed ? Reviewed : Translation ?? "";

    /// <summary>The line has English for the game, in <see cref="Translation"/> or <see cref="Reviewed"/>.</summary>
    [JsonIgnore]
    public bool IsTranslated => FinalText.Length > 0;

    /// <summary>Where the line stands: reviewed when it has reviewed text, otherwise its translation's <see cref="Status"/>.</summary>
    [JsonIgnore]
    public TranslationStatus EffectiveStatus => HasReviewed ? TranslationStatus.Reviewed : Status;
}
