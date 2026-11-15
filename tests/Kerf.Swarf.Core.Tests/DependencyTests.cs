using Kerf.Modeling;
using Schematiq.Collections;
using Xunit;
using static Kerf.Modeling.Operations;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Core's dependencies work on every platform continuous integration runs (Windows, Linux, macOS): Kerf models and
/// meshes, and Schematiq.Collections builds. The roadmap's spike A chain, checked by number.
/// </summary>
public sealed class DependencyTests
{
    [Fact]
    public void Kerf_fillets_cuts_and_meshes_a_box_to_the_volume_worked_by_hand()
    {
        Part box = new Box(10, 10, 10);
        var filleted = Fillet(box, box.Edges(), 1);
        Assert.True(filleted.TryGetValue(out var rounded), $"fillet: {filleted.Error}");
        var cut = rounded.Subtract(new Cylinder(3, 20));
        Assert.True(cut.TryGetValue(out var part), $"cut: {cut.Error}");

        // A rounded 10 mm cube (all edges and corners r = 1) with a 6 mm hole through it.
        var expected = 512 + 384 + Math.PI * 24 + 4.0 / 3 * Math.PI - Math.PI * 90;
        Assert.Equal(expected, part.Volume, 3);
        Assert.True(part.IsValid);
        Assert.True(part.Triangulate().TriangleCount > 0);
    }

    [Fact]
    public void Schematiq_collections_build_and_read_back()
    {
        ISchematiqList<int> list = SchematiqList.Empty<int>();
        for (var i = 0; i < 1000; i++)
        {
            list = list.Push(i);
        }

        Assert.Equal(1000, list.Count);
        Assert.Equal(999 * 1000 / 2, list.Sum());
    }
}
