using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Selectors = Kerf.Swarf.State.Selectors;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The inspector's plane and axis editors (D10 of docs/format-4.md): what is set, in words; a standard plane or axis
/// chosen from the list; a plane's distance along its normal; a face picked in the view and given to the input from the
/// picks panel; and what is refused, said under the input. Headless; screenshots in both themes.
/// </summary>
public sealed class PlaneEditorUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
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

    private static Argument? Argument(MainView view, string name) => view.Store.State.Graph.Nodes[^1].Arguments.GetValueOrDefault(name);

    [AvaloniaFact]
    public async Task A_plane_is_chosen_moved_along_its_normal_and_said_in_words()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.split"));
        await Settle(view);
        Assert.Equal("XY", Find<TextBlock>(view, "Words.plane").Text);

        var source = Find<ComboBox>(view, "Source.plane");
        Assert.Equal(["XY", "XZ", "YZ", "A face, picked in the view"], source.Items.Take(4).Select(i => i!.ToString()));
        source.SelectedItem = source.Items.First(i => i!.ToString() == "XZ");
        await Settle(view);
        Assert.Equal(new Literal(PlaneValue.Named("XZ")!), Argument(view, "plane"));

        Type(window, Find<TextBox>(view, "Edit.plane.distance"), "2 mm");
        await Settle(view);
        Assert.Equal("XZ, 2 mm towards −Y", Find<TextBlock>(view, "Words.plane").Text);
        var moved = Assert.IsType<Call>(Argument(view, "plane"));
        Assert.Equal("plane.offset", moved.Operation);

        // Choosing another standard plane keeps the distance; nought takes it away.
        source = Find<ComboBox>(view, "Source.plane");
        source.SelectedItem = source.Items.First(i => i!.ToString() == "XY");
        await Settle(view);
        Assert.Equal("XY, 2 mm up", Find<TextBlock>(view, "Words.plane").Text);
        Type(window, Find<TextBox>(view, "Edit.plane.distance"), "0");
        await Settle(view);
        Assert.Equal(new Literal(PlaneValue.Named("XY")!), Argument(view, "plane"));

        // What it can't read is said, and nothing changes.
        Type(window, Find<TextBox>(view, "Edit.plane.distance"), "30°");
        await Settle(view);
        Assert.True(Find<TextBlock>(view, "Problem.plane.distance").IsVisible);
        Assert.Equal(new Literal(PlaneValue.Named("XY")!), Argument(view, "plane"));
    }

    [AvaloniaFact]
    public async Task A_face_given_for_a_plane_reads_as_the_face_and_a_curved_one_is_refused_under_the_input()
    {
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.Rename(s, s.Graph.Nodes[0].Id, "plate"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.mirror"));
        await Settle(view);
        var plate = view.Store.State.Graph.Nodes[0];
        var mirror = view.Store.State.Graph.Nodes[^1].Id;

        // Picking the box's +X face, as the view does, then the picks panel's "Use for Mirror's Plane".
        var side = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.X).Last()"), new NodeReference(plate.Id));
        view.Store.Dispatch(s => Commands.SetArgument(s, mirror, "plane", side, registry));
        await Settle(view);
        Assert.StartsWith("the face", Find<TextBlock>(view, "Words.plane").Text);
        Assert.False(Find<TextBlock>(view, "Refused.plane").IsVisible);
        Assert.IsType<PartValue>(view.Store.State.ResultOf(mirror));

        // A selector of every face: refused, saying what it was given, under the input.
        var all = Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(""), new NodeReference(plate.Id));
        view.Store.Dispatch(s => Commands.SetArgument(s, mirror, "plane", all, registry));
        await Settle(view);
        var refused = Find<TextBlock>(view, "Refused.plane");
        Assert.True(refused.IsVisible);
        Assert.StartsWith("Plane takes a plane, or one flat face; it was given 6 faces.", refused.Text);
    }

    [AvaloniaFact]
    public async Task A_revolves_axis_offers_the_sketchs_own_first_and_says_where_each_is_now()
    {
        // F9b (D10): the sketch's vertical, a new Revolve's, and its horizontal head the list, by the words the messages
        // use; the words under the input say which line each is now. A fixed axis is chosen as before.
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, Core.Operations.Flow.Sketch));
        await Settle(view);
        var sketch = view.Store.State.Graph.Nodes[^1].Id;
        view.Store.Dispatch(s => Commands.SetArgument(s, sketch, "plane", new Literal(PlaneValue.Named("XZ")!), registry));
        view.Store.Dispatch(s => Commands.AddNode(s with { Sketching = null, Selected = sketch }, registry, "op.revolve"));
        await Settle(view);
        Assert.Same(SketchFrame.Vertical, Argument(view, "axis"));
        Assert.Equal("the sketch's vertical: Z", Find<TextBlock>(view, "Words.axis").Text);
        var source = Find<ComboBox>(view, "Source.axis");
        Assert.Equal(["The sketch's vertical", "The sketch's horizontal", "X", "Y", "Z", "An edge or a face, picked in the view"],
            source.Items.Take(6).Select(i => i!.ToString()));
        Assert.Equal("The sketch's vertical", source.SelectedItem!.ToString());

        source.SelectedItem = source.Items.First(i => i!.ToString() == "The sketch's horizontal");
        await Settle(view);
        Assert.Same(SketchFrame.Horizontal, Argument(view, "axis"));
        Assert.Equal("the sketch's horizontal: X", Find<TextBlock>(view, "Words.axis").Text);

        // Its sketch put on YZ, the same choice is now YZ's horizontal, Y: it went with the sketch.
        view.Store.Dispatch(s => Commands.SetArgument(s, sketch, "plane", new Literal(PlaneValue.Named("YZ")!), registry));
        await Settle(view);
        Assert.Equal("the sketch's horizontal: Y", Find<TextBlock>(view, "Words.axis").Text);

        source = Find<ComboBox>(view, "Source.axis");
        source.SelectedItem = source.Items.First(i => i!.ToString() == "Z");
        await Settle(view);
        Assert.Equal(new Literal(AxisValue.Named("Z")!), Argument(view, "axis"));
        Assert.Equal("Z", Find<TextBlock>(view, "Words.axis").Text);
    }

    [AvaloniaFact]
    public async Task An_axis_is_chosen_from_the_list_and_offers_an_edge_or_a_round_face()
    {
        var (_, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.rotate"));
        await Settle(view);
        Assert.Equal("Z", Find<TextBlock>(view, "Words.axis").Text);
        var source = Find<ComboBox>(view, "Source.axis");
        Assert.Equal(["X", "Y", "Z", "An edge or a face, picked in the view"], source.Items.Take(4).Select(i => i!.ToString()));
        source.SelectedItem = source.Items.First(i => i!.ToString() == "X");
        await Settle(view);
        Assert.Equal(new Literal(AxisValue.Named("X")!), Argument(view, "axis"));
        Assert.Throws<Xunit.Sdk.XunitException>(() => Find<TextBox>(view, "Edit.axis.distance")); // an axis has no distance
    }

    [AvaloniaFact]
    public async Task Choosing_to_pick_in_the_view_starts_with_nothing_picked_and_a_plain_prompt()
    {
        // Not the four top edges or the top faces, which would at once be an error the maker didn't cause (D7).
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.rotate"));
        await Settle(view);
        var rotate = view.Store.State.Graph.Nodes[^1].Id;
        var source = Find<ComboBox>(view, "Source.axis");
        source.SelectedItem = source.Items.First(i => i!.ToString()!.StartsWith("An edge", StringComparison.Ordinal));
        await Settle(view);
        Assert.Equal(new Literal(AxisValue.Named("Z")!), Argument(view, "axis")); // unchanged: still Z
        Assert.IsType<PartValue>(view.Store.State.ResultOf(rotate));
        Assert.Equal("Nothing picked yet: Z until one is", Find<TextBlock>(view, "Words.axis").Text);
        Assert.Equal("Pick a straight edge, or a round face (its axis) or a flat face (its normal), in the view, then Use for Rotate's Axis.", Find<TextBlock>(view, "Hint.axis").Text);
        Assert.False(Find<TextBlock>(view, "Refused.axis").IsVisible);
        Assert.StartsWith("An edge", Find<ComboBox>(view, "Source.axis").SelectedItem!.ToString());

        // A pick given from the picks panel ends the wait.
        var plate = view.Store.State.Graph.Nodes[0].Id;
        view.Store.Dispatch(s => Commands.UseSelection(s, registry, rotate, "axis", Core.Selection.Selects.Edges,
            Core.Selection.SelectorSteps.Parse(".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()"), null, plate));
        await Settle(view);
        Assert.Equal("plus-y", AxisWays.KeyOf(AxisWays.Taken(Argument(view, "axis"))!.Value.Points));
        Assert.EndsWith(", pointing along +Y", Find<TextBlock>(view, "Words.axis").Text);

        // One button turns it round, and turns it back.
        Assert.Equal("Turn it round", Find<Button>(view, "Way.axis").Content switch { TextBlock t => t.Text, var c => c });
        Find<Button>(view, "Way.axis").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Equal("minus-y", AxisWays.KeyOf(AxisWays.Taken(Argument(view, "axis"))!.Value.Points));
        Assert.EndsWith(", pointing along −Y", Find<TextBlock>(view, "Words.axis").Text);
        Find<Button>(view, "Way.axis").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.EndsWith(", pointing along +Y", Find<TextBlock>(view, "Words.axis").Text);

        // A plane the same: Mirror waits for a face.
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.mirror"));
        await Settle(view);
        source = Find<ComboBox>(view, "Source.plane");
        source.SelectedItem = source.Items.First(i => i!.ToString()!.StartsWith("A face", StringComparison.Ordinal));
        await Settle(view);
        Assert.Equal(new Literal(PlaneValue.Named("YZ")!), Argument(view, "plane")); // unchanged: still YZ
        Assert.Equal("Pick a flat face in the view, then Use for Mirror's Plane.", Find<TextBlock>(view, "Hint.plane").Text);
        Assert.False(Find<TextBlock>(view, "Refused.plane").IsVisible);
    }

    [AvaloniaFact]
    public async Task An_axis_from_a_round_face_says_which_way_it_points()
    {
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.cylinder"));
        var bore = view.Store.State.Graph.Nodes[0].Id;
        view.Store.Dispatch(s => Commands.Rename(s, bore, "bore"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.rotate"));
        var rotate = view.Store.State.Graph.Nodes[^1].Id;
        await Settle(view); // the cylinder is seen before its face is picked
        view.Store.Dispatch(s => Commands.SetArgument(s, rotate, "axis",
            Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".Where(GeomType.Cylinder)"), new NodeReference(bore)), registry));
        await Settle(view);
        Assert.Equal("the axis of the cylinder face of bore, pointing up (+Z)", Find<TextBlock>(view, "Words.axis").Text);
    }

    /// <summary>Screenshots of the plane editor (a round face given for a plane, moved out, and refused) and the axis
    /// editor (a hole's, which way it points said), light and dark: the words, the list, the hint and the refusal.</summary>
    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Screenshots(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var (window, view) = Open();
            var registry = view.Store.Registry;
            static Selector Faces(NodeId of, string steps) =>
                Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(steps), new NodeReference(of));
            view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
            var plate = view.Store.State.Graph.Nodes[0].Id;
            view.Store.Dispatch(s => Commands.Rename(s, plate, "plate"));
            view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.cylinder"));
            var bore = view.Store.State.Graph.Nodes[^1].Id;
            view.Store.Dispatch(s => Commands.Rename(s, bore, "bore"));
            view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.mirror"));
            var mirror = view.Store.State.Graph.Nodes[^1].Id;
            // A round face given for Mirror's plane, moved 2 mm out: said in words, and refused under the input.
            view.Store.Dispatch(s => Commands.SetArgument(s, mirror, "shape", new NodeReference(plate), registry));
            view.Store.Dispatch(s => Commands.SetArgument(s, mirror, "plane",
                PlaneArguments.Join(Faces(bore, ".Where(GeomType.Cylinder)"), Literal.Number(2, NumberUnit.Millimetre)), registry));
            view.Store.Dispatch(s => Commands.SetArgument(s, mirror, "result", new Literal(new ChoiceValue("new")), registry));
            await Settle(view);
            Assert.True(Find<TextBlock>(view, "Refused.plane").IsVisible);
            Show(view, "Refused.plane");
            Save(window, $"plane-editor-{theme}.png");

            // A hole's axis, which way it points said in words.
            view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.rotate"));
            var rotate = view.Store.State.Graph.Nodes[^1].Id;
            view.Store.Dispatch(s => Commands.SetArgument(s, rotate, "shape", new NodeReference(plate), registry));
            await Settle(view);
            view.Store.Dispatch(s => Commands.SetArgument(s, rotate, "axis", Faces(bore, ".Where(GeomType.Cylinder)"), registry));
            await Settle(view);
            Assert.Equal("the axis of the cylinder face of bore, pointing up (+Z)", Find<TextBlock>(view, "Words.axis").Text);
            Show(view, "Hint.axis");
            Save(window, $"axis-editor-{theme}.png");
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    // The inspector scrolled down to the editor's last control, so the editor shows.
    private static void Show(MainView view, string name)
    {
        Dispatcher.UIThread.RunJobs();
        Find<Control>(view, name).BringIntoView();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Save(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame()!;
        var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(folder);
        frame.Save(Path.Combine(folder, name), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
