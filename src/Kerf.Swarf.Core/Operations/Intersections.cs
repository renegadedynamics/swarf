using Kerf.Booleans;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The one way Swarf's own checks outside a node (Check fit) take an intersection from Kerf, as <see cref="Distances"/> is
/// for a distance: Kerf's result, every warning Kerf gave with it said in Swarf's words (<see cref="Explain"/>), for the
/// caller to say beside what it decides, and whether a warning leaves the result unfit to decide anything by
/// (<see cref="Taken.Doubtful"/>). A node's own Booleans keep their warnings on the node (<see cref="Warned.Kept"/>, or
/// <see cref="Checks.Ask"/> for one it only asks a question of); a source test finds any other.
/// </summary>
public static class Intersections
{
    /// <summary>
    /// What Kerf gave for an intersection: its result, its warnings said, and whether one of them leaves the result in doubt,
    /// by the rule a node's questions share (<see cref="Checks.Doubts"/>). <c>boolean.empty-result</c> (a common of shapes
    /// that share nothing) is the answer itself, which the caller reads, so it is neither said nor doubtful. A result Kerf
    /// proved wrong at its first try and made again exactly, and then checked (<c>boolean.other-way-round</c>,
    /// <c>boolean.crossings-apart</c>), is said but is Kerf's checked answer. Any other warning (one made again with a fuzzy
    /// value, which may blur a thin overlap into a touch; an approximation Kerf kept past its tolerance; pieces its builders
    /// left out; or one Swarf doesn't know) is said and makes the result doubtful: nothing may be decided by it.
    /// </summary>
    public sealed record Taken(Result<ShapeWithHistory<Shape>> Result, IReadOnlyList<Notice> Said, bool Doubtful);

    /// <summary>The part <paramref name="a"/> and <paramref name="b"/> share, as Kerf intersects them, with every warning
    /// said for the <paramref name="noun"/> ("intersection", "intersection of their faces").</summary>
    public static Taken Common(Shape a, Shape b, string noun = "intersection", CancellationToken cancellationToken = default)
    {
        var result = KerfSeam.WithBoolean(BooleanOperations.Intersect([a], [b], null, null, cancellationToken), a, b);
        if (!result.IsSuccess)
        {
            return new Taken(result, [], false);
        }

        var warnings = result.Diagnostics.Where(d => d.Severity == Severity.Warning && d.Code != BooleanDiagnostics.EmptyResult).ToList();
        var said = Explain.Notices("fit", null, null, Notice.Of(warnings), noun: noun);
        return new Taken(result, said, Checks.Doubts(warnings));
    }
}
