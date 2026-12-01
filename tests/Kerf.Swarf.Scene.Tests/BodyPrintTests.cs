using System.Reflection;
using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.Scene.Tests;

/// <summary>
/// A body's fingerprint (<see cref="BodyPrint"/>) takes its centre and inertia from Kerf, which may not be able to confirm
/// them to its precision (1e-9) where it confirms the volume itself: NIST's CTC-02 (AP203, geometry only), whose volume
/// Kerf confirms to 1e-10. The print threw, and with it every surface that lists bodies (the view, Check fit, the print
/// checks, an export), so `swarf fit-check` and `swarf print-check` died on it. A print is never shown, only compared with
/// another worked out alike, so it is Kerf's fixed rule's there, the same each time. No shape made in Kerf reaches it on
/// demand, so Kerf's own switch for its tests is set, as Kerf's tests set it: every confirmation on this thread fails.
/// </summary>
public sealed class BodyPrintTests
{
    // MeasureOperations.s_confirmNothing, thread-static, as Kerf 0.10.0-offline.13 and .14 have it.
    private static T Unconfirmable<T>(Func<T> work)
    {
        var field = typeof(MeasureOperations).GetField("s_confirmNothing", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(field); // a test of the test, if Kerf changes it
        field.SetValue(null, true);
        try
        {
            return work();
        }
        finally
        {
            field.SetValue(null, false);
        }
    }

    [Fact]
    public void A_body_whose_centre_Kerf_cant_confirm_has_a_print_the_same_each_time()
    {
        var box = (Shape)new Box(10, 20, 30).Translate(new Vector3D(1, 2, 3)).Shape;
        var confirmed = BodyPrint.Of(box);
        var rough = Unconfirmable(() => BodyPrint.Of(box));
        var again = Unconfirmable(() => BodyPrint.Of(box));

        Assert.Equal(rough, again);
        Assert.True(rough.Matches(again));
        // Kerf's fixed rule is exact on flat faces, so here it is the confirmed print too.
        Assert.True(rough.Matches(confirmed));
        Assert.Equal(6000, rough.Volume, 1e-6);
        Assert.True(rough.Centre.DistanceTo(new Point3D((rough.Min.X + rough.Max.X) / 2, (rough.Min.Y + rough.Max.Y) / 2, (rough.Min.Z + rough.Max.Z) / 2)) < 1e-6);
        Assert.NotEqual(0, rough.Inertia.Xx);

        // Not the same as another body.
        var other = (Shape)new Box(10, 30, 20).Translate(new Vector3D(1, 2, 3)).Shape;
        Assert.False(rough.Matches(Unconfirmable(() => BodyPrint.Of(other))));
    }
}
