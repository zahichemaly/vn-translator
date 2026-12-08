using Vnt.Core.Models;
using Vnt.Core.Pipeline;

namespace Vnt.Workflows.Editing;

/// <summary>Which lines the editor shows, by their status, their problems, or what's left to save.</summary>
public enum LineStatusFilter
{
    Any,
    Untranslated,

    /// <summary>Written by an AI model and not reviewed yet.</summary>
    Machine,

    Reviewed,

    /// <summary>Left empty by the AI step: the model declined, or its answers failed the checks.</summary>
    RefusedOrFailed,

    /// <summary>With an error or warning from validate's checks.</summary>
    WithProblems,

    /// <summary>Changed in the editor and not saved yet.</summary>
    Unsaved,
}

/// <summary>Which lines the editor shows.</summary>
/// <param name="Script">Only this script's lines; null for every script.</param>
/// <param name="Speaker">Only this speaker's lines, as the game shows the name; "" for lines nobody speaks; null for anyone.</param>
/// <param name="Text">Only lines whose Japanese, English, ID or speaker contains this, ignoring case; empty for every line.</param>
public sealed record LineFilter(string? Script = null, string? Speaker = null, LineStatusFilter Status = LineStatusFilter.Any, string Text = "")
{
    /// <param name="line">The line as the editor has it now.</param>
    /// <param name="check">What the checks found in it now.</param>
    /// <param name="unsaved">It was changed in the editor and not saved.</param>
    /// <param name="speakerTranslation">The speaker's English name, so a search for it finds their lines.</param>
    public bool Matches(string script, TextUnit line, LineCheck check, bool unsaved, string? speakerTranslation)
    {
        if (Script is not null && !string.Equals(script, Script, StringComparison.Ordinal))
        {
            return false;
        }

        if (Speaker is not null && !string.Equals(line.Speaker ?? "", Speaker, StringComparison.Ordinal))
        {
            return false;
        }

        bool status = Status switch
        {
            LineStatusFilter.Untranslated => line.EffectiveStatus == TranslationStatus.Untranslated,
            LineStatusFilter.Machine => line.EffectiveStatus == TranslationStatus.Machine,
            LineStatusFilter.Reviewed => line.EffectiveStatus == TranslationStatus.Reviewed,
            LineStatusFilter.RefusedOrFailed => line.EffectiveStatus is TranslationStatus.Refused or TranslationStatus.Failed,
            LineStatusFilter.WithProblems => check.Problems.Count > 0,
            LineStatusFilter.Unsaved => unsaved,
            _ => true,
        };
        if (!status)
        {
            return false;
        }

        ReadOnlySpan<char> text = Text.AsSpan().Trim();
        return text.IsEmpty
            || Has(line.Source, text)
            || Has(line.Translation, text)
            || Has(line.Reviewed, text)
            || Has(line.Id, text)
            || Has(line.Speaker, text)
            || Has(speakerTranslation, text);
    }

    private static bool Has(string? value, ReadOnlySpan<char> text) =>
        value is not null && value.AsSpan().Contains(text, StringComparison.OrdinalIgnoreCase);
}
