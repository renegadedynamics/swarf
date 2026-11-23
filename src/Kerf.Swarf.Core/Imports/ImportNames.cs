using System.Text;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// The one rule for a name a file gives a body (a STEP's product, a 3MF's object): it keeps everything a name of Swarf's
/// may hold, and changes only what one can't, as the check of a node's name judges it (<c>Commands.CheckName</c>): a dot,
/// a slash or a bracket (each reaches into a group, a list or a sketch's pattern), and a control character or a line's end
/// (which no name shows). Each becomes a space, spaces run together, and the name is at most 80 characters. So
/// Fusion's "Component1:1" and "Bracket &amp; nut" come in as they are. What was changed is said, once a file, with what
/// it was and why: marks taken out, or the name cut short.
/// </summary>
public static class ImportNames
{
    /// <summary>The most characters a body's name from a file keeps.</summary>
    public const int MaxLength = 80;

    /// <summary>How a name from a file was changed.</summary>
    [Flags]
    public enum Change
    {
        None = 0,

        /// <summary>A mark a name can't hold was made a space.</summary>
        Marks = 1,

        /// <summary>It was longer than <see cref="MaxLength"/>, and cut.</summary>
        Cut = 2,
    }

    // What a name of Swarf's can't hold: what reaches into a group, a list or a pattern, and what no name shows.
    private static bool Held(char c) => c is not ('.' or '/' or '[' or ']') && !char.IsControl(c) && c is not ('\u2028' or '\u2029');

    /// <summary>A body's name from a file, as Swarf's names hold it; whether it was changed.</summary>
    public static string Body(string raw, out bool changed)
    {
        var name = Changed(raw, out var how);
        changed = how != Change.None;
        return name;
    }

    /// <summary>A body's name from a file, as Swarf's names hold it; how it was changed.</summary>
    public static string Changed(string raw, out Change how)
    {
        how = Change.None;
        var name = new StringBuilder(Math.Min(raw.Length, MaxLength));
        var space = false;
        foreach (var c in raw)
        {
            if (char.IsWhiteSpace(c) && Held(c) || !Held(c))
            {
                if (!Held(c))
                {
                    how |= Change.Marks;
                }

                space = true;
                continue;
            }

            if (name.Length >= MaxLength)
            {
                how |= Change.Cut;
                break;
            }

            if (space && name.Length > 0)
            {
                name.Append(' ');
            }

            name.Append(c);
            space = false;
        }

        // A space before the cut, or at the end, isn't kept.
        var made = name.ToString().TrimEnd();
        return made.Length == 0 ? "unnamed" : made;
    }

    /// <summary>What is said of the names a file gave that were changed: how many, the first few before and after, and
    /// why each was.</summary>
    public static Notice Said(string file, IReadOnlyList<(string From, string To)> renamed)
    {
        static string Quoted(string s) => "\"" + new string([.. s.Take(40).Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c)]) + (s.Length > 40 ? "…" : "") + "\"";
        static string Why(string from)
        {
            Changed(from, out var how);
            return how switch
            {
                Change.Cut => $"cut to {MaxLength} characters",
                Change.Marks => "a dot, a slash or a bracket made a space",
                _ => $"a dot, a slash or a bracket made a space, and cut to {MaxLength} characters",
            };
        }

        var examples = string.Join("; ", renamed.Take(3).Select(r => $"{Quoted(r.From)} is {Quoted(r.To)} ({Why(r.From)})"));
        return new Notice("swarf.import-name-changed",
            $"{file} names {(renamed.Count == 1 ? "a body" : $"{renamed.Count} bodies")} as a name of Swarf's can't be (it holds no dot, slash or bracket, and at most {MaxLength} characters), " +
            $"so {(renamed.Count == 1 ? "it was" : "they were")} changed: {examples}{(renamed.Count > 3 ? "; …" : "")}.");
    }
}
