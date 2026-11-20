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
        var side = Selectors.Inline(Core.Selection.SelectorOf.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.X).Last()"), new NodeReference(plate.Id));
        view.Store.Dispatch(s => Commands.SetArgument(s, mirror, "plane", side, registry));
        await Settle(view);
        Assert.StartsWith("the face", Find<TextBlock>(view, "Words.plane").Text);
        Assert.False(Find<TextBlock>(view, "Refused.plane").IsVisible);
        Assert.IsType<PartValue>(view.Store.State.ResultOf(mirror));

        // A selector of every face: refused, saying what it was given, under the input.
        var all = Selectors.Inline(Core.Selection.SelectorOf.Faces, Core.Selection.SelectorSteps.Parse(""), new NodeReference(plate.Id));
        view.Store.Dispatch(s => Commands.SetArgument(s, mirror, "plane", all, registry));
        await Settle(view);
        var refused = Find<TextBlock>(view, "Refused.plane");
        Assert.True(refused.IsVisible);
        Assert.StartsWith("Plane takes a plane, or one flat face; it was given 6 faces.", refused.Text);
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
        Assert.Equal(["X", "Y", "Z", "An edge or a round face, picked in the view"], source.Items.Take(4).Select(i => i!.ToString()));
        source.SelectedItem = source.Items.First(i => i!.ToString() == "X");
        await Settle(view);
        Assert.Equal(new Literal(AxisValue.Named("X")!), Argument(view, "axis"));
        Assert.Throws<Xunit.Sdk.XunitException>(() => Find<TextBox>(view, "Edit.axis.distance")); // an axis has no distance
    }

    /// <summary>Screenshots of the plane editor (a face's, moved out) and the axis editor (a hole's), light and dark.</summary>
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
            static Call Faces(NodeId of, string steps) =>
                Selectors.Inline(Core.Selection.SelectorOf.Faces, Core.Selection.SelectorSteps.Parse(steps), new NodeReference(of));
            view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
            var plate = view.Store.State.Graph.Nodes[0].Id;
            view.Store.Dispatch(s => Commands.Rename(s, plate, "plate"));
            view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.mirror"));
            var mirror = view.Store.State.Graph.Nodes[^1].Id;
            view.Store.Dispatch(s => Commands.SetArgument(s, mirror, "plane",
                PlaneArguments.Join(Faces(plate, ".GroupBy(Axis.X).Last()"), Literal.Number(2, NumberUnit.Millimetre)), registry));
            view.Store.Dispatch(s => Commands.SetArgument(s, mirror, "result", new Literal(new ChoiceValue("new")), registry));
            await Settle(view);
            Show(view, "Edit.plane.distance");
            Save(window, $"plane-editor-{theme}.png");

            view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.cylinder"));
            var bore = view.Store.State.Graph.Nodes[^1].Id;
            view.Store.Dispatch(s => Commands.Rename(s, bore, "bore"));
            view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.rotate"));
            var rotate = view.Store.State.Graph.Nodes[^1].Id;
            view.Store.Dispatch(s => Commands.SetArgument(s, rotate, "axis", Faces(bore, ".Where(GeomType.Cylinder)"), registry));
            await Settle(view);
            Assert.StartsWith("the axis of", Find<TextBlock>(view, "Words.axis").Text);
            Show(view, "Show.axis");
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
