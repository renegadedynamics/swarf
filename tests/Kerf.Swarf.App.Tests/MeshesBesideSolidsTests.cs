using System.IO.Compression;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// An imported mesh in a list beside solids (D19; wrong must be loud): shown with them, written beside them as its own
/// object in an STL or a 3MF, said left out of a STEP by name, said not checked by the print checks, and measured against
/// them by Check fit on its triangles. It was once dropped from the view and every export without a word.
/// </summary>
public sealed class MeshesBesideSolidsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly FakeFiles _files = new();

    // A closed tetrahedron 10 mm along each axis from the origin, as an ASCII STL, its lines ended as Windows ends them.
    private static byte[] Tetrahedron()
    {
        var stl = new StringBuilder("solid t\r\n");
        double[][] v = [[0, 0, 0], [10, 0, 0], [0, 10, 0], [0, 0, 10]];
        foreach (var t in new[] { new[] { 0, 2, 1 }, new[] { 0, 1, 3 }, new[] { 0, 3, 2 }, new[] { 1, 2, 3 } })
        {
            stl.Append("facet normal 0 0 0\r\nouter loop\r\n");
            foreach (var c in t)
            {
                stl.Append(System.Globalization.CultureInfo.InvariantCulture, $"vertex {v[c][0]} {v[c][1]} {v[c][2]}\r\n");
            }

            stl.Append("endloop\r\nendfacet\r\n");
        }

        return Encoding.ASCII.GetBytes(stl.Append("endsolid t\r\n").ToString());
    }

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A list of the tetrahedron, imported as "tet", and a 4 mm box, "block", which overlaps it near the origin.
    private static Graph Pair()
    {
        var tet = Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("tet.stl", Tetrahedron())))).WithName("tet");
        var box = Node.Create("part.box", Registry.Default.Find("part.box")!.Version, ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4))).WithName("block");
        return Graph.Of(Node.Create(Flow.List, Registry.Default.Find(Flow.List)!.Version).WithName("parts").WithBlocks(Block.Of("items", tet, box)));
    }

    private static async Task<AppState> Worked(Graph graph)
    {
        var results = await new Core.Evaluation.Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
    }

    [Fact]
    public async Task The_view_shows_the_mesh_beside_the_box_never_as_a_solid()
    {
        var s = await Worked(Pair());
        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.Equal(2, shown.Items.Count);
        Assert.Single(shown.Items, i => MeshValue.IsMesh(i.Shape));
        Assert.Single(shown.Items, i => i.Shape is Kerf.Modeling.Part);
        Assert.Contains("2 shapes together", shown.Note?.ToString(), StringComparison.Ordinal);
        // Shown together as an assembly, never a part: nothing reads the mesh's triangles as a solid's faces.
        Assert.IsNotType<Kerf.Modeling.Part>(shown.Shape);
        // And a body each in the view's list, so either can be hidden.
        Assert.Equal(["tet", "block"], Bodies.Of(s, shown).Bodies.Select(b => b.Name));
    }

    [Fact]
    public async Task A_3MF_writes_the_mesh_as_its_own_object_named_beside_the_box()
    {
        var file = Exports.Write(await Worked(Pair()), ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal(2, file.Bodies);
        Assert.Equal(["tet", "block"], file.BodyNames);
        using var zip = new ZipArchive(new MemoryStream(file.Data));
        using var reader = new StreamReader(zip.GetEntry("3D/3dmodel.model")!.Open());
        var model = await reader.ReadToEndAsync(Token);
        Assert.Equal(2, model.Split("<object ").Length - 1);
        Assert.Contains("name=\"tet\"", model, StringComparison.Ordinal);
        Assert.Contains("name=\"block\"", model, StringComparison.Ordinal);
        // Its own four triangles, as imported, beside the box's twelve.
        Assert.Equal(16, file.Triangles);
        Assert.DoesNotContain(file.Warnings, w => w.Code == "swarf.export-mesh-unsound");

        // Read back, the 3MF holds the two bodies.
        var back = Assert.IsType<MeshValue>(MeshImport.ReadThreeMf(ImportFiles.Embedded("back.3mf", file.Data), file.Data, "mm", Token));
        Assert.Equal(2, back.Bodies.Count);
    }

    [Fact]
    public async Task An_STL_writes_the_mesh_with_the_box()
    {
        var file = Exports.Write(await Worked(Pair()), ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal(2, file.Bodies);
        Assert.Equal(16, file.Triangles);
        Assert.Equal(84 + 16 * 50, file.Data.Length);
    }

    [Fact]
    public async Task A_STEP_writes_the_box_and_the_mesh_as_its_solid_and_refuses_the_file_for_a_mesh_that_bounds_none()
    {
        // C28, 4 December 2026: the mesh is written as its solid, named as the view's list names it.
        var file = Exports.Write(await Worked(Pair()), ShapeFormat.Step, cancellationToken: Token);
        Assert.Equal(2, file.Bodies);
        Assert.Contains("tet", file.BodyNames);
        Assert.DoesNotContain(file.Warnings, w => w.Code == "swarf.export-mesh-left-out");

        // A list of meshes alone: written too.
        var tet = Pair().Nodes[0].Block("items")!.Nodes[0];
        var only = Graph.Of(Node.Create(Flow.List, Registry.Default.Find(Flow.List)!.Version).WithName("meshes").WithBlocks(Block.Of("items", tet)));
        var meshesOnly = Commands.Select(await Worked(only), only.Nodes[0].Id);
        Assert.Equal(1, Exports.Write(meshesOnly, ShapeFormat.Step, cancellationToken: Token).Bodies);

        // One that bounds none refuses the whole file, naming it, never a STEP quietly without it (the coordinator's ruling).
        var open = Node.Create(BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("open.stl", Encoding.ASCII.GetBytes(
            Encoding.ASCII.GetString(Tetrahedron()).Replace("facet normal 0 0 0\r\nouter loop\r\nvertex 0 0 0\r\nvertex 0 10 0\r\nvertex 10 0 0\r\nendloop\r\nendfacet\r\n", "", StringComparison.Ordinal)))))).WithName("lid");
        var box = Node.Create("part.box", Registry.Default.Find("part.box")!.Version).WithName("block");
        var mixed = Graph.Of(Node.Create(Flow.List, Registry.Default.Find(Flow.List)!.Version).WithName("parts").WithBlocks(Block.Of("items", open, box)));
        var worked = Commands.Select(await Worked(mixed), mixed.Nodes[0].Id);
        var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(worked, ShapeFormat.Step, cancellationToken: Token));
        Assert.Equal("swarf.mesh-open", refused.Code);
        Assert.Contains("A STEP file can't take the mesh \"lid\" (open.stl) as a solid: it isn't closed", refused.Message, StringComparison.Ordinal);
        Assert.StartsWith("Leave that node out of the export, or mend the mesh.", refused.Try, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_mesh_hidden_in_the_view_is_left_out_of_the_3MF_and_said()
    {
        var s = await Worked(Pair());
        var body = Bodies.Of(s, Shown.For(s)).Bodies.Single(b => b.Name == "tet");
        var file = Exports.Write(Bodies.Show(s, body, shown: false), ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal(1, file.Bodies);
        Assert.Contains("(tet)", Assert.Single(file.Warnings, w => w.Code == "swarf.export-hidden-left-out").Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_print_checks_check_the_box_and_say_the_mesh_is_not_checked_by_name()
    {
        var report = PrintChecks.Run(await Worked(Pair()), Printer.Default, cancellationToken: Token);
        var said = Assert.Single(report.Unchecked, u => u.Contains("imported mesh", StringComparison.Ordinal));
        Assert.StartsWith("tet, an imported mesh, isn't checked", said, StringComparison.Ordinal);
        Assert.Contains("the fit on the bed", said, StringComparison.Ordinal);
        Assert.All(report.Items, i => Assert.IsAssignableFrom<Kerf.Modeling.Part>(i.Shape));
    }

    [Fact]
    public async Task Check_fit_measures_the_mesh_against_the_box_on_its_triangles()
    {
        var report = FitChecks.Run(await Worked(Pair()), 0.2, cancellationToken: Token);
        Assert.Equal(2, report.Bodies.Count);
        Assert.Single(report.Bodies, b => b.Mesh && b.Name == "tet");
        Assert.DoesNotContain(report.Unchecked, l => l.Code == "swarf.fit-mesh-left-out");
        var pair = Assert.Single(report.Pairs);
        Assert.Equal(FitKind.Overlap, pair.Kind);
        Assert.Contains("1 pair overlaps", report.Counted, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task The_app_draws_both_the_mesh_and_the_box_and_exports_both()
    {
        var view = new MainView(new AppStore(OnUi.Post()), _files);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        try
        {
            var graph = Pair();
            _files.ToOpen = ("pair.swarf", Encoding.UTF8.GetBytes(Core.Files.GraphFile.Write(graph)));
            await view.OpenAsync();
            await Settle(view);
            view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[0].Id));
            await Settle(view);

            var items = view.Model.Session.Scene.Items;
            Assert.Equal(view.Store.State.Graph.Nodes[0].Block("items")!.Nodes.Select(n => n.Id.Value), items.Select(i => i.Id));
            Assert.All(items, i => Assert.True(i.FaceCount > 0));
            Assert.Contains("2 shapes together", view.Model.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ViewStatus").Text, StringComparison.Ordinal);

            await view.ExportShapeAsync(ShapeFormat.ThreeMf);
            Assert.NotNull(_files.Exported);
            Assert.Contains(": 2 bodies, ", view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "BannerText").Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public async Task A_mesh_on_its_own_is_written_as_imported_by_an_STL_or_a_3MF_and_as_its_solid_by_a_STEP()
    {
        // The same as a list holding it writes: its own four triangles, never meshed again.
        var tet = Pair().Nodes[0].Block("items")!.Nodes[0];
        var s = await Worked(Graph.Of(tet));
        var stl = Exports.Write(s, ShapeFormat.Stl, cancellationToken: Token);
        Assert.Equal((1, 4), (stl.Bodies, stl.Triangles));
        Assert.Equal(84 + 4 * 50, stl.Data.Length);
        var threeMf = Exports.Write(s, ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal(["tet"], threeMf.BodyNames);
        Assert.Equal(4, threeMf.Triangles);
        var back = Assert.IsType<MeshValue>(MeshImport.ReadThreeMf(ImportFiles.Embedded("back.3mf", threeMf.Data), threeMf.Data, "mm", Token));
        Assert.Equal(4, back.Health.Triangles);
        Assert.True(back.Health.Sound);

        // Selected, it is what is written, never another node's result.
        var selected = Commands.Select(await Worked(Graph.Of(tet, Node.Create("part.box", Registry.Default.Find("part.box")!.Version))), tet.Id);
        Assert.Equal(tet.Id, Exports.Write(selected, ShapeFormat.Stl, cancellationToken: Token).Node);

        // A STEP writes it as its solid (C28, 4 December 2026); selected, too, never another node's in its place.
        Assert.Equal(1, Exports.Write(s, ShapeFormat.Step, cancellationToken: Token).Bodies);
        Assert.Equal(tet.Id, Exports.Write(selected, ShapeFormat.Step, cancellationToken: Token).Node);
    }

    [AvaloniaFact]
    public async Task A_mesh_shown_on_its_own_counts_in_the_beds_fit()
    {
        var view = new MainView(new AppStore(OnUi.Post()), _files);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        try
        {
            var tet = Pair().Nodes[0].Block("items")!.Nodes[0];
            _files.ToOpen = ("tet.swarf", Encoding.UTF8.GetBytes(Core.Files.GraphFile.Write(Graph.Of(tet))));
            await view.OpenAsync();
            await Settle(view);
            Assert.Single(view.Model.Session.Scene.Items);

            // 10 mm across: it fits a bed of 20, and is too big for one of 5, as a solid of its size would be.
            view.Model.Surroundings = view.Model.Surroundings with { Bed = true, Printer = PrinterBed.Own(20, 20, 20) };
            Assert.Equal(BedFit.Fits, view.Model.Session.BedFit);
            view.Model.Surroundings = view.Model.Surroundings with { Printer = PrinterBed.Own(5, 5, 5) };
            Assert.StartsWith("Too big for the bed", view.Model.Session.BedFit.Problem, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }
}
