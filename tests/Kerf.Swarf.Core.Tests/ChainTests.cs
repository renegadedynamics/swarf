using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The lead and the base of every operation (D1 of docs/format-4.md): what a new node is given from the node before
/// it, and the input whose shape its result carries on. Each operation says both, or that it has none, and this table
/// says them again, so a new operation can't be added without deciding.
/// </summary>
public sealed class ChainTests
{
    // D1's table, per operation as it stands today: the lead, the base, and the base while a feature joins, cuts or
    // intersects. "-" is none. (Fillet, Chamfer, Shell and Draft take a selection and no shape besides, D4: it is their
    // lead and their base, meaning the shape it is selected of; a Hole's points and solid are still called sketch and shape until F12; and
    // the sketch Booleans, which F10 merges into Join, Cut and Intersect, follow them: the tool leads, the sketch it is
    // cut from is carried on.)
    private static readonly Dictionary<string, (string Lead, string Base, string Combining)> Table = new(StringComparer.Ordinal)
    {
        // Move, Rotate, Scale, Mirror, the patterns, Split, Offset, Round corners, Place: the same input; a mirror or pattern
        // that combines, its target.
        ["op.move"] = ("shape", "shape", "-"), ["op.rotate"] = ("shape", "shape", "-"), ["op.scale"] = ("shape", "shape", "-"), ["op.split"] = ("shape", "shape", "-"),
        ["op.mirror"] = ("shape", "shape", "target"), ["op.pattern-line"] = ("shape", "shape", "target"), ["op.pattern-circle"] = ("shape", "shape", "target"),
        ["op.pattern-path"] = ("shape", "shape", "target"),
        ["op.offset"] = ("shape", "shape", "-"), ["sketch.round-corners"] = ("sketch", "sketch", "-"),
        ["sketch.place"] = ("sketch", "sketch", "-"), ["sketch.name-point"] = ("sketch", "sketch", "-"),
        // Fillet, Chamfer, Shell, Draft.
        ["op.fillet"] = ("edges", "edges", "-"), ["op.chamfer"] = ("edges", "edges", "-"), ["op.shell"] = ("openings", "openings", "-"), ["op.draft"] = ("faces", "faces", "-"), ["op.move-faces"] = ("faces", "faces", "-"),
        // Place against: its face is its lead and its base, the solid placed, as a fillet's edges are.
        [BuiltIn.PlaceAgainst] = ("face", "face", "-"),
        // Join, Cut, Intersect, of solids or sketches (D12): the tool leads, the target is carried on.
        ["op.join"] = ("tool", "target", "-"), ["op.cut"] = ("tool", "target", "-"), ["op.intersect"] = ("tool", "target", "-"),
        // Extrude, Revolve, Loft, Sweep, Thicken, Enclose: the target when Result isn't a new solid; else none.
        ["op.extrude"] = ("profile", "-", "target"), ["op.revolve"] = ("sketch", "-", "target"),
        ["op.loft"] = ("sections", "-", "target"), ["op.surface-loft"] = ("sections", "-", "-"), ["op.patch"] = ("edges", "-", "-"), ["op.enclose"] = ("faces", "-", "target"), ["op.sweep"] = ("path", "-", "target"), ["op.thicken"] = ("faces", "-", "target"),
        // Hole: where it goes leads, the target is carried on (D1's table).
        ["op.hole"] = ("at", "target", "-"), ["op.thread"] = ("face", "face", "-"),
        // If, Switch, the loops: From.
        ["flow.if"] = ("from", "from", "-"), ["flow.switch"] = ("from", "from", "-"), ["flow.repeat"] = ("from", "from", "-"),
        ["flow.while"] = ("from", "from", "-"), ["flow.until"] = ("from", "from", "-"),
        // Push.
        ["list.push"] = ("list", "list", "-"),
        // Selector nodes, and what reads a value without making a new version of it: a lead, no base.
        ["select.edges"] = ("select", "-", "-"), ["select.faces"] = ("select", "-", "-"),
        ["value.is-error"] = ("value", "-", "-"), ["list.count"] = ("list", "-", "-"), ["sketch.regions"] = ("curves", "-", "-"),
        ["sketch.chamfer-corners"] = ("sketch", "sketch", "-"), ["sketch.hull"] = ("sketch", "sketch", "-"), ["sketch.line-to-shape"] = ("sketch", "sketch", "-"),
        ["sketch.full-round"] = ("edge", "-", "-"), ["sketch.superellipse"] = ("-", "-", "-"),
        // What reads a solid and makes a sketch of it: the solid goes on below as it was.
        ["sketch.section"] = ("shape", "-", "-"), ["sketch.project"] = ("shape", "-", "-"),
        // Primitives, Sketch, Text, Helix, Number, Vector, groups and lists: sources.
        ["part.box"] = ("-", "-", "-"), ["part.cylinder"] = ("-", "-", "-"), ["part.sphere"] = ("-", "-", "-"), ["part.cone"] = ("-", "-", "-"),
        ["part.torus"] = ("-", "-", "-"), ["part.wedge"] = ("-", "-", "-"), ["sketch.drawn"] = ("-", "-", "-"), ["sketch.text"] = ("-", "-", "-"),
        ["asm.frame"] = ("-", "-", "-"), ["asm.joint"] = ("-", "-", "-"), ["import.step"] = ("-", "-", "-"), ["import.freecad"] = ("-", "-", "-"), ["import.brep"] = ("-", "-", "-"), ["import.mesh"] = ("-", "-", "-"), ["import.drawing"] = ("-", "-", "-"), ["mesh.solid"] = ("mesh", "-", "-"), ["import.image"] = ("-", "-", "-"),
        ["curve.helix"] = ("-", "-", "-"), ["value.number"] = ("-", "-", "-"), ["value.boolean"] = ("-", "-", "-"), ["value.choice"] = ("-", "-", "-"), ["value.vector"] = ("-", "-", "-"),
        ["value.group"] = ("-", "-", "-"), ["value.list"] = ("-", "-", "-"),
        // An assembly is made of its parts, and goes in no step; a part takes the shape it places, and hands on none.
        ["asm.assembly"] = ("-", "-", "-"), ["asm.part"] = ("shape", "-", "-"), ["asm.bom"] = ("assembly", "-", "-"),
        // Planes and axes (D10): sources too, though made of faces and edges.
        ["plane.offset"] = ("-", "-", "-"), ["plane.of-face"] = ("-", "-", "-"), ["axis.of-edge"] = ("-", "-", "-"),
        ["axis.of-face"] = ("-", "-", "-"), ["axis.through"] = ("-", "-", "-"), ["plane.between"] = ("-", "-", "-"), ["plane.of-sketch"] = ("-", "-", "-"),
        ["axis.along"] = ("-", "-", "-"), ["axis.of-sketch"] = ("-", "-", "-"),
        ["point.along"] = ("-", "-", "-"), ["point.meeting"] = ("-", "-", "-"),
        ["curve.line"] = ("-", "-", "-"), ["curve.polyline"] = ("-", "-", "-"), ["curve.spline"] = ("-", "-", "-"), ["curve.of-edges"] = ("-", "-", "-"),
        ["curve.opening"] = ("-", "-", "-"), ["curve.bridge"] = ("-", "-", "-"), ["curve.on-faces"] = ("-", "-", "-"), ["curve.where-faces-meet"] = ("-", "-", "-"), ["curve.from-views"] = ("-", "-", "-"),
    };

    [Fact]
    public void Every_operation_says_its_lead_and_its_base_or_that_it_has_none()
    {
        var missing = new List<string>();
        foreach (var operation in Registry.Default.All)
        {
            Assert.NotNull(operation.Chain); // required of every operation, by the compiler too
            var said = (operation.Chain.Lead ?? "-", operation.Chain.Base ?? "-", operation.Chain.Combining ?? "-");

            // What goes only in a sketch, and the parts of an expression, are never added to a chain.
            if (Sketching.SketchNodes.InSketchOnly(operation.Id) || operation.Category == BuiltIn.ExpressionCategory)
            {
                Assert.Equal(("-", "-", "-"), said);
                continue;
            }

            if (!Table.TryGetValue(operation.Id, out var expected))
            {
                missing.Add(operation.Id);
                continue;
            }

            Assert.True(expected == said, $"{operation.Id}: says {said}, D1's table gives {expected}.");
            Assert.Equal(operation.Chain.Lead, operation.Parameters.SingleOrDefault(p => p.Lead)?.Name);
        }

        Assert.True(missing.Count == 0, $"Not in D1's table here: {string.Join(", ", missing)}. A new operation says its lead and its base, and this test with it.");
        Assert.DoesNotContain(Table.Keys, id => Registry.Default.Find(id) is null); // and none here that has gone
    }

    [Fact]
    public void A_feature_has_a_base_only_while_it_joins_cuts_or_intersects()
    {
        var extrude = Registry.Default["op.extrude"];
        var plate = Box(10, 10, 10);
        Assert.Null(extrude.Base(Node("op.extrude", ("result", Choice("new")), ("target", Ref(plate))).Arguments));
        Assert.Equal("target", extrude.Base(Node("op.extrude", ("result", Choice("join")), ("target", Ref(plate))).Arguments)?.Name);
        Assert.Equal("target", extrude.Base(Node("op.extrude", ("result", Choice("cut"))).Arguments)?.Name);

        // A mirror that makes a new solid is a new version of its shape; one that joins, of its target.
        var mirror = Registry.Default["op.mirror"];
        Assert.Equal("shape", mirror.Base(Node("op.mirror", ("result", Choice("new"))).Arguments)?.Name);
        Assert.Equal("target", mirror.Base(Node("op.mirror", ("result", Choice("join"))).Arguments)?.Name);
    }

    [Fact]
    public void A_functions_first_input_is_its_lead_and_its_base_where_it_is_a_shape()
    {
        var round = Functions.AsOperation(new Function("fn.round", "Round",
            [new FunctionInput("shape", ValueKind.Part), new FunctionInput("radius", ValueKind.Number, Dimension.Length)], []));
        Assert.Equal(("shape", "shape"), (round.Chain.Lead, round.Chain.Base));
        Assert.True(round.Parameter("shape")!.Lead);
        Assert.False(round.Parameter("radius")!.Lead);

        // A number is a value, never carried on: a call that takes one leads from it, and takes nothing's place.
        var twice = Functions.AsOperation(new Function("fn.twice", "Twice", [new FunctionInput("x", ValueKind.Number, Dimension.Length)], []));
        Assert.Equal(("x", null), (twice.Chain.Lead, twice.Chain.Base));
        Assert.Equal(Chain.None, Functions.AsOperation(new Function("fn.none", "None", [], [])).Chain);
    }

    [Theory]
    [InlineData("nowhere", null, "its lead, \"nowhere\", isn't one of its parameters")]
    [InlineData("size", "size", "its base, \"size\", must take a shape")]
    public void A_chain_that_names_what_isnt_there_is_refused_when_registered(string lead, string? @base, string expected)
    {
        var op = new Operation
        {
            Id = "test.chain", DisplayName = "Test", Category = "Test", NameStem = "test", Output = ValueKind.Part,
            Parameters = [new Parameter("shape", "Shape", ValueKind.Part), new Parameter("size", "Size", ValueKind.Number)],
            Chain = Chain.Leads(lead, @base), Evaluate = i => i["shape"], Export = e => e["shape"],
        };
        var e = Assert.Throws<ArgumentException>(() => new Registry([op]));
        Assert.Contains(expected, e.Message);
    }
}
