using Kerf.Modeling;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>The assistant tools (C21): building and editing a graph through the app's commands, as text; marks; one undo
/// step a call; loud refusals that change nothing; pictures.</summary>
public sealed class AssistantToolsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> Args(params (string Name, string Text)[] args) => args.ToDictionary(a => a.Name, a => a.Text);

    private static (FileWorkspace Workspace, AssistantTools Tools) Empty()
    {
        var w = new FileWorkspace(Graph.Empty);
        return (w, new AssistantTools(w));
    }

    [Fact]
    public async Task An_assistant_builds_a_plate_with_rounded_corners_and_a_hole()
    {
        var (w, tools) = Empty();
        var said = await tools.Add("Box", Args(("length", "80 mm"), ("width", "50"), ("height", "8mm")), name: "plate", cancellationToken: Token);
        Assert.Contains("Added 1 plate", said);
        Assert.Contains("solid, 32000 mm³", said);

        await tools.Add("op.fillet", Args(("edges", "edges(.ParallelTo(Axis.Z))"), ("radius", "6 mm")), cancellationToken: Token);
        await tools.Add("part.cylinder", Args(("diameter", "14"), ("height", "60")), name: "bore", cancellationToken: Token);
        var cut = await tools.Add("op.cut", Args(("target", "@2"), ("tool", "@bore")), cancellationToken: Token);
        Assert.Contains("No errors or warnings", cut);

        // 80 × 50 × 8, less four vertical corners of radius 6 (each 36 − 9π mm² across), less a bore of radius 7.
        var expected = (4000 - 4 * (36 - 9 * Math.PI) - Math.PI * 49) * 8;
        var result = Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part;
        Assert.Equal(expected, result.Volume, 6);
        Assert.Equal("fillet1", w.State.Graph.Nodes[1].Name); // named when referred to by place (C7)

        var shown = await tools.Show(Token);
        // Every input is named, the node before too: it is stored as a reference to plate, not as "the node above".
        Assert.Contains("2 fillet1 [yours, not yet looked over]: Fillet: edges(@plate: .ParallelTo(Axis.Z)), 6 mm", shown);
        Assert.Contains("4 nodes are marked as yours", shown);
    }

    [Fact]
    public async Task Each_call_is_one_undo_step_and_the_maker_touching_a_node_clears_its_mark()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "30"), ("width", "20"), ("height", "10")), name: "block", cancellationToken: Token);
        var box = w.State.Graph.Nodes[0];
        Assert.True(box.ByAssistant);

        await tools.Set("block", Args(("length", "40")), Token);
        w.Apply(Commands.Undo); // the Set, whole
        Assert.Equal(new Literal(new NumberValue(30, Dimension.Length)), w.State.Graph.Nodes[0].Arguments["length"]);
        w.Apply(Commands.Undo); // the Add, with its arguments and name
        Assert.Empty(w.State.Graph.Nodes);
        w.Apply(Commands.Redo);

        // The maker edits the node: it's theirs now.
        w.Apply(s => Commands.SetArgument(s, box.Id, "height", new Literal(new NumberValue(12, Dimension.Length))));
        Assert.False(w.State.Graph.Nodes[0].ByAssistant);

        await tools.Set("block", Args(("width", "25")), Token);
        Assert.True(w.State.Graph.Nodes[0].ByAssistant);
        w.Apply(Commands.AcceptAll);
        Assert.False(w.State.Graph.Nodes[0].ByAssistant);
    }

    [Fact]
    public async Task A_mistake_changes_nothing_and_says_what_would_work()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", cancellationToken: Token);
        var before = w.State.Graph;

        var bad = await Assert.ThrowsAsync<AssistException>(() => tools.Add("Cylinder", Args(("diameter", "10 mm"), ("height", "tall")), cancellationToken: Token));
        Assert.Contains("a length, such as 40 mm", bad.Message);
        Assert.Same(before, w.State.Graph); // the cylinder wasn't added half-made

        var unknown = await Assert.ThrowsAsync<AssistException>(() => tools.Set("1", Args(("depth", "5")), Token));
        Assert.Contains("its parameters are length, width, height", unknown.Message);
        var angle = await Assert.ThrowsAsync<AssistException>(() => tools.Set("1", Args(("length", "90°")), Token));
        Assert.Contains("a length, not an angle", angle.Message);
        var op = await Assert.ThrowsAsync<AssistException>(() => tools.Add("Teapot", cancellationToken: Token)); // (Torus is one now)
        Assert.Contains("no operation", op.Message);

        // A node can't use one below it (C7).
        await tools.Add("Sphere", name: "ball", cancellationToken: Token);
        var below = await Assert.ThrowsAsync<AssistException>(() => tools.Add("op.cut", Args(("target", "@1"), ("tool", "@ball")), after: "1", cancellationToken: Token));
        Assert.Contains("can't refer to @ball", below.Message);
    }

    [Fact]
    public async Task Failures_are_reported_loudly_with_the_node()
    {
        var (_, tools) = Empty();
        await tools.Add("Box", Args(("length", "10"), ("width", "10"), ("height", "10")), cancellationToken: Token);
        var said = await tools.Add("op.fillet", Args(("edges", "edges(above: .GroupBy(Axis.Z).Last())"), ("radius", "50")), cancellationToken: Token);
        Assert.Contains("ERROR", said);
        Assert.Contains("1 error", said);
        var check = await tools.Check(Token);
        Assert.StartsWith("ERROR at 2", check);
    }

    [Fact]
    public async Task A_fillet_added_with_no_edges_has_none_chosen_for_it_and_check_says_so()
    {
        // D7 of docs/format-4.md: no selection is chosen for an assistant either. The fillet is of the step before, with
        // no rule: it rounds nothing, and says so, until a rule is given.
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "10 mm"), ("width", "10 mm"), ("height", "10 mm")), cancellationToken: Token);
        var said = await tools.Add("op.fillet", Args(("radius", "1 mm")), name: "rounded", cancellationToken: Token);
        Assert.Contains("edges(above: unset)", said);
        Assert.Contains(Kerf.Swarf.Core.Operations.BuiltIn.NothingChosen, await tools.Check(Token));
        Assert.Null(Assert.IsType<Selector>(w.State.Graph.Nodes[1].Arguments["edges"]).Steps);
    }

    [Fact]
    public void Places_only_given_to_a_node_are_never_shown_as_what_failed()
    {
        // D17: where Kerf named nothing, the edges listed are what the fillet was given, and every output says so.
        var given = new Place(InWords.Fixed("edge 4, a 12 mm line at (20, 9, -4)")) { Kind = "edge", Number = 4, Source = PlaceSource.Given };
        var error = new ErrorValue("modeling.fillet-failed", "The fillet couldn't be made.") { Where = [given], Detail = " " };
        var text = State.NodeText.Explained(error);
        Assert.Contains("Given (Kerf named none): edge 4, a 12 mm line at (20, 9, -4).", text);
        Assert.DoesNotContain("Where:", text);
        Assert.DoesNotContain("Kerf:", text); // Kerf said nothing: no empty line
        var named = error with { Where = [given with { Source = PlaceSource.Named }] };
        Assert.Contains("Where: edge 4", State.NodeText.Explained(named));
    }

    [Fact]
    public async Task Check_and_describe_give_the_code_what_to_try_where_and_what_waits()
    {
        // D17: in a form an assistant can act on. The fillet's error, its code, what to try, the edges by number and
        // place, Kerf's words marked as Kerf's, and the node that waits on it.
        var (_, tools) = Empty();
        await tools.Add("Box", Args(("length", "40"), ("width", "30"), ("height", "20"), ("align", "centre")), cancellationToken: Token);
        await tools.Add("op.fillet", Args(("edges", "edges()"), ("radius", "20 mm")), name: "round", cancellationToken: Token);
        await tools.Add("op.move", Args(("by", "(1, 0, 0)")), name: "moved", cancellationToken: Token);
        var check = (await tools.Check(Token)).Split('\n');
        Assert.StartsWith("ERROR at 2 (round): A fillet of radius 20 mm is too large for all 12 of its edges", check[0]);
        Assert.EndsWith("(modeling.fillet-failed)", check[0].TrimEnd());
        // The most that fits, as Kerf carries it (its limit, 10), so an assistant can act on the number: just under it.
        Assert.Equal("  Try: Make the radius 9.99 mm or less.", check[1].TrimEnd());
        Assert.StartsWith("  Where: edge 0, a 20 mm line at (-20, -15, 0) mm;", check[2]);
        Assert.StartsWith("  Kerf (numbering the edges among those given): The fillet with a radius of 20 is too large", check[3]);
        Assert.Equal("  Not run until it's fixed: 3 (moved).", check[4].TrimEnd());

        var described = await tools.Describe("round", Token);
        Assert.Contains("edge 11, a 40 mm line at (0, 15, 10) mm.", described);
        Assert.Contains("  Kerf (numbering the edges among those given): The fillet with a radius of 20", described);
    }

    [Fact]
    public async Task Nodes_are_found_by_name_or_by_place_in_blocks_and_functions()
    {
        var w = new FileWorkspace(Examples.HolePlate());
        var tools = new AssistantTools(w);
        var graph = w.State.Graph;
        Assert.Equal(graph.Nodes[^1].Block("body")!.Nodes[1].Id, Addresses.Find(graph, "6.body.2"));
        Assert.Equal("6.body.2", Addresses.Of(graph, graph.Nodes[^1].Block("body")!.Nodes[1].Id));
        Assert.Equal(graph.Function("fn.hole")!.Body[0].Id, Addresses.Find(graph, "hole:1"));
        Assert.Equal(graph.Nodes[0].Id, Addresses.Find(graph, "length"));
        var missing = Assert.Throws<AssistException>(() => Addresses.Find(graph, "6.lid.1"));
        Assert.Contains("its blocks are body", missing.Message);

        var described = await tools.Describe("6.body.3", Token);
        Assert.Contains("Operation fn.hole (Hole)", described);
        Assert.Contains("@drilled (the loop's running result)", described);
    }

    [Fact]
    public async Task A_function_is_made_filled_and_called()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "30"), ("width", "30"), ("height", "10")), cancellationToken: Token);
        var made = tools.NewFunction("Peg", ["shape:solid", "diameter:length=6"]);
        Assert.Contains("inputs shape (a solid, no default), diameter (a number, a length, default 6 mm)", made);
        await tools.Add("Cylinder", Args(("diameter", "input(diameter)"), ("height", "20")), into: "peg:", cancellationToken: Token);
        await tools.Add("Join", Args(("target", "input(shape)"), ("tool", "above")), into: "peg:", cancellationToken: Token);
        var called = await tools.Add("Peg", Args(("diameter", "8 mm")), cancellationToken: Token);
        Assert.Contains("No errors or warnings", called);
        // The peg stands on the XY plane as the box does: 10 mm of it stands out above.
        Assert.Equal(9000 + Math.PI * 16 * 10, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part.Volume, 6);
    }

    [Fact]
    public async Task A_cut_that_misses_and_a_join_of_separate_solids_warn_but_touching_parts_join_quietly()
    {
        // Found by a trial run: a cut of the wrong node passed without a word (wrong must be loud).
        var (_, tools) = Empty();
        await tools.Add("Box", Args(("length", "20"), ("width", "20"), ("height", "10")), name: "block", cancellationToken: Token);
        await tools.Add("Cylinder", Args(("diameter", "4"), ("height", "4")), name: "far", cancellationToken: Token);
        await tools.Add("op.move", Args(("shape", "above"), ("by", "(50, 0, 0)")), cancellationToken: Token);
        var cut = await tools.Add("Cut", Args(("target", "@block"), ("tool", "above")), cancellationToken: Token);
        Assert.Contains("WARNING The tool doesn't touch the target: nothing was cut", cut);
        var join = await tools.Add("Join", Args(("target", "@block"), ("tool", "@3")), cancellationToken: Token);
        Assert.Contains("2 separate solids", join);

        // Two plates meeting on a face, as a bracket's base and upright: one solid, no warning.
        var (_, joined) = Empty();
        await joined.Add("Box", Args(("length", "60"), ("width", "40"), ("height", "5")), name: "base", cancellationToken: Token);
        await joined.Add("Box", Args(("length", "60"), ("width", "5"), ("height", "35")), cancellationToken: Token);
        await joined.Add("op.move", Args(("by", "(0, -17.5, 5)")), name: "upright", cancellationToken: Token);
        var bracket = await joined.Add("Join", Args(("target", "@base"), ("tool", "@upright")), cancellationToken: Token);
        Assert.Contains("No errors or warnings", bracket);
    }

    [Fact]
    public async Task A_numbers_bare_value_is_of_its_kind_and_a_node_named_by_reference_is_noted()
    {
        // A Number says its kind (owner's ruling on #158): a length unless said, so a bare 100 is 100 mm here.
        var (w, tools) = Empty();
        var number = await tools.Add("value.number", Args(("value", "100")), name: "length", cancellationToken: Token);
        Assert.Contains("Number: 100 mm -> 100 mm", number);
        await tools.Add("value.number", Args(("kind", "number"), ("value", "4")), name: "count", cancellationToken: Token);
        Assert.Equal(new NumberValue(4, Dimension.None), w.ResultOf(w.State.Graph.Nodes[1].Id));
        // A unit says the kind where none is given: 30° makes an angle.
        await tools.Add("value.number", Args(("value", "30°")), name: "tilt", cancellationToken: Token);
        Assert.Equal(new NumberValue(30, Dimension.Angle), w.ResultOf(w.State.Graph.Nodes[2].Id));

        await tools.Add("Box", cancellationToken: Token);
        await tools.Add("Sphere", cancellationToken: Token);
        var cut = await tools.Add("Cut", Args(("target", "@4"), ("tool", "above")), cancellationToken: Token);
        Assert.Contains("Note: node 4 was named box1, so 6 can refer to it.", cut);
    }

    [Fact]
    public async Task A_picture_of_the_result_is_a_PNG()
    {
        var w = new FileWorkspace(Examples.Bracket());
        var drawn = await new AssistantTools(w).Picture(view: "iso", width: 320, height: 240, cancellationToken: Token);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], drawn.Png[..4]);
        Assert.Null(drawn.Note); // nothing to say of a part Kerf bounds
        await Assert.ThrowsAsync<AssistException>(() => new AssistantTools(w).Picture(view: "underneath", cancellationToken: Token));
    }

    [Fact]
    public async Task The_mark_survives_the_file()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", cancellationToken: Token);
        var read = GraphFile.Read(GraphFile.Write(w.State.Graph));
        Assert.True(read.Nodes[0].ByAssistant);
        Assert.DoesNotContain("assistant", Core.Export.CSharpExport.Export(read), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Operations_searches_for_all_the_words_then_for_any_of_them()
    {
        var (_, tools) = Empty();
        Assert.Contains("Slot", tools.Operations("slot sketch"));
        var either = tools.Operations("box fillet"); // no operation is both: each is listed
        Assert.Contains("Box", either);
        Assert.Contains("Fillet", either);
        Assert.StartsWith("No operation matches", tools.Operations("teapot"));
    }

    [Fact]
    public async Task A_starter_sketch_is_added_by_name_its_sizes_as_arguments()
    {
        var (w, tools) = Empty();
        var added = await tools.Add("Slot", Args(("centres", "30 mm"), ("radius", "5 mm")), name: "outline", cancellationToken: Token);
        Assert.Contains("No errors or warnings", added);
        var slot = w.State.Graph.Nodes[0];
        Assert.Equal("sketch.drawn", slot.Operation);
        Assert.Equal(30 * 10 + Math.PI * 25, Assert.IsType<SketchValue>(w.ResultOf(slot.Id)).Sketch.Area, 6);
        Assert.Contains("rounded-rectangle (Rounded rectangle)", tools.Operations("rounded"));
        await Assert.ThrowsAsync<AssistException>(() => tools.Add("Circle", Args(("radius", "5 mm")), cancellationToken: Token)); // a circle's is its diameter
    }

    [Fact]
    public async Task A_starters_size_is_set_by_its_address_from_a_number_above_and_reads_as_the_graph_shows_it()
    {
        var (w, tools) = Empty();
        await tools.Add("value.number", Args(("value", "60 mm")), name: "length", cancellationToken: Token);
        await tools.Add("Slot", Args(("centres", "50 mm")), name: "outline", cancellationToken: Token);
        var set = await tools.Set("outline.centres", Args(("value", "@length")), Token);
        Assert.Contains("= length -> 60 mm", set);
        Assert.Equal(60 * 16 + Math.PI * 64, Assert.IsType<SketchValue>(w.ResultOf(w.State.Graph.Nodes[1].Id)).Sketch.Area, 6);

        // Each node as the graph shows it: the sketch says what's in it, a line its length, a constraint that it holds.
        var shown = await tools.Show(Token);
        Assert.Contains("Sketch: 2 lines, 2 arcs, 1 point; 12 constraints, 2 dimensions", shown);
        Assert.Contains("2.nodes.1 top [yours, not yet looked over]: Line: (-25, 8) to (25, 8) -> 60 mm long", shown);
        Assert.Contains("Coincident: top.end, right.end -> holds", shown);
    }

    [Fact]
    public async Task A_number_can_be_an_expression_and_a_sketchs_dimension_too()
    {
        var (w, tools) = Empty();
        await tools.Add("value.number", Args(("value", "60 mm")), name: "length", cancellationToken: Token);
        await tools.Add("value.number", Args(("value", "2 mm")), name: "wall", cancellationToken: Token);
        var inner = await tools.Add("value.number", Args(("value", "length - 2 * wall")), name: "inner", cancellationToken: Token);
        Assert.Contains("Number: length − 2 × wall -> 56 mm", inner);
        var box = await tools.Add("Box", Args(("length", "inner"), ("width", "@inner / 2"), ("height", "wall + 2")), cancellationToken: Token);
        Assert.Contains("Box: inner × (inner ÷ 2) × (wall + 2 mm)", box); // as the graph reads it, a sum bracketed, the bare 2 given the document's unit
        Assert.Equal(56 * 28 * 4, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part.Volume, 6);
        await Assert.ThrowsAsync<AssistException>(() => tools.Add("Box", Args(("length", "inner +")), cancellationToken: Token));

        // A sketch's dimension, an expression of numbers above it.
        await tools.Add("Rectangle", name: "plate", cancellationToken: Token);
        await tools.Set("plate.width", Args(("value", "inner / 2")), Token);
        Assert.Equal(28 * 20, Assert.IsType<SketchValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Sketch.Area, 6);
        Assert.Contains("width: length bottom = inner ÷ 2", await tools.Sketch("plate", Token));
    }

    [Fact]
    public async Task A_yes_or_no_is_an_expression_too()
    {
        var (w, tools) = Empty();
        await tools.Add("value.number", Args(("kind", "number"), ("value", "4")), name: "count", cancellationToken: Token);
        var test = await tools.Add("Yes or no", Args(("value", "count >= 3 and not (count = 5)")), name: "enough", cancellationToken: Token);
        Assert.Contains("count ≥ 3 and not (count = 5) -> true", test);
        Assert.Equal(new BooleanValue(true), w.ResultOf(w.State.Graph.Nodes[^1].Id));
        await Assert.ThrowsAsync<AssistException>(() => tools.Set("enough", Args(("value", "count >")), Token));
    }

    [Fact]
    public async Task An_extrusion_joins_the_solid_its_given_faces_came_from_and_cuts_when_asked()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("Sphere", Args(("diameter", "6 mm")), cancellationToken: Token);

        // Faces of the plate, given: the target follows them, not the sphere above that a new node would have guessed.
        var joined = await tools.Add("op.extrude", Args(("profile", "faces(@plate: .GroupBy(Axis.Z).Last())"), ("distance", "4 mm")), cancellationToken: Token);
        Assert.Contains("joined to plate", joined);
        Assert.Equal(30 * 20 * 14, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part.Volume, 6);

        var cut = await tools.Add("op.extrude", Args(("profile", "faces(@plate: .GroupBy(Axis.Z).Last())"), ("distance", "4 mm"), ("result", "Cut")),
                                  cancellationToken: Token);
        Assert.Contains("cut from plate", cut);
        Assert.Equal(30 * 20 * 6, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part.Volume, 6);

        var kept = await tools.Add("op.extrude", Args(("profile", "faces(@plate: .GroupBy(Axis.Z).Last())"), ("distance", "4 mm"), ("result", "New solid")),
                                   cancellationToken: Token);
        Assert.Equal(30 * 20 * 4, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part.Volume, 6);
        Assert.Contains("target: not used", await tools.Describe(w.State.Graph.Nodes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), Token));
        Assert.DoesNotContain("joined", kept);
    }

    [Theory]
    [InlineData("to-depth")]
    [InlineData("To a depth")]
    [InlineData("to a DEPTH")]
    public async Task A_choice_is_read_by_its_key_or_its_name_and_written_by_its_name(string given)
    {
        // The file keeps the key (D15 of docs/format-4.md); an assistant may give either, and reads the name back.
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("op.hole", Args(("extent", given), ("depth", "3 mm")), cancellationToken: Token);
        var hole = w.State.Graph.Nodes[^1];
        Assert.Equal(new ChoiceValue("to-depth"), Assert.IsType<Literal>(hole.Arguments["extent"]).Value);

        var described = await tools.Describe("2", Token);
        Assert.Contains("extent = To a depth", described);
        Assert.Contains("one of Through, To a depth", described);
        Assert.DoesNotContain("to-depth", described);
        Assert.Contains("\"choice\": \"to-depth\"", GraphFile.Write(w.State.Graph));
    }

    [Fact]
    public void A_function_with_two_inputs_of_one_name_is_refused()
    {
        // A file holding one is refused on opening (review of #149), so the tools don't make one.
        var (w, tools) = Empty();
        var e = Assert.Throws<AssistException>(() => tools.NewFunction("Peg", ["size:length", "size:number"]));
        Assert.Equal("Two inputs are called \"size\"; each needs a name of its own.", e.Message);
        Assert.Empty(w.State.Graph.Functions);
    }

    [Fact]
    public async Task A_graph_that_would_be_refused_on_opening_isnt_saved_and_the_file_is_left_as_it_was()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-save-").FullName;
        try
        {
            var path = Path.Combine(folder, "part.swarf");
            var good = Graph.Of(Node.Create("part.box", 1));
            await GraphFiles.Save(path, good, Token);
            var before = await File.ReadAllTextAsync(path, Token);

            // A node of an operation this Swarf hasn't got: only a fault in Swarf could make one.
            var bad = Graph.Of(Node.Create("part.gear", 1));
            var e = await Assert.ThrowsAsync<GraphFileException>(() => GraphFiles.Save(path, bad, Token));
            Assert.Contains("node 1: unknown operation \"part.gear\".", e.Message);
            Assert.Equal(before, await File.ReadAllTextAsync(path, Token));
            Assert.Equal(["part.swarf"], Directory.EnumerateFiles(folder).Select(Path.GetFileName));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task A_choice_that_is_neither_a_key_nor_a_name_is_refused_listing_the_names()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "30 mm"), ("width", "20 mm"), ("height", "10 mm")), cancellationToken: Token);
        var e = await Assert.ThrowsAsync<AssistException>(() => tools.Add("op.split", Args(("keep", "W")), cancellationToken: Token));
        Assert.Equal("Keep is one of Top, Bottom, Both, or a Choice node, as @screw; not \"W\".", e.Message);
        Assert.Single(w.State.Graph.Nodes);
    }

    [Fact]
    public async Task Planes_and_axes_are_read_and_written_as_XY_plus_a_distance_Z_or_a_selector()
    {
        // D10, D19: a standard plane, one moved along its normal, a flat face; a standard axis, a round face's.
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "20 mm"), ("width", "20 mm"), ("height", "20 mm"), ("align", "centre")), name: "block", cancellationToken: Token);
        await tools.Add("op.split", Args(("plane", "XY + 5 mm"), ("keep", "Top")), name: "lid", cancellationToken: Token);
        Assert.Equal(20 * 20 * 5, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part.Volume, 6);
        Assert.Contains("plane = XY + 5 mm", await tools.Describe("lid", Token));

        await tools.Add("op.split", Args(("shape", "@block"), ("plane", "XZ - 2 mm"), ("keep", "Top")), cancellationToken: Token);
        // XZ's normal is −Y, as Kerf's: 2 mm back is y = +2, and the top, the side it faces, is y from −10 to 2.
        Assert.Equal(20 * 20 * 12, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part.Volume, 6);

        await tools.Add("op.mirror", Args(("shape", "@block"), ("plane", "faces(@block: .GroupBy(Axis.X).Last())")), name: "doubled", cancellationToken: Token);
        var doubled = Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part;
        Assert.Equal(30, doubled.Bounds().Value.Maximum.X, 6);

        await tools.Add("op.rotate", Args(("shape", "@block"), ("axis", "y"), ("angle", "90°")), name: "turned", cancellationToken: Token);
        Assert.Contains("axis = Y", await tools.Describe("turned", Token));

        var e = await Assert.ThrowsAsync<AssistException>(() => tools.Add("op.mirror", Args(("plane", "AB")), cancellationToken: Token));
        Assert.StartsWith("Plane takes a plane: XY, XZ or YZ", e.Message);
        e = await Assert.ThrowsAsync<AssistException>(() => tools.Add("op.rotate", Args(("axis", "Z + 5 mm")), cancellationToken: Token));
        Assert.StartsWith("Axis takes an axis", e.Message);
    }

    [Fact]
    public async Task A_hole_drills_the_solid_its_given_points_are_placed_on()
    {
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "40 mm"), ("width", "20 mm"), ("height", "5 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("sketch.drawn", Args(("drawing", "\"point a (-10, 0)\npoint b (10, 0)\nfix a\nfix b\"")), name: "points", cancellationToken: Token);
        await tools.Add("sketch.place", Args(("plane", "faces(@plate: .GroupBy(Axis.Z).Last())")), name: "placed", cancellationToken: Token);
        await tools.Add("Sphere", Args(("diameter", "6 mm")), cancellationToken: Token);

        // The placed points, given: the solid follows them, not the sphere above that a new node would have guessed.
        await tools.Add("op.hole", Args(("at", "@placed"), ("size", "m4")), cancellationToken: Token);
        Assert.Equal(40 * 20 * 5 - 2 * Math.PI * 2.25 * 2.25 * 5, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part.Volume, 6);
        // M4, written as Swarf's table has it, was copied into the document's table when given (D18 of docs/format-4.md).
        Assert.NotNull(w.State.Graph.Row(Core.Graphs.TableKind.Screws, "M4"));
        Assert.Null(w.State.Graph.Row(Core.Graphs.TableKind.Screws, "M3"));
    }

    [Fact]
    public async Task A_holes_old_inputs_are_refused_naming_what_they_are_now()
    {
        var (_, tools) = Empty();
        await tools.Add("Box", cancellationToken: Token);
        var e = await Assert.ThrowsAsync<AssistException>(() => tools.Add("op.hole", Args(("sketch", "above")), cancellationToken: Token));
        Assert.Contains("sketch is now at", e.Message);
        e = await Assert.ThrowsAsync<AssistException>(() => tools.Add("op.hole", Args(("shape", "above")), cancellationToken: Token));
        Assert.Contains("shape is now target", e.Message);
    }

    [Fact]
    public async Task A_Choice_node_drives_a_holes_size_and_a_parameter_offers_it()
    {
        // countersunk M5 driven by a Choice node, made a parameter: the rows it offers are copied in as it is wired (D18),
        // and changing the choice changes the hole.
        var (w, tools) = Empty();
        await tools.Add("Box", Args(("length", "40 mm"), ("width", "20 mm"), ("height", "5 mm")), name: "plate", cancellationToken: Token);
        await tools.Add("value.choice", Args(("value", "M3 of M3, M5")), name: "screw", cancellationToken: Token);
        await tools.MakeParameter("screw", true, Token);
        await tools.Add("op.hole", Args(("at", "(0 mm, 0 mm, 5 mm)"), ("target", "@plate"), ("size", "@screw")), cancellationToken: Token);
        Assert.NotNull(w.State.Graph.Row(Core.Graphs.TableKind.Screws, "M3"));
        Assert.NotNull(w.State.Graph.Row(Core.Graphs.TableKind.Screws, "M5"));
        Assert.Equal(40 * 20 * 5 - Math.PI * 1.7 * 1.7 * 5, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part.Volume, 6);

        await tools.Set("screw", Args(("value", "M5")), Token);
        Assert.Equal(40 * 20 * 5 - Math.PI * 2.75 * 2.75 * 5, Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id)).Part.Volume, 6);

        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Set("screw", Args(("value", "M4")), Token));
        Assert.Contains("\"M4\" isn't one of its options (M3, M5)", refused.Message);

        // One rule for keys (D15, D18): typed in any case, a key offered already is written as it is spelled; stored and
        // compared exactly. m5 is M5, and m3 of m3, m4 is M3 of M3, M4, so no row for "m3" is asked for.
        await tools.Set("screw", Args(("value", "m5")), Token);
        Assert.Equal("M5", ((ChoiceValue)((Literal)w.State.Graph.Nodes.First(n => n.Name == "screw").Arguments["value"]).Value).Choice);
        await tools.Set("screw", Args(("value", "m3 of m3, m4")), Token);
        var held = (ChoiceValue)((Literal)w.State.Graph.Nodes.First(n => n.Name == "screw").Arguments["value"]).Value;
        Assert.Equal("M3", held.Choice);
        Assert.Equal(["M3", "M4"], held.Of!);
        Assert.IsType<PartValue>(w.ResultOf(w.State.Graph.Nodes[^1].Id));

        // A row's key and an option alike: no comma, no " of ".
        Assert.Contains("it has a comma in it", Assert.Throws<AssistException>(() => tools.Table("M3,5", new Dictionary<string, string> { ["clearance"] = "3.9 mm" })).Message);
    }

    [Fact]
    public async Task The_settings_and_the_table_tools_say_what_the_document_holds_and_change_it()
    {
        var (w, tools) = Empty();
        Assert.Contains("a tolerance of 0.01 mm", tools.Settings());
        Assert.Contains("a tolerance of 0.05 mm", tools.Settings(tolerance: "0.05 mm"));
        Assert.Equal(0.05, w.State.Graph.Settings.Export.Millimetres);
        Assert.Throws<AssistException>(() => tools.Settings(angle: "120°"));

        Assert.Contains("has no rows", tools.Table());
        var said = tools.Table("M3", new Dictionary<string, string> { ["clearance"] = "3.5 mm" });
        Assert.Contains("M3: clearance 3.5 mm", said);
        Assert.Equal(3.5, w.State.Graph.Row(Core.Graphs.TableKind.Screws, "M3")!.Number("clearance"));
        Assert.StartsWith("edited; was ISO 273 medium clearance;", w.State.Graph.Row(Core.Graphs.TableKind.Screws, "M3")!.Source);
        var unknown = Assert.Throws<AssistException>(() => tools.Table("M7", new Dictionary<string, string> { ["clearance"] = "7.6 mm" }));
        Assert.Contains("every figure is needed", unknown.Message);

        // What the no-row error tells an assistant to do: the size alone adds Swarf's row.
        tools.Table("M5");
        Assert.Equal(Core.Graphs.TableLibrary.Swarf.Row(Core.Graphs.TableKind.Screws, "M5"), w.State.Graph.Row(Core.Graphs.TableKind.Screws, "M5"));

        // 34 typed for 3.4: set, as asked, and the reply warns.
        Assert.Contains("Warning: M3's counterbore, 6.5 mm, isn't wider than its clearance hole, 34 mm.",
                        tools.Table("M3", new Dictionary<string, string> { ["clearance"] = "34 mm" }));
    }

    [Fact]
    public async Task A_size_given_to_a_calls_input_that_reaches_a_Hole_is_a_size_and_copies_its_row_in()
    {
        // drill(shape, size): a Hole into the shape, sized by the input. Given m5, in any case, the call's size is M5, as
        // the Hole's own would be, and M5's row is copied in (D18).
        var registry = Core.Operations.Registry.Default;
        Node N(string op, params (string, Argument)[] a) => Node.Create(op, registry.Find(op)?.Version ?? 1, a);
        var mm = (double x) => new Literal(new NumberValue(x, Dimension.Length));
        var hole = N("op.hole", ("at", Core.Operations.Literals.Vector(0, 0, 5)), ("target", new Input("shape")), ("size", new Input("size")));
        var function = new Function("fn.drill", "drill", [new FunctionInput("shape", ValueKind.Part), new FunctionInput("size", ValueKind.Choice)], [hole]);
        var plate = N("part.box", ("length", mm(40)), ("width", mm(20)), ("height", mm(10))).WithName("plate");
        var call = N("fn.drill", ("shape", new NodeReference(plate.Id))).WithName("drilled");
        var w = new FileWorkspace(Graph.Of(plate, call) with { Functions = [function] });
        var tools = new AssistantTools(w);
        await tools.Set("drilled", Args(("size", "m5")), Token);
        Assert.Equal("M5", ((ChoiceValue)((Literal)w.State.Graph.Nodes[1].Arguments["size"]).Value).Choice);
        Assert.Equal(TableLibrary.Swarf.Row(TableKind.Screws, "M5"), w.State.Graph.Row(TableKind.Screws, "M5"));
    }
}
