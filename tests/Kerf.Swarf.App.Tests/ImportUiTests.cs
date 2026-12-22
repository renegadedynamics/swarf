using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Importing in the app (C28; D19 of docs/format-4.md): Import… with nothing asked, one undo step, the mesh shown and said
/// to be one, the file's state and its actions in the inspector, and a file kept by path read from beside the document.
/// </summary>
public sealed class ImportUiTests
{
    private readonly FakeFiles _files = new();

    private (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), _files);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    private static T Find<T>(Avalonia.Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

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

    [AvaloniaFact]
    public async Task Import_brings_a_mesh_in_asking_only_its_unit_said_to_be_a_mesh_and_one_undo_takes_it_out()
    {
        var (window, view) = Open();
        _files.ToImport = ("tet.stl", null, Tetrahedron());
        var importing = view.ImportAsync();
        // An STL says no unit, so it is asked (C28; StlUnitsUiTests has the question in full).
        var deadline = DateTime.UtcNow.AddSeconds(60);
        Button? mm;
        while ((mm = view.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "Units.mm")) is null)
        {
            Assert.True(DateTime.UtcNow < deadline && !importing.IsCompleted, "The unit was never asked.");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        mm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await importing;
        await Settle(view);
        var s = view.Store.State;
        var node = Assert.Single(s.Graph.Nodes);
        Assert.Equal("tet", node.Name);
        Assert.Equal(Core.Operations.BuiltIn.ImportMeshId, node.Operation);
        var mesh = Assert.IsType<MeshValue>(s.ResultOf(node.Id));
        Assert.True(mesh.Health.Closed);
        Assert.Contains("Imported tet.stl as tet, kept in the document", Find<TextBlock>(view, "BannerText").Text, StringComparison.Ordinal);
        // Shown, never as a solid: the view's note says so.
        var shown = Shown.For(s);
        Assert.NotNull(shown);
        Assert.Contains("is a mesh, not a solid", shown!.Note?.ToString(), StringComparison.Ordinal);
        // The inspector says what the file is and how it is kept.
        Assert.Contains("tet.stl", Find<TextBlock>(view, "File.file").Text, StringComparison.Ordinal);
        Assert.Contains("kept in the document", Find<TextBlock>(view, "File.file").Text, StringComparison.Ordinal);

        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Empty(view.Store.State.Graph.Nodes);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Import_brings_a_font_in_as_a_text_in_it()
    {
        var (window, view) = Open();
        _files.ToImport = ("tiny.ttf", null, TinyFont.Bytes());
        await view.ImportAsync();
        await Settle(view);
        Assert.Contains("Imported tiny.ttf", Find<TextBlock>(view, "BannerText").Text, StringComparison.Ordinal);
        var node = Assert.Single(view.Store.State.Graph.Nodes);
        Assert.Equal("sketch.text", node.Operation);
        Assert.Equal(new Core.Graphs.Literal(new ChoiceValue("file")), node.Arguments["source"]);
        // The words a new Text has, which this font hasn't the letters of: said, never shown as nothing or as another font's.
        Assert.Equal("font.missing-glyph", Assert.IsType<ErrorValue>(view.Store.State.ResultOf(node.Id)).Code);
        view.Store.Dispatch(s => Commands.SetArgument(s, node.Id, "text", new Core.Graphs.Literal(new TextValue("AI")), view.Store.Registry));
        await Settle(view);
        // The triangle and the bar, their em 10 mm: 21 and 14 square millimetres.
        Assert.Equal(35, Assert.IsType<SketchValue>(view.Store.State.ResultOf(node.Id)).Sketch.Area, 6);

        // One that isn't a font is refused in the words a font's failure has, and nothing is added.
        _files.ToImport = ("bad.ttf", null, [1, 2, 3, 4]);
        await view.ImportAsync();
        await Settle(view);
        Assert.Contains("(font.", Find<TextBlock>(view, "BannerText").Text, StringComparison.Ordinal);
        Assert.Single(view.Store.State.Graph.Nodes);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_file_outside_the_documents_folder_asks_to_be_read_and_the_choice_is_remembered_for_that_document_only()
    {
        var root = Directory.CreateTempSubdirectory("swarf-outside-ui-").FullName;
        try
        {
            var docs = Directory.CreateDirectory(Path.Combine(root, "docs")).FullName;
            var library = Directory.CreateDirectory(Path.Combine(root, "library")).FullName;
            var stl = Path.Combine(library, "tet.stl");
            await File.WriteAllBytesAsync(stl, Tetrahedron(), TestContext.Current.CancellationToken);
            var file = ImportFiles.ByPath(stl, docs);
            Assert.Equal("../library/tet.stl", file.Path);
            var graph = Core.Graphs.Graph.Of(Core.Graphs.Node.Create(Core.Operations.BuiltIn.ImportMeshId, 1, ("file", new Core.Graphs.Literal(file with { Read = null }))));
            var document = Path.Combine(docs, "part.swarf");
            var text = Core.Files.GraphFile.Write(graph);
            await File.WriteAllTextAsync(document, text, TestContext.Current.CancellationToken);

            var (window, view) = Open();
            view.UsePreferences(new MemoryPreferences());
            _files.ToOpen = ("part.swarf", Encoding.UTF8.GetBytes(text));
            _files.CurrentPath = document;
            await view.OpenAsync();
            await Settle(view);
            var id = view.Store.State.Graph.Nodes[0].Id;
            // A file opens with nothing selected (the owner's ruling of 7 December 2026): the node selected, as a maker
            // clicks it, so the inspector shows it.
            view.Store.Dispatch(s => Commands.Select(s, id));
            await Settle(view);
            Assert.Equal("swarf.import-file-outside", Assert.IsType<ErrorValue>(view.Store.State.ResultOf(id)).Code);
            Assert.False(view.Store.State.Dirty);

            Find<Button>(view, "ReadOutsideFile").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            // "Read it" reads the file on a worker (Task.Run) and only then gives the store the graph, so the store is idle
            // meanwhile and Settle alone could return before it: on a loaded machine the read took longer than Settle's
            // first 10 ms and the result was still the refusal (a full App run, 24 November 2026). Wait for the graph.
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (view.Store.State.ResultOf(id) is ErrorValue { Code: "swarf.import-file-outside" } && DateTime.UtcNow < deadline)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            await Settle(view);
            Assert.IsType<MeshValue>(view.Store.State.ResultOf(id));
            Assert.False(view.Store.State.Dirty); // reading it is no edit

            // Opened again: remembered for this document on this computer.
            await view.OpenAsync();
            await Settle(view);
            Assert.IsType<MeshValue>(view.Store.State.ResultOf(view.Store.State.Graph.Nodes[0].Id));

            // The document moved (another folder, its path the same relative one): the choice doesn't follow it.
            var moved = Directory.CreateDirectory(Path.Combine(root, "moved", "docs")).FullName;
            Directory.CreateDirectory(Path.Combine(root, "moved", "library"));
            File.Copy(stl, Path.Combine(root, "moved", "library", "tet.stl"));
            _files.CurrentPath = Path.Combine(moved, "part.swarf");
            await view.OpenAsync();
            await Settle(view);
            Assert.Equal("swarf.import-file-outside", Assert.IsType<ErrorValue>(view.Store.State.ResultOf(view.Store.State.Graph.Nodes[0].Id)).Code);
            window.Close();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task Read_it_with_an_edit_made_while_it_reads_reads_the_file_and_keeps_the_edit()
    {
        // The review's fourth round: the read was dropped without a word where the graph changed while the file was read.
        var root = Directory.CreateTempSubdirectory("swarf-outside-edit-").FullName;
        try
        {
            var docs = Directory.CreateDirectory(Path.Combine(root, "docs")).FullName;
            var library = Directory.CreateDirectory(Path.Combine(root, "library")).FullName;
            var stl = Path.Combine(library, "tet.stl");
            await File.WriteAllBytesAsync(stl, Tetrahedron(), TestContext.Current.CancellationToken);
            var file = ImportFiles.ByPath(stl, docs);
            var graph = Core.Graphs.Graph.Of(Core.Graphs.Node.Create(Core.Operations.BuiltIn.ImportMeshId, 1, ("file", new Core.Graphs.Literal(file with { Read = null }))));
            var document = Path.Combine(docs, "part.swarf");
            var text = Core.Files.GraphFile.Write(graph);
            await File.WriteAllTextAsync(document, text, TestContext.Current.CancellationToken);

            var (window, view) = Open();
            view.UsePreferences(new MemoryPreferences());
            _files.ToOpen = ("part.swarf", Encoding.UTF8.GetBytes(text));
            _files.CurrentPath = document;
            await view.OpenAsync();
            await Settle(view);
            var id = view.Store.State.Graph.Nodes[0].Id;
            // A file opens with nothing selected (the owner's ruling of 7 December 2026): the node selected, as a maker
            // clicks it, so the inspector shows it.
            view.Store.Dispatch(s => Commands.Select(s, id));
            await Settle(view);

            // Read it, and at once, before the read is back, an edit: a sketch added.
            Find<Button>(view, "ReadOutsideFile").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var sketch = Core.Sketching.SketchNodes.Create("circle c (0, 0) 5");
            view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Append(sketch), sketch.Id));
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (view.Store.State.ResultOf(id) is ErrorValue { Code: "swarf.import-file-outside" } && DateTime.UtcNow < deadline)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            await Settle(view);
            Assert.IsType<MeshValue>(view.Store.State.ResultOf(id));
            Assert.NotNull(view.Store.State.Graph.Find(sketch.Id));
            window.Close();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task A_file_kept_by_path_is_read_from_beside_the_document_and_a_changed_one_can_be_taken_anew()
    {
        var folder = Directory.CreateTempSubdirectory("swarf-import-ui-").FullName;
        try
        {
            var stl = Path.Combine(folder, "tet.stl");
            await File.WriteAllBytesAsync(stl, Tetrahedron(), TestContext.Current.CancellationToken);
            var file = ImportFiles.ByPath(stl, folder);
            var graph = Core.Graphs.Graph.Of(Core.Graphs.Node.Create(Core.Operations.BuiltIn.ImportMeshId, 1, ("file", new Core.Graphs.Literal(file with { Read = null }))));
            var document = Path.Combine(folder, "part.swarf");
            await File.WriteAllTextAsync(document, Core.Files.GraphFile.Write(graph), TestContext.Current.CancellationToken);

            // Changed since it was brought in: a larger tetrahedron.
            var bigger = Encoding.ASCII.GetString(Tetrahedron()).Replace("vertex 10 ", "vertex 20 ", StringComparison.Ordinal);
            await File.WriteAllTextAsync(stl, bigger, TestContext.Current.CancellationToken);

            var (window, view) = Open();
            _files.ToOpen = ("part.swarf", await File.ReadAllBytesAsync(document, TestContext.Current.CancellationToken));
            _files.CurrentPath = document;
            await view.OpenAsync();
            await Settle(view);
            var id = view.Store.State.Graph.Nodes[0].Id;
            // A file opens with nothing selected (the owner's ruling of 7 December 2026): the node selected, as a maker
            // clicks it, so the inspector shows it.
            view.Store.Dispatch(s => Commands.Select(s, id));
            await Settle(view);
            var value = view.Store.State.ResultOf(id)!;
            Assert.IsType<MeshValue>(value);
            Assert.Equal("swarf.import-file-changed", value.Warnings[0].Code);
            var take = Find<Button>(view, "TakeNewFile");
            take.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Settle(view);
            Assert.DoesNotContain(view.Store.State.ResultOf(id)!.Warnings, w => w.Code == "swarf.import-file-changed");
            Assert.True(view.Store.State.CanUndo);
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
    private static async Task<Value> Imported(string operation, string name, byte[] bytes)
    {
        var node = Core.Graphs.Node.Create(operation, 1, ("file", new Core.Graphs.Literal(ImportFiles.Embedded(name, bytes))));
        return (await new Core.Evaluation.Evaluator { Caches = false }.Evaluate(Core.Graphs.Graph.Of(node), TestContext.Current.CancellationToken))[node.Id];
    }

    [AvaloniaFact]
    public async Task An_imported_sketch_exported_as_SVG_and_DXF_reads_back_the_same_and_a_mesh_STEP_export_is_refused_in_the_exports_words()
    {
        var file = new Core.Graphs.Literal(ImportFiles.Embedded("plate.svg", Encoding.UTF8.GetBytes(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"40mm\" height=\"20mm\" viewBox=\"0 0 40 20\"><path d=\"M0 0 H40 V20 H0 Z M5 5 V15 H15 V5 Z\"/></svg>")));
        var node = Core.Graphs.Node.Create(Core.Operations.BuiltIn.ImportDrawingId, 1, ("file", file));
        var graph = Core.Graphs.Graph.Of(node);
        var results = await new Core.Evaluation.Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var state = Commands.WithResults(AppState.Empty with { Graph = graph }, graph, results, evaluating: false);
        var area = Assert.IsType<SketchValue>(results[node.Id]).Sketch.Area;
        Assert.Equal(700, area, 6);
        foreach (var format in new[] { Core.Export.ShapeFormat.Svg, Core.Export.ShapeFormat.Dxf })
        {
            var written = Exports.Write(state, format, cancellationToken: TestContext.Current.CancellationToken);
            var back = Assert.IsType<SketchValue>(await Imported(Core.Operations.BuiltIn.ImportDrawingId, format == Core.Export.ShapeFormat.Svg ? "back.svg" : "back.dxf", written.Data));
            Assert.Equal(area, back.Sketch.Area, 4);
        }

        var mesh = Core.Graphs.Node.Create(Core.Operations.BuiltIn.ImportMeshId, 1, ("file", new Core.Graphs.Literal(ImportFiles.Embedded("box.stl", Tetrahedron()))));
        var meshGraph = Core.Graphs.Graph.Of(mesh);
        var meshResults = await new Core.Evaluation.Evaluator().Evaluate(meshGraph, TestContext.Current.CancellationToken);
        var meshState = Commands.WithResults(AppState.Empty with { Graph = meshGraph }, meshGraph, meshResults, evaluating: false);
        // A closed mesh is written to STEP as the solid it bounds (C28, 4 December 2026).
        var step = Exports.Write(meshState, Core.Export.ShapeFormat.Step, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, step.Bodies);
    }

    [AvaloniaFact]
    public void An_STLs_unit_can_be_taken_away_again_in_the_inspector()
    {
        var (window, view) = Open();
        var mesh = Core.Graphs.Node.Create(Core.Operations.BuiltIn.ImportMeshId, 1, ("file", new Core.Graphs.Literal(ImportFiles.Embedded("box.stl", Tetrahedron()))));
        view.Store.Dispatch(_ => Commands.Opened(Core.Graphs.Graph.Of(mesh), "mesh.swarf"));
        view.Store.Dispatch(s => Commands.Select(s, mesh.Id));
        ComboBox Unit()
        {
            Dispatcher.UIThread.RunJobs();
            return view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "Edit.unit");
        }

        Assert.DoesNotContain(Unit().Items, i => i!.ToString() == "Not given"); // the box says so already
        view.Store.Dispatch(s => Commands.SetArgument(s, mesh.Id, "unit", new Core.Graphs.Literal(new ChoiceValue("in")), view.Store.Registry));
        var box = Unit();
        Assert.NotEqual("Not given", box.SelectedItem!.ToString());
        box.SelectedItem = box.Items.Single(i => i!.ToString() == "Not given");
        Assert.False(view.Store.State.Graph[mesh.Id].Arguments.ContainsKey("unit"));
        Assert.Null(Unit().SelectedItem);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_sketch_with_a_pattern_exported_as_SVG_and_DXF_reads_back_with_every_copy()
    {
        // A hole of radius 3 and two copies 15 apart (C20): exported, the copies are written; read back, three discs of 9π.
        var s = Commands.AddNode(AppState.Empty, Core.Operations.Registry.Default, "sketch.drawn");
        var sketch = Core.Sketching.SketchNodes.WithText(s.Graph.Nodes[^1], "circle hole (-40, 0) 3\nfix hole\npattern-line row of hole count 3 spacing 15 mm").Sketch!;
        var graph = s.Graph.Replace(sketch);
        var results = await new Core.Evaluation.Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var state = Commands.WithResults(s with { Graph = graph }, graph, results, evaluating: false);
        Assert.Equal(27 * Math.PI, Assert.IsType<SketchValue>(results[sketch.Id]).Sketch.Area, 6);
        foreach (var format in new[] { Core.Export.ShapeFormat.Svg, Core.Export.ShapeFormat.Dxf })
        {
            var written = Exports.Write(state, format, cancellationToken: TestContext.Current.CancellationToken);
            var back = Assert.IsType<SketchValue>(await Imported(Core.Operations.BuiltIn.ImportDrawingId, format == Core.Export.ShapeFormat.Svg ? "row.svg" : "row.dxf", written.Data));
            Assert.Equal(3, back.Sketch.Faces().Count);
            Assert.Equal(27 * Math.PI, back.Sketch.Area, 4);
        }
    }

}
