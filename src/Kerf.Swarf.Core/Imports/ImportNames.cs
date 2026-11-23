using System.Text;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// The one rule for a name a file gives a body (a STEP's product, a 3MF's object): Swarf's names hold letters, digits,
/// spaces and a few marks (<c>- _ . , ( ) + # '</c>), never a path's or a list's marks (<c>/ \ [ ]</c>), markup
/// (<c>&amp; &lt; &gt; "</c>) or control characters, which a body's name is shown in, written into a 3MF and read by
/// assistants beside. Anything else becomes a space, spaces run together, and the name is at most 80 characters; a
/// name changed so is said, once a file, with what it was.
/// </summary>
public static class ImportNames
{
    /// <summary>The most characters a body's name from a file keeps.</summary>
    public const int MaxLength = 80;

    /// <summary>A body's name from a file, as Swarf's names hold it; whether it was changed.</summary>
    public static string Body(string raw, out bool changed)
    {
        var name = new StringBuilder(Math.Min(raw.Length, MaxLength));
        var space = false;
        foreach (var c in raw)
        {
            if (Kept(c))
            {
                if (space && name.Length > 0)
                {
                    name.Append(' ');
                }

                name.Append(c);
                space = false;
                if (name.Length >= MaxLength)
                {
                    break;
                }
            }
            else
            {
                space = true;
            }
        }

        var made = name.ToString();
        // Spaces trimmed or run together are no change; a mark taken out, or a name cut short, is.
        changed = raw.Any(c => c != ' ' && !Kept(c)) || made.Length >= MaxLength && raw.Trim().Length > MaxLength;
        return made.Length == 0 ? "unnamed" : made;
    }

    private static bool Kept(char c) => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or ',' or '(' or ')' or '+' or '#' or '\'';

    /// <summary>What is said of the names a file gave that were changed: how many, and the first few, before and after.</summary>
    public static Notice Said(string file, IReadOnlyList<(string From, string To)> renamed)
    {
        static string Quoted(string s) => "\"" + new string([.. s.Take(40).Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c)]) + (s.Length > 40 ? "…" : "") + "\"";
        var examples = string.Join("; ", renamed.Take(3).Select(r => $"{Quoted(r.From)} is {Quoted(r.To)}"));
        return new Notice("swarf.import-name-changed",
            $"{file} names {(renamed.Count == 1 ? "a body" : $"{renamed.Count} bodies")} with marks a name of Swarf's doesn't hold (a slash, a bracket, markup), so {(renamed.Count == 1 ? "it was" : "they were")} changed: {examples}{(renamed.Count > 3 ? "; …" : "")}.");
    }
}
