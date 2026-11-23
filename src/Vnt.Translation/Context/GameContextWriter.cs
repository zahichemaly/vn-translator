using System.Text;
using System.Text.RegularExpressions;
using Vnt.Core.Storage;

namespace Vnt.Translation.Context;

/// <summary>A speaker name filled in from VNDB, and why it matched.</summary>
public sealed record FilledName(string Speaker, string English, string Character, string Match);

/// <summary>What filling names.json from VNDB did.</summary>
/// <param name="Ambiguous">Speakers who could be more than one character, left empty.</param>
/// <param name="StillEmpty">Names still without a translation.</param>
public sealed record NameFill(IReadOnlyList<FilledName> Filled, IReadOnlyList<string> Ambiguous, int StillEmpty);

/// <summary>
/// Turns VNDB's answers into the project's context files, which go into every prompt: <c>context/story.md</c> and
/// <c>context/characters.md</c>, with VNDB's formatting removed and spoilers labelled. Also fills speaker names
/// from the characters' romanized names.
/// </summary>
public static partial class GameContextWriter
{
    public static string Story(VndbGame game)
    {
        var text = new StringBuilder();
        text.Append("# ").Append(game.Title).Append("\n\n");
        Bullet(text, "Original title", game.Original != game.Title ? game.Original : null);
        Bullet(text, "Also known as", game.Aliases.Count > 0 ? string.Join(", ", game.Aliases.Take(5)) : null);
        Bullet(text, "Released", game.Released);
        Bullet(text, "Developer", game.Developers.Count > 0 ? string.Join(", ", game.Developers) : null);
        Bullet(text, "VNDB", $"https://vndb.org/{game.Id}");
        text.Append("\n## Synopsis\n\n").Append(Clean(game.Description) is { Length: > 0 } synopsis ? synopsis : "(VNDB has no synopsis.)").Append('\n');
        return text.ToString();
    }

    public static string Characters(VndbGame game, IReadOnlyList<VndbCharacter> characters)
    {
        var text = new StringBuilder();
        text.Append("# Characters\n\n")
            .Append("From VNDB (https://vndb.org/").Append(game.Id).Append("/chars), written by its users. ")
            .Append("Descriptions may give away the story; those parts are marked (spoiler: …).\n");

        foreach (VndbCharacter character in characters
                     .OrderBy(c => VndbClient.RoleRank(c.Role))
                     .ThenBy(c => c.Spoiler)
                     .ThenBy(c => c.Name, StringComparer.Ordinal)
                     .Take(80))
        {
            text.Append("\n## ").Append(character.Name);
            if (character.Original is { } original && original != character.Name)
            {
                text.Append(" (").Append(original).Append(')');
            }

            text.Append("\n\n");
            Bullet(text, "Role", character.Role switch
            {
                "main" => "protagonist",
                "primary" => "main character",
                "side" => "side character",
                _ => "appears",
            });
            Bullet(text, "Also called", character.Aliases.Count > 0 ? string.Join(", ", character.Aliases) : null);
            Bullet(text, "Gender", character.Gender switch
            {
                "m" => "male",
                "f" => "female",
                "o" => "non-binary",
                "a" => "ambiguous",
                "b" => "both",
                "n" => "none",
                _ => null,
            });
            Bullet(text, "Age", character.Age?.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Bullet(text, "Spoiler", character.Spoiler > 0 ? "knowing about this character gives away the story" : null);
            if (Clean(character.Description) is { Length: > 0 } description)
            {
                text.Append('\n').Append(description).Append('\n');
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// VNDB's description markup made readable: links become their text, spoilers become "(spoiler: …)", and
    /// emphasis and source notes are dropped.
    /// </summary>
    public static string Clean(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return "";
        }

        string text = description.ReplaceLineEndings("\n");
        text = Link().Replace(text, "$1");
        text = Spoiler().Replace(text, m => $"(spoiler: {m.Groups[1].Value.Trim()})");
        text = SourceNote().Replace(text, "");
        text = Markup().Replace(text, "");
        return ExtraBlankLines().Replace(text, "\n\n").Trim();
    }

    /// <summary>
    /// Fills empty speaker names whose Japanese matches a character: the whole Japanese name, one part of it (family
    /// or given name), or an alias. Names that already have a translation are never changed, and a speaker who
    /// could be more than one character is left for the user.
    /// </summary>
    public static (IReadOnlyList<NameEntry> Names, IReadOnlyList<FilledName> Filled, IReadOnlyList<string> Ambiguous) FillNames(
        IReadOnlyList<NameEntry> names, IReadOnlyList<VndbCharacter> characters)
    {
        var filled = new List<FilledName>();
        var ambiguous = new List<string>();
        var updated = new List<NameEntry>(names.Count);
        foreach (NameEntry name in names)
        {
            if (!string.IsNullOrWhiteSpace(name.Translation))
            {
                updated.Add(name);
                continue;
            }

            List<(string English, VndbCharacter Character, string Match)> matches = characters
                .Select(c => Match(name.Source, c) is { } m ? (m.English, c, m.How) : default)
                .Where(m => m.English is not null)
                .ToList();
            List<string> distinct = matches.Select(m => m.English).Distinct(StringComparer.Ordinal).ToList();
            if (distinct.Count == 1)
            {
                (string english, VndbCharacter character, string how) = matches[0];
                updated.Add(name with { Translation = english });
                filled.Add(new FilledName(name.Source, english, character.Name, how));
            }
            else
            {
                if (distinct.Count > 1)
                {
                    ambiguous.Add(name.Source);
                }

                updated.Add(name);
            }
        }

        return (updated, filled, ambiguous);
    }

    private static (string English, string How)? Match(string speaker, VndbCharacter character)
    {
        string wanted = Squeeze(speaker);
        if (wanted.Length == 0 || character.Original is not { } original)
        {
            return null;
        }

        string[] japanese = NameParts().Split(original.Trim());
        string[] romanized = character.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (Squeeze(original) == wanted)
        {
            return (character.Name, "full name");
        }

        if (japanese.Length > 1 && japanese.Length == romanized.Length)
        {
            for (int i = 0; i < japanese.Length; i++)
            {
                if (Squeeze(japanese[i]) == wanted)
                {
                    return (romanized[i], i == 0 ? "family name" : "given name");
                }
            }
        }

        foreach (string alias in character.Aliases)
        {
            if (Squeeze(alias) == wanted)
            {
                // A Japanese alias can't be romanized here, so the given name stands in for it.
                string english = alias.Any(char.IsAsciiLetter) ? alias : romanized.Length > 1 ? romanized[^1] : character.Name;
                return (english, $"alias {alias}");
            }
        }

        return null;
    }

    /// <summary>
    /// Fills the translator's names.json (translation/names.json) from the characters. Null when there's no
    /// names.json yet, before 'vnt export'.
    /// </summary>
    public static async Task<NameFill?> FillNamesAsync(
        Vnt.Core.Projects.Project project, IReadOnlyList<VndbCharacter> characters, CancellationToken cancellationToken)
    {
        string path = Path.Combine(project.TranslationDirectory, NamesFile.FileName);
        if (!File.Exists(path))
        {
            return null;
        }

        NamesFile file = await JsonFiles.ReadAsync(path, VntJson.Context.NamesFile, cancellationToken);
        (IReadOnlyList<NameEntry> names, IReadOnlyList<FilledName> filled, IReadOnlyList<string> ambiguous) = FillNames(file.Names, characters);
        if (filled.Count > 0)
        {
            await JsonFiles.WriteAsync(path, file with { Names = names }, VntJson.Context.NamesFile, cancellationToken);
        }

        return new NameFill(filled, ambiguous, names.Count(n => string.IsNullOrWhiteSpace(n.Translation)));
    }

    /// <summary>A name without spaces and middle dots, for comparing.</summary>
    private static string Squeeze(string name) => NameParts().Replace(name, "");

    private static void Bullet(StringBuilder text, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            text.Append("- **").Append(label).Append(":** ").Append(value).Append('\n');
        }
    }

    [GeneratedRegex(@"\[url=[^\]]*\](.*?)\[/url\]", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    [GeneratedRegex(@"\[spoiler\](.*?)\[/spoiler\]", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Spoiler();

    [GeneratedRegex(@"\n*\[(?:From|Source:?|Edited from)[^\]\n]*\]\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SourceNote();

    [GeneratedRegex(@"\[/?(?:b|i|u|s|raw|code|quote)\]", RegexOptions.IgnoreCase)]
    private static partial Regex Markup();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ExtraBlankLines();

    [GeneratedRegex(@"[\s　・･]+")]
    private static partial Regex NameParts();
}
