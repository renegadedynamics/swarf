using Kerf.Booleans;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The one way Swarf's own checks outside a node (Check fit) take an intersection from Kerf, as <see cref="Distances"/> is
/// for a distance: Kerf's result, every warning Kerf gave with it said in Swarf's words (<see cref="Explain"/>), for the
/// caller to say beside what it decides, and whether a warning leaves the result unfit to decide anything by
/// (<see cref="Taken.Doubtful"/>). A node's own Booleans keep their warnings on the node (<see cref="Warned.Kept"/>); a source
/// test finds any other call of Kerf's Booleans outside Swarf's core.
/// </summary>
public static class Intersections
{
    /// <summary>
    /// What Kerf gave for an intersection: its result, its warnings said, and whether one of them leaves the result in doubt.
    /// <c>boolean.empty-result</c> (a common of shapes that share nothing) is the answer itself, which the caller reads, so it
    /// is neither said nor doubtful. A result Kerf proved wrong at its first try and made again, and then checked
    /// (<c>boolean.fuzzy-value</c>, <c>boolean.other-way-round</c>, <c>boolean.crossings-apart</c>), is said but is Kerf's
    /// checked answer. Any other warning (an approximation Kerf kept past its tolerance, pieces its builders left out, or one
    /// Swarf doesn't know) is said and makes the result doubtful: nothing may be decided by it.
    /// </summary>
    public sealed record Taken(Result<Built<Shape>> Result, IReadOnlyList<Notice> Said, bool Doubtful);

    // The warnings of a Boolean Kerf proved wrong at first, made again and checked: its answer stands.
    private static readonly HashSet<string> Remade = new(StringComparer.Ordinal)
    {
        BooleanOperations.BuiltWithFuzzyValue.Value, BooleanOperations.BuiltOtherWayRound.Value, BooleanOperations.BuiltWithCrossingsApart.Value,
    };

    /// <summary>The part <paramref name="a"/> and <paramref name="b"/> share, as Kerf intersects them, with every warning
    /// said for the <paramref name="noun"/> ("intersection", "intersection of their faces").</summary>
    public static Taken Common(Shape a, Shape b, string noun = "intersection", CancellationToken cancellationToken = default)
    {
        var result = KerfSeam.WithBoolean(BooleanOperations.Common([a], [b], null, null, cancellationToken), a, b);
        if (!result.IsSuccess)
        {
            return new Taken(result, [], false);
        }

        var warnings = result.Diagnostics.Where(d => d.Severity == Severity.Warning && d.Code != BooleanOperations.EmptyResult).ToList();
        var said = Explain.Notices("fit", null, null, Notice.Of(warnings), noun: noun);
        return new Taken(result, said, warnings.Any(d => !Remade.Contains(d.Code.Value)));
    }
}
