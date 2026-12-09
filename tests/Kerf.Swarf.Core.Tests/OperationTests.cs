using Kerf;
using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Every built-in operation, through the evaluator, against the same Kerf.Modeling call made directly: Swarf's result
/// must be Kerf's, to the last digit. Volumes worked by hand where that's easy.
/// </summary>
public sealed class OperationTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    [Fact]
    public void Every_choice_lists_its_options_and_its_default_is_one_of_them()
    {
        // Choices drive the inspector's lists and the checking of a choice; null ones once slipped through, unchecked.
        foreach (var op in Kerf.Swarf.Core.Operations.BuiltIn.All)
        {
            foreach (var p in op.Parameters.Where(p => p.Kind == ValueKind.Choice))
            {
                // A Choice node's options are its own (D15), said in its value; a screw size's are the rows of the
                // document's table and Custom (D18), and its default is a row of Swarf's.
                if (op.Id == "value.choice")
                {
                    Assert.Null(p.Choices);
                    Assert.Null(Kerf.Swarf.Core.Operations.BuiltIn.ChoiceProblem((ChoiceValue)p.Default!));
                    continue;
                }

                Assert.True(p.Choices is { Count: > 0 } || p.Table is not null, $"{op.Id}'s {p.Name} has no choices");
                if (p.Default is null)
                {
                    // Only a choice that may be left out, saying what that means (an STL's Unit: not given, millimetres,
                    // warned), has no default.
                    Assert.True(p.Optional && p.NotGiven is not null, $"{op.Id}'s {p.Name} has no default, and isn't optional with what not given means");
                    continue;
                }

                if (p.Table is { } table)
                {
                    Assert.NotNull(Kerf.Swarf.Core.Graphs.TableLibrary.Swarf.Row(table, ((ChoiceValue)p.Default!).Choice));
                    continue;
                }

                Assert.NotNull(p.Option(((ChoiceValue)p.Default!).Choice));
            }
        }
    }

    [Theory]
    [InlineData("New solid", "new", "the key \"New solid\" isn't lower case and hyphenated")]
    [InlineData("new", "join", "the default \"join\" isn't one of its keys")]
    public void A_choice_whose_keys_a_file_couldnt_keep_is_refused_when_registered(string key, string @default, string expected)
    {
        // Keys are what files hold (D15 of docs/format-4.md), so a wrong one is refused before any file is written.
        var choice = new Kerf.Swarf.Core.Operations.Parameter("result", "Result", ValueKind.Choice)
        {
            Choices = [new(key, "New solid")], Default = new ChoiceValue(@default),
        };
        var op = new Kerf.Swarf.Core.Operations.Operation
        {
            Id = "test.choice", DisplayName = "Test", Category = "Test", NameStem = "test", Parameters = [choice], Output = ValueKind.Number,
            Chain = Kerf.Swarf.Core.Operations.Chain.None, Evaluate = _ => new NumberValue(1, Dimension.None), Export = _ => "1.0",
        };
        var e = Assert.Throws<ArgumentException>(() => new Kerf.Swarf.Core.Operations.Registry([op]));
        Assert.Contains(expected, e.Message);
    }

    [Fact]
    public void A_choice_whose_name_is_another_options_key_is_refused_when_registered()
    {
        // Text is read as a key before a name, so the name "in" could never be reached past the key "in".
        var choice = new Kerf.Swarf.Core.Operations.Parameter("way", "Way", ValueKind.Choice)
        {
            Choices = [new("out", "In"), new("in", "Inward")], Default = new ChoiceValue("out"),
        };
        var op = new Kerf.Swarf.Core.Operations.Operation
        {
            Id = "test.choice", DisplayName = "Test", Category = "Test", NameStem = "test", Parameters = [choice], Output = ValueKind.Number,
            Chain = Kerf.Swarf.Core.Operations.Chain.None, Evaluate = _ => new NumberValue(1, Dimension.None), Export = _ => "1.0",
        };
        var e = Assert.Throws<ArgumentException>(() => new Kerf.Swarf.Core.Operations.Registry([op]));
        Assert.Contains("the name \"In\" is another option's key", e.Message);
    }

    [Fact]
    public async Task A_node_at_another_version_says_nothing_converts_it()
    {
        var node = Graphs.Node.Create("part.box", 2);
        var error = Assert.IsType<ErrorValue>(await Last(node));
        Assert.Equal("Box is at version 2 here, but this Swarf has only version 1, and nothing converts between them.", error.Message);
    }

    [Fact]
    public async Task An_unknown_choice_is_an_error_saying_what_the_choices_are()
    {
        var v = await Last(Box(30, 20, 10), Node("op.split", ("shape", Up), ("keep", Choice("W"))));
        Assert.Contains("must be Top, Bottom or Both", Assert.IsType<ErrorValue>(v).Message);
    }

    [Fact]
    public async Task A_number_is_its_value_with_its_unit()
    {
        var v = await Last(Node("value.number", ("kind", Choice("angle")), ("value", Deg(30))));
        Assert.Equal(new NumberValue(30, Dimension.Angle), v);
    }

    [Fact]
    public async Task The_primitives_have_their_volumes()
    {
        Assert.Equal(6000, PartOf(await Last(Box(30, 20, 10))).Volume, 6);
        Assert.Equal(Math.PI * 25 * 10, PartOf(await Last(Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(10)), ("align", Choice("centre"))))).Volume, 6);
        Assert.Equal(4.0 / 3 * Math.PI * 125, PartOf(await Last(Node("part.sphere", ("diameter", Mm(10))))).Volume, 3);
    }

    [Fact]
    public async Task Move_moves_and_rotate_turns()
    {
        var box = Box(30, 20, 10);
        var moved = PartOf(await Last(box, Node("op.move", ("shape", Up), ("by", Vector(10, 0, 5)))));
        Assert.Equal(-5, moved.Shape.Bounds().Value.Minimum.X, 6);
        Assert.Equal(0, moved.Shape.Bounds().Value.Minimum.Z, 6);

        var rotated = PartOf(await Last(box, Node("op.rotate", ("shape", Up), ("axis", AxisOf("Z")), ("angle", Deg(90)))));
        var b = rotated.Shape.Bounds().Value;
        Assert.Equal(20, b.Maximum.X - b.Minimum.X, 6);
        Assert.Equal(30, b.Maximum.Y - b.Minimum.Y, 6);
    }

    [Fact]
    public async Task The_Booleans_are_Kerfs()
    {
        var box = Box(30, 20, 10);
        var tool = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(30)), ("align", Choice("centre"))).Named("hole");
        Part kBox = new Box(30, 20, 10);
        Part kTool = new Cylinder(5, 30);

        var union = PartOf(await Last(tool, box, Node("op.join", ("target", Up), ("tool", Ref(tool)))));
        var cut = PartOf(await Last(tool, box, Node("op.cut", ("target", Up), ("tool", Ref(tool)))));
        var common = PartOf(await Last(tool, box, Node("op.intersect", ("target", Up), ("tool", Ref(tool)))));

        Assert.Equal(kBox.Add(kTool).Value.Volume, union.Volume);
        Assert.Equal(6000 - Math.PI * 25 * 10, cut.Volume, 6);
        Assert.Equal(kBox.Subtract(kTool).Value.Volume, cut.Volume);
        Assert.Equal(Math.PI * 25 * 10, common.Volume, 6);
    }

    [Fact]
    public async Task An_intersection_of_solids_that_dont_overlap_is_an_error_that_says_so()
    {
        // D13 of docs/format-4.md: an empty solid passed on with a warning made every node below fail far from the cause.
        var box = Box(30, 20, 10);
        var far = Node("op.move", ("shape", Ref(box)), ("by", Vector(100, 0, 0)));
        var value = await Last(box, far, Node("op.intersect", ("target", Ref(box)), ("tool", Up)));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal(BuiltIn.EmptyIntersection, error.Code);
        Assert.Equal("The target and the tool don't overlap, so intersecting them leaves nothing.", error.Message);
        Assert.NotNull(error.Try);
    }

    [Fact]
    public async Task A_features_intersect_that_leaves_nothing_is_the_same_error()
    {
        // An extrusion of the box's top face upwards, kept where it overlaps a box far away: nothing.
        var box = Box(30, 20, 10);
        var far = Node("op.move", ("shape", Ref(box)), ("by", Vector(100, 0, 0)));
        var raised = Node("op.extrude", ("profile", TopOf("select.faces", Ref(box))), ("distance", Mm(4)), ("result", Choice("intersect")), ("target", Ref(far)));
        var error = Assert.IsType<ErrorValue>(await Last(box, far, raised));
        Assert.Equal(BuiltIn.EmptyIntersection, error.Code);
        Assert.Equal("The target and the extrusion don't overlap, so intersecting them leaves nothing.", error.Message);
    }

    [Fact]
    public async Task Fillet_and_chamfer_of_selected_edges_are_Kerfs()
    {
        var box = Box(30, 20, 10);
        Part kBox = new Box(30, 20, 10);
        var top = kBox.Edges().GroupBy(Axis3D.ZAxis).Last();

        var fillet = PartOf(await Last(box, Node("op.fillet", ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)))));
        var chamfer = PartOf(await Last(box, Node("op.chamfer", ("edges", TopOf("select.edges", Up)), ("length", Mm(2)))));

        Assert.Equal(Kerf.Modeling.Operations.Fillet(kBox, top, 2).Value.Volume, fillet.Volume);
        Assert.Equal(Kerf.Modeling.Operations.Chamfer(kBox, top, 2).Value.Volume, chamfer.Volume);
        Assert.True(fillet.IsValid && chamfer.IsValid);
    }

    [Fact]
    public async Task Extrude_raises_a_face_into_a_solid()
    {
        var box = Box(30, 20, 10);
        var top = Node("select.faces", ("select", Select("select.faces", Up, ".GroupBy(Axis.Z).Last()")));
        var extrusion = PartOf(await Last(box, top, Node("op.extrude", ("profile", Up), ("distance", Mm(5)))));
        Assert.Equal(30 * 20 * 5, extrusion.Volume, 6);
        Assert.Equal(5, extrusion.Shape.Bounds().Value.Minimum.Z, 6);
    }

    [Theory]
    [InlineData("select.edges", "", 12)]
    [InlineData("select.edges", ".Where(GeomType.Line)", 12)]
    [InlineData("select.edges", ".ParallelTo(Axis.Z)", 4)]
    [InlineData("select.edges", ".GroupBy(Axis.Z).Last()", 4)]
    [InlineData("select.edges", ".GroupBy(Axis.Z).Last().GroupBy(Axis.X)[0]", 1)]
    [InlineData("select.edges", ".GroupBy(ShapeKey.Length).Last()", 4)]
    [InlineData("select.edges", ".Numbered(0, 3)", 2)]
    [InlineData("select.faces", ".Where(GeomType.Plane)", 6)]
    [InlineData("select.faces", ".GroupBy(Axis.Z)[^1]", 1)]
    [InlineData("select.faces", ".GroupBy(ShapeKey.Area).Last()", 2)]
    public async Task Selectors_select_what_Kerfs_selector_language_does(string selector, string steps, int count)
    {
        var v = await Last(Box(30, 20, 10), Selecting(selector, Up, steps));
        Assert.Equal(count, v switch { EdgesValue e => e.Edges.Count, FacesValue f => f.Faces.Count, _ => -1 });
    }

    [Fact]
    public async Task Picking_by_number_works_but_warns()
    {
        var v = await Last(Box(30, 20, 10), Selecting("select.edges", Up, ".Numbered(3, 7)", Expected(new Box(30, 20, 10), "select.edges", ".Numbered(3, 7)")));
        var edges = Assert.IsType<EdgesValue>(v);
        Assert.Contains("Picked by number (edge 3, 7)", Assert.Single(edges.Warnings).Message);
    }

    // Steps are data now (D5 of docs/format-4.md), so text that can't be read never reaches a node: it is refused where
    // the text is read, for the assistants' tools, saying where.
    [Theory]
    [InlineData(".GroupBy(Axis.W).Last()", "Can't read the selector")]
    [InlineData(".Where(GeomType.Square)", "\"Square\" isn't a geometry type Kerf knows")]
    [InlineData(".ParallelTo(Axis.Z).Numbered(1)", "must be the selector's only step")]
    public void Steps_text_that_cant_be_read_says_why(string steps, string expected)
    {
        var error = Assert.Throws<Selection.SelectorException>(() => Selection.SelectorSteps.Parse(steps));
        Assert.Contains(expected, error.Message);
    }

    [Theory]
    [InlineData(".Numbered(99)", "There is no edge 99: the solid has 12")]
    [InlineData(".GroupBy(ShapeKey.Radius).Last()", "The step .GroupBy(ShapeKey.Radius).Last() can't be applied to the solid's edges")]
    public async Task A_selector_that_cant_be_applied_says_why(string steps, string expected)
    {
        var v = await Last(Box(30, 20, 10), Selecting("select.edges", Up, steps));
        var error = Assert.IsType<ErrorValue>(v);
        Assert.Equal("swarf.bad-selector", error.Code);
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public async Task A_selector_that_selects_nothing_is_an_error_not_an_empty_selection()
    {
        // Loud, not wrong: a fillet of no edges would quietly do nothing.
        var v = await Last(Box(30, 20, 10), Node("select.edges", ("select", Select("select.edges", Up, ".Where(GeomType.Circle)"))));
        Assert.Equal("swarf.selects-nothing", Assert.IsType<ErrorValue>(v).Code);
    }
}
