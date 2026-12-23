using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using static Kerf.Swarf.App.Tests.FocusKeysUiTests;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// An STL's unit asked on every import (C28; the owner's ruling of 2 December 2026): the question in the banner, saying the
/// guess and why, the guess first and the last answer the next default; answered by the keyboard as by a click, heard with
/// its answers; Cancel and Esc import nothing; the answer on the node, one undo step with the import; and the unit changed
/// afterwards in the inspector as an ordinary edit.
/// </summary>
public sealed class StlUnitsUiTests
{
    private readonly FakeFiles _files = new();
    private readonly MemoryPreferences _preferences = new();

    private (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), _files);
        view.UsePreferences(_preferences);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    /// <summary>A tetrahedron <paramref name="size"/> of the file's numbers along each axis, as text.</summary>
    private static byte[] Tetrahedron(double size)
    {
        var stl = new StringBuilder("solid t\r\n");
        double[][] v = [[0, 0, 0], [size, 0, 0], [0, size, 0], [0, 0, size]];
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

    private static byte[] Zip(params (string Name, string Text)[] entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in entries)
            {
                using var w = zip.CreateEntry(name).Open();
                w.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return stream.ToArray();
    }

    /// <summary>A box from the origin to (x, y, z), its twelve triangles facing out, as text: an uneven one shows which
    /// side the guess reads.</summary>
    private static byte[] Box(double x, double y, double z)
    {
        double[][] v = [[0, 0, 0], [x, 0, 0], [x, y, 0], [0, y, 0], [0, 0, z], [x, 0, z], [x, y, z], [0, y, z]];
        int[][] faces = [[0, 2, 1], [0, 3, 2], [4, 5, 6], [4, 6, 7], [0, 1, 5], [0, 5, 4], [1, 2, 6], [1, 6, 5], [2, 3, 7], [2, 7, 6], [3, 0, 4], [3, 4, 7]];
        var stl = new StringBuilder("solid box\n");
        foreach (var t in faces)
        {
            stl.Append("facet normal 0 0 0\nouter loop\n");
            foreach (var c in t)
            {
                stl.Append(System.Globalization.CultureInfo.InvariantCulture, $"vertex {v[c][0]} {v[c][1]} {v[c][2]}\n");
            }

            stl.Append("endloop\nendfacet\n");
        }

        return Encoding.ASCII.GetBytes(stl.Append("endsolid box\n").ToString());
    }

    private static T Find<T>(Avalonia.Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static List<Button> Answers(MainView view) =>
        [.. view.GetVisualDescendants().OfType<Button>().Where(b => b.Name?.StartsWith("Units.", StringComparison.Ordinal) == true && b.IsEffectivelyVisible)];

    /// <summary>Starts an import of a file and waits for its unit's question (the file is read off the UI thread first).</summary>
    private static Task<Task> Asked(Window window, MainView view) => Asked(window, view, view.ImportAsync());

    private static async Task<Task> Asked(Window window, MainView view, Task importing)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (Answers(view).Count == 0)
        {
            Assert.False(importing.IsCompleted, $"The import ended without asking: {Banners(view)}");
            Assert.True(DateTime.UtcNow < deadline, "The unit was never asked.");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        window.UpdateLayout();
        return importing;
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static string? UnitOf(Node node) => (node.Arguments.GetValueOrDefault("unit") as Literal)?.Value is ChoiceValue c ? c.Choice : null;

    [AvaloniaFact]
    public async Task Import_asks_an_STLs_unit_with_the_guess_first_said_with_why_and_the_answer_is_on_the_node_and_the_next_default()
    {
        var (window, view) = Open();
        _files.ToImport = ("tet.stl", null, Tetrahedron(10));
        var importing = await Asked(window, view);
        Assert.Contains("What unit is tet.stl in? STL says none. Its largest side is 10 mm in millimetres, 254 mm in inches or 100 mm in centimetres. " +
                        "Likely millimetres.", Banners(view), StringComparison.Ordinal);
        // The units the owner named, the guess first and marked, then Cancel: the question is each answer's help.
        Assert.Equal(["Units.mm", "Units.in", "Units.cm", "Units.Cancel"], Answers(view).Select(b => b.Name));
        Assert.Equal(["Millimetres", "Inches", "Centimetres", "Cancel"], Answers(view).Select(b => b.Content as string));
        Assert.Contains("accent", Answers(view)[0].Classes);
        Assert.All(Answers(view), b => Assert.StartsWith("What unit is tet.stl in?", AutomationProperties.GetHelpText(b), StringComparison.Ordinal));
        Assert.Empty(view.Store.State.Graph.Nodes); // nothing yet

        Click(Find<Button>(view, "Units.in"));
        await importing;
        await Settle(window, view);
        var node = Assert.Single(view.Store.State.Graph.Nodes);
        Assert.Equal("in", UnitOf(node));
        var mesh = Assert.IsType<MeshValue>(view.Store.State.ResultOf(node.Id));
        Assert.Equal(254, mesh.Health.Size.X, 1e-4);
        Assert.DoesNotContain(mesh.Warnings, w => w.Code == MeshImport.UnitAssumed);
        Assert.Equal("in", _preferences.Get(Importing.UnitsKey));

        // The next import offers inches first: the last answer, and a likely size in it.
        _files.ToImport = ("tet2.stl", null, Tetrahedron(4));
        importing = await Asked(window, view);
        Assert.Contains("Its largest side is 4 mm in millimetres, 102 mm in inches or 40 mm in centimetres. Likely inches.", Banners(view), StringComparison.Ordinal);
        Assert.Equal("Units.in", Answers(view)[0].Name);
        Click(Find<Button>(view, "Units.cm"));
        await importing;
        await Settle(window, view);
        Assert.Equal("cm", UnitOf(view.Store.State.Graph.Nodes[^1]));
        Assert.Equal("cm", _preferences.Get(Importing.UnitsKey));

        // One undo takes the import out, unit and all; redo brings it back with its unit.
        view.Store.Dispatch(Commands.Undo);
        await Settle(window, view);
        Assert.Single(view.Store.State.Graph.Nodes);
        view.Store.Dispatch(Commands.Redo);
        await Settle(window, view);
        Assert.Equal("cm", UnitOf(view.Store.State.Graph.Nodes[^1]));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_part_2_across_offers_inches_first_saying_why()
    {
        var (window, view) = Open();
        _files.ToImport = ("pin.stl", null, Tetrahedron(2));
        var importing = await Asked(window, view);
        Assert.Contains("Its largest side is 2 mm in millimetres, 51 mm in inches or 20 mm in centimetres. Likely inches.", Banners(view), StringComparison.Ordinal);
        Assert.Equal("Units.in", Answers(view)[0].Name);
        // Millimetres taken all the same: the maker's answer, said as chosen, never warned as assumed.
        Click(Find<Button>(view, "Units.mm"));
        await importing;
        await Settle(window, view);
        var node = Assert.Single(view.Store.State.Graph.Nodes);
        Assert.Equal("mm", UnitOf(node));
        Assert.DoesNotContain(view.Store.State.ResultOf(node.Id)!.Warnings, w => w.Code == MeshImport.UnitAssumed);
        window.Close();
    }

    [AvaloniaFact]
    public async Task By_the_keyboard_the_first_Tab_reaches_the_guess_and_Enter_takes_it_and_the_question_is_heard_with_its_answers()
    {
        var (window, view) = Open();
        var heard = new List<string>();
        view.Announcer.Announced += (words, _) => heard.Add(words);
        _files.ToImport = ("tet.stl", null, Tetrahedron(10));
        var importing = await Asked(window, view);
        Assert.Contains(heard, w => w.StartsWith("What unit is tet.stl in?", StringComparison.Ordinal) &&
                                   w.Contains("Millimetres, or Inches, or Centimetres, or Cancel: Esc answers Cancel.", StringComparison.Ordinal));
        window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Units.mm", (Focused(window) as Control)?.Name);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await importing;
        await Settle(window, view);
        Assert.Equal("mm", UnitOf(Assert.Single(view.Store.State.Graph.Nodes)));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Cancel_and_Esc_import_nothing_and_say_so_and_the_last_answer_is_kept()
    {
        var (window, view) = Open();
        _preferences.Set(Importing.UnitsKey, "cm");
        _files.ToImport = ("tet.stl", null, Tetrahedron(10));
        var importing = await Asked(window, view);
        Click(Find<Button>(view, "Units.Cancel"));
        await importing;
        await Settle(window, view);
        Assert.Empty(view.Store.State.Graph.Nodes);
        Assert.Contains("tet.stl wasn't imported: no unit was chosen for it.", Banners(view), StringComparison.Ordinal);

        importing = await Asked(window, view);
        await Press(window, view, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        // Answered by Esc: the import ends (never awaited blind, so a question Esc left waiting fails here, not hangs).
        Assert.True(importing.IsCompleted, "Esc didn't answer the question.");
        Assert.Empty(Answers(view));
        await importing;
        Assert.Empty(view.Store.State.Graph.Nodes);
        Assert.False(view.Store.State.CanUndo);
        Assert.Equal("cm", _preferences.Get(Importing.UnitsKey));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_3MF_says_its_own_unit_so_nothing_is_asked()
    {
        var (window, view) = Open();
        var model = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<model xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\" unit=\"millimeter\"><resources>" +
                    "<object id=\"1\" type=\"model\"><mesh><vertices><vertex x=\"0\" y=\"0\" z=\"0\"/><vertex x=\"10\" y=\"0\" z=\"0\"/><vertex x=\"0\" y=\"10\" z=\"0\"/>" +
                    "<vertex x=\"0\" y=\"0\" z=\"10\"/></vertices><triangles><triangle v1=\"0\" v2=\"2\" v3=\"1\"/><triangle v1=\"0\" v2=\"1\" v3=\"3\"/>" +
                    "<triangle v1=\"0\" v2=\"3\" v3=\"2\"/><triangle v1=\"1\" v2=\"2\" v3=\"3\"/></triangles></mesh></object></resources><build><item objectid=\"1\"/></build></model>";
        _files.ToImport = ("tet.3mf", null, Zip(("[Content_Types].xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"model\" ContentType=\"application/vnd.ms-package.3dmanufacturing-3dmodel+xml\"/></Types>"),
            ("_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rel0\" Target=\"/3D/3dmodel.model\" Type=\"http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel\"/></Relationships>"),
            ("3D/3dmodel.model", model)));
        await view.ImportAsync();
        await Settle(window, view);
        var node = Assert.Single(view.Store.State.Graph.Nodes);
        Assert.Null(UnitOf(node));
        Assert.Empty(view.Store.State.ResultOf(node.Id)!.Warnings);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Its_unit_changed_in_the_inspector_is_an_ordinary_edit_undone_and_redone()
    {
        var (window, view) = Open();
        _files.ToImport = ("tet.stl", null, Tetrahedron(10));
        var importing = await Asked(window, view);
        Click(Find<Button>(view, "Units.mm"));
        await importing;
        await Settle(window, view);
        var id = view.Store.State.Graph.Nodes[0].Id;
        var combo = Find<ComboBox>(view, "Edit.unit");
        combo.SelectedItem = combo.Items.Cast<object>().Single(i => i.ToString() == "Inches");
        await Settle(window, view);
        Assert.Equal("in", UnitOf(view.Store.State.Graph[id]));
        Assert.Equal(254, Assert.IsType<MeshValue>(view.Store.State.ResultOf(id)).Health.Size.X, 1e-4);
        view.Store.Dispatch(Commands.Undo);
        await Settle(window, view);
        Assert.Equal("mm", UnitOf(view.Store.State.Graph[id]));
        Assert.Equal(10, Assert.IsType<MeshValue>(view.Store.State.ResultOf(id)).Health.Size.X, 1e-4);
        view.Store.Dispatch(Commands.Redo);
        await Settle(window, view);
        Assert.Equal("in", UnitOf(view.Store.State.Graph[id]));
        // An edit of the node's, never the next import's default: that is the last answer to the question.
        Assert.Equal("mm", _preferences.Get(Importing.UnitsKey));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_document_whose_STL_unit_nobody_gave_warns_shows_Not_given_and_Millimetres_chosen_ends_the_warning()
    {
        // As the command line or an assistant leaves it without units.
        var node = Node.Create(Core.Operations.BuiltIn.ImportMeshId, 1, ("file", new Literal(ImportFiles.Embedded("tet.stl", Tetrahedron(10)))));
        var older = GraphFile.Write(Graph.Of(node));
        var (window, view) = Open();
        _files.ToOpen = ("unset.swarf", Encoding.UTF8.GetBytes(older));
        await view.OpenAsync();
        await Settle(window, view);
        var id = view.Store.State.Graph.Nodes[0].Id;
        Assert.Null(UnitOf(view.Store.State.Graph[id]));
        Assert.False(view.Store.State.Dirty);
        var value = Assert.IsType<MeshValue>(view.Store.State.ResultOf(id));
        Assert.Equal([MeshImport.UnitAssumed], value.Warnings.Select(w => w.Code));
        view.Store.Dispatch(s => Commands.Select(s, id));
        await Settle(window, view);
        var combo = Find<ComboBox>(view, "Edit.unit");
        Assert.Null(combo.SelectedItem);
        Assert.Equal("Not given", combo.PlaceholderText);
        // Millimetres chosen now is the maker's: the warning goes.
        combo.SelectedItem = combo.Items.Cast<object>().Single(i => i.ToString() == "Millimetres");
        await Settle(window, view);
        Assert.Empty(view.Store.State.ResultOf(id)!.Warnings);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Kept_by_path_its_unit_holds_when_the_file_changes_on_disk_and_the_new_file_is_taken()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-stl-units-").FullName;
        try
        {
            var stl = Path.Combine(folder, "tet.stl");
            await File.WriteAllBytesAsync(stl, Tetrahedron(4), TestContext.Current.CancellationToken);
            var file = ImportFiles.ByPath(stl, folder);
            var graph = Graph.Of(Node.Create(Core.Operations.BuiltIn.ImportMeshId, 1, ("file", new Literal(file with { Read = null })), ("unit", new Literal(new ChoiceValue("in")))));
            var document = Path.Combine(folder, "part.swarf");
            await File.WriteAllTextAsync(document, GraphFile.Write(graph), TestContext.Current.CancellationToken);
            // Changed after it was brought in: twice the size.
            await File.WriteAllBytesAsync(stl, Tetrahedron(8), TestContext.Current.CancellationToken);

            var (window, view) = Open();
            _files.ToOpen = ("part.swarf", await File.ReadAllBytesAsync(document, TestContext.Current.CancellationToken));
            _files.CurrentPath = document;
            await view.OpenAsync();
            await Settle(window, view);
            var id = view.Store.State.Graph.Nodes[0].Id;
            // A file opens with nothing selected (the owner's ruling of 7 December 2026): the node selected, as a maker
            // clicks it, so the inspector shows it.
            view.Store.Dispatch(s => Commands.Select(s, id));
            await Settle(window, view);
            var value = Assert.IsType<MeshValue>(view.Store.State.ResultOf(id));
            Assert.Equal(8 * 25.4, value.Health.Size.X, 1e-4); // held in single precision, as every mesh shown is
            Assert.Equal(["swarf.import-file-changed"], value.Warnings.Select(w => w.Code));
            Click(Find<Button>(view, "TakeNewFile"));
            await Settle(window, view);
            Assert.Equal("in", UnitOf(view.Store.State.Graph[id]));
            Assert.Empty(view.Store.State.ResultOf(id)!.Warnings);
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
    [AvaloniaFact]
    public async Task The_guess_reads_the_largest_side_of_an_uneven_part()
    {
        var (window, view) = Open();
        // 100 × 100 × 2: by its largest side a likely part in millimetres; by its smallest, it would look like inches.
        _files.ToImport = ("plate.stl", null, Box(100, 100, 2));
        var importing = await Asked(window, view);
        Assert.Contains("Its largest side is 100 mm in millimetres, 2.5 m in inches or 1 m in centimetres. Likely millimetres.", Banners(view), StringComparison.Ordinal);
        Assert.Equal("Units.mm", Answers(view)[0].Name);
        Click(Find<Button>(view, "Units.Cancel"));
        await importing;
        window.Close();
    }

    [AvaloniaFact]
    public async Task With_inches_last_a_30_mm_part_offers_inches_first_but_says_every_reading()
    {
        // The review's case: likely in both units, so the guess is the last answer; the question must show the other.
        var (window, view) = Open();
        _preferences.Set(Importing.UnitsKey, "in");
        _files.ToImport = ("clip.stl", null, Box(30, 20, 10));
        var importing = await Asked(window, view);
        Assert.Contains("Its largest side is 30 mm in millimetres, 762 mm in inches or 300 mm in centimetres. Likely inches.",
                        Banners(view), StringComparison.Ordinal);
        Assert.Equal("Units.in", Answers(view)[0].Name);
        Click(Find<Button>(view, "Units.mm"));
        await importing;
        await Settle(window, view);
        Assert.Equal("mm", UnitOf(Assert.Single(view.Store.State.Graph.Nodes)));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Taking_a_guess_made_from_the_size_is_remembered_as_the_next_default()
    {
        var (window, view) = Open();
        _files.ToImport = ("pin.stl", null, Tetrahedron(2));
        var importing = await Asked(window, view);
        Assert.Equal("Units.in", Answers(view)[0].Name);
        Click(Answers(view)[0]);
        await importing;
        await Settle(window, view);
        Assert.Equal("in", _preferences.Get(Importing.UnitsKey));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_next_default_is_read_from_the_preferences_file_when_asked_not_from_the_copy_read_at_start()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-stl-prefs-").FullName;
        try
        {
            var view = new MainView(new AppStore(OnUi.Post()), _files);
            view.UsePreferences(new FilePreferences(folder));
            var window = new Window { Width = 1440, Height = 900, Content = view };
            window.Show();
            // Another Swarf running at once answers centimetres after this one started.
            new FilePreferences(folder).Set(Importing.UnitsKey, "cm");
            _files.ToImport = ("tet.stl", null, Tetrahedron(10));
            var importing = await Asked(window, view);
            Assert.Equal("Units.cm", Answers(view)[0].Name);
            Click(Answers(view)[^1]);
            await importing;
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task A_document_replaced_while_the_question_waits_withdraws_it_and_gets_no_import()
    {
        var (window, view) = Open();
        var first = view.Store.State.Document;
        _files.ToImport = ("tet.stl", null, Tetrahedron(10));
        var importing = await Asked(window, view);
        _files.ToOpen = ("other.swarf", Encoding.UTF8.GetBytes(GraphFile.Write(Graph.Empty)));
        await view.OpenAsync();
        await Settle(window, view);
        Assert.NotSame(first, view.Store.State.Document);
        Assert.True(importing.IsCompleted, "The question wasn't withdrawn.");
        await importing;
        Assert.Empty(Answers(view));
        Assert.Empty(view.Store.State.Graph.Nodes);
        Assert.Contains("Withdrawn: \"What unit is tet.stl in?", Banners(view), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Choose_file_for_an_STL_asks_its_unit_the_nodes_own_first_and_takes_file_and_unit_in_one_edit()
    {
        var (window, view) = Open();
        _files.ToImport = ("tet.stl", null, Tetrahedron(4));
        var importing = await Asked(window, view);
        Click(Find<Button>(view, "Units.in"));
        await importing;
        await Settle(window, view);
        var id = view.Store.State.Graph.Nodes[0].Id;

        // A millimetre file of a larger part chosen again: asked, the node's inches first, saying why.
        _preferences.Set(Importing.UnitsKey, "mm");
        _files.ToImport = ("bigger.stl", null, Tetrahedron(120));
        var choosing = await Asked(window, view, view.ChooseFileAgainAsync(id));
        Assert.Contains("Its largest side is 120 mm in millimetres", Banners(view), StringComparison.Ordinal);
        Assert.Contains("The node it replaces the file of is in inches.", Banners(view), StringComparison.Ordinal);
        Assert.Equal("Units.in", Answers(view)[0].Name);
        Click(Find<Button>(view, "Units.mm"));
        await choosing;
        await Settle(window, view);
        Assert.Equal("mm", UnitOf(view.Store.State.Graph[id]));
        Assert.Equal(120, Assert.IsType<MeshValue>(view.Store.State.ResultOf(id)).Health.Size.X, 1e-4);
        // One edit: undo puts back the old file and its inches together.
        view.Store.Dispatch(Commands.Undo);
        await Settle(window, view);
        Assert.Equal("in", UnitOf(view.Store.State.Graph[id]));
        Assert.Equal(4 * 25.4, Assert.IsType<MeshValue>(view.Store.State.ResultOf(id)).Health.Size.X, 1e-4);

        // Cancelled: the file isn't changed, said.
        _files.ToImport = ("bigger.stl", null, Tetrahedron(120));
        choosing = await Asked(window, view, view.ChooseFileAgainAsync(id));
        Click(Find<Button>(view, "Units.Cancel"));
        await choosing;
        await Settle(window, view);
        Assert.Equal("in", UnitOf(view.Store.State.Graph[id]));
        Assert.Contains("bigger.stl wasn't taken: no unit was chosen for it.", Banners(view), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_STL_chosen_for_a_node_of_another_kind_is_refused_before_anything_is_asked_or_remembered()
    {
        var (window, view) = Open();
        var drawing = Node.Create(Core.Operations.BuiltIn.ImportDrawingId, 1, ("file", new Literal(ImportFiles.Embedded("plate.svg", Encoding.UTF8.GetBytes(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"20mm\" height=\"10mm\" viewBox=\"0 0 20 10\"><rect width=\"20\" height=\"10\"/></svg>")))));
        view.Store.Dispatch(s => Commands.Edit(s, Graph.Of(drawing), drawing.Id));
        await Settle(window, view);
        _files.ToImport = ("tet.stl", null, Tetrahedron(2));
        await view.ChooseFileAgainAsync(drawing.Id);
        await Settle(window, view);
        Assert.Empty(Answers(view));
        Assert.Contains("(swarf.import-wrong-kind)", Banners(view), StringComparison.Ordinal);
        Assert.Null(_preferences.Get(Importing.UnitsKey));
        Assert.Equal("plate.svg", Importing.FileOf(view.Store.State.Graph[drawing.Id])!.Name);
        window.Close();
    }
}
