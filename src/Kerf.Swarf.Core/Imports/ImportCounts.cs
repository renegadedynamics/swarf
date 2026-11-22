namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// What an import did, counted, for the tests that hold its bounds: the comparisons Swarf's own reading and planning made,
/// the calls into Kerf, the bytes and elements scanned. Given only by a caller that wants them; never part of a result, and
/// never written into exported C# (the code that counts isn't the code the export writes).
/// </summary>
public sealed class ImportCounts
{
    /// <summary>Comparisons made finding crossings, nesting, overlaps and duplicates (the planner's work).</summary>
    public long Comparisons { get; set; }

    /// <summary>Calls into Kerf that build curves, faces, regions or unions.</summary>
    public int KerfCalls { get; set; }

    /// <summary>Bytes read by a pass over a file's text (a STEP's units).</summary>
    public long Scanned { get; set; }

    /// <summary>Elements read by the SVG's first pass.</summary>
    public long Elements { get; set; }
}
