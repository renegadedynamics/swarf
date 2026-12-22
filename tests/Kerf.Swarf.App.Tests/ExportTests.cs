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
        XNamespace m = "http://schemas.microsoft.com/3dmanufacturing/core/2015/02"; // the 3MF core model's namespace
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
    public async Task A_name_of_nothing_but_spaces_is_no_name()
    {
        var (graph, list) = LidAndBase(lidName: " ");
        var s = await Evaluated(graph, list.Id);
        var file = Exports.Write(s, ShapeFormat.ThreeMf, cancellationToken: Token);
        var place = Tree.Label(graph, list.Block("items")!.Nodes[0].Id);
        Assert.Equal([place, "base"], Names3mf(file.Data));
        Assert.Equal("swarf.export-body-unnamed", Assert.Single(file.Warnings).Code);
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
    public async Task An_ellipses_helper_axes_are_left_out_and_said_once()
    {
        // As the Ellipse tool draws one: the curve, and its two axes as construction lines named for it.
        var sketch = Sketching("ellipse oval (0, 0) (20, 0) 5\nline oval_major_axis (-20, 0) (20, 0) construction\nline oval_minor_axis (0, -5) (0, 5) construction");
        var s = await Evaluated(Graph.Of(sketch), sketch.Id);
        foreach (var format in new[] { ShapeFormat.Svg, ShapeFormat.Dxf })
        {
            var file = Exports.Write(s, format, cancellationToken: Token);
            var said = Assert.Single(file.Warnings, w => w.Code == "swarf.export-construction-left-out");
            Assert.Contains("2 entities", said.Message);
            Assert.DoesNotContain("LINE\n", System.Text.Encoding.UTF8.GetString(file.Data).Replace("\r", "", StringComparison.Ordinal)
                                                     .Replace("LWPOLYLINE", "", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task A_picked_flat_face_is_written_with_its_holes_and_a_curved_one_is_refused()
    {
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var pin = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(20)));
        var holed = N("op.cut", ("target", Ref(plate)), ("tool", Ref(pin))).WithName("holed");
        var s = await Evaluated(Graph.Of(plate, pin, holed), holed.Id);
        var shape = Shown.For(s)!.Shape;
        var faces = shape.Faces();
        var top = Enumerable.Range(0, faces.Count).Single(i => faces[i].TryGetPlane(out _) && faces[i].Center().Z > 4.9);
        var picked = Commands.Pick(s, new HashSet<ElementRef> { new(holed.Id.Value, ElementKind.Face, top) });
        var file = Exports.Write(picked, ShapeFormat.Dxf, cancellationToken: Token);
        var dxf = System.Text.Encoding.UTF8.GetString(file.Data);
        Assert.Contains("CIRCLE", dxf); // the hole, as a circle
        Assert.Equal(holed.Id, file.Node);

        var bore = Enumerable.Range(0, faces.Count).First(i => !faces[i].TryGetPlane(out _));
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

    [Fact]
    public void Cura_on_Windows_is_found_in_the_folder_of_its_newest_version_compared_as_a_version()
    {
        var root = @"C:\Program Files";
        string[] versions = [Path.Combine(root, "UltiMaker Cura 5.9.0"), Path.Combine(root, "UltiMaker Cura 5.10.0"), Path.Combine(root, "UltiMaker Cura 5.8.1")];
        var found = Slicers.Find(Desktop.Windows, p => p == root || versions.Any(v => p == Path.Combine(v, "UltiMaker-Cura.exe")),
                                 d => d == root ? versions : [], v => v == "ProgramFiles" ? root : null);
        Assert.Equal(Path.Combine(versions[1], "UltiMaker-Cura.exe"), Assert.Single(found).Path); // 5.10 is newer than 5.9
    }

    [Fact]
    public void On_Linux_a_snap_and_an_AppImage_in_Applications_are_found()
    {
        var apps = Path.Combine("/home/me", "Applications");
        string[] images = [Path.Combine(apps, "OrcaSlicer_Linux_V2.1.1.AppImage"), Path.Combine(apps, "OrcaSlicer_Linux_V2.10.0.AppImage"), Path.Combine(apps, "notes.txt")];
        var found = Slicers.Find(Desktop.Linux, p => p == apps || p == Path.Combine("/snap/bin", "prusa-slicer") || images.Contains(p),
                                 d => d == apps ? images : [], v => v == "HOME" ? "/home/me" : null);
        Assert.Equal([("PrusaSlicer", Path.Combine("/snap/bin", "prusa-slicer")), ("OrcaSlicer", images[1])], found.Select(s => (s.Name, s.Path)));
    }

    [Theory]
    [InlineData(Desktop.MacOs, "HOME=/Users/me", "/Users/me/Library/Caches/Swarf/slicer")]
    [InlineData(Desktop.Windows, @"LOCALAPPDATA=C:\Users\me\AppData\Local", @"C:/Users/me/AppData/Local/Swarf/slicer")]
    [InlineData(Desktop.Linux, "XDG_RUNTIME_DIR=/run/user/1000;XDG_CACHE_HOME=/home/me/.c;HOME=/home/me", "/run/user/1000/swarf/slicer")]
    [InlineData(Desktop.Linux, "XDG_CACHE_HOME=/home/me/.c;HOME=/home/me", "/home/me/.c/swarf/slicer")]
    [InlineData(Desktop.Linux, "HOME=/home/me", "/home/me/.cache/swarf/slicer")]
    public void The_slicers_folder_is_the_makers_own_never_the_shared_temporary_one(Desktop desktop, string variables, string expected)
    {
        var set = variables.Split(';').Select(v => v.Split('=')).ToDictionary(v => v[0], v => v[1]);
        Assert.Null(Slicers.Folder(Desktop.Linux, v => v == "HOME" ? "relative/home" : null)); // never a relative place
        // A Windows path isn't fully qualified on a Mac or Linux, nor a Unix one on Windows: each checked where it is.
        if ((desktop == Desktop.Windows) != OperatingSystem.IsWindows())
        {
            Assert.Null(Slicers.Folder(desktop, v => set.GetValueOrDefault(v)));
            return;
        }

        var (_, folder) = Slicers.Folder(desktop, v => set.GetValueOrDefault(v))!.Value;
        Assert.Equal(expected, folder.Replace('\\', '/'));
    }

    private static string Base() => Path.Combine(Path.GetTempPath(), "swarf-tests", "slicer-" + Guid.NewGuid().ToString("N"));

    private static SlicerService Service(string @base, ILauncher launcher, IReadOnlyList<Slicer>? installed = null, IPreferences? preferences = null,
                                         Desktop desktop = Desktop.MacOs) =>
        new(desktop, installed ?? [], launcher, preferences ?? new MemoryPreferences(), Path.Combine(@base, "Swarf"), Path.Combine(@base, "Swarf", "slicer"));

    private static void Clean(string @base)
    {
        if (Directory.Exists(@base))
        {
            Directory.Delete(@base, recursive: true); // a link in it is taken away, never followed
        }
    }

    private static readonly UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    [Fact]
    public void Open_in_slicer_writes_over_the_last_file_whole_so_the_slicer_can_load_it_again_and_keeps_the_choice_per_machine()
    {
        var @base = Base();
        try
        {
            var launcher = new FakeLauncher();
            var preferences = new MemoryPreferences();
            var prusa = new Slicer("PrusaSlicer", "/Applications/PrusaSlicer.app");
            var orca = new Slicer("OrcaSlicer", "/Applications/OrcaSlicer.app");
            var service = Service(@base, launcher, [prusa, orca], preferences);

            var (first, used, notes) = service.Open([1, 2, 3], "bracket", "3mf");
            Assert.Equal("PrusaSlicer", used);
            Assert.Contains("2 slicers are installed", Assert.Single(notes)); // the choice made for the maker, said
            var (again, _, _) = service.Open([4, 5], "bracket", "3mf");
            Assert.Equal(first, again);
            Assert.Equal([4, 5], File.ReadAllBytes(again));
            Assert.Equal(Path.Combine(service.Folder, "bracket.3mf"), again);
            Assert.Equal(["bracket.3mf"], Directory.EnumerateFileSystemEntries(service.Folder).Select(Path.GetFileName)); // nothing half-written left

            service.Choose(orca);
            Assert.Equal(orca.Path, preferences.Get(Slicers.Preference));
            var (_, now, none) = service.Open([6], "bracket", "3mf");
            Assert.Equal("OrcaSlicer", now);
            Assert.Empty(none);
            Assert.Equal(["-a", orca.Path, again], launcher.Started[^1].ArgumentList);
            Assert.Equal(3, launcher.Started.Count);
            if (!OperatingSystem.IsWindows())
            {
                // The maker's alone: only its owner can read, write or enter it, and the folder Swarf made above it.
                Assert.Equal(OwnerOnly, File.GetUnixFileMode(service.Folder));
                Assert.Equal(OwnerOnly, File.GetUnixFileMode(Path.Combine(@base, "Swarf")));
            }
        }
        finally
        {
            Clean(@base);
        }
    }

    /// <summary>A link made on a real disk, or the test skipped where the platform won't make one (Windows without the
    /// right to).</summary>
    private static void Link(string path, string target, bool folder)
    {
        try
        {
            if (folder)
            {
                Directory.CreateSymbolicLink(path, target);
            }
            else
            {
                File.CreateSymbolicLink(path, target);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This machine won't make a symbolic link here (on Windows it takes developer mode or an administrator).");
        }
    }

    private static string Thesis(string @base)
    {
        var mine = Path.Combine(@base, "mine");
        Directory.CreateDirectory(mine);
        var thesis = Path.Combine(mine, "thesis.docx");
        File.WriteAllBytes(thesis, [7, 7, 7]);
        File.SetLastWriteTimeUtc(thesis, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        return thesis;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_slicer_folder_that_is_a_link_to_somewhere_else_is_refused_and_nothing_there_is_touched(bool swarfIsTheLink)
    {
        // The review's case: Swarf/slicer (or Swarf itself) planted as a link to a folder of the maker's, with an old file.
        var @base = Base();
        try
        {
            var thesis = Thesis(@base);
            var mine = Path.GetDirectoryName(thesis)!;
            if (swarfIsTheLink)
            {
                Link(Path.Combine(@base, "Swarf"), mine, folder: true);
            }
            else
            {
                Directory.CreateDirectory(Path.Combine(@base, "Swarf"));
                Link(Path.Combine(@base, "Swarf", "slicer"), mine, folder: true);
            }

            var launcher = new FakeLauncher();
            var refused = Assert.Throws<SlicerException>(() => Service(@base, launcher).Open([1], "thesis", "3mf"));
            Assert.Equal("swarf.slicer-folder-not-own", refused.Code);
            Assert.Contains("is a link", refused.Message);
            Assert.Equal([7, 7, 7], File.ReadAllBytes(thesis));
            Assert.Equal(["thesis.docx"], Directory.EnumerateFileSystemEntries(mine).Select(Path.GetFileName));
            Assert.Empty(launcher.Started);
        }
        finally
        {
            Clean(@base);
        }
    }

    [Fact]
    public void A_link_left_in_the_folder_is_never_written_through()
    {
        var @base = Base();
        try
        {
            var thesis = Thesis(@base);
            var service = Service(@base, new FakeLauncher());
            service.Open([1], "first", "3mf"); // makes the folder
            Link(Path.Combine(service.Folder, "m.3mf"), thesis, folder: false);
            var (path, _, notes) = service.Open([9], "m", "3mf");
            Assert.Equal(Path.Combine(service.Folder, "m (2).3mf"), path);
            Assert.Equal([7, 7, 7], File.ReadAllBytes(thesis));
            Assert.Contains(notes, n => n.Contains("wasn't written over (a link to somewhere else is there, which Swarf never writes through)", StringComparison.Ordinal));
        }
        finally
        {
            Clean(@base);
        }
    }

    [Fact]
    public void A_slicer_folder_left_open_to_others_is_made_the_makers_alone()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no Unix permissions; its folder is in the user's own LOCALAPPDATA.");
        }

        var @base = Base();
        try
        {
            var swarf = Path.Combine(@base, "Swarf", "slicer");
            Directory.CreateDirectory(swarf);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(swarf, (UnixFileMode)0b111_111_111);
                Service(@base, new FakeLauncher()).Open([1], "m", "3mf");
                Assert.Equal(OwnerOnly, File.GetUnixFileMode(swarf));
            }
            // A folder of someone else's can't be made owner-only by the maker, and is refused the same way
            // (swarf.slicer-folder-not-own); that needs a second user on the machine, so it isn't tested here.
        }
        finally
        {
            Clean(@base);
        }
    }

    [Fact]
    public void A_slicer_not_found_or_failing_to_start_is_said_in_Swarfs_words()
    {
        var @base = Base();
        try
        {
            var launcher = new FakeLauncher();
            var service = Service(@base, launcher, desktop: Desktop.Linux);
            var (_, used, notes) = service.Open([1], "m", "3mf");
            Assert.Null(used);
            Assert.Contains("No slicer was found", Assert.Single(notes));
            Assert.Equal("xdg-open", launcher.Started[0].FileName);

            launcher.Fails = new System.ComponentModel.Win32Exception("no such program, in the system's words");
            var failed = Assert.Throws<SlicerException>(() => service.Open([1], "m", "3mf"));
            Assert.Equal("swarf.slicer-not-started", failed.Code);
            Assert.Contains(Path.Combine(service.Folder, "m.3mf"), failed.Message);
            Assert.DoesNotContain("system's words", failed.Message); // no exception's text reaches the maker
        }
        finally
        {
            Clean(@base);
        }
    }

    [Theory]
    [InlineData("bracket", "bracket")]
    [InlineData("a/b:c*", "a_b_c_")]
    [InlineData("  ", "Model")]
    [InlineData("con", "_con")]
    [InlineData("NUL.backup", "_NUL.backup")]
    [InlineData("com1 ", "_com1")]
    [InlineData("lid. . ", "lid")]
    [InlineData(".hidden", "hidden")]
    public void A_documents_name_is_a_safe_file_name_on_every_desktop(string stem, string safe) => Assert.Equal(safe, SlicerService.Safe(stem));

    [Fact]
    public void A_very_long_documents_name_is_cut_short_and_written()
    {
        var @base = Base();
        try
        {
            var (path, _, _) = Service(@base, new FakeLauncher()).Open([1], new string('x', 300), "3mf");
            Assert.Equal(SlicerService.LongestName + ".3mf".Length, Path.GetFileName(path).Length);
            Assert.True(File.Exists(path));
        }
        finally
        {
            Clean(@base);
        }
    }

    // ----- Through the app

    private static (Window Window, MainView View, FakeFiles Files) Open()
    {
        var files = new FakeFiles();
        var view = new MainView(new AppStore(OnUi.Post()), files);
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
        var @base = Base();
        try
        {
            var launcher = new FakeLauncher();
            view.Slicer = Service(@base, launcher, [new Slicer("OrcaSlicer", @"C:\Orca\orca-slicer.exe")], desktop: Desktop.Windows);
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
            Clean(@base);
        }
    }

    // ----- What is suppressed, said with every export (D2 of docs/format-4.md, "Suppress")

    // A plate, its top rounded by a suppressed fillet, and a sketch beside it.
    private static (Graph Graph, Node Plate, Node Round, Node Outline) Suppressed()
    {
        var plate = Box("plate", 20);
        var round = N("op.fillet", ("edges", Selectors.Make(Core.Selection.Selects.Edges, Selectors.Top, Ref(plate))), ("radius", Mm(1))).WithName("round") with { Suppressed = true };
        var outline = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(10, 5)).WithName("outline");
        return (Graph.Of(plate, round, outline), plate, round, outline);
    }

    [Fact]
    public async Task Every_format_says_what_is_suppressed_and_a_body_handed_on_is_named_for_what_made_it()
    {
        var (graph, plate, round, outline) = Suppressed();
        foreach (var format in new[] { ShapeFormat.Stl, ShapeFormat.ThreeMf, ShapeFormat.Gltf, ShapeFormat.Step, ShapeFormat.Brep })
        {
            var file = Exports.Write(await Evaluated(graph, round.Id), format, cancellationToken: Token);
            Assert.Equal(HandingOn.SuppressedCode, file.Warnings[0].Code);
            Assert.Contains("round", file.Warnings[0].Message, StringComparison.Ordinal);
            if (format == ShapeFormat.ThreeMf)
            {
                Assert.Equal(["plate"], Names3mf(file.Data)); // the body is the plate's, not the switched-off step's
            }
        }

        foreach (var format in new[] { ShapeFormat.Svg, ShapeFormat.Dxf })
        {
            var file = Exports.Write(await Evaluated(graph, outline.Id), format, cancellationToken: Token);
            Assert.Equal(HandingOn.SuppressedCode, file.Warnings[0].Code);
        }

        Assert.Contains("suppressed in Swarf", Suppressing.CSharp(await Evaluated(graph), "Model", Registry.Default), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_outline_of_a_sketch_that_is_off_is_refused_saying_why()
    {
        var (graph, _, _, outline) = Suppressed();
        var off = graph.Replace(outline with { Suppressed = true });
        var state = await Evaluated(off, outline.Id);
        var refused = Assert.Throws<ShapeExportException>(() => Exports.Write(state, ShapeFormat.Svg, cancellationToken: Token));
        Assert.Contains("outline is suppressed, and hands nothing on", refused.Message, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task The_banner_says_what_is_suppressed_for_a_mesh_a_slicer_and_the_C_sharp()
    {
        var (_, view, _) = Open();
        var (graph, _, round, _) = Suppressed();
        view.Store.Dispatch(s => Commands.Select(Commands.Edit(s, graph), round.Id));
        await Settle(view);
        await view.ExportShapeAsync(ShapeFormat.Stl);
        Assert.Contains("(swarf.suppressed)", Banner(view), StringComparison.Ordinal);
        await view.ExportAsync();
        Assert.Contains("is suppressed", Banner(view), StringComparison.Ordinal);
        var @base = Base();
        try
        {
            view.Slicer = Service(@base, new FakeLauncher(), [new Slicer("OrcaSlicer", @"C:\Orca\orca-slicer.exe")], desktop: Desktop.Windows);
            await view.OpenInSlicerAsync();
            Assert.Contains("(swarf.suppressed)", Banner(view), StringComparison.Ordinal);
        }
        finally
        {
            Clean(@base);
        }
    }
}
