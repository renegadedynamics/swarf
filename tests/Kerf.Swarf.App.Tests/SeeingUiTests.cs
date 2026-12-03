using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.State;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Picking and seeing in the app (roadmap step 8): view options in the state, the ghosted tool, sections,
/// peeling and box selection.</summary>
public sealed class SeeingUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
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

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static async Task Bracket(MainView view)
    {
        await view.OpenExampleAsync();
        await Settle(view);
    }

    [AvaloniaFact]
    public async Task A_cut_node_shows_its_tool_ghosted_in_red_and_the_toggle_hides_it()
    {
        var (_, view) = Open();
        await Bracket(view);
        var cut = view.Store.State.Graph.Nodes[9]; // the bracket: node 7 cut by the slot
        view.Store.Dispatch(s => Commands.Select(s, cut.Id));
        await Settle(view);

        var session = view.Model.Session;
        Assert.Equal(2, session.Scene.Items.Count);
        var (id, ghost) = Assert.Single(session.Ghosts);
        var tint = ghost.Tint;
        Assert.Equal($"{cut.Id.Value}/tool", id);
        Assert.True(tint.X > tint.Y && tint.X > tint.Z); // red

        Find<ToggleButton>(view, "Operands").IsChecked = false;
        await Settle(view);
        Assert.Single(session.Scene.Items);
        Assert.Empty(session.Ghosts);
        Assert.False(view.Store.State.View.Operands);
    }

    [AvaloniaFact]
    public async Task A_section_starts_through_the_middle_and_flips_to_keep_the_other_side()
    {
        var (_, view) = Open();
        await Bracket(view);
        var session = view.Model.Session;
        Find<ComboBox>(view, "Section").SelectedIndex = 3; // across Z
        await Settle(view);

        var v = view.Store.State.View;
        Assert.Equal(SectionAxis.Z, v.Section);
        Assert.Equal(session.Scene.Bounds.Centre.Z, v.SectionAt, 1e-4f);
        Assert.Equal(new Viewer.SectionPlane(Vector3.UnitZ, v.SectionAt), session.Section);

        Find<Button>(view, "FlipSection").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Equal(new Viewer.SectionPlane(-Vector3.UnitZ, -v.SectionAt), session.Section); // keeps what is above now

        Find<ComboBox>(view, "Section").SelectedIndex = 0;
        await Settle(view);
        Assert.Null(session.Section);
    }

    [AvaloniaFact]
    public async Task A_section_box_starts_round_the_model_or_the_picks_and_a_plane_replaces_it()
    {
        var (_, view) = Open();
        await Bracket(view);
        var session = view.Model.Session;
        Find<ComboBox>(view, "Section").SelectedIndex = 4; // a section box
        await Settle(view);

        var bounds = session.Scene.Bounds;
        var box = Assert.NotNull(session.SectionBox);
        Assert.True(box.Min.X < bounds.Min.X && box.Max.Z > bounds.Max.Z); // round the model, a little larger: nothing cut
        Assert.Null(session.Section);

        // Round the picks: a pick on the model, then the palette's command.
        var face = new Scene.ElementRef(session.Scene.Items[0].Id, Scene.ElementKind.Face, 0);
        view.Store.Dispatch(s => s with { Picked = new HashSet<Scene.ElementRef> { face } });
        Assert.True(view.Model.SectionBox(view.Store.State.Picked));
        await Settle(view);
        var round = Assert.NotNull(session.SectionBox);
        var picked = session.Scene.BoundsOf([face]);
        Assert.True(round.Min.X <= picked.Min.X && round.Max.X >= picked.Max.X);
        Assert.True(round.Max.X - round.Min.X < box.Max.X - box.Min.X || round.Max.Z - round.Min.Z < box.Max.Z - box.Min.Z);

        Find<ComboBox>(view, "Section").SelectedIndex = 1; // a plane across X instead
        await Settle(view);
        Assert.Null(session.SectionBox);
        Assert.NotNull(session.Section);
        Assert.Null(view.Store.State.View.SectionBox);
    }

    [AvaloniaFact]
    public async Task Faces_can_be_peeled_isolated_and_all_shown_again()
    {
        var (_, view) = Open();
        await Bracket(view);
        var node = view.Store.State.Graph.Nodes[^1].Id.Value;
        var top = new ElementRef(node, ElementKind.Face, 0);
        view.Store.Dispatch(s => Commands.Peel(s, top));
        await Settle(view);
        Assert.Contains(top, view.Model.Session.Peeled);
        Assert.True(Find<Button>(view, "ShowAll").IsVisible);

        var keep = new ElementRef(node, ElementKind.Face, 3);
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<ElementRef> { keep }));
        view.Model.IsolatePicked();
        await Settle(view);
        var faces = view.Model.Session.Scene.Find(node)!.FaceCount;
        Assert.Equal(faces - 1, view.Store.State.View.Peeled.Count);
        Assert.DoesNotContain(keep, view.Store.State.View.Peeled);

        Find<Button>(view, "ShowAll").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle(view);
        Assert.Empty(view.Model.Session.Peeled);
        Assert.False(Find<Button>(view, "ShowAll").IsVisible);
    }

    [AvaloniaFact]
    public async Task A_box_adds_to_the_picks_and_the_filter_reaches_the_viewer()
    {
        var (_, view) = Open();
        await Bracket(view);
        var session = view.Model.Session;
        session.Resize(950, 860, 1);
        session.FitAll(animate: false);

        Find<ComboBox>(view, "Filter").SelectedIndex = 2; // edges
        await Settle(view);
        Assert.Equal(ElementKinds.Edges, session.Filter);

        session.PointerDown(5, 5, Viewer.PointerButton.Left, Viewer.Modifiers.Shift);
        session.PointerMove(945, 855);
        session.PointerUp(945, 855, Viewer.PointerButton.Left, Viewer.Modifiers.Shift);
        await Settle(view);
        var picked = view.Store.State.Picked;
        Assert.Equal(session.Scene.Items[0].EdgeCount, picked.Count); // every edge, and only edges
        Assert.All(picked, p => Assert.Equal(ElementKind.Edge, p.Kind));
    }
}
