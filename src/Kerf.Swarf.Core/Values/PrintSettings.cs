namespace Kerf.Swarf.Core.Values;

/// <summary>
/// Which way up a document's part is printed (the file's <c>settings.print</c>, draft 27): the face that goes down onto
/// the printer's bed, kept as a selector of the printed part (its rule, found at the pick, and what it selected then), and
/// whether an export turns the part so. It belongs to the part, so it travels with the document: the print checks, the
/// bed's fit and every STL, 3MF and STEP export work out the way down from this one face each time, so the slicer gets
/// the part the way up it was checked.
/// </summary>
/// <remarks>
/// A face, not a direction: the maker chose a face, and a direction stays where it was when an edit turns the part, so
/// another face would go down and nothing would say so. The face is kept the way every other reference to the model is
/// (C14): by a rule and what it selected when made, so it follows the model through edits and is loud when it finds
/// something else or nothing; the way down is its outward normal, never stored. As drawn (no face) is every document's
/// until the maker chooses, and a file then says nothing of it.
/// </remarks>
public sealed record PrintSettings
{
    /// <summary>The part as drawn: its own −Z onto the bed, resting on its lowest point.</summary>
    public static PrintSettings AsDrawn { get; } = new();

    /// <summary>The face that goes onto the bed: a selector of faces of the printed part (its <c>of</c> names the node
    /// it was picked on, the graph's result then); null as drawn.</summary>
    public Graphs.Selector? Face { get; init; }

    /// <summary>
    /// The part as seen from the face when it was chosen (the file's <c>seen</c>): in the face's own frame (its point,
    /// the model's X, or Y where the face faces along X, laid into it, the second axis square to that, and its normal),
    /// the mean of the part's corners along each, and the means of their products two by two and all three. A face found
    /// again with the part lying otherwise from it (turned half round, mirrored) is not the face chosen. Seven numbers.
    /// </summary>
    public IReadOnlyList<double>? Seen { get; init; }

    /// <summary>Whether STL, 3MF and STEP exports turn the part so its face is on the bed (on unless the maker turns it
    /// off: a part that reaches the slicer the right way up is the point of choosing).</summary>
    public bool TurnExports { get; init; } = true;

    /// <summary>Whether the part is as drawn: no face chosen.</summary>
    public bool IsAsDrawn => Face is null;

    public bool Equals(PrintSettings? other) => other is not null && Equals(Face, other.Face) && TurnExports == other.TurnExports &&
                                                (Seen ?? []).SequenceEqual(other.Seen ?? []);

    public override int GetHashCode() => HashCode.Combine(Face, TurnExports);
}
