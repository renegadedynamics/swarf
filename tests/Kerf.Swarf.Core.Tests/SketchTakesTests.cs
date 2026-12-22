using Kerf.Geometry;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What a Sketch takes (D11 of docs/format-4.md, work item F11): a plane (a standard one, moved or not, a plane node, or one
/// flat face by the face's frame), on which it is drawn; an origin, the point (0, 0) on that plane that every sketch has
/// and its constraints hold things to by name; and nothing at all, at first: an empty sketch is a value. Text takes a
/// plane too.
/// </summary>
public sealed class SketchTakesTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Results(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    private static async Task<Value> Last(params Node[] nodes)
    {
        var graph = Linked(nodes);
        return (await Results(graph))[graph.Nodes[^1].Id];
    }

    private static Node Square(Argument? plane = null)
    {
        var sketch = Sketch(Starters.Rectangle(10, 10));
        return plane is null ? sketch : sketch.WithArgument("plane", plane);
    }

    private static Sketch SketchOf(Value value) => Assert.IsType<SketchValue>(value).Sketch;

    [Fact]
    public async Task On_XY_a_sketch_is_the_very_sketch_it_was()
    {
        // XY written in, or no plane at all, leaves the solve's own sketch as it is: not moved by nothing.
        var plain = Assert.IsType<SketchValue>(await Last(Square()));
        var onXY = Assert.IsType<SketchValue>(await Last(Square(PlaneOf("XY"))));
        Assert.Equal(plain.Sketch.Bounds().Value.Minimum.X, onXY.Sketch.Bounds().Value.Minimum.X);
        Assert.Equal(0, onXY.Sketch.Bounds().Value.Maximum.Z);
        Assert.True(BuiltIn.IsXY(onXY.Frame!.Value));
    }

    private static void Near((double X, double Y, double Z) expected, Point3D actual) =>
        Assert.True(Math.Abs(expected.X - actual.X) < 1e-9 && Math.Abs(expected.Y - actual.Y) < 1e-9 && Math.Abs(expected.Z - actual.Z) < 1e-9,
            $"({actual.X}, {actual.Y}, {actual.Z}), not {expected}");

    [Theory]
    [InlineData("XZ", 0, -1, 0)]
    [InlineData("YZ", 1, 0, 0)]
    public async Task On_a_standard_plane_moved_along_its_normal_the_sketch_lies_there(string key, double nx, double ny, double nz)
    {
        // XZ's normal is −Y and YZ's +X, as Kerf has them; moved 5 mm along it.
        var sketch = SketchOf(await Last(Square(PlaneOf(key, 5))));
        var b = sketch.Bounds().Value;
        Assert.Equal(100, sketch.Area, 6);
        Assert.Equal(5, b.Minimum.X * nx + b.Minimum.Y * ny + b.Minimum.Z * nz, 9);
        Assert.Equal(5, b.Maximum.X * nx + b.Maximum.Y * ny + b.Maximum.Z * nz, 9);
    }

    [Fact]
    public async Task On_a_face_the_sketch_is_drawn_by_the_faces_frame()
    {
        // A box 40 × 20 × 10 standing on the bed: its top face is XY moved 10 mm up, so a square centred on the sketch's
        // origin is over the model's origin, 10 mm up, X along the model's X.
        var box = Node("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
        var square = Square(TopOf("select.faces", Ref(box)));
        var value = Assert.IsType<SketchValue>(await Last(box, square));
        var b = value.Sketch.Bounds().Value;
        Near((-5, -5, 10), b.Minimum);
        Near((5, 5, 10), b.Maximum);
        Near((0, 0, 10), value.Frame!.Value.Origin);

        // Its named points, read from outside it, are where they are in the model: the bottom line starts 10 mm up.
        var bottom = Assert.IsType<GroupValue>(value.Parts["bottom"]);
        Assert.Equal(new VectorValue(-5, -5, 10), bottom.Named["start"]);

        // The front face, upright (its normal −Y): Y up the model's Z and X along the model's X, its origin the model's
        // dropped onto it, so the square stands centred on (0, −10, 0), half of it below the bed.
        var front = Square(Select("select.faces", Ref(box), ".GroupBy(Axis.Y).First()"));
        var upright = SketchOf(await Last(box, front)).Bounds().Value;
        Near((-5, -10, -5), upright.Minimum);
        Near((5, -10, 5), upright.Maximum);
    }

    [Fact]
    public async Task A_sketch_on_a_face_extruded_joins_the_solid_it_stands_on()
    {
        var box = Node("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
        var square = Square(TopOf("select.faces", Ref(box)));
        var raised = Node("op.extrude", ("profile", Up), ("distance", Mm(4)), ("result", Choice("join")), ("target", Ref(box)));
        var part = Assert.IsType<PartValue>(await Last(box, square, raised)).Part;
        Assert.Equal(40 * 20 * 10 + 10 * 10 * 4, part.Volume, 6);
        Assert.Equal(14, part.Shape.Bounds().Value.Maximum.Z, 9);
    }

    [Fact]
    public async Task A_plane_that_isnt_one_flat_face_is_the_sketchs_error_and_its_nodes_dont_run()
    {
        // Every face of the box is no plane: said, naming what was given, and nothing in the sketch is solved for it.
        var box = Node("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
        var square = Square(Select("select.faces", Ref(box), ""));
        var graph = Linked(box, square);
        var results = await Results(graph);
        var error = Assert.IsType<ErrorValue>(results[square.Id]);
        Assert.Equal("swarf.not-a-plane", error.Code);
        Assert.Contains("6 faces", error.Message, StringComparison.Ordinal);
        Assert.All(SketchNodes.NodesOf(square), n => Assert.True(results[n.Id] is ErrorValue { IsNotRun: true }));
    }

    [Fact]
    public async Task An_empty_sketch_is_a_value_with_nothing_said_and_what_needs_faces_says_it_has_none()
    {
        var empty = Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes));
        var value = Assert.IsType<SketchValue>(await Last(empty));
        Assert.Empty(value.Warnings);
        Assert.Equal("an empty sketch", value.Summary);
        Assert.Empty(value.Sketch.Faces());

        var extruded = Assert.IsType<ErrorValue>(await Last(Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes)),
                                                                Node("op.extrude", ("profile", Up), ("distance", Mm(4)))));
        Assert.Equal("swarf.no-faces", extruded.Code);
        Assert.Contains("The sketch is empty", extruded.Message, StringComparison.Ordinal);
        Assert.Contains("Draw a closed shape in it first", extruded.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sketch_of_numbers_alone_is_empty_too()
    {
        // Nothing drawn, though it has a size ready: still an empty sketch, not an error.
        var sketch = Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes, Node("value.number", ("value", Mm(10))).Named("width")));
        Assert.Equal("an empty sketch", Assert.IsType<SketchValue>(await Last(sketch)).Summary);
    }

    [Fact]
    public async Task The_origin_holds_what_is_held_to_it_and_only_where_it_is_used()
    {
        // A circle drawn off the origin, held to it by name: solved onto it, fully constrained, nothing said.
        var held = Sketch("circle c (3, 4) 5\ncoincident c.center origin\nradius c = 5 mm");
        var value = Assert.IsType<SketchValue>(await Last(held));
        Assert.Empty(value.Warnings);
        var centre = Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(value.Parts["c"]).Named["center"]);
        Assert.Equal(0, centre.X, 9);
        Assert.Equal(0, centre.Y, 9);

        // In the file, the origin is an argument of its own, {"sketch": "origin"}: no node's id, so nothing that follows
        // references meets it. In the text form it is the name origin.
        var coincident = SketchNodes.NodesOf(held).Single(n => n.Operation == "constraint.coincident");
        Assert.Same(SketchFrame.Origin, coincident.Arguments["b"]);
        Assert.Equal("circle c (3, 4) 5\ncoincident c.center origin\nradius c = 5 mm", SketchNodes.Text(held).Text);
        var written = GraphFile.Write(Graph.Of(held));
        Assert.Contains("\"sketch\": \"origin\"", written, StringComparison.Ordinal);
        Assert.DoesNotContain($"\"node\": \"{held.Id.Value}\"", written, StringComparison.Ordinal);
        Assert.Equal(written, GraphFile.Write(GraphFile.Read(written)));

        // A sketch that doesn't use it is given to the solver as before: no origin among its entities.
        var (input, _, _) = SketchInput.Of(Sketch("circle c (3, 4) 5\nfix c.center\nradius c = 5 mm"));
        Assert.False(input!.UsesOrigin);
        Assert.DoesNotContain("origin", input.Build(new Dictionary<string, Value>()).Sketch!.Entities.Select(e => e.Id));
    }

    [Fact]
    public void The_origin_is_read_strictly_and_its_old_form_is_refused_saying_what_it_is_now()
    {
        var held = Sketch("circle c (3, 4) 5\ncoincident c.center origin\nradius c = 5 mm");
        var written = GraphFile.Write(Graph.Of(held));
        var form = System.Text.RegularExpressions.Regex.Match(written, "\\{\\s*\"sketch\": \"origin\"\\s*\\}").Value;
        Assert.NotEmpty(form);

        // Format 4's tenth draft wrote it as a reference to the sketch itself, from inside it.
        var old = written.Replace(form, $"{{\"node\": \"{held.Id.Value}\"}}", StringComparison.Ordinal);
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Read(old));
        Assert.Contains("{\"sketch\": \"origin\"} now", refused.Message, StringComparison.Ordinal);

        // The sketch's own axes (F9b) are an axis of an operation that takes a sketch, and (draft 37) a line its own
        // constraints and dimensions can name, so the file reads one there (it's the solve that says a coincident can't
        // take a line); nothing else is by that word, and no other field goes beside it.
        GraphFile.Read(written.Replace(form, "{\"sketch\": \"x\"}", StringComparison.Ordinal));
        Assert.Contains("not \"middle\"", Assert.Throws<GraphFileException>(() => GraphFile.Read(written.Replace(form, "{\"sketch\": \"middle\"}", StringComparison.Ordinal))).Message,
            StringComparison.Ordinal);
        Assert.Throws<GraphFileException>(() => GraphFile.Read(written.Replace(form, "{\"sketch\": \"origin\", \"node\": \"a\"}", StringComparison.Ordinal)));

        // Outside a sketch's geometry, constraints and dimensions there is no origin to name.
        var box = Node("part.box", ("length", SketchFrame.Origin));
        Assert.Contains("a sketch's origin", Assert.Throws<GraphFileException>(() => GraphFile.Write(Graph.Of(box))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_point_called_origin_is_refused_saying_whose_name_it_is()
    {
        var (sketch, problem) = SketchNodes.WithText(Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes)), "point origin (0, 0)\nfix origin");
        Assert.Null(sketch);
        Assert.Contains("origin is the sketch's own origin", problem, StringComparison.Ordinal);

        var (_, part) = SketchNodes.WithText(Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes)), "point p (1, 1)\ncoincident p origin.x");
        Assert.Contains("it has no x", part, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_geometry_node_named_origin_in_a_file_is_its_nodes_error()
    {
        // Made some other way than the text: the solve refuses it at the node, saying why.
        var sketch = Sketch("point p (1, 1)\nfix p");
        var renamed = SketchNodes.With(sketch, SketchNodes.NodesOf(sketch)[0].Id, n => n.WithName("origin"));
        var results = await Results(Graph.Of(renamed));
        var error = Assert.IsType<ErrorValue>(results[SketchNodes.NodesOf(renamed)[0].Id]);
        Assert.Contains("the sketch's own origin", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Rectangle")]
    [InlineData("Circle")]
    [InlineData("Polygon")]
    [InlineData("Slot")]
    [InlineData("Rounded rectangle")]
    [InlineData("Trapezoid")]
    public async Task Every_starter_holds_itself_to_the_origin_and_is_finished(string kind)
    {
        var text = Starters.Of(kind);
        Assert.Contains("origin", text, StringComparison.Ordinal);
        Assert.DoesNotContain("fix", text, StringComparison.Ordinal);
        var value = Assert.IsType<SketchValue>(await Last(Sketch(text)));
        Assert.Empty(value.Warnings);
        var b = value.Sketch.Bounds().Value;
        Assert.Equal(0, (b.Minimum.X + b.Maximum.X) / 2, 9);
    }

    [Theory]
    [InlineData("Rectangle")]
    [InlineData("Slot")]
    [InlineData("Rounded rectangle")]
    [InlineData("Trapezoid")]
    public async Task The_starters_with_no_entity_at_their_middle_still_give_their_centre(string kind)
    {
        // A graph that used rectangle1.centre before sketches had an origin still can: a construction point, held to it.
        var value = Assert.IsType<SketchValue>(await Last(Sketch(Starters.Of(kind))));
        var centre = Assert.IsType<GroupValue>(value.Parts["centre"]);
        Assert.Contains(centre.Named.Values, v => v is VectorValue { X: 0, Y: 0 });
    }

    [Fact]
    public async Task Text_takes_a_plane_as_a_sketch_does()
    {
        var box = Node("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
        var text = Node("sketch.text", ("text", new Literal(new TextValue("F11"))), ("size", Mm(6)), ("plane", TopOf("select.faces", Ref(box))));
        var on = SketchOf(await Last(box, text)).Bounds().Value;
        Assert.Equal(10, on.Minimum.Z, 9);
        Assert.Equal(10, on.Maximum.Z, 9);
        var flat = SketchOf(await Last(Node("sketch.text", ("text", new Literal(new TextValue("F11"))), ("size", Mm(6))))).Bounds().Value;
        Assert.Equal(flat.Maximum.X - flat.Minimum.X, on.Maximum.X - on.Minimum.X, 9);
    }

    private static PathReference PathOf(Node node, params string[] steps) =>
        new(Ref(node), Schematiq.Collections.SchematiqList.Create<PathStep>([.. steps.Select(step => new NameStep(step))]));

    [Theory]
    [InlineData("front", 6, -10, 9)] // the box's front face, upright: the sketch's X along the model's X, its Y up the model's Z
    [InlineData("moved", 6, 9, 5)] // XY moved 5 mm up
    [InlineData("XY", 6, 9, 0)] // on XY nothing changes
    public async Task A_sketchs_point_read_from_outside_it_is_where_it_is_in_the_model(string plane, double x, double y, double z)
    {
        var box = Node("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(30)));
        Argument on = plane switch
        {
            "front" => Select("select.faces", Ref(box), ".GroupBy(Axis.Y).First()"),
            "moved" => PlaneOf("XY", 5),
            _ => PlaneOf("XY"),
        };
        var sketch = Sketch("circle c (6, 9) 2\nfix c.center\nradius c = 2 mm").WithArgument("plane", on);
        var pin = Node("part.sphere", ("diameter", Mm(2)), ("align", Choice("centre")));
        var moved = Node("op.move", ("shape", Ref(pin)), ("by", PathOf(sketch, "c", "center")));
        var radius = Node("value.number", ("value", PathOf(sketch, "c", "radius")));
        var graph = Linked(box, sketch, pin, moved, radius);
        var results = await Results(graph);
        var b = Assert.IsType<PartValue>(results[moved.Id]).Part.Shape.Bounds().Value;
        Near((x, y, z), new Point3D((b.Minimum.X + b.Maximum.X) / 2, (b.Minimum.Y + b.Maximum.Y) / 2, (b.Minimum.Z + b.Maximum.Z) / 2));
        // Sizes are what they are, on any plane.
        Assert.Equal(2, Assert.IsType<NumberValue>(results[radius.Id]).Number, 9);

        // Inside the sketch, its own coordinates: the circle's node gives (6, 9).
        var circle = Assert.IsType<GroupValue>(results[SketchNodes.NodesOf(sketch)[0].Id]);
        Assert.Equal(new VectorValue(6, 9, 0), circle.Named["center"]);
    }

    [Fact]
    public async Task A_texts_plane_warns_once()
    {
        // A face that remembers nothing it selected warns, as any selector does: once, on the Text it is written in.
        var box = Node("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
        Node Text(Argument? plane) => plane is null
            ? Node("sketch.text", ("text", new Literal(new TextValue("F11"))), ("size", Mm(6)))
            : Node("sketch.text", ("text", new Literal(new TextValue("F11"))), ("size", Mm(6)), ("plane", plane));
        var flat = (await Last(box, Text(null))).Warnings.Count;
        var on = await Last(box, Text(TopOf("select.faces", Ref(box))));
        Assert.Equal(flat + 1, on.Warnings.Count);

        // As a Sketch's does.
        Assert.Single((await Last(box, Square(TopOf("select.faces", Ref(box))))).Warnings);
    }

    [Fact]
    public async Task A_texts_plane_given_as_a_plane_node_carries_that_nodes_warnings_as_a_sketchs_does()
    {
        // A plane node on a face that remembers nothing it selected warns; a Sketch on that node says so too, since what
        // it stands on may not be what it was made on. A Text on it says so as well, once.
        var box = Node("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10)));
        var work = Node("plane.of-face", ("face", TopOf("select.faces", Ref(box))));
        var text = Node("sketch.text", ("text", new Literal(new TextValue("F11"))), ("size", Mm(6)));
        var said = Assert.Single((await Last(box, work)).Warnings);
        var flat = (await Last(box, text)).Warnings;

        var onSketch = (await Last(box, work, Square(Ref(work)))).Warnings;
        Assert.Single(onSketch, w => w.Message.Contains(said.Message, StringComparison.Ordinal));
        var onText = (await Last(box, work, text.WithArgument("plane", Ref(work)))).Warnings;
        Assert.Single(onText, w => w.Message.Contains(said.Message, StringComparison.Ordinal));
        Assert.Equal(flat.Count + 1, onText.Count);
    }

    [Fact]
    public void The_primitives_choice_is_align_and_the_old_name_is_refused_naming_it()
    {
        // One word, one meaning (D14, F11): a sketch's origin is a point, so how a solid sits against the origin is Align.
        foreach (var op in new[] { "part.box", "part.cylinder", "part.sphere", "part.cone", "part.torus", "part.wedge" })
        {
            var operation = Registry.Default[op];
            Assert.Equal("Align", operation.Parameter("align")!.DisplayName);
            Assert.Null(operation.Parameter("origin"));
            Assert.StartsWith("origin is now align", BuiltIn.RenamedParameter(op, "origin"), StringComparison.Ordinal);
        }

        // Plane of a face keeps its Origin: where the plane's origin is, the same idea as a sketch's.
        Assert.NotNull(Registry.Default["plane.of-face"].Parameter("origin"));
    }
}
