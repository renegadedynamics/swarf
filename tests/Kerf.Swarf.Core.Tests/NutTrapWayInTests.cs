using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A nut trap's way out past a hollow (the re-review of kerf/offline-7): where Kerf can't prove whether the way out lies on a
/// hollow's face, it isn't taken as closed; the air's own analysis says. No real part has been found to reach it, so Kerf's
/// answer is stood in for by an undecided one. A 20 mm cube with a closed 10 mm hollow in its middle; the way out leaves by
/// the cube's side at x = 10, so it is open whatever the hollow.
/// </summary>
public sealed class NutTrapWayInTests
{
    private static readonly Part Hollowed = new Box(20, 20, 20) - new Box(10, 10, 10);

    private static (int Way, double Widest) Past(Func<Kerf.Topology.Shape, Point3D, Checks.Apart>? measure) =>
        new NutTraps.WayIn(Hollowed, measure).Past(new Point3D(10, 0, 0), new Vector3D(1, 0, 0), 10, 5);

    [Fact]
    public void A_way_out_Kerf_cant_prove_on_a_hollow_goes_on_to_the_airs_own_analysis()
    {
        // Kerf's figure over the 1e-4 that decides, its least under it: undecided. Not taken as closed.
        Assert.Equal(NutTraps.WayIn.Open, Past((_, _) => new Checks.Apart(2e-4, 0, false, 2e-4)).Way);

        // Proved on the hollow's face: closed, as before.
        Assert.Equal(NutTraps.WayIn.Closed, Past((_, _) => new Checks.Apart(0, 0, true, 0)).Way);

        // Kerf's own measure: the way out is 5 from the hollow, and open.
        Assert.Equal(NutTraps.WayIn.Open, Past(null).Way);
    }
}
