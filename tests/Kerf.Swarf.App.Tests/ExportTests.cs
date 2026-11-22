using System.Diagnostics;
using System.IO.Compression;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The roadmap's "Export and the slicer", through the app's state and its controls: what is exported (each body named,
/// a hidden one left out and said), the outlines of a sketch and a face, the same bytes from the app, the command line and
/// an assistant, and "Open in slicer" with a launcher that starts nothing.
/// </summary>
public sealed class ExportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Node N(string op, params (string, Argument)[] arguments) => Node.Create(op, 1, arguments);

    private static Node Box(string name, double size) =>
        N("part.box", ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size))).WithName(name);

    private static async Task<AppState> Evaluated(Graph graph, NodeId? select = null)
    {
        var results = await new Evaluator().Evaluate(graph, Token);
        return Commands.WithResults(AppState.Empty with { Graph = graph, Selected = select }, graph, results, evaluating: false);
    }

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    /// <summary>A lid and a base in a list: what a maker prints as two objects.</summary>
    private static (Graph Graph, Node List) LidAndBase(string? lidName = "lid")
    {
        var lid = N("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(4)));
        lid = lidName is null ? lid : lid.WithName(lidName);
        var list = Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", lid, Box("base", 20)));
        return (Graph.Of(list), list);
    }

    /// <summary>The names of a 3MF's objects, read as the specification lays the model out.</summary>
    private static List<string?> Names3mf(byte[] data)
    {
        using var zip = new ZipArchive(new MemoryStream(data));
        var model = XDocument.Load(zip.GetEntry("3D/3dmodel.model")!.Open());
        XNamespace m = MeshFiles.CoreNamespace;
        var objects = model.Root!.Element(m + "resources")!.Elements(m + "object").ToList();
        Assert.Equal(objects.Count, model.Root.Element(m + "build")!.Elements(m + "item").Count());
        return [.. objects.Select(o => (string?)o.Attribute("name"))];
    }

    [Fact]
    public async Task A_list_of_named_parts_is_a_3MF_of_named_objects_as_the_list_of_bodies_names_them()
    {
        var (graph, list) = LidAndBase();
        var s = await Evaluated(graph, list.Id);
        var file = Exports.Write(s, ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal(["lid", "base"], Names3mf(file.Data));
        Assert.Equal(["lid", "base"], Bodies.Of(s, Shown.For(s)).Bodies.Select(b => b.Name)); // one name, two places
        Assert.Empty(file.Warnings);
    }

    [Fact]
    public async Task A_body_with_no_name_of_its_own_is_listed_by_place_and_said()
    {
        var (graph, list) = LidAndBase(lidName: null);
        var s = await Evaluated(graph, list.Id);
        var file = Exports.Write(s, ShapeFormat.ThreeMf, cancellationToken: Token);
        var place = Tree.Label(graph, list.Block("items")!.Nodes[0].Id);
        Assert.Equal([place, "base"], Names3mf(file.Data));
        var note = Assert.Single(file.Warnings);
        Assert.Equal("swarf.export-body-unnamed", note.Code);
        Assert.Contains(place, note.Message);
        Assert.Contains("Name the node", note.Try);

        // A lone body with no name is left unnamed: the slicer names it after the file.
        var one = await Evaluated(Graph.Of(N("part.box", ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5)))));
        Assert.Equal([null], Names3mf(Exports.Write(one, ShapeFormat.ThreeMf, cancellationToken: Token).Data));
    }

    [Fact]
    public async Task A_hidden_body_is_left_out_of_a_3MF_and_said_unless_asked_for()
    {
        var (graph, list) = LidAndBase();
        var s = await Evaluated(graph, list.Id);
        var lid = Bodies.Of(s, Shown.For(s)).Bodies.Single(b => b.Name == "lid");
        var hidden = Bodies.Show(s, lid, shown: false);
        var file = Exports.Write(hidden, ShapeFormat.ThreeMf, cancellationToken: Token);
        Assert.Equal(["base"], Names3mf(file.Data));
        Assert.Equal("swarf.export-hidden-left-out", Assert.Single(file.Warnings).Code);
        Assert.Equal(["lid", "base"], Names3mf(Exports.Write(hidden, ShapeFormat.ThreeMf, withHidden: true, cancellationToken: Token).Data));
    }

    [Fact]
    public async Task A_sketchs_outline_leaves_its_construction_out_and_says_so()
    {
        // The rectangle starter has its centre lines as construction; a circle added inside is a hole in the face.
        var sketch = Sketching(Core.Sketching.Starters.Rectangle(40, 20) + "\ncircle hole (10, 0) 3");
        var s = await Evaluated(Graph.Of(sketch), sketch.Id);
        var svg = Exports.Write(s, ShapeFormat.Svg, cancellationToken: Token);
        Assert.Contains(svg.Warnings, w => w.Code == "swarf.export-construction-left-out");
        var text = System.Text.Encoding.UTF8.GetString(svg.Data);
        Assert.Contains("width=\"40.0254mm\"", text);
        var dxf = Exports.Write(s, ShapeFormat.Dxf, cancellationToken: Token);
        Assert.Contains(dxf.Warnings, w => w.Code == "swarf.export-construction-left-out");
        Assert.Contains("CIRCLE", System.Text.Encoding.UTF8.GetString(dxf.Data));
    }

    private static Node Sketching(string drawing) => Core.Sketching.SketchNodes.Create(drawing);

    [Fact]
    public async Task A_picked_flat_face_is_written_with_its_holes_and_a_curved_one_is_refused()
    {
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var pin = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(20)));
        var holed = N("op.cut", ("target", Ref(plate)), ("tool", Ref(pin))).WithName("holed");
        var s = await Evaluated(Graph.Of(plate, pin, holed), holed.Id);
        var shape = Shown.For(s)!.Shape;
        var faces = shape.Faces();
        var top = Enumerable.Range(0, faces.Count).Single(i => faces[i].IsPlanar is not null && faces[i].Center().Z > 4.9);
        var picked = Commands.Pick(s, new HashSet<ElementRef> { new(holed.Id.Value, ElementKind.Face, top) });
        var file = Exports.Write(picked, ShapeFormat.Dxf, cancellationToken: Token);
        var dxf = System.Text.Encoding.UTF8.GetString(file.Data);
        Assert.Contains("CIRCLE", dxf); // the hole, as a circle
        Assert.Equal(holed.Id, file.Node);

        var bore = Enumerable.Range(0, faces.Count).First(i => faces[i].IsPlanar is null);
        var curved = Commands.Pick(s, new HashSet<ElementRef> { new(holed.Id.Value, ElementKind.Face, bore) });
        var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(curved, ShapeFormat.Svg, cancellationToken: Token));
        Assert.Equal("swarf.export-face-not-flat", refused.Code);

        // A solid with nothing picked has no outline: said, with what to do.
        var none = Assert.Throws<ShapeExportException>(() => Exports.Write(s, ShapeFormat.Svg, cancellationToken: Token));
        Assert.Equal("swarf.export-not-a-sketch", none.Code);
    }

    // ----- Slicers, with nothing ever started

    private sealed class FakeLauncher : ILauncher
    {
        public List<ProcessStartInfo> Started { get; } = [];
        public Exception? Fails { get; set; }

        public void Start(ProcessStartInfo start)
        {
            if (Fails is { } e)
            {
                throw e;
            }

            Started.Add(start);
        }
    }

    [Theory]
    [InlineData(Desktop.MacOs, "/Applications/OrcaSlicer.app", "OrcaSlicer")]
    [InlineData(Desktop.MacOs, "/Users/me/Applications/PrusaSlicer.app", "PrusaSlicer")]
    [InlineData(Desktop.Windows, @"C:\Program Files\Bambu Studio\bambu-studio.exe", "Bambu Studio")]
    [InlineData(Desktop.Linux, "/var/lib/flatpak/exports/bin/com.prusa3d.PrusaSlicer", "PrusaSlicer")]
    [InlineData(Desktop.Linux, "/usr/bin/cura", "UltiMaker Cura")]
    public void Slicers_are_found_where_their_installers_put_them(Desktop desktop, string path, string name)
    {
        // Paths compared as each desktop writes them: Path.Combine on this machine joins with its own separator.
        static string Norm(string p) => p.Replace('\\', '/');
        var variables = new Dictionary<string, string> { ["HOME"] = "/Users/me", ["ProgramFiles"] = @"C:\Program Files" };
        var found = Slicers.Find(desktop, p => Norm(p) == Norm(path), _ => [], v => variables.GetValueOrDefault(v));
        var slicer = Assert.Single(found);
        Assert.Equal(name, slicer.Name);
        Assert.Equal(Norm(path), Norm(slicer.Path));
    }

    [Fact]
    public void Cura_on_Windows_is_found_in_the_folder_of_its_newest_version()
    {
        var root = @"C:\Program Files";
        string[] versions = [Path.Combine(root, "UltiMaker Cura 5.7.0"), Path.Combine(root, "UltiMaker Cura 5.8.1")];
        var found = Slicers.Find(Desktop.Windows, p => p == root || versions.Any(v => p == Path.Combine(v, "UltiMaker-Cura.exe")),
                                 d => d == root ? versions : [], v => v == "ProgramFiles" ? root : null);
        Assert.Equal(Path.Combine(versions[1], "UltiMaker-Cura.exe"), Assert.Single(found).Path);
    }

    [Theory]
    [InlineData(Desktop.MacOs, true, "open", "-a|/S/Orca.app|/t/a b.3mf", false)]
    [InlineData(Desktop.MacOs, false, "open", "/t/a b.3mf", false)]
    [InlineData(Desktop.Windows, true, "/S/Orca.app", "/t/a b.3mf", false)]
    [InlineData(Desktop.Windows, false, "/t/a b.3mf", "", true)]
    [InlineData(Desktop.Linux, true, "/S/Orca.app", "/t/a b.3mf", false)]
    [InlineData(Desktop.Linux, false, "xdg-open", "/t/a b.3mf", false)]
    public void A_file_is_opened_in_a_slicer_or_the_systems_program_on_each_desktop(Desktop desktop, bool slicer, string program, string arguments, bool shell)
    {
        var start = Slicers.Start(desktop, slicer ? new Slicer("OrcaSlicer", "/S/Orca.app") : null, "/t/a b.3mf");
        Assert.Equal(program, start.FileName);
        Assert.Equal(arguments, string.Join('|', start.ArgumentList)); // each an argument of its own: a space is only a space
        Assert.Equal(shell, start.UseShellExecute);
    }

    private static string Folder() => Path.Combine(Path.GetTempPath(), "swarf-tests", "slicer-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Open_in_slicer_writes_over_the_last_file_so_the_slicer_can_load_it_again_and_keeps_the_choice_per_machine()
    {
        var folder = Folder();
        try
        {
            var launcher = new FakeLauncher();
            var preferences = new MemoryPreferences();
            var prusa = new Slicer("PrusaSlicer", "/Applications/PrusaSlicer.app");
            var orca = new Slicer("OrcaSlicer", "/Applications/OrcaSlicer.app");
            var service = new SlicerService(Desktop.MacOs, [prusa, orca], launcher, preferences, folder, () => DateTimeOffset.UnixEpoch);

            var (first, used, notes) = service.Open([1, 2, 3], "bracket", "3mf");
            Assert.Equal("PrusaSlicer", used);
            Assert.Contains("2 slicers are installed", Assert.Single(notes)); // the choice made for the maker, said
            var (again, _, _) = service.Open([4, 5], "bracket", "3mf");
            Assert.Equal(first, again);
            Assert.Equal([4, 5], File.ReadAllBytes(again));
            Assert.Equal(Path.Combine(folder, "bracket.3mf"), again);

            service.Choose(orca);
            Assert.Equal(orca.Path, preferences.Get(Slicers.Preference));
            var (_, now, none) = service.Open([6], "bracket", "3mf");
            Assert.Equal("OrcaSlicer", now);
            Assert.Empty(none);
            Assert.Equal(["-a", orca.Path, again], launcher.Started[^1].ArgumentList);
            Assert.Equal(3, launcher.Started.Count);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void A_slicer_not_found_or_failing_to_start_is_said()
    {
        var folder = Folder();
        try
        {
            var launcher = new FakeLauncher();
            var service = new SlicerService(Desktop.Linux, [], launcher, new MemoryPreferences(), folder, () => DateTimeOffset.UnixEpoch);
            var (_, used, notes) = service.Open([1], "m", "3mf");
            Assert.Null(used);
            Assert.Contains("No slicer was found", Assert.Single(notes));
            Assert.Equal("xdg-open", launcher.Started[0].FileName);

            launcher.Fails = new System.ComponentModel.Win32Exception("no such program");
            var failed = Assert.Throws<SlicerException>(() => service.Open([1], "m", "3mf"));
            Assert.Equal("swarf.slicer-not-started", failed.Code);
            Assert.Contains(Path.Combine(folder, "m.3mf"), failed.Message);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void Files_for_the_slicer_older_than_a_week_are_cleared_but_this_documents()
    {
        var folder = Folder();
        try
        {
            Directory.CreateDirectory(folder);
            var old = Path.Combine(folder, "other.3mf");
            File.WriteAllBytes(old, [1]);
            File.SetLastWriteTimeUtc(old, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            var mine = Path.Combine(folder, "mine.3mf");
            File.WriteAllBytes(mine, [1]);
            File.SetLastWriteTimeUtc(mine, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            var recent = Path.Combine(folder, "recent.3mf");
            File.WriteAllBytes(recent, [1]);
            File.SetLastWriteTimeUtc(recent, new DateTime(2026, 1, 20, 0, 0, 0, DateTimeKind.Utc));
            var service = new SlicerService(Desktop.MacOs, [], new FakeLauncher(), new MemoryPreferences(), folder,
                                            () => new DateTimeOffset(2026, 1, 21, 0, 0, 0, TimeSpan.Zero));
            service.Open([2], "mine", "3mf");
            Assert.False(File.Exists(old));
            Assert.True(File.Exists(recent));
            Assert.Equal([2], File.ReadAllBytes(mine));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("bracket", "bracket")]
    [InlineData("a/b:c*", "a_b_c_")]
    [InlineData("  ", "Model")]
    public void A_documents_name_is_a_safe_file_name_on_every_desktop(string stem, string safe) => Assert.Equal(safe, SlicerService.Safe(stem));

    // ----- Through the app

    private static (Window Window, MainView View, FakeFiles Files) Open()
    {
        var files = new FakeFiles();
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), files);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view, files);
    }

    private static async Task Settle(MainView view)
    {
        for (var i = 0; i < 6000 && (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static string Banner(MainView view) =>
        view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "BannerText").Text ?? "";

    [AvaloniaFact]
    public async Task Exporting_a_list_with_a_body_hidden_says_so_with_a_button_that_exports_it_too()
    {
        var (_, view, files) = Open();
        var (graph, list) = LidAndBase();
        view.Store.Dispatch(s => Commands.Select(Commands.Edit(s, graph), list.Id));
        await Settle(view);
        var lid = Bodies.Of(view.Store.State, Shown.For(view.Store.State)).Bodies.Single(b => b.Name == "lid");
        view.Store.Dispatch(s => Bodies.Show(s, lid, shown: false));
        await Settle(view);

        await view.ExportShapeAsync(ShapeFormat.ThreeMf);
        Assert.Equal(["base"], Names3mf(files.Exported!));
        Assert.Contains("1 body hidden in the view was left out (lid)", Banner(view));
        Assert.Contains("(swarf.export-hidden-left-out)", Banner(view));
        Assert.Contains("triangles", Banner(view));

        var again = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ExportWithHidden");
        again.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for (var i = 0; i < 600 && Names3mf(files.Exported!).Count < 2; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, Token);
        }

        Assert.Equal(["lid", "base"], Names3mf(files.Exported!));
    }

    [AvaloniaFact]
    public async Task Open_in_slicer_is_in_the_palette_only_where_a_slicer_can_be_started()
    {
        var (_, view, _) = Open();
        Assert.DoesNotContain(view.PaletteCommands(), c => c.Title == "Open in slicer"); // the browser's case
        var folder = Folder();
        try
        {
            var launcher = new FakeLauncher();
            view.Slicer = new SlicerService(Desktop.Windows, [new Slicer("OrcaSlicer", @"C:\Orca\orca-slicer.exe")], launcher, new MemoryPreferences(), folder,
                                            () => DateTimeOffset.UnixEpoch);
            Assert.Contains(view.PaletteCommands(), c => c.Title == "Open in slicer");
            Assert.Contains(view.PaletteCommands(), c => c.Title == "Slicer: use OrcaSlicer");
            await view.OpenExampleAsync();
            await Settle(view);

            await view.OpenInSlicerAsync();
            Assert.Contains("opened it in OrcaSlicer", Banner(view));
            var start = Assert.Single(launcher.Started);
            Assert.Equal(@"C:\Orca\orca-slicer.exe", start.FileName);
            Assert.True(File.Exists(Assert.Single(start.ArgumentList)));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
