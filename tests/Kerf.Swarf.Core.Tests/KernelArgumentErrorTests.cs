using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Kerf's argument errors, told by Kerf's own verdict (from Kerf 0.12, <c>Whose.Caller</c>, its decision 3368, asked for
/// by Swarf's requests 70, 80 and 81): <see cref="KerfMarks.Argument"/> and <see cref="Boxes.Refuses"/> read it, trim-safe
/// and the same ahead of time. Before 0.12 Swarf told the kernel's three argument types by their names, as asking a type
/// for its interfaces is reflection the trimmed browser build refuses (IL2075, found by the trim check on 14 December
/// 2026), and Kerf.Modeling threw .NET's own, which no one could tell from Swarf's.
/// </summary>
public sealed class KernelArgumentErrorTests
{
    private static Exception Caught(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            return e;
        }

        throw new InvalidOperationException("Nothing was thrown.");
    }

    public static TheoryData<string> Refused => ["direction", "colour", "box", "cylinder", "sphere", "polyline"];

    private static Exception Thrown(string what) => what switch
    {
        // The kernel's own.
        "direction" => Caught(() => _ = new Kerf.Geometry.Direction3D(0, 0, 0)),
        // Read as Kerf's bug before 0.12, as the kernel's index faults threw the same type; Kerf now marks those as its bug
        // (its decision 3369) and this as the caller's.
        "colour" => Caught(() => _ = new Kerf.Color(2, 0, 0)),
        // Kerf.Modeling's, of its own types from 0.12 (.NET's before, told by no one).
        "box" => Caught(() => _ = new Kerf.Modeling.Box(-1, 1, 1)),
        "cylinder" => Caught(() => _ = new Kerf.Modeling.Cylinder(0, 5)),
        "sphere" => Caught(() => _ = new Kerf.Modeling.Sphere(-1)),
        "polyline" => Caught(() => _ = new Kerf.Modeling.Polyline(new Kerf.Geometry.Point3D(0, 0, 0))),
        _ => throw new ArgumentOutOfRangeException(nameof(what)),
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void An_argument_Kerf_refused_is_its_refusal_by_Swarf_and_by_Boxes(string what)
    {
        var e = Thrown(what);
        Assert.Equal(Kerf.Whose.Caller, Kerf.Diagnostic.Whose(e));
        Assert.True(KerfMarks.Argument(e));
        Assert.True(KerfMarks.Refusal(e));
        Assert.False(KerfMarks.Bug(e));
        Assert.True(Boxes.Refuses(e));
        Assert.Equal(Kerf.DiagnosticCode.InvalidArgument, KerfMarks.DiagnosticOf(e).Code);
    }

    [Fact]
    public void A_polyline_of_one_point_says_so_in_Kerfs_words()
    {
        Assert.StartsWith("A polyline needs at least two points.", Thrown("polyline").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NETs_own_argument_errors_are_never_Kerfs_whoever_threw_them()
    {
        foreach (var plain in new Exception[] { new ArgumentException("Not Kerf's."), new ArgumentOutOfRangeException("x") })
        {
            Assert.Equal(Kerf.Whose.NotKerfs, Kerf.Diagnostic.Whose(plain));
            Assert.False(KerfMarks.Argument(plain));
            Assert.False(KerfMarks.Refusal(plain));
            Assert.False(Boxes.Refuses(plain));
        }
    }
}
