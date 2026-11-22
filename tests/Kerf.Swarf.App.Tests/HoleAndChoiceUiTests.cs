using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Driven choices, the document's screw table and its export settings in the inspector (D15, D18 of docs/format-4.md):
/// a choice's list offers the Choice nodes that can drive it, and choosing one makes the reference; a Choice node edits
/// the options it offers and is a parameter in the strip; a Hole's size shows the document's row, and a figure changed
/// there changes the document; a size the document hasn't is added from Swarf's table; and with nothing selected, the
/// export tolerance is set as an edit. Headless.
/// </summary>
public sealed class HoleAndChoiceUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 1200, Content = view };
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

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static void Type(Window window, TextBox box, string text)
    {
        box.Focus();
        box.Text = text;
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    }

    // A picture of the window, in the tests' screenshots folder, to look the inspector over.
    private static void Shot(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame()!;
        var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(folder);
        frame.Save(Path.Combine(folder, name), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    private static Literal Offering(string key, params string[] of) => new(new ChoiceValue(key) { Of = of });

    /// <summary>A plate, a Choice node named screw offering M3 or M5, and a Hole at the middle of the plate's top, selected.</summary>
    private static async Task<(Window Window, MainView View, NodeId Hole, NodeId Screw)> Drilled()
    {
        var (window, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        var plate = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, Core.Operations.BuiltIn.ChoiceNode));
        var screw = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.Rename(Commands.SetArgument(s, screw, "value", Offering("M3", "M3", "M5")), screw, "screw"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.hole"));
        var hole = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.SetArgument(Commands.SetArgument(s, hole, "at", Core.Operations.Literals.Vector(0, 0, 10)), hole, "target",
                                                      new NodeReference(plate)));
        await Settle(view);
        return (window, view, hole, screw);
    }

    [AvaloniaFact]
    public async Task A_choices_list_offers_the_Choice_nodes_that_can_drive_it_and_choosing_one_makes_the_reference()
    {
        var (_, view, hole, screw) = await Drilled();
        var size = Find<ComboBox>(view, "Edit.size");
        var items = size.Items.Select(i => i!.ToString()).ToList();
        // The document's row first (M3, copied in when the Hole was made), Custom, Swarf's others, then the Choice node.
        Assert.Equal("M3", items[0]);
        Assert.Contains("Custom", items);
        Assert.Contains("M5 (from Swarf's table)", items);
        Assert.Equal("From screw (M3, M5)", items[^1]);
        // The Kind's list doesn't offer screw, whose options aren't kinds.
        Assert.DoesNotContain(Find<ComboBox>(view, "Edit.kind").Items, i => i!.ToString()!.StartsWith("From", StringComparison.Ordinal));

        size.SelectedItem = size.Items[^1];
        await Settle(view);
        Assert.Equal(new NodeReference(screw), view.Store.State.Graph[hole].Arguments["size"]);
        Assert.NotNull(view.Store.State.Graph.Row(TableKind.Screws, "M5")); // copied in as the Choice node was wired to the size
        Assert.IsType<PartValue>(view.Store.State.ResultOf(hole));
    }

    [AvaloniaFact]
    public async Task A_Choice_node_edits_its_options_and_is_a_parameter_in_the_strip()
    {
        var (window, view, _, screw) = await Drilled();
        view.Store.Dispatch(s => Commands.Select(s, screw));
        await Settle(view);
        Type(window, Find<TextBox>(view, "Edit.options"), "M3, M3");
        await Settle(view);
        Assert.Contains("the option \"M3\" is there twice", Find<TextBlock>(view, "Problem.options").Text);

        Type(window, Find<TextBox>(view, "Edit.options"), "m4, M5");
        await Settle(view);
        // The option it held is gone, so it holds the first left; m4, typed in another case, is written as M4 is spelled.
        var held = (ChoiceValue)((Literal)view.Store.State.Graph[screw].Arguments["value"]).Value;
        Assert.Equal("M4", held.Choice);
        Assert.Equal(["M4", "M5"], held.Of!);

        Find<CheckBox>(view, "Edit.parameter").IsChecked = true;
        await Settle(view);
        var strip = Find<ComboBox>(view, "Parameter.screw");
        strip.SelectedItem = "M5";
        await Settle(view);
        Assert.Equal("M5", ((ChoiceValue)((Literal)view.Store.State.Graph[screw].Arguments["value"]).Value).Choice);
    }

    [AvaloniaFact]
    public async Task A_figure_of_the_documents_row_changed_in_the_inspector_changes_every_hole_of_that_size()
    {
        var (window, view, hole, _) = await Drilled();
        Find<TextBox>(view, "Row.clearance").BringIntoView();
        Shot(window, "hole-size-row.png");
        var before = ((PartValue)view.Store.State.ResultOf(hole)!).Part.Volume;
        Type(window, Find<TextBox>(view, "Row.clearance"), "3.5 mm");
        await Settle(view);
        Assert.Equal(3.5, view.Store.State.Graph.Row(TableKind.Screws, "M3")!.Number("clearance"));
        // A through hole 10 mm long, 3.4 mm across before and 3.5 now: π × (1.75² − 1.7²) × 10 = 5.42 mm³ more taken away.
        var after = ((PartValue)view.Store.State.ResultOf(hole)!).Part.Volume;
        Assert.Equal(before - Math.PI * (1.75 * 1.75 - 1.7 * 1.7) * 10, after, 6);

        Type(window, Find<TextBox>(view, "Row.clearance"), "-1 mm");
        await Settle(view);
        Assert.Contains("can't be the clearance hole", Find<TextBlock>(view, "RowProblem.clearance").Text);
        Assert.Equal(3.5, view.Store.State.Graph.Row(TableKind.Screws, "M3")!.Number("clearance"));
    }

    [AvaloniaFact]
    public async Task A_size_the_document_has_no_row_for_is_added_from_Swarfs_table()
    {
        var (_, view, hole, _) = await Drilled();
        view.Store.Dispatch(s => Commands.Edit(s, s.Graph.WithoutRow(TableKind.Screws, "M3")));
        await Settle(view);
        Assert.Equal(Core.Operations.BuiltIn.NoRow, Assert.IsType<ErrorValue>(view.Store.State.ResultOf(hole)).Code);
        // The error's own remedy is under it, as well as under the size: either adds the row.
        Assert.Equal("Add M3 from Swarf's table", Find<Button>(view, "ErrorAddRow").Content);
        Find<Button>(view, "AddRow").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.NotNull(view.Store.State.Graph.Row(TableKind.Screws, "M3"));
        Assert.IsType<PartValue>(view.Store.State.ResultOf(hole));
    }

    [AvaloniaFact]
    public async Task With_nothing_selected_the_export_tolerance_is_set_as_an_edit_that_undo_takes_back()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => s with { Selected = null });
        await Settle(view);
        Type(window, Find<TextBox>(view, "Export.tolerance"), "0,05 mm");
        await Settle(view);
        Assert.Equal(0.05, view.Store.State.Graph.Settings.Export.Millimetres);
        Type(window, Find<TextBox>(view, "Export.angle"), "100°");
        await Settle(view);
        Assert.Contains("at most 90°", Find<TextBlock>(view, "ExportProblem.angle").Text);
        Shot(window, "document-settings.png");
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);
        Assert.Equal(0.01, view.Store.State.Graph.Settings.Export.Millimetres);
    }

    [AvaloniaFact]
    public async Task A_figure_that_gives_away_a_slip_is_said_under_the_row()
    {
        var (window, view, _, _) = await Drilled();
        Type(window, Find<TextBox>(view, "Row.clearance"), "34 mm");
        await Settle(view);
        Assert.Equal("M3's counterbore, 6.5 mm, isn't wider than its clearance hole, 34 mm.", Find<TextBlock>(view, "RowDoubt").Text);
    }

    [AvaloniaFact]
    public async Task A_Hole_whose_size_a_call_gives_offers_that_sizes_row_and_adds_it()
    {
        // drill(shape, size) is a Hole sized by its input; the call gives M5, and the document has no M5 (a file made so).
        var hole = Core.Graphs.Node.Create("op.hole", 1, ("at", Core.Operations.Literals.Vector(0, 0, 5)), ("target", new Input("shape")), ("size", new Input("size")));
        var function = new Function("fn.drill", "drill", [new FunctionInput("shape", ValueKind.Part), new FunctionInput("size", ValueKind.Choice)], [hole]);
        var mm = (double x) => new Literal(new NumberValue(x, Dimension.Length));
        var plate = Core.Graphs.Node.Create("part.box", 1, ("length", mm(40)), ("width", mm(20)), ("height", mm(10)));
        var call = Core.Graphs.Node.Create("fn.drill", 1, ("shape", new NodeReference(plate.Id)), ("size", new Literal(new ChoiceValue("M5"))));
        var (_, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, call) with { Functions = [function] }, "drill.swarf"));
        view.Store.Dispatch(s => Commands.Select(Commands.EditFunction(s, "fn.drill"), hole.Id));
        await Settle(view);
        Find<Button>(view, "AddRow").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Equal(Core.Graphs.TableLibrary.Swarf.Row(TableKind.Screws, "M5"), view.Store.State.Graph.Row(TableKind.Screws, "M5"));
        Assert.Equal("This document's M5. Its source: " + view.Store.State.Graph.Row(TableKind.Screws, "M5")!.Source + ". A change here changes every hole of this size.",
                     view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text?.StartsWith("This document's M5", StringComparison.Ordinal) == true).Text);
    }

    [AvaloniaFact]
    public async Task A_paste_whose_size_differs_here_says_which_figures_and_offers_to_keep_the_copied_ones()
    {
        // Copied from a document whose M3 is opened to 3.6 mm, into this one, whose M3 is Swarf's.
        var (_, view, hole, _) = await Drilled();
        var opened = view.Store.State.Graph.Row(TableKind.Screws, "M3")!.With("clearance", new Literal(new NumberValue(3.6, Dimension.Length)));
        var clip = Clip.Of(view.Store.State.Graph.WithRow(TableKind.Screws, opened), hole)!;
        view.Store.Dispatch(s => Commands.Paste(s, view.Store.Registry, clip).State);
        await Settle(view);
        Assert.Contains("its clearance hole is 3.4 mm here and 3.6 mm in the copy", Find<TextBlock>(view, "ToldText").Text);
        Find<Button>(view, "KeepCopied.M3").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        var pasted = view.Store.State.Graph.Nodes[^1];
        Assert.Equal(3.6, ((NumberValue)((Literal)pasted.Arguments["diameter"]).Value).Number);
    }

    [AvaloniaFact]
    public async Task A_row_kept_as_the_makers_own_can_be_forgotten_and_the_document_keeps_it()
    {
        var (window, view, _, _) = await Drilled();
        var preferences = new MemoryPreferences { };
        preferences.Set("welcome-seen", "yes");
        view.UsePreferences(preferences);
        Type(window, Find<TextBox>(view, "Row.clearance"), "3.6 mm");
        await Settle(view);
        Find<Button>(view, "KeepRow").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.True(view.Store.State.Library.IsMakers(TableKind.Screws, "M3"));
        // Kept with a source that is true of it: its figures aren't the standard's.
        Assert.StartsWith("edited; was ISO 273", view.Store.State.Library.Row(TableKind.Screws, "M3")!.Source);

        Find<Button>(view, "ForgetRow").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.False(view.Store.State.Library.IsMakers(TableKind.Screws, "M3"));
        Assert.Equal(Core.Graphs.TableLibrary.Swarf.Row(TableKind.Screws, "M3"), view.Store.State.Library.Row(TableKind.Screws, "M3"));
        Assert.Equal(3.6, view.Store.State.Graph.Row(TableKind.Screws, "M3")!.Number("clearance")); // this document keeps it
        Assert.Null(MakersRows.Read(preferences).Library.Makers.FirstOrDefault()?.Row("M3"));
    }

    [AvaloniaFact]
    public async Task The_documents_table_removes_a_row_nothing_names()
    {
        var (window, view, hole, _) = await Drilled();
        Type(window, Find<TextBox>(view, "Row.clearance"), "3.6 mm"); // edited: the maker's work, kept when unused
        await Settle(view);
        view.Store.Dispatch(s => Commands.SetArgument(s, hole, "size", new Literal(new ChoiceValue("M5")), view.Store.Registry));
        view.Store.Dispatch(s => s with { Selected = null });
        await Settle(view);
        Assert.Throws<Xunit.Sdk.XunitException>(() => Find<Button>(view, "RemoveRow.M5")); // M5 is used
        Find<Button>(view, "RemoveRow.M3").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Null(view.Store.State.Graph.Row(TableKind.Screws, "M3"));
    }
}
