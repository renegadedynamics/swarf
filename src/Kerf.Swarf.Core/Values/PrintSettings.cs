namespace Kerf.Swarf.Core.Values;

/// <summary>
/// Which way up a document's part is printed (the file's <c>settings.print</c>, draft 27): the direction, in the model's
/// own coordinates, that goes down onto the printer's bed, and whether an export turns the part so. It belongs to the part,
/// not to the printer, so it travels with the document: the print checks, the bed's fit and every STL, 3MF and STEP
/// export read this one orientation, so the slicer gets the part the way up it was checked.
/// </summary>
/// <remarks>
/// A direction, not a face: a face is a selection of the model as it was, and an edit may make it another face or none,
/// while the direction a maker chose stays what they chose. Where nothing flat lies on the bed in that direction after an
/// edit, the checks say so. As drawn (−Z down, the model's own Z up) is every document's until the maker chooses, and a
/// file says nothing of it then, so a document that was never turned reads and writes exactly as before.
/// </remarks>
public sealed record PrintSettings
{
    /// <summary>The part as drawn: its own −Z onto the bed.</summary>
    public static PrintSettings AsDrawn { get; } = new();

    /// <summary>The unit direction, in the model's coordinates, that goes down onto the bed.</summary>
    public (double X, double Y, double Z) Down { get; init; } = (0, 0, -1);

    /// <summary>Whether STL, 3MF and STEP exports write the part turned so <see cref="Down"/> is on the bed (on unless the
    /// maker turns it off: a part that reaches the slicer the right way up is the point of choosing).</summary>
    public bool TurnExports { get; init; } = true;

    /// <summary>Whether the part is as drawn: nothing to turn.</summary>
    public bool IsAsDrawn => Same(Down, (0, 0, -1));

    /// <summary>
    /// A direction made a unit one, or null where it is no direction (zero, or not a number). Within a millionth of an axis
    /// it is made that axis exactly, so a face picked square to an axis says so in the file.
    /// </summary>
    public static (double X, double Y, double Z)? Unit(double x, double y, double z)
    {
        var length = Math.Sqrt(x * x + y * y + z * z);
        if (!double.IsFinite(length) || length < 1e-9)
        {
            return null;
        }

        (x, y, z) = (x / length, y / length, z / length);
        static double Snap(double v) => Math.Abs(v) < 1e-6 ? 0 : Math.Abs(Math.Abs(v) - 1) < 1e-6 ? Math.Sign(v) : v;
        return (Snap(x), Snap(y), Snap(z));
    }

    /// <summary>Whether two unit directions are the same within a millionth.</summary>
    public static bool Same((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Y - b.Y) < 1e-6 && Math.Abs(a.Z - b.Z) < 1e-6;

    /// <summary>"−Y" for an axis, "(0.71, 0, −0.71)" for any other: which way down is, as a maker reads it.</summary>
    public static string Describe((double X, double Y, double Z) d)
    {
        foreach (var (axis, v) in new[] { ("X", (1.0, 0.0, 0.0)), ("Y", (0.0, 1.0, 0.0)), ("Z", (0.0, 0.0, 1.0)) })
        {
            if (Same(d, v))
            {
                return "+" + axis;
            }

            if (Same(d, (-v.Item1, -v.Item2, -v.Item3)))
            {
                return "−" + axis;
            }
        }

        return $"({NumberValue.Format(Math.Round(d.X, 3))}, {NumberValue.Format(Math.Round(d.Y, 3))}, {NumberValue.Format(Math.Round(d.Z, 3))})";
    }

    /// <summary>The model's face that points <see cref="Down"/>, in words: "the model's −Y side down" or "as drawn, Z up".</summary>
    public string Said => IsAsDrawn ? "as drawn, its Z up" : $"turned so the side facing {Describe(Down)} in the model is on the bed";

    public bool Equals(PrintSettings? other) => other is not null && Same(Down, other.Down) && TurnExports == other.TurnExports;

    public override int GetHashCode() => HashCode.Combine(Math.Round(Down.X, 5), Math.Round(Down.Y, 5), Math.Round(Down.Z, 5), TurnExports);
}
