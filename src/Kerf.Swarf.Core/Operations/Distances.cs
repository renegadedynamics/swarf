using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The one way Swarf's own checks outside a node (Check fit, Measuring, an STL's meeting bodies) take a distance from Kerf:
/// Kerf's result, what Kerf proves of it (<see cref="Checks.Proof"/>), and every other warning Kerf gave with it, said in
/// Swarf's words (<see cref="Explain"/>), for the caller to say beside what it decides. <c>measurement.distance-unproven</c>
/// is the proof's, so it is said by the caller with the figures, not here; any other warning (an approximation Kerf kept
/// past its tolerance, from Kerf 0.10.0-offline.8) is here, and also makes the distance unproved (Checks.Proof). A node's
/// own checks take theirs through <see cref="Checks.Measured(Shape, Shape)"/>, which the exported code shares, and keeps
/// them on the node. A source test finds any other call of Kerf's distance.
/// </summary>
public static class Distances
{
    /// <summary>What Kerf gave for a distance: its result, its proof (null where it failed), and its other warnings, said.</summary>
    public sealed record Taken(Result<DistanceResult> Result, Checks.Apart? Apart, IReadOnlyList<Notice> Said);

    /// <summary>Kerf's distance between two shapes, with what it proves and every other warning said.</summary>
    public static Taken Between(Shape a, Shape b, DistanceOptions? options = null, CancellationToken cancellationToken = default)
    {
        var result = KerfSeam.With(a.Distance(b, options ?? new DistanceOptions(), cancellationToken));
        var said = result.IsSuccess
            ? Explain.Notices("measure", null, null, Notice.Of(result.Diagnostics.Where(d => d.Code != MeasurementDiagnostics.DistanceUnproven)))
            : [];
        return new Taken(result, Checks.Proof(result), said);
    }
}
