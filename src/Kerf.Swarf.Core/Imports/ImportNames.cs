using System.Text;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// The one rule for a name a file gives a body (a STEP's product, a 3MF's object). A body's name is a label, never a node's
/// name nor a step of a path or a selector: it is shown (the view's bodies, a mesh's summary, its warnings) and written as
/// the body's name in an export, and nothing reaches into it. So it keeps what the file gives, dots, slashes and brackets
/// too ("ring 2.5mm", "M2.5", "Component1:1", "Bracket &amp; nut" come in as they are), and changes only what no label
/// shows: a control character or a line's end becomes a space, spaces run together, and it is at most 80 characters, each
/// change said, once a file, with what it was and why. A trailing model file's extension, as slicers name an object after
/// its file ("3DBenchy.stl", "Plate_1.obj"), is dropped without a word, so long as something is left.
/// </summary>
public static class ImportNames
{
    // <exported>
    /// <summary>The most characters a body's name from a file keeps.</summary>
    public const int MaxLength = 80;

    /// <summary>The extensions of model files a slicer may leave on an object's name, dropped from its end.</summary>
    public static System.Collections.Generic.IReadOnlyList<string> ModelExtensions { get; } = [".stl", ".obj", ".3mf", ".step", ".stp", ".iges", ".igs", ".amf", ".ply", ".glb", ".gltf", ".brep", ".brp"];

    /// <summary>How a name from a file was changed.</summary>
    [System.Flags]
    public enum Change
    {
        None = 0,

        /// <summary>A control character or a line's end, which no label shows, was made a space.</summary>
        Marks = 1,

        /// <summary>It was longer than <see cref="MaxLength"/>, and cut.</summary>
        Cut = 2,
    }

    // What a label can't show: a control character, or a line's end of any kind.
    private static bool Held(char c) => !char.IsControl(c) && c is not ('\u2028' or '\u2029');

    /// <summary>A body's name from a file, as Swarf holds it; whether it was changed in a way that is said.</summary>
    public static string Body(string raw, out bool changed)
    {
        var name = Changed(raw, out var how);
        changed = how != Change.None;
        return name;
    }

    /// <summary>A body's name from a file, as Swarf holds it; how it was changed (a model file's extension dropped is no
    /// change: it isn't said).</summary>
    public static string Changed(string raw, out Change how)
    {
        how = Change.None;
        var name = new System.Text.StringBuilder(System.Math.Min(raw.Length, MaxLength));
        var space = false;
        foreach (var c in raw)
        {
            if (!Held(c) || char.IsWhiteSpace(c))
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

        // A space before the cut, or at the end, isn't kept; nor is a model file's extension where a name is left without it.
        var made = name.ToString().TrimEnd();
        if (how.HasFlag(Change.Cut) is false && ModelExtensions.FirstOrDefault(e => made.EndsWith(e, StringComparison.OrdinalIgnoreCase)) is { } extension &&
            made[..^extension.Length].TrimEnd() is { Length: > 0 } stem)
        {
            made = stem;
        }

        return made.Length == 0 ? "unnamed" : made;
    }

    /// <summary>What is said of the names a file gave that were changed: how many, the first few before and after, and
    /// why each was. The exported C# says it in these words too, where it reads a file whose bodies it names (a FreeCAD
    /// document's).</summary>
    public static string SaidWords(string file, System.Collections.Generic.IReadOnlyList<(string From, string To)> renamed)
    {
        static string Quoted(string s) => "\"" + new string([.. s.Take(40).Select(c => Held(c) ? c : ' ')]) + (s.Length > 40 ? "…" : "") + "\"";
        static string Why(string from)
        {
            Changed(from, out var how);
            return how switch
            {
                Change.Cut => $"cut to {MaxLength} characters",
                Change.Marks => "a control character or a line's end made a space",
                _ => $"a control character or a line's end made a space, and cut to {MaxLength} characters",
            };
        }

        var examples = string.Join("; ", renamed.Take(3).Select(r => $"{Quoted(r.From)} is {Quoted(r.To)} ({Why(r.From)})"));
        return $"{file} names {(renamed.Count == 1 ? "a body" : $"{renamed.Count} bodies")} as a body's name can't be (it shows no control character or line's end, and has at most {MaxLength} characters), " +
               $"so {(renamed.Count == 1 ? "it was" : "they were")} changed: {examples}{(renamed.Count > 3 ? "; …" : "")}.";
    }
    // </exported>

    /// <summary>What is said of the names a file gave that were changed (<see cref="SaidWords"/>), as a warning.</summary>
    public static Notice Said(string file, IReadOnlyList<(string From, string To)> renamed) => new("swarf.import-name-changed", SaidWords(file, renamed));
}
