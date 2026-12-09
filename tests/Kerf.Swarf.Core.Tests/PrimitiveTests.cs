using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>The primitives (D13 of docs/format-4.md): each stands on the XY plane, centred over the origin, unless its
/// Align says centre; round ones are sized by diameter. Volumes against their formulas, the wedge as a ramp with Z up,
/// the loud cases, and the export.</summary>
public sealed class PrimitiveTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private static Node Cone(double diameter, double tip, double height) =>
        Node("part.cone", ("diameter", Mm(diameter)), ("tip", Mm(tip)), ("height", Mm(height)));

    private static Node Torus(double diameter, double tube) => Node("part.torus", ("diameter", Mm(diameter)), ("tube", Mm(tube)));

    private static Node Wedge(double top) => Node("part.wedge", ("length", Mm(40)), ("width", Mm(10)), ("height", Mm(20)), ("top", Mm(top)));

    private static Node Centred(Node node) => node.WithArgument("align", Choice("centre"));

    // Every primitive as a new node makes it, and as its Align can say.
    public static TheoryData<string> Primitives => new() { "part.box", "part.cylinder", "part.sphere", "part.cone", "part.torus", "part.wedge" };

    [Theory]
    [MemberData(nameof(Primitives))]
    public async Task A_new_primitive_stands_on_the_XY_plane_centred_over_the_origin(string operation)
    {
        // A part that's half below the bed was the surprise D13 names: from format 4 a new one sits on it.
        var b = PartOf(await Last(Node(operation))).Shape.Bounds().Value;
        Assert.Equal(0, b.Minimum.Z, 9);
        Assert.True(b.Maximum.Z > 0);
        Assert.Equal(0, (b.Minimum.X + b.Maximum.X) / 2, 9);
        Assert.Equal(0, (b.Minimum.Y + b.Maximum.Y) / 2, 9);
    }

    [Theory]
    [MemberData(nameof(Primitives))]
    public async Task With_align_centre_it_is_centred_on_the_origin(string operation)
    {
        var standing = PartOf(await Last(Node(operation)));
        var centred = PartOf(await Last(Centred(Node(operation))));
        var b = centred.Shape.Bounds().Value;
        Assert.Equal(0, (b.Minimum.Z + b.Maximum.Z) / 2, 9);
        Assert.Equal(0, (b.Minimum.X + b.Maximum.X) / 2, 9);
        // The same solid, only moved.
        Assert.Equal(standing.Volume, centred.Volume, 9);
    }

    [Fact]
    public async Task Round_primitives_are_sized_by_diameter()
    {
        var cylinder = PartOf(await Last(Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(4)), ("align", Choice("centre")))));
        Assert.Equal(Math.PI * 25 * 4, cylinder.Volume, 6);
        Assert.Equal(10, cylinder.Shape.Bounds().Value.Maximum.X - cylinder.Shape.Bounds().Value.Minimum.X, 6); // across it, as callipers read it
        Assert.Equal(4.0 / 3 * Math.PI * 125, PartOf(await Last(Node("part.sphere", ("diameter", Mm(10))))).Volume, 3);
    }

    [Fact]
    public async Task A_cone_and_a_frustum()
    {
        Assert.Equal(Math.PI * 100 * 20 / 3, PartOf(await Last(Cone(20, 0, 20))).Volume, 6);
        Assert.Equal(Math.PI * 20 / 3 * (100 + 50 + 25), PartOf(await Last(Cone(20, 10, 20))).Volume, 6);
        Assert.IsType<ErrorValue>(await Last(Cone(0, 0, 20)));
    }

    [Fact]
    public async Task A_torus_is_sized_as_callipers_measure_it()
    {
        // 48 mm across the outside, of a tube 8 mm across: R = 20 to the tube's middle, r = 4. Volume 2π²Rr².
        var ring = PartOf(await Last(Torus(48, 8)));
        Assert.Equal(2 * Math.PI * Math.PI * 20 * 16, ring.Volume, 6);
        Assert.Equal(48, ring.Shape.Bounds().Value.Maximum.X - ring.Shape.Bounds().Value.Minimum.X, 6); // across it, as callipers read it
        Assert.Equal(8, ring.Shape.Bounds().Value.Maximum.Z - ring.Shape.Bounds().Value.Minimum.Z, 6);

        // A tube as wide as half the outside diameter, or wider, would fill the hole: said with the sizes, and the fix.
        var fat = Assert.IsType<ErrorValue>(await Last(Torus(16, 8)));
        Assert.Equal("A tube 8 mm across is too thick for a ring 16 mm across: it would fill the hole in the middle.", fat.Message);
        Assert.StartsWith("Make the outside diameter more than twice the tube's (16 mm)", fat.Try, StringComparison.Ordinal);
        Assert.IsType<PartValue>(await Last(Torus(17, 8)));
    }

    [Fact]
    public async Task A_wedge_is_a_ramp_with_its_top_at_the_minus_X_end()
    {
        var ramp = PartOf(await Last(Wedge(10)));
        Assert.Equal((40 + 10) / 2.0 * 20 * 10, ramp.Volume, 6);
        var b = ramp.Shape.Bounds().Value;
        Assert.Equal(0, b.Minimum.Z, 6);
        Assert.Equal(20, b.Maximum.Z, 6);
        var top = ramp.Faces().OrderByDescending(f => f.Center().Z).First().Bounds().Value;
        Assert.Equal(-20, top.Minimum.X, 6);
        Assert.Equal(-10, top.Maximum.X, 6);

        Assert.Equal(40 / 2.0 * 20 * 10, PartOf(await Last(Wedge(0))).Volume, 6); // sharp
        Assert.Equal(40 * 20 * 10, PartOf(await Last(Wedge(40))).Volume, 6); // a box
        Assert.IsType<ErrorValue>(await Last(Wedge(50)));
    }

    [Fact]
    public async Task Each_exports_as_Kerfs_object_and_gives_the_graphs_result()
    {
        var nodes = new[]
        {
            Node("part.box"), Centred(Node("part.box")), Node("part.cylinder"), Centred(Node("part.sphere")), Cone(20, 10, 20), Centred(Cone(20, 10, 20)),
            Torus(40, 8), Wedge(10), Centred(Wedge(10)),
        };
        foreach (var node in nodes)
        {
            var graph = Linked(node);
            var expected = PartOf((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
            var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph)));
            Assert.Equal(expected.Volume, part.Volume, 9);
            // Placed where the graph puts it, not only the same size.
            Assert.Equal(expected.Shape.Bounds().Value.Minimum.Z, part.Shape.Bounds().Value.Minimum.Z, 9);
            Assert.Equal(expected.Shape.Bounds().Value.Minimum.X, part.Shape.Bounds().Value.Minimum.X, 9);
        }
    }
}
