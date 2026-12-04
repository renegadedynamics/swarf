using System.Text;
using Kerf.Modeling;

namespace Kerf.Swarf.Tests;

/// <summary>
/// A solid Kerf can't bound, for the views and pictures that mesh by its box. Kerf's STEP reader builds every edge's
/// pcurves, so no file Swarf imports gives one (ko18 read 72 STEP files and found none); Kerf's own operations don't
/// either. It is a damaged shape all the same, as one could come from a Kerf fault, written by hand in Kerf's BRep text.
/// </summary>
internal static class DamagedShapes
{
    /// <summary>
    /// Swarf's turned bowl (a Bézier side, (20, 0) to (40, 60) through (35, 10) and (30, 40), turned about Y, as op.revolve
    /// makes it), as Kerf writes it in BRep text, but for two lines: the top circle's pcurve on the turned face is taken
    /// away, and the circle is moved 0.5 mm off that face along Z. The shape check calls it invalid (NoCurveOnSurface). As
    /// the turned face continues past its meridian's range, Kerf (0.10.0-offline.18, decision 12602) projects the unread
    /// edge onto it to find its reach, the projection can't be verified, and its loose and optimal boxes are the whole
    /// space, ±1e100. From offline.19 (decision 12701) Kerf says so, <c>measurement.box-fallback</c>.
    /// </summary>
    public static ModelShape UnboundedBowl() =>
        Importers.ImportBrep(new MemoryStream(Encoding.ASCII.GetBytes(Bowl))).Value;

    private const string Bowl = """

        CASCADE Topology V3, (c) Open Cascade
        Locations 0
        Curve2ds 7
        1 0 0 1 0
        2 0 0 -1 0 0 1 20
        1 0 1 1 0
        2 0 0 1 0 -0 1 40
        1 6.2831853071795862 0 0 1
        1 0 0 0 1
        6 0 3 3.5823996494389263 -33.013369196304225  18.582399649438926 -23.013369196304225  13.582399649438926 6.9866308036957747  23.582399649438926 26.986630803695775
        Curves 3
        2 0 0 0 0 1 0 1 0 0 0 0 -1 20
        2 0 60 0.5 0 1 0 1 0 0 0 0 -1 40
        6 0 3 20 0 0  35 10 0  30 40 0  40 60 0
        Polygon3D 0
        PolygonOnTriangulations 0
        Surfaces 4
        7 0 0 0 0 1 0
        8 0 1
        6 0 3 20 0 0  35 10 0  30 40 0  40 60 0
        1 0 0 0 0 1 0 -1 0 -0 0 0 -1
        1 0 60 0 0 1 0 1 0 0 0 0 -1
        1 16.417600350561074 33.013369196304225 0 0 0 1 1 0 -0 -0 1 0
        Triangulations 0

        TShapes 14
        Ve
        1e-07
        20 0 0
        0 0

        0101101
        *
        Ed
         1e-07 1 1 0
        1  1 0 0 6.28318530717959
        2  1 1 0 0 6.28318530717959
        2  2 2 0 0 6.28318530717959
        0

        0101000
        +14 0 -14 0 *
        Ve
        1e-07
        40 60 0
        0 0

        0101101
        *
        Ed
         1e-07 1 1 0
        1  2 0 0 6.28318530717959
        2  4 3 0 0 6.28318530717959
        0

        0101000
        +12 0 -12 0 *
        Ed
         1e-07 1 1 0
        1  3 0 0 1
        3  5 6CN 1 0 0 1
        2  7 4 0 0 1
        0

        0101000
        +14 0 -12 0 *
        Wi

        0101100
        +13 0 -11 0 -10 0 +10 0 *
        Fa
        0  1e-07 1 0

        0101000
        +9 0 *
        Wi

        0101100
        +11 0 *
        Fa
        0  1e-07 3 0

        0101000
        +7 0 *
        Wi

        0101100
        -13 0 *
        Fa
        0  1e-07 2 0

        0101000
        +5 0 *
        Sh

        0101100
        +8 0 +6 0 +4 0 *
        So

        1100000
        +3 0 *
        Co

        1100000
        +2 0 *

        +1 0
        """;
}
