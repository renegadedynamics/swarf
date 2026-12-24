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
}
