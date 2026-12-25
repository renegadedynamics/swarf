using Kerf.Modeling;
using Kerf.Swarf.Cli;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.State;
using Xunit;
using Kerf.Topology;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// <c>swarf export</c> and the assistants' <c>export</c> tool: the same choices and words as the app's export, and the
/// same bytes for the same file.
/// </summary>
public sealed class ExportCommandTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-export-").FullName;

    private string Data => Path.Combine(_folder, "data");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string File(string name) => Path.Combine(_folder, name);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_app_the_command_line_and_an_assistant_write_the_same_bytes()
    {
        var path = File("bracket.swarf");
        await System.IO.File.WriteAllTextAsync(path, GraphFile.Write(Examples.Bracket()), Token);
        var graph = GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token));
        var results = await new Evaluator().Evaluate(graph, Token);
        // The app's export, of a state with nothing selected, picked or hidden.
        var app = Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
        foreach (var format in new[] { "stl", "3mf", "glb", "step", "brep" })
        {
            var expected = Exports.Write(app, AssistantTools.Format(format)!.Value, cancellationToken: Token).Data;
            var said = await Program.Run(["export", path, format, "--out", File($"cli.{format}")], Data);
            Assert.Contains("Wrote node", said);
            var tool = File($"tool.{format}");
            var replied = await new AssistantTools(new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token)))).Export(format, tool, cancellationToken: Token);
            Assert.Equal(expected, await System.IO.File.ReadAllBytesAsync(File($"cli.{format}"), Token));
            Assert.Equal(expected, await System.IO.File.ReadAllBytesAsync(tool, Token));
            Assert.Equal(said.Replace(File($"cli.{format}"), tool, StringComparison.Ordinal), replied); // the same words too
        }
    }

    // A list of two boxes, a sketch and a helix, turned for printing: the sketch and the helix were lost from the STEP, unsaid.
    [Fact]
    public async Task A_STEP_turned_for_printing_keeps_a_lists_sketch_and_curve_by_every_way()
    {
        static Core.Graphs.Literal Mm(double x) => new(new Core.Values.NumberValue(x, Core.Values.Dimension.Length));
        static Core.Graphs.Node Make(string operation, string name, params (string, Core.Graphs.Argument)[] arguments) =>
            Core.Graphs.Node.Create(operation, Core.Operations.Registry.Default.Find(operation)!.Version, arguments).WithName(name);
        static Core.Graphs.Node Box(string name, double width) => Make("part.box", name, ("length", Mm(10)), ("width", Mm(width)), ("height", Mm(10)));
        static async Task<AppState> Worked(Core.Graphs.Graph graph) =>
            Commands.WithResults(AppState.Empty with { Graph = graph }, graph, await new Evaluator().Evaluate(graph, Token), evaluating: false);

        // 4 mm square about the origin.
        var plate = Core.Sketching.SketchNodes.WithText(Make(Core.Operations.Flow.Sketch, "plate"),
            "line a (-2, -2) (2, -2)\nline b (2, -2) (2, 2)\nline c (2, 2) (-2, 2)\nline d (-2, 2) (-2, -2)\n" +
            "coincident a.end b.start\ncoincident b.end c.start\ncoincident c.end d.start\ncoincident d.end a.start").Sketch!;
        var drawn = await Worked(Core.Graphs.Graph.Of(Make(Core.Operations.Flow.List, "all").WithBlocks(Core.Graphs.Block.Of("items",
            Box("one", 10), Box("two", 20), plate, Make("curve.helix", "wire")))));
        var printed = PrintFace.Printed(drawn)!.Value.Shape;
        var put = PrintFace.PutOnBed(drawn, printed, Enumerable.Range(0, printed.Faces().Count).First(i => printed.Faces()[i].NormalAt().X > 0.99));
        Assert.Null(put.Refusal);
        var path = File("turned.swarf");
        await System.IO.File.WriteAllTextAsync(path, GraphFile.Write(put.Graph), Token);

        var expected = Exports.Write(await Worked(put.Graph), ShapeFormat.Step, cancellationToken: Token);
        Assert.True(expected.Turned);
        var said = await Program.Run(["export", path, "step", "--out", File("cli.step")], Data);
        var replied = await new AssistantTools(new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token)))).Export("step", File("tool.step"), cancellationToken: Token);
        foreach (var (file, words) in new[] { ("cli.step", said), ("tool.step", replied) })
        {
            var data = await System.IO.File.ReadAllBytesAsync(File(file), Token);
            Assert.Equal(expected.Data, data);
            var read = Kerf.Modeling.Importers.ImportStep(new MemoryStream(data), cancellationToken: Token).Value;
            Assert.Equal((2, 13, 29), (read.Solids().Count, read.Faces().Count, read.Edges().Count));
            Assert.Equal(5, Assert.Single(read.Faces(), f => Math.Abs(f.Area - 16) < 1e-6).Center().Z, 6); // turned with the boxes
            Assert.Contains("Wire, a curve, reaches 3 mm below the bed", words, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_3MF_made_solid_names_its_bodies_from_the_file_the_same_by_every_way_and_by_Core()
    {
        // Two named boxes by Swarf's own 3MF, imported and made solid in a node named "kept".
        var pair = new Kerf.Modeling.Part([new Kerf.Modeling.Box(10, 10, 10).Shape,
                                           (Placement.At(new Kerf.Geometry.Point3D(20, 0, 0)) * new Kerf.Modeling.Box(5, 5, 5)).Shape]);
        var threeMf = ShapeExport.Write(new ExportTarget(new("p"), "p", pair, [new("lid", pair.Solids()[0]), new("base", pair.Solids()[1])]), ShapeFormat.ThreeMf, Core.Values.ExportSettings.Default, cancellationToken: Token).Data;
        var mesh = Core.Graphs.Node.Create(Core.Operations.BuiltIn.ImportMeshId, 1, [("file", new Core.Graphs.Literal(Core.Imports.ImportFiles.Embedded("pair.3mf", threeMf)))]);
        var solid = Core.Graphs.Node.Create(Core.Operations.BuiltIn.MeshSolidId, 1, [("mesh", new Core.Graphs.NodeReference(mesh.Id))]).WithName("kept");
        var graph = Core.Graphs.Graph.Of(mesh, solid);
        var path = File("pair.swarf");
        await System.IO.File.WriteAllTextAsync(path, GraphFile.Write(graph), Token);
        var results = await new Evaluator().Evaluate(graph, Token);
        var app = Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
        var expected = Exports.Write(app, ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal(["kept, lid", "kept, base"], expected.BodyNames);
        await Program.Run(["export", path, "3mf", "--out", File("cli.3mf")], Data);
        var tool = File("tool.3mf");
        await new AssistantTools(new FileWorkspace(GraphFile.Read(await System.IO.File.ReadAllBytesAsync(path, Token)))).Export("3mf", tool, cancellationToken: Token);
        Assert.Equal(expected.Data, await System.IO.File.ReadAllBytesAsync(File("cli.3mf"), Token));
        Assert.Equal(expected.Data, await System.IO.File.ReadAllBytesAsync(tool, Token));
        // Core's own export of the graph names them by the same rule.
        Assert.Equal(expected.BodyNames, ShapeExport.Write(graph, results, ShapeFormat.ThreeMf, Token).BodyNames);
    }

    [Fact]
    public async Task A_sketch_is_exported_as_SVG_and_DXF_and_a_refusal_carries_its_code()
    {
        var graph = File("plate.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=40 mm", "width=20 mm", "height=5 mm", "--name", "plate"], Data);
        var refused = await Assert.ThrowsAsync<AssistException>(() => Program.Run(["export", graph, "svg", "--out", File("plate.svg")], Data));
        Assert.Contains("(swarf.export-not-a-sketch)", refused.Message);

        // Face 5 of a box is its top: written as its outline, a rectangle at true size.
        var said = await Program.Run(["export", graph, "dxf", "--face", "5", "--out", File("top.dxf")], Data);
        Assert.Contains("DXF outline", said);
        var dxf = await System.IO.File.ReadAllTextAsync(File("top.dxf"), Token);
        Assert.Equal(4, dxf.Split('\n').Count(l => l.TrimEnd('\r') == "LINE"));

        var usage = await Assert.ThrowsAsync<UsageException>(() => Program.Run(["export", graph, "obj", "--out", File("x.obj")], Data));
        Assert.Contains("svg, dxf or csv", usage.Message);
    }

    [Fact]
    public async Task A_tolerance_set_from_the_command_line_makes_a_finer_mesh_and_is_said()
    {
        var graph = File("pin.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Cylinder", "diameter=20 mm", "height=10 mm"], Data);
        var coarse = await Program.Run(["settings", graph, "tolerance=0.05mm"], Data);
        Assert.Contains("0.05 mm", coarse);
        await Program.Run(["export", graph, "stl", "--out", File("coarse.stl")], Data);
        await Program.Run(["settings", graph, "tolerance=0.01mm"], Data);
        var fine = await Program.Run(["export", graph, "stl", "--out", File("fine.stl")], Data);
        Assert.Contains("to 0.01 mm", fine);
        Assert.True(new FileInfo(File("fine.stl")).Length > new FileInfo(File("coarse.stl")).Length);
    }

    [Theory]
    [InlineData("stl --node nosuch --out x.stl", "(swarf.export-no-such-node)")]
    [InlineData("stl", "(swarf.export-no-out)")]
    [InlineData("obj --out x.obj", "(swarf.export-unknown-format)")]
    [InlineData("svg --face x --out x.svg", "(swarf.export-no-such-face)")]
    [InlineData("svg --face -1 --out x.svg", "(swarf.export-no-such-face)")]
    [InlineData("dxf --face 99 --out x.dxf", "(swarf.export-nothing)")]
    [InlineData("stl --out x.step", "(swarf.export-wrong-extension)")]
    public async Task Every_refusal_of_swarf_export_is_said_with_a_code_and_writes_nothing(string arguments, string code)
    {
        var graph = File("plate.swarf");
        await Program.Run(["new", graph], Data);
        await Program.Run(["add", graph, "Box", "length=40 mm", "width=20 mm", "height=5 mm", "--name", "plate"], Data);
        var parts = arguments.Split(' ').Select(a => a.StartsWith("x.", StringComparison.Ordinal) ? File(a) : a).ToArray();
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => Program.Run(["export", graph, .. parts], Data));
        Assert.True(refused is AssistException or UsageException, refused.GetType().Name);
        Assert.Contains(code, refused.Message);
        Assert.Empty(Directory.EnumerateFiles(_folder, "x.*"));
    }

    [Fact]
    public async Task The_export_tool_writes_only_a_file_of_its_format_and_says_every_body_it_wrote()
    {
        static Core.Graphs.Literal Mm(double x) => new(new Core.Values.NumberValue(x, Core.Values.Dimension.Length));
        static Core.Graphs.Node Box(string name, double size) =>
            Core.Graphs.Node.Create("part.box", 1, ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size))).WithName(name);
        var list = Core.Graphs.Node.Create(Core.Operations.Flow.List, 1).WithName("parts").WithBlocks(Core.Graphs.Block.Of("items", Box("lid", 10), Box("base", 20)));
        var workspace = new FileWorkspace(Core.Graphs.Graph.Of(list));
        var tools = new AssistantTools(workspace);

        // Not over a file of another kind, whatever its name.
        var notes = File("notes.3mf");
        await System.IO.File.WriteAllTextAsync(notes, "my notes", Token);
        var refused = await Assert.ThrowsAsync<AssistException>(() => tools.Export("3mf", notes, cancellationToken: Token));
        Assert.Contains("(swarf.export-would-overwrite)", refused.Message);
        Assert.Equal("my notes", await System.IO.File.ReadAllTextAsync(notes, Token));

        // Nor over a slicer's own project, a 3MF of its plates and settings that Swarf didn't write.
        var project = File("project.3mf");
        using (var zip = new System.IO.Compression.ZipArchive(System.IO.File.Create(project), System.IO.Compression.ZipArchiveMode.Create))
        {
            using var model = new StreamWriter(zip.CreateEntry("3D/3dmodel.model").Open());
            await model.WriteAsync("<model xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\"><metadata name=\"Application\">PrusaSlicer</metadata></model>");
        }

        var before = await System.IO.File.ReadAllBytesAsync(project, Token);
        var project3mf = await Assert.ThrowsAsync<AssistException>(() => tools.Export("3mf", project, cancellationToken: Token));
        Assert.Contains("(swarf.export-would-overwrite)", project3mf.Message);
        Assert.Equal(before, await System.IO.File.ReadAllBytesAsync(project, Token));

        // Over an earlier export of its own format, yes, each format by Swarf's mark in it; and the reply names the bodies.
        foreach (var (format, name) in new[] { ("stl", "again.stl"), ("step", "again.step"), ("gltf", "again.glb"), ("brep", "again.brep") })
        {
            await tools.Export(format, File(name), cancellationToken: Token);
            await tools.Export(format, File(name), cancellationToken: Token);
        }

        // Not over a file that is read-only, though it is Swarf's.
        var locked = File("locked.stl");
        await tools.Export("stl", locked, cancellationToken: Token);
        new FileInfo(locked).IsReadOnly = true;
        var readOnly = await Assert.ThrowsAsync<AssistException>(() => tools.Export("stl", locked, cancellationToken: Token));
        Assert.Contains("is read-only", readOnly.Message);
        Assert.Contains("(swarf.export-would-overwrite)", readOnly.Message);
        new FileInfo(locked).IsReadOnly = false;

        var out3mf = File("parts.3mf");
        Assert.Contains("Bodies written: lid, base.", await tools.Export("3mf", out3mf, cancellationToken: Token));
        Assert.Contains("Bodies written: lid, base.", await tools.Export("3mf", out3mf, cancellationToken: Token));

        // What the maker hid in Swarf's view is written all the same, and said.
        var s = workspace.State;
        var lid = Bodies.Of(s, Shown.For(s with { Selected = s.Graph.Nodes[^1].Id })).Bodies.Single(b => b.Name == "lid");
        workspace.Apply(st => Bodies.Show(st with { Selected = st.Graph.Nodes[^1].Id }, lid, shown: false));
        var said = await tools.Export("3mf", out3mf, cancellationToken: Token);
        Assert.Contains("the body the maker has hidden in Swarf's view included (lid)", said);
        Assert.Contains("Bodies written: lid, base.", said);
    }
}
