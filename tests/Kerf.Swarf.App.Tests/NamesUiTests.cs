using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What assistive technology is told beyond a control's name (conventions, names for assistive technology): a graph's row
/// says its node, its operation and its state; the graph's value is the selected node, and says when it changes; the view,
/// which is drawn, is named and described by what the bars say; the status line and the banner are heard as they change;
/// an icon button's tooltip and its name come from one source.
/// </summary>
public sealed class NamesUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static Task Settle(Window window, MainView view) => FocusKeysUiTests.Settle(window, view);

    private static AutomationPeer Peer(Control c) => ControlAutomationPeer.CreatePeerForElement(c);

    private static T Find<T>(Visual root, string name) where T : Control => FocusKeysUiTests.Find<T>(root, name);

    private static Node Made(MainView view, string op, params (string, Argument)[] arguments) => Node.Create(op, view.Store.Registry.Find(op)!.Version, arguments);

    [AvaloniaFact]
    public async Task A_row_of_the_graph_says_its_node_its_operation_and_its_state()
    {
        var (window, view) = Open();
        var plate = Made(view, "part.box").WithName("plate");
        var lost = Made(view, "op.move").WithName("lost"); // a Move given nothing to move fails
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, lost), "rows.swarf") with { Selected = plate.Id });
        await Settle(window, view);

        var first = Peer(Find<Border>(view, "Node1")).GetName();
        Assert.StartsWith("1. plate: Box", first, StringComparison.Ordinal);
        Assert.Contains("selected", first, StringComparison.Ordinal);
        Assert.DoesNotContain("error", first, StringComparison.Ordinal);
        Assert.Equal(AutomationControlType.ListItem, Peer(Find<Border>(view, "Node1")).GetAutomationControlType());

        var second = Peer(Find<Border>(view, "Node2")).GetName();
        Assert.StartsWith("2. lost: Move", second, StringComparison.Ordinal);
        Assert.Contains("error: ", second, StringComparison.Ordinal); // the red mark, in words
        Assert.DoesNotContain("selected", second, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_graph_is_named_and_its_value_is_the_selected_node_told_as_it_changes()
    {
        var (window, view) = Open();
        var plate = Made(view, "part.box").WithName("plate");
        var post = Made(view, "part.cylinder").WithName("post");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, post), "graph.swarf") with { Selected = plate.Id });
        await Settle(window, view);

        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        var peer = Peer(graph);
        Assert.Equal("The graph", peer.GetName());
        Assert.Equal(AutomationControlType.List, peer.GetAutomationControlType());
        var value = Assert.IsAssignableFrom<IValueProvider>(peer);
        Assert.True(value.IsReadOnly);
        Assert.StartsWith("1. plate: Box", value.Value, StringComparison.Ordinal);

        var told = new List<object?>();
        peer.PropertyChanged += (_, e) =>
        {
            if (e.Property == ValuePatternIdentifiers.ValueProperty)
            {
                told.Add(e.NewValue);
            }
        };
        view.Store.Dispatch(s => Commands.Select(s, post.Id));
        await Settle(window, view);
        Assert.StartsWith("2. post: Cylinder", value.Value, StringComparison.Ordinal);
        Assert.Contains(told, v => v is string s && s.StartsWith("2. post", StringComparison.Ordinal));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_view_is_one_named_thing_described_by_what_is_shown_and_picked()
    {
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Examples.Bracket(), "bracket.swarf"));
        await Settle(window, view);
        var solid = Tree.AllNodes(view.Store.State.Graph)[0].Id;
        view.Store.Dispatch(s => Commands.Select(s, solid));
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef> { new(solid.Value, Scene.ElementKind.Face, 0), new(solid.Value, Scene.ElementKind.Face, 1), new(solid.Value, Scene.ElementKind.Edge, 2) }));
        await Settle(window, view);

        var viewer = view.Model.GetVisualDescendants().OfType<Control>().Single(c => AutomationProperties.GetName(c) == ModelView.ViewName);
        var peer = Peer(viewer);
        Assert.True(peer.IsControlElement());
        Assert.True(viewer.Focusable);
        var status = Find<TextBlock>(view, "ViewStatus").Text!;
        Assert.StartsWith("2 faces and 1 edge picked. ", peer.GetHelpText(), StringComparison.Ordinal);
        Assert.EndsWith(status, peer.GetHelpText(), StringComparison.Ordinal); // the status line's own words, one source
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_status_line_and_the_banner_are_heard_as_they_change()
    {
        var (window, view) = Open();
        await Settle(window, view);
        var status = Find<TextBlock>(view, "ViewStatus");
        Assert.Equal(AutomationLiveSetting.Polite, Peer(status).GetLiveSetting());

        _ = view.AskAsync("A question, as a test asks?", "Yes");
        await Settle(window, view);
        var banner = Find<Border>(view, "Banner");
        var peer = Peer(banner);
        Assert.True(peer.IsControlElement());
        Assert.Equal("A question, as a test asks?", peer.GetName());
        Assert.Equal(AutomationLiveSetting.Assertive, peer.GetLiveSetting());
        window.Close();
    }

    [AvaloniaFact]
    public void An_icon_buttons_tooltip_and_its_name_come_from_one_source()
    {
        var undo = Ui.IconButton(Icons.Undo2, "Undo", () => { }, keys: "Ctrl+Z");
        Assert.Equal("Undo (Ctrl+Z)", ToolTip.GetTip(undo));
        Assert.Equal("Undo", AutomationProperties.GetName(undo));
        Assert.Equal("Ctrl+Z", AutomationProperties.GetAcceleratorKey(undo));

        var attach = Ui.IconButton(Icons.Paperclip, "Attach a picture", () => { }, help: "a photo of the object");
        Assert.Equal("Attach a picture: a photo of the object", ToolTip.GetTip(attach));
        Assert.Equal("Attach a picture", AutomationProperties.GetName(attach));
        Assert.Equal("a photo of the object", AutomationProperties.GetHelpText(attach));

        // The icon itself is only drawn: nothing to a screen reader.
        Assert.Equal(AccessibilityView.Raw, AutomationProperties.GetAccessibilityView((Control)undo.Content!));
    }

    [AvaloniaFact]
    public async Task A_fields_controls_are_called_by_its_label()
    {
        var (window, view) = Open();
        var moved = Made(view, "op.move", ("by", Core.Operations.Literals.Vector(40, 0, 0))).WithName("moved");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(moved), "field.swarf") with { Selected = moved.Id });
        await Settle(window, view);
        Assert.Equal("By: x", Peer(Find<TextBox>(view, "Edit.by.x")).GetName());
        Assert.Equal("By: z", Peer(Find<TextBox>(view, "Edit.by.z")).GetName());

        var plate = Made(view, "part.box").WithName("plate");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate), "box.swarf") with { Selected = plate.Id });
        await Settle(window, view);
        var length = Find<TextBox>(view, "Edit.length");
        Assert.IsType<TextBlock>(AutomationProperties.GetLabeledBy(length)); // tied to the label a sighted maker reads
        Assert.Equal("Length", Peer(length).GetName());
        window.Close();
    }

    /// <summary>Tab goes down the view as it is drawn (what a screen reader's user acts on is reached in an order that
    /// follows the screen): the sidebar, the divider, the view, then the status line's bar under it. Before, the dock's
    /// own order put the bar first and the view after it.</summary>
    [AvaloniaFact]
    public async Task Tab_goes_down_the_view_as_it_is_drawn()
    {
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Examples.Bracket(), "bracket.swarf"));
        await Settle(window, view);
        var order = new List<string>();
        var seen = new HashSet<IInputElement>();
        for (var i = 0; i < 120; i++)
        {
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            await Settle(window, view);
            if (window.FocusManager!.GetFocusedElement() is not Control focused || !seen.Add(focused))
            {
                break;
            }

            order.Add(focused.Name is { Length: > 0 } name ? name : AutomationProperties.GetName(focused) ?? focused.GetType().Name);
        }

        var divider = order.IndexOf("The divider between the sidebar and the view");
        var shown = order.IndexOf(ModelView.ViewName);
        var bar = order.IndexOf("ProblemsCount");
        Assert.True(divider >= 0 && shown == divider + 1 && bar == shown + 1, "Tab's order: " + string.Join(" → ", order));
        window.Close();
    }
}
