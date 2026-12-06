namespace Vnt.Core.Text;

/// <summary>
/// The <c>{code}</c> placeholders in source and translation text. <c>{{</c> and <c>}}</c> are literal braces, and a
/// <c>{</c> without a closing <c>}</c> is a literal brace too.
/// </summary>
public static class Placeholders
{
    public static List<string> Find(string text)
    {
        var found = new List<string>();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if ((c == '{' || c == '}') && i + 1 < text.Length && text[i + 1] == c)
            {
                i++;
            }
            else if (c == '{' && text.IndexOf('}', i + 1) is int end and > 0)
            {
                found.Add(text[i..(end + 1)]);
                i = end;
            }
        }

        return found;
    }

    /// <summary>
    /// The text cut into its placeholders and the text between them, in order, for showing placeholders apart. Joined
    /// again, the pieces give the text back.
    /// </summary>
    public static List<(string Text, bool IsPlaceholder)> Split(string text)
    {
        var pieces = new List<(string, bool)>();
        int plain = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if ((c == '{' || c == '}') && i + 1 < text.Length && text[i + 1] == c)
            {
                i++;
            }
            else if (c == '{' && text.IndexOf('}', i + 1) is int end and > 0)
            {
                if (i > plain)
                {
                    pieces.Add((text[plain..i], false));
                }

                pieces.Add((text[i..(end + 1)], true));
                i = end;
                plain = end + 1;
            }
        }

        if (plain < text.Length)
        {
            pieces.Add((text[plain..], false));
        }

        return pieces;
    }

    /// <summary>Whether both texts contain the same placeholders, in any order.</summary>
    public static bool Match(string source, string translation) =>
        Find(source).Order(StringComparer.Ordinal).SequenceEqual(Find(translation).Order(StringComparer.Ordinal), StringComparer.Ordinal);

    /// <summary>Describes how the translation's placeholders differ from the source's.</summary>
    public static string DescribeDifference(string source, string translation)
    {
        List<string> expected = Find(source);
        List<string> actual = Find(translation);
        var missing = new List<string>(expected);
        var extra = new List<string>();
        foreach (string placeholder in actual)
        {
            if (!missing.Remove(placeholder))
            {
                extra.Add(placeholder);
            }
        }

        var parts = new List<string>();
        if (missing.Count > 0)
        {
            parts.Add($"missing {string.Join(" ", missing)}");
        }

        if (extra.Count > 0)
        {
            parts.Add($"unexpected {string.Join(" ", extra)}");
        }

        return string.Join("; ", parts);
    }
}
