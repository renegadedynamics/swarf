using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Phase 3's feature depth in the inspector, headless: an Extrude's Extent reveals only what each choice needs, and a new
/// Extrude shows what it showed before, its Taper tucked under More options; once a taper is given it shows in its place.
/// </summary>
public sealed class FeatureDepthUiTests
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

    // The inspector's controls by name, and whether each is shown: a control inside a closed expander isn't.
    private static bool Shown(Visual root, string name) =>
        root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name && c.IsEffectivelyVisible &&
                                                              !c.GetVisualAncestors().OfType<Expander>().Any(e => !e.IsExpanded));

    private static bool Present(Visual root, string name) =>
        root.GetVisualDescendants().OfType<Control>().Any(c => c.Name == name) ||
        root.GetVisualDescendants().OfType<Expander>().Any(e => e.Content is Control content &&
                                                               (content.Name == name || content.GetLogicalDescendants().OfType<Control>().Any(c => c.Name == name)));

    [AvaloniaFact]
    public async Task An_extrudes_extent_reveals_only_what_each_choice_needs()
    {
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.extrude"));
        var extrusion = view.Store.State.Selected!.Value;
        await Settle(view);

        // A new Extrude: its distance and extent as before, no face, and the taper tucked away under More options.
        Assert.True(Shown(view, "Edit.distance"));
        Assert.False(Present(view, "Source.face"));
        Assert.True(Shown(view, "MoreOptions"));
        Assert.False(Shown(view, "Edit.taper"));
        Assert.False(view.Store.State.Graph[extrusion].Arguments.ContainsKey("taper")); // a new node leaves it out

        // Up to a face: the face to pick, and no distance.
        view.Store.Dispatch(s => Commands.SetArgument(s, extrusion, "extent", new Core.Graphs.Literal(new ChoiceValue(BuiltIn.UpToFace)), registry));
        await Settle(view);
        Assert.False(Present(view, "Edit.distance"));
        Assert.True(Shown(view, "Source.face"));

        // Through: neither.
        view.Store.Dispatch(s => Commands.SetArgument(s, extrusion, "extent", new Core.Graphs.Literal(new ChoiceValue("through")), registry));
        await Settle(view);
        Assert.False(Present(view, "Edit.distance"));
        Assert.False(Present(view, "Source.face"));

        // A taper given: shown in its place, and More options holds the Direction and what a taper has more to say.
        view.Store.Dispatch(s => Commands.SetArgument(s, extrusion, "extent", new Core.Graphs.Literal(new ChoiceValue("distance")), registry));
        view.Store.Dispatch(s => Commands.SetArgument(s, extrusion, "taper", new Core.Graphs.Literal(new NumberValue(5, Dimension.Angle)), registry));
        await Settle(view);
        Assert.True(Shown(view, "Edit.distance"));
        Assert.True(Shown(view, "Edit.taper"));
        Assert.True(Shown(view, "MoreOptions"));
        Assert.False(Shown(view, "Edit.direction"));
        Assert.False(Present(view, "Edit.try-for"));
        Assert.False(Shown(view, "Edit.corners"));
        view.GetVisualDescendants().OfType<Expander>().Single(e => e.Name == "MoreOptions").IsExpanded = true;
        await Settle(view);
        Assert.True(Shown(view, "Edit.corners"));
        Assert.True(Shown(view, "Edit.holes"));

        // Straight again, neither is there.
        view.Store.Dispatch(s => Commands.SetArgument(s, extrusion, "taper", new Core.Graphs.Literal(new NumberValue(0, Dimension.Angle)), registry));
        await Settle(view);
        Assert.False(Present(view, "Edit.corners"));
        Assert.False(Present(view, "Edit.holes"));

        // Up to the next face: how long to try for is there too, and no taper.
        view.Store.Dispatch(s => Commands.SetArgument(s, extrusion, "extent", new Core.Graphs.Literal(new ChoiceValue(BuiltIn.UpToNextFace)), registry));
        await Settle(view);
        Assert.False(Present(view, "Edit.distance"));
        view.GetVisualDescendants().OfType<Expander>().Single(e => e.Name == "MoreOptions").IsExpanded = true;
        await Settle(view);
        Assert.True(Shown(view, "Edit.direction"));
        Assert.True(Shown(view, "Edit.try-for"));
    }

    [AvaloniaFact]
    public async Task More_options_is_open_for_the_node_it_was_opened_for_only()
    {
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.extrude"));
        var first = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.extrude"));
        var second = view.Store.State.Selected!.Value;
        await Settle(view);

        // Opened for the second, it is open for the second, and closed for the first.
        Expander More() => view.GetVisualDescendants().OfType<Expander>().Single(e => e.Name == "MoreOptions");
        More().IsExpanded = true;
        view.Store.Dispatch(s => Commands.Select(s, first));
        await Settle(view);
        Assert.False(More().IsExpanded);
        view.Store.Dispatch(s => Commands.Select(s, second));
        await Settle(view);
        Assert.True(More().IsExpanded);
    }

    [AvaloniaFact]
    public async Task A_chamfers_kind_reveals_its_second_figure_and_first_face()
    {
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.chamfer"));
        var chamfer = view.Store.State.Selected!.Value;
        await Settle(view);
        Assert.True(Shown(view, "Edit.length"));
        Assert.False(Present(view, "Edit.second") || Present(view, "Edit.angle") || Present(view, "Source.face"));

        view.Store.Dispatch(s => Commands.SetArgument(s, chamfer, "kind", new Core.Graphs.Literal(new ChoiceValue("two-lengths")), registry));
        await Settle(view);
        Assert.True(Shown(view, "Edit.second") && Shown(view, "Source.face"));
        Assert.False(Present(view, "Edit.angle"));

        view.Store.Dispatch(s => Commands.SetArgument(s, chamfer, "kind", new Core.Graphs.Literal(new ChoiceValue("angle")), registry));
        await Settle(view);
        Assert.True(Shown(view, "Edit.angle") && Shown(view, "Source.face"));
        Assert.False(Present(view, "Edit.second"));
    }
}
