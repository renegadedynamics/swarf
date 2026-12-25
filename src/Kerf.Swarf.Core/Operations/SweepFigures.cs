using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

// Kerf has a Figure of its own from 0.13.0, a number and how sure it is; this is Swarf's, a line said to a maker.
using Figure = Kerf.Swarf.Core.Values.Figure;

/// <summary>
/// What a sweep through sections, or beside a rail, says of itself in a maker's words: how far it turned, how nearly it bends
/// sharper than its profile can go round, where its sections are and how near the rail comes. Only what can be acted on, and only
/// where such a sweep is made: a plain one says what it always has.
/// </summary>
internal static class SweepFigures
{
    public static IReadOnlyList<Figure> Of(Sweeping.Swept swept)
    {
        var report = swept.Report;
        var figures = new List<Figure>();
        static NumberValue Length(double mm) => new(mm, Dimension.Length);
        static NumberValue Degrees(double degrees) => new(Math.Round(degrees, 1), Dimension.Angle);

        if (swept.Places.Count > 1)
        {
            var said = string.Join(", ", swept.Places.Select((_, k) => $"{{{k}}}"));
            figures.Add(new Figure("Sections", $"{swept.Places.Count}, at {said} along the path", [.. swept.Places.Select(p => Length(p.At))]));
            var leaning = Enumerable.Range(0, swept.Places.Count).MaxBy(k => swept.Places[k].Lean);
            if (swept.Places[leaning].Lean > 0.1)
            {
                figures.Add(new Figure("Section lean", $"section {leaning + 1} leans {{0}} from square to the path", Degrees(swept.Places[leaning].Lean)));
            }
        }

        // How far the profile turned about the path, in all.
        figures.Add(report.LargestTwist.Degrees < 0.05
            ? new Figure("Turn", "none about the path")
            : new Figure("Turn", "as much as {0} about the path", Degrees(report.LargestTwist.Degrees)));
        if (report.LargestTilt.Degrees > 0.1)
        {
            figures.Add(new Figure("Tilt", "as much as {0} off square to the path", Degrees(report.LargestTilt.Degrees)));
        }

        // Past where its reach is the bend's radius the profile folds, which Kerf refuses: how near it is, is the news.
        if (double.IsFinite(report.TightestRadius) && report.TightestRadius < 1e6 && report.TightestExtent > 0)
        {
            // With several sections Kerf 0.13.0 takes the largest to be all along the path (Kerf #134: a square growing from 4 mm to 36 is said to reach 18 mm at the
            // first bend, where the solid reaches 4 to 6), so it is said as that and not as what the solid does.
            var by = swept.Apart ? "by the larger of the sections either side" : "by its largest section";
            figures.Add(new Figure(LoftFound.NearestToFolding, swept.Places.Count > 1 ? $"{by}: the path's radius there is {{0}}, and that section would reach {{1}} towards the inside"
                : "where the path's radius is {0}, and the profile reaches {1} towards its inside", Length(report.TightestRadius), Length(report.TightestExtent)));
        }

        if (swept.Rail is { } rail)
        {
            figures.Add(rail.Furthest - rail.Nearest < 0.005
                ? new Figure("Rail", "{0} from the path all the way", Length(rail.Nearest))
                : new Figure("Rail", "{0} from the path at its nearest, {1} along it, and {2} at its furthest", Length(rail.Nearest), Length(rail.At), Length(rail.Furthest)));
        }

        return figures;
    }
}
