using System.Reflection;
using Kerf.Measurement;
using Xunit;

namespace Kerf.Swarf.Tests;

/// <summary>
/// Kerf's own switch for its tests (<c>MeasureOperations.s_confirmNothing</c>, as Kerf 0.10.0-offline.13 and .14 have it):
/// while it is on, every confirmation of an area, a volume or a centre on this thread fails, as where a face's figures
/// don't agree with finer ones (NIST CTC-02's face 369). No shape made in Kerf reaches that on demand (Kerf's operations
/// check their own volumes, and refuse first), so it is set as Kerf's own tests set it. It is thread-static, so only what
/// this thread measures is touched: a test of the test checks it still is, if Kerf changes it.
/// </summary>
internal static class KerfConfirmsNothing
{
    public static T While<T>(Func<T> work)
    {
        var field = typeof(MeasureOperations).GetField("s_confirmNothing", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(field);
        Assert.NotNull(field.GetCustomAttribute<ThreadStaticAttribute>());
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

    public static void While(Action work) => While(() =>
    {
        work();
        return 0;
    });
}
