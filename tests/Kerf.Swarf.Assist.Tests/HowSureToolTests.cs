using Kerf.Swarf.Cli;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// How sure a figure is, as the command line and the assistants are told it, and an export with proof (step 28): the same words by every way,
/// never more than Kerf says, and a file asked to be proved isn't written where it can't be.
/// </summary>
public sealed class HowSureToolTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-sure-").FullName;

    private string Data => Path.Combine(_folder, "data");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string File(string name) => Path.Combine(_folder, name);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // plate, a box; drilled, a hole cut through it; rounded, its upright edges filleted.
    private async Task<string> Model(bool rounded = false)
    {
        var path = File(rounded ? "rounded.swarf" : "drilled.swarf");
        await Program.Run(["new", path], Data);
        await Program.Run(["add", path, "Box", "length=40 mm", "width=20 mm", "height=5 mm", "--name", "plate"], Data);
        await Program.Run(["add", path, "Cylinder", "diameter=6 mm", "height=30 mm", "--name", "drill"], Data);
        await Program.Run(["add", path, "op.cut", "target=@plate", "tool=@drill", "--name", "drilled"], Data);
        if (rounded)
        {
            await Program.Run(["add", path, "op.fillet", "edges=edges(@drilled: .ParallelTo(Axis.Z))", "radius=2 mm", "--name", "rounded"], Data);
        }

        return path;
    }

    private static async Task<AppState> Worked(string path)
    {
        var graph = GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token));
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, await new Evaluator().Evaluate(graph, Token), evaluating: false);
    }

    private static NodeId Named(AppState s, string name) => s.Graph.AllNodes().Single(n => n.Name == name).Id;

    [Fact]
    public async Task Describe_says_what_Kerf_said_as_it_was_made_and_how_sure_checks_it_closely()
    {
        var path = await Model();
        Assert.Contains("How sure: Exact: nothing in the shape was fitted or measured.", await Program.Run(["describe", path, "plate"], Data), StringComparison.Ordinal);
        Assert.Contains("How sure: Measured, not proved: Kerf measured the shape closely as it was made, in drilled,", await Program.Run(["describe", path, "drilled"], Data), StringComparison.Ordinal);
        var said = await Program.Run(["how-sure", path, "drilled"], Data);
        Assert.StartsWith("drilled: Proved: Kerf has shown that every edge lies on its faces, to within ", said, StringComparison.Ordinal);
        var tools = new AssistantTools(new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token))));
        Assert.Equal(said.TrimEnd(), (await tools.HowSure("drilled", Token)).TrimEnd());
    }

    [Fact]
    public async Task The_step_that_leaves_it_not_known_is_named_and_one_before_it_is_not()
    {
        var s = await Worked(await Model(rounded: true));
        Assert.Equal(["rounded"], Sure.Because(s, Named(s, "rounded"), Sureness.NotKnown));
        Assert.Equal(["drilled"], Sure.Because(s, Named(s, "drilled"), Sureness.Measured));
        Assert.Empty(Sure.Because(s, Named(s, "plate"), Sureness.Exact));
        Assert.StartsWith("Not known: Kerf doesn't say how true a shape rounded makes is.", Sure.Said(s, Named(s, "rounded")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_drawn_sketchs_solid_names_the_sketch_and_says_what_a_close_check_proves_of_its_edges()
    {
        // Kerf states nothing of the faces it finds in drawn curves, so nothing made from one is said to be surer than it says.
        var plate = Core.Sketching.SketchNodes.WithText(Node.Create(Flow.Sketch, Registry.Default.Find(Flow.Sketch)!.Version, []).WithName("outline"),
            "line a (0, 0) (10, 0)\nline b (10, 0) (10, 5)\nline c (10, 5) (0, 5)\nline d (0, 5) (0, 0)\n" +
            "coincident a.end b.start\ncoincident b.end c.start\ncoincident c.end d.start\ncoincident d.end a.start").Sketch!;
        var graph = Graph.Of(plate, Node.Create("op.extrude", Registry.Default.Find("op.extrude")!.Version,
            [("profile", new NodeReference(plate.Id)), ("distance", new Literal(new Core.Values.NumberValue(3, Core.Values.Dimension.Length)))]).WithName("block"));
        var tools = new AssistantTools(new FileWorkspace(graph));
        var described = await tools.Describe("block", Token);
        Assert.Contains("How sure: Not known: Kerf doesn't say how true a shape outline makes is.", described, StringComparison.Ordinal);
        Assert.Contains("150 mm³", described, StringComparison.Ordinal);
        Assert.Contains("its edges are proved to lie on their faces", await tools.HowSure("block", Token), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ShapeFormat.Step)]
    [InlineData(ShapeFormat.Brep)]
    [InlineData(ShapeFormat.Stl)]
    [InlineData(ShapeFormat.ThreeMf)]
    [InlineData(ShapeFormat.Gltf)]
    public async Task An_export_that_asks_for_proof_writes_the_same_file_and_says_it_is_proved(ShapeFormat format)
    {
        var s = await Worked(await Model());
        var plain = Exports.Write(s, format, cancellationToken: Token);
        Assert.DoesNotContain(plain.Noted.Concat(plain.Warnings), n => n.Code.StartsWith("swarf.export-pro", StringComparison.Ordinal) || n.Code == "swarf.export-not-proved");
        var proved = Exports.Write(s, format, cancellationToken: Token, proof: Proof.Required);
        Assert.Equal(plain.Data, proved.Data);
        var said = Assert.Single(proved.Noted, n => n.Code == "swarf.export-proved");
        Assert.Contains("every edge lies on its faces", said.Message, StringComparison.Ordinal);
        // Of a mesh, what is proved is the model, never the triangles.
        Assert.Equal(ShapeExport.IsMesh(format), said.Message.Contains("That is of the model: the file's triangles", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(ShapeFormat.Step)]
    [InlineData(ShapeFormat.Stl)]
    public async Task One_that_cannot_be_proved_is_refused_or_written_and_said(ShapeFormat format)
    {
        var s = await Worked(await Model(rounded: true));
        var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(s, format, cancellationToken: Token, proof: Proof.Required));
        Assert.Equal("swarf.export-not-proved", refused.Code);
        Assert.Contains("nothing was written", refused.Message, StringComparison.Ordinal);
        Assert.Contains("rounded", refused.Message, StringComparison.Ordinal);
        var written = Exports.Write(s, format, cancellationToken: Token, proof: Proof.Said);
        Assert.Equal(Exports.Write(s, format, cancellationToken: Token).Data, written.Data);
        Assert.Contains(written.Warnings, n => n.Code == "swarf.export-not-proved");
        Assert.DoesNotContain(written.Noted, n => n.Code == "swarf.export-proved");
    }

    [Fact]
    public async Task The_command_line_and_an_assistant_ask_for_proof_in_the_same_words()
    {
        var path = await Model(rounded: true);
        var refused = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["export", path, "step", "--proof", "require", "--out", File("a.step")], Data));
        Assert.Contains("(swarf.export-not-proved)", refused.Message, StringComparison.Ordinal);
        Assert.False(System.IO.File.Exists(File("a.step")));
        var tools = new AssistantTools(new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token))));
        Assert.Equal(refused.Message, (await Assert.ThrowsAsync<AssistException>(() => tools.Export("step", File("a.step"), cancellationToken: Token, proof: "require"))).Message);

        var said = await Program.Run(["export", path, "step", "--proof", "say", "--out", File("b.step")], Data);
        Assert.Contains("Written, though it isn't proved.", said, StringComparison.Ordinal);
        Assert.True(System.IO.File.Exists(File("b.step")));

        var wrong = await Assert.ThrowsAsync<AssistException>(() => tools.Export("step", File("c.step"), cancellationToken: Token, proof: "yes"));
        Assert.Contains("proof is say", wrong.Message, StringComparison.Ordinal);
        Assert.False(System.IO.File.Exists(File("c.step")));
    }

    [Fact]
    public async Task A_drawing_has_nothing_to_prove_and_says_so()
    {
        var s = await Worked(await Model());
        var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(s, ShapeFormat.Svg, Named(s, "plate"), face: 5, cancellationToken: Token, proof: Proof.Said));
        Assert.Equal("swarf.export-proof-of-drawing", refused.Code);
    }

    [Fact]
    public async Task An_export_stopped_as_it_checks_writes_nothing()
    {
        var s = await Worked(await Model());
        Assert.ThrowsAny<OperationCanceledException>(() => Exports.Write(s, ShapeFormat.Step, cancellationToken: new CancellationToken(true), proof: Proof.Said));
    }

    [Fact]
    public async Task A_node_with_no_shape_says_there_is_nothing_to_check()
    {
        var path = File("number.swarf");
        await Program.Run(["new", path], Data);
        await Program.Run(["add", path, "Number", "value=10 mm", "--name", "amount"], Data);
        var said = await Program.Run(["how-sure", path, "amount"], Data);
        Assert.Contains("has no solid, sketch, surface or curve to check", said, StringComparison.Ordinal);
    }

    private static NodeReference To(Node node) => new(node.Id);

    private static Argument Mm(double x) => new Literal(new Core.Values.NumberValue(x, Core.Values.Dimension.Length));

    private static Node New(string operation, string name, params (string, Argument)[] arguments) =>
        Node.Create(operation, Registry.Default.Find(operation)!.Version, arguments).WithName(name);

    private static Node Box(string name) => New("part.box", name, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));

    private static Node Moved(string name, Node shape, double by, bool off = false) =>
        New("op.move", name, ("shape", To(shape)), ("by", Literals.Vector(by, 0, 0))) with { Suppressed = off };

    private static Node Rounded(string name, Node of, bool off = false) =>
        New("op.fillet", name, ("edges", new Selector(Core.Selection.Selects.Edges, To(of), Core.Selection.SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(1))) with { Suppressed = off };

    private static Node Listed(string name, params Node[] items) => New("value.list", name).WithBlocks(Block.Of("items", items));

    // A mesh from a file, as the maker imports one.
    private static async Task<Node> Scan() =>
        GraphFile.Read(await System.IO.File.ReadAllBytesAsync(Path.Combine(Files, "imports", "stl-box-made-a-solid.swarf"), Token)).Nodes[0].WithName("scan");

    private static string Files
    {
        get
        {
            var folder = AppContext.BaseDirectory;
            while (!Directory.Exists(Path.Combine(folder, "tests", "files", "4")))
            {
                folder = Path.GetDirectoryName(folder) ?? throw new DirectoryNotFoundException("tests/files/4");
            }

            return Path.Combine(folder, "tests", "files", "4");
        }
    }

    private static async Task<AppState> Worked(Graph graph) =>
        Commands.WithResults(AppState.Empty with { Graph = graph }, graph, await new Evaluator().Evaluate(graph, Token), evaluating: false);

    private static AssistantTools Tools(Graph graph) => new(new FileWorkspace(graph));

    [Fact]
    public async Task A_suppressed_item_of_a_list_is_as_unproved_as_what_it_hands_on()
    {
        var box = Box("box");
        var rounded = Rounded("rounded", box);
        var list = Listed("both", Moved("beside", box, 50), Moved("off", rounded, 100, off: true));
        var s = await Worked(Graph.Of(box, rounded, list));
        var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(s, ShapeFormat.Step, list.Id, cancellationToken: Token, proof: Proof.Required));
        Assert.Equal("swarf.export-not-proved", refused.Code);
        Assert.Contains("rounded", refused.Message, StringComparison.Ordinal);
        Assert.Contains(Exports.Write(s, ShapeFormat.Step, list.Id, cancellationToken: Token, proof: Proof.Said).Warnings, n => n.Code == "swarf.export-not-proved");
    }

    [Fact]
    public async Task So_is_a_suppressed_step_handing_on_a_mesh()
    {
        var (scan, box) = (await Scan(), Box("box"));
        var list = Listed("both", Moved("beside", box, 200), Moved("off", scan, 100, off: true));
        var s = await Worked(Graph.Of(scan, box, list));
        var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(s, ShapeFormat.ThreeMf, list.Id, cancellationToken: Token, proof: Proof.Required));
        Assert.Equal("swarf.export-not-proved", refused.Code);
        Assert.Contains("an imported mesh", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_model_that_ends_in_a_suppressed_step_is_what_that_hands_on()
    {
        var box = Box("box");
        var graph = Graph.Of(box, Rounded("rounded", box, off: true));
        var s = await Worked(graph);
        var written = Exports.Write(s, ShapeFormat.Step, cancellationToken: Token, proof: Proof.Required);
        Assert.Contains("Exact:", Assert.Single(written.Noted, n => n.Code == "swarf.export-proved").Message, StringComparison.Ordinal);
        Assert.Equal("rounded: Exact: nothing in the shape was fitted or measured.", await Tools(graph).HowSure("rounded", Token));
        Assert.Contains("How sure: Exact:", await Tools(graph).Describe("rounded", Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Figures_with_an_imported_mesh_among_them_are_never_exact_and_every_place_says_so()
    {
        var (scan, box) = (await Scan(), Box("block"));
        Node Part(string name, Node shape, double x) => New("asm.part", name, ("shape", To(shape)), ("offset", Literals.Vector(x, 0, 0)));
        var whole = New("asm.assembly", "whole").WithBlocks(Block.Of("nodes", [Part("a", scan, 0), Part("b", box, 200)]));
        var graph = Graph.Of(scan, box, whole);
        var s = await Worked(graph);
        const string said = "Not known: it holds an imported mesh, whose triangles are all there is of it. Of the rest: Exact: nothing in the shape was fitted or measured.";
        // The file's mesh has a warning of its own too, which is said after.
        Assert.Equal($"{said} There is a warning on scan: read it before trusting any figure.", Sure.Said(s, whole.Id));
        Assert.Contains(said, await Tools(graph).Describe("whole", Token), StringComparison.Ordinal);
        Assert.Contains(said, await Tools(graph).HowSure("whole", Token), StringComparison.Ordinal);
        Assert.Equal(said, HowSure.Of(Sure.Figured(s, whole.Id, Shown.WholeOf(s, whole.Id)!.Shape))!.Said()); // Measure, of what the view shows
        Assert.Contains(said, Assert.Throws<ShapeExportException>(() => Exports.Write(s, ShapeFormat.ThreeMf, whole.Id, cancellationToken: Token, proof: Proof.Required)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_is_measured_on_several_shapes_shown_together_is_as_sure_as_the_node_is()
    {
        var box = Box("box");
        var list = Listed("boxes", Moved("one", box, 50), Moved("two", box, 100));
        var s = await Worked(Graph.Of(box, list));
        Assert.Equal(Sureness.Exact, Sure.Of(s, list.Id)!.Class);
        Assert.Equal(Sureness.Exact, HowSure.Of(Sure.Figured(s, list.Id, Shown.WholeOf(s, list.Id)!.Shape))!.Class);
    }

    [Fact]
    public async Task A_warning_on_a_step_is_named_and_one_on_a_step_that_no_longer_feeds_it_is_not()
    {
        // The fillet's selection remembers nothing, which its node warns of.
        var box = Box("box");
        var rounded = Rounded("rounded", box);
        var last = Moved("last", rounded, 5);
        var s = await Worked(Graph.Of(box, rounded, last));
        Assert.NotEmpty(s.ResultOf(rounded.Id)!.Warnings);
        Assert.Equal(["rounded"], Sure.Warned(s, last.Id));
        var said = Sure.Said(s, last.Id)!;
        Assert.DoesNotContain("no sign that anything is wrong", said, StringComparison.Ordinal);
        Assert.Contains("There is a warning on rounded", said, StringComparison.Ordinal);

        // The tool of a cut that is off is no part of what it hands on.
        var cut = New("op.cut", "cut", ("target", To(box)), ("tool", To(rounded))) with { Suppressed = true };
        var after = Moved("after", cut, 5);
        s = await Worked(Graph.Of(box, rounded, cut, after));
        Assert.Empty(Sure.Warned(s, cut.Id));
        Assert.Empty(Sure.Warned(s, after.Id));
        Assert.Equal(Sureness.Exact, Sure.Of(s, after.Id)!.Class);
    }

    [Fact]
    public async Task The_command_line_exits_with_a_code_for_what_a_check_finds()
    {
        var path = await Model();
        Assert.Equal(0, (await Program.RunToEnd(["how-sure", path, "drilled"], Data)).Exit);
        await Program.Run(["add", path, "op.fillet", "edges=edges(@drilled: .ParallelTo(Axis.Z))", "radius=900 mm", "--name", "failing"], Data);
        var (failed, none) = await Program.RunToEnd(["how-sure", path, "failing"], Data);
        Assert.Equal(Program.NoAnswer, none);
        Assert.Contains("it failed", failed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_check_that_finds_a_fault_or_gives_no_answer_is_told_apart_from_one_that_answers()
    {
        var box = Box("box");
        var workspace = new FileWorkspace(Graph.Of(box));
        var tools = new AssistantTools(workspace);
        Assert.Equal(CheckedAs.Answered, (await tools.SureOf("box", Token)).Came);
        var shape = Assert.Single(Sure.Figured(workspace.State, box.Id).Shapes);
        CloseChecks.Keep(shape, new Checked(shape.Assurance, [Kerf.Diagnostic.Warning(Kerf.Modeling.ModelingDiagnostics.AssuranceInvalid, "Kerf's words.")]));
        var (said, came) = await tools.SureOf("box", Token);
        Assert.Equal(CheckedAs.Wrong, came);
        Assert.Contains("WRONG:", said, StringComparison.Ordinal);
        Assert.DoesNotContain("no sign that anything is wrong", said, StringComparison.Ordinal);
        CloseChecks.Keep(shape, new Checked(null, [], "Kerf: it couldn't."));
        Assert.Equal(CheckedAs.NotFinished, (await tools.SureOf("box", Token)).Came);
    }
}
