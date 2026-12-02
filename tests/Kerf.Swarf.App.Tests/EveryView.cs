using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Every view the app can show, one after another, each handed to a look once it has settled: the main view, every
/// example and every node of each selected (the inspector for each kind of node and editor), a node of every operation, a
/// function edited, sketch mode with each tool, choosing, the palette, the chat, the problems list, the welcome and about
/// panels, the banner with a question, an offer, a message and a fault, the bodies list, and recovered work. The tests
/// that hold of every control (its keys' kind, its name for assistive technology) walk the same views, so a view added
/// here is checked by all of them.
/// </summary>
internal static class EveryView
{
    /// <summary>Opens the app in a window of its own size and walks every view, handing each to <paramref name="look"/>
    /// with the window, the main view and where it is, in words.</summary>
    public static async Task Walk(Action<Window, MainView, string> look, IPreferences? preferences = null)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        view.UsePreferences(preferences ?? new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();

        Task Settle() => FocusKeysUiTests.Settle(window, view);
        void Look(string where)
        {
            window.UpdateLayout();
            look(window, view, where);
        }

        async Task Each(string what)
        {
            Look(what);
            foreach (var node in Tree.AllNodes(view.Store.State.Graph))
            {
                view.Store.Dispatch(s => Commands.Select(s, node.Id));
                await Settle();
                Look($"{what}, {node.Name ?? node.Operation} selected");
            }
        }

        await Settle();
        Look("the main view");
        view.ShowWelcome();
        await Settle();
        Look("the welcome");
        view.ShowAbout();
        await Settle();
        Look("about");

        foreach (var (name, graph) in new[]
                 {
                     ("the bracket", Examples.Bracket()), ("the sketched link", Examples.SketchedLink()), ("the constrained link", Examples.ConstrainedLink()),
                     ("the spacer", Examples.Spacer()), ("the hole plate", Examples.HolePlate()),
                 })
        {
            view.Store.Dispatch(_ => Commands.Opened(graph, "example.swarf"));
            view.Store.Dispatch(Commands.ExpandAll);
            await Settle();
            await Each(name);
            view.Model.Problems.IsVisible = true;
            await Settle();
            Look($"{name}, its problems");
            view.Model.Problems.IsVisible = false;
        }

        // A node suppressed, selected: its tag in the graph, the inspector's switch, and why its handles can't be had.
        view.Store.Dispatch(_ => Commands.Opened(Examples.Bracket(), "example.swarf"));
        await Settle();
        var last = Tree.AllNodes(view.Store.State.Graph).Last(n => Core.Graphs.HandingOn.CanSuppress(view.Store.State.Graph, n.Id));
        view.Store.Dispatch(s => Commands.Suppress(Commands.Select(s, last.Id), [last.Id], true));
        view.Store.Dispatch(s => Commands.Select(s, last.Id));
        await Settle();
        Look("the bracket, a node suppressed");

        // A function edited: the graph's header.
        view.Store.Dispatch(s => Commands.EditFunction(s, "fn.hole"));
        await Settle();
        await Each("the hole plate's function");
        view.Store.Dispatch(s => Commands.EditFunction(s, null));

        // A node of every operation, alone: the inspector for each kind of editor.
        foreach (var op in view.Store.Registry.All.Where(o => o.Category != Core.Operations.BuiltIn.ExpressionCategory && !Core.Sketching.SketchNodes.InSketchOnly(o.Id)))
        {
            view.Store.Dispatch(_ => Commands.New());
            view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, op.Id));
            await Settle();
            Look($"a new {op.DisplayName}");
        }

        // Feature depth's inspector states: an Extrude with More options open and with each Extent, a Chamfer of each Kind.
        view.Store.Dispatch(_ => Commands.New());
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.extrude"));
        var extrusion = view.Store.State.Selected!.Value;
        await Settle();
        if (view.GetVisualDescendants().OfType<Expander>().FirstOrDefault(e => e.Name == "MoreOptions") is { } more)
        {
            more.IsExpanded = true;
            await Settle();
            Look("a new Extrude, More options open");
        }

        foreach (var extent in Core.Operations.BuiltIn.Extents)
        {
            view.Store.Dispatch(s => Commands.SetArgument(s, extrusion, "extent", new Literal(new Core.Values.ChoiceValue(extent.Key)), view.Store.Registry));
            await Settle();
            Look($"an Extrude, {extent.Name}");
        }

        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.chamfer"));
        var chamfer = view.Store.State.Selected!.Value;
        foreach (var kind in new[] { "equal", "two-lengths", "angle" })
        {
            view.Store.Dispatch(s => Commands.SetArgument(s, chamfer, "kind", new Literal(new Core.Values.ChoiceValue(kind)), view.Store.Registry));
            await Settle();
            Look($"a Chamfer, {kind}");
        }

        // A Hole of each kind, a threaded one with its thread to a depth and of a custom size, and a Thread with More
        // options open.
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.hole"));
        var hole = view.Store.State.Selected!.Value;
        foreach (var kind in new[] { "threaded", "insert", "nut" })
        {
            view.Store.Dispatch(s => Commands.SetArgument(s, hole, "kind", new Literal(new Core.Values.ChoiceValue(kind)), view.Store.Registry));
            await Settle();
            Look($"a Hole, {kind}");
        }

        view.Store.Dispatch(s => Commands.SetArgument(s, hole, "kind", new Literal(new Core.Values.ChoiceValue("threaded")), view.Store.Registry));
        view.Store.Dispatch(s => Commands.SetArgument(s, hole, "thread-extent", new Literal(new Core.Values.ChoiceValue("to-depth")), view.Store.Registry));
        view.Store.Dispatch(s => Commands.SetArgument(s, hole, "thread", new Literal(new Core.Values.ChoiceValue("custom")), view.Store.Registry));
        await Settle();
        Look("a threaded Hole, custom, to a depth");
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.thread"));
        await Settle();
        if (view.GetVisualDescendants().OfType<Expander>().FirstOrDefault(e => e.Name == "MoreOptions") is { } threadMore)
        {
            threadMore.IsExpanded = true;
            await Settle();
        }

        Look("a new Thread, More options open");

        // Patterns about the model (22 November 2026): a Pattern along a path with each Spacing is, and a line pattern
        // whose Direction is a face, its More options open.
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.pattern-path"));
        var along = view.Store.State.Selected!.Value;
        foreach (var spread in new[] { "whole", "between", "fit" })
        {
            view.Store.Dispatch(s => Commands.SetArgument(s, along, "spacing-is", new Literal(new Core.Values.ChoiceValue(spread)), view.Store.Registry));
            await Settle();
            Look($"a Pattern along a path, {spread}");
        }

        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.pattern-line"));
        var row = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.SetArgument(s, row, "direction",
            Selectors.Make(Core.Selection.Selects.Faces, Core.Selection.SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), new NodeReference(chamfer)), view.Store.Registry));
        await Settle();
        if (view.GetVisualDescendants().OfType<Expander>().FirstOrDefault(e => e.Name == "MoreOptions") is { } options)
        {
            options.IsExpanded = true;
            await Settle();
        }

        Look("a Pattern in a line along a face's normal, More options open");

        // Sketch mode, with each tool.
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle);
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(sketch), "sketch.swarf"));
        view.Store.Dispatch(s => SketchCommands.Enter(s, sketch.Id));
        await Settle();
        foreach (var (tool, label) in ModelView.SketchTools)
        {
            view.Store.Dispatch(s => SketchCommands.Tool(s, tool));
            await Settle();
            Look($"sketch mode, {label}");
        }

        view.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, ["bottom"]));
        await Settle();
        Look("sketch mode, a line selected");
        view.Store.Dispatch(s => Commands.Select(s, null));

        // A dimension typed over in the view: the box it goes into.
        var dimension = SketchView.Of(view.Store.State, sketch.Id)!.Constraints.First(c => c.Line.StartsWith("length", StringComparison.Ordinal)).Id;
        view.Store.Dispatch(s => SketchCommands.EditDimension(s, view.Store.Registry, dimension));
        await Settle();
        Look("sketch mode, a dimension typed over");
        view.Store.Dispatch(SketchCommands.EditCancel);
        view.Store.Dispatch(s => Commands.Select(s, null));

        // The picks and what they measure, and what an edit changed.
        view.Store.Dispatch(_ => Commands.Opened(Examples.Bracket(), "bracket.swarf"));
        await Settle();
        var solid = Tree.AllNodes(view.Store.State.Graph)[0].Id;
        view.Store.Dispatch(s => Commands.Select(s, solid));
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef> { new(solid.Value, Scene.ElementKind.Face, 0), new(solid.Value, Scene.ElementKind.Face, 1) }));
        await Settle();
        Look("two faces picked, measured");
        view.Store.Dispatch(s => Commands.DeleteNode(s, solid, view.Store.Registry));
        await Settle();
        Look("what a delete changed");
        view.ShowAssistants(1, () => { });
        await Settle();
        Look("an assistant connected");

        // Choosing, the palette, the chat.
        view.PaletteCommands().Single(i => i.Id == "part.box").Run();
        await Settle();
        view.PaletteCommands().Single(i => i.Id == "op.fillet").Run();
        await Settle();
        Look("choosing");
        view.ShowPalette("box");
        await Settle();
        Look("the palette");
        view.ToggleChat();
        await Settle();
        Look("the chat");
        // With a key kept: the conversation, its box and its buttons (nothing is sent, so nothing reaches the network).
        view.ToggleChat();
        var keys = new Kerf.Swarf.Chat.MemoryKeyStore();
        keys.Save("sk-ant-test-key");
        view.KeyStore = keys;
        view.EnvironmentKey = () => null;
        view.ToggleChat();
        await Settle();
        if (!view.GetVisualDescendants().OfType<TextBox>().Any(b => b.Name == "ChatInput" && b.IsEffectivelyVisible))
        {
            throw new InvalidOperationException("The chat's conversation didn't show with a key kept.");
        }

        Look("the chat, with a key");

        // The banner: a question, an offer, a message, a fault.
        _ = view.AskAsync("A question, as a test asks?", "Yes");
        view.ShowOffer("An offer, as a test makes.", "Take it", () => { }, "Test");
        view.ShowMessage("A message, as a test says.");
        view.SayFault(new SwarfFault(new InvalidOperationException("a test's fault"), FaultDuring.Command, DateTimeOffset.UnixEpoch));
        await Settle();
        Look("the banner's question");
        foreach (var expander in view.GetVisualDescendants().OfType<Expander>())
        {
            expander.IsExpanded = true;
        }

        await Settle();
        Look("the banner, expanded");

        Node Made(string op, params (string, Argument)[] arguments) => Node.Create(op, view.Store.Registry.Find(op)!.Version, arguments);
        static Literal Mm(double x) => new(new Core.Values.NumberValue(x, Core.Values.Dimension.Length));

        // A model in trouble: a node in error and one with a warning, each selected, with the problems list open (the
        // examples have none); then a pinned measurement; then a selector with a made-by step.
        var plate = Made("part.box").WithName("plate");
        var lost = Made("op.move").WithName("lost"); // given nothing to move: an error
        var rounded = Made("op.fillet", ("shape", new NodeReference(plate.Id)), ("radius", Mm(1))).WithName("rounded"); // no edges yet: a warning
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, lost, rounded), "trouble.swarf"));
        await Settle();
        view.Model.Problems.IsVisible = true;
        await Each("a node in error and one warned, the problems open");
        foreach (var fold in view.GetVisualDescendants().OfType<Button>().Where(b => b.Name is { } n && (n.StartsWith("ProblemKerf.", StringComparison.Ordinal) || n.StartsWith("ProblemWaiting.", StringComparison.Ordinal))).ToList())
        {
            fold.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        }

        await Settle();
        Look("the problems, their folds open");
        view.Model.Problems.IsVisible = false;

        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef> { new(plate.Id.Value, Scene.ElementKind.Edge, 0) }));
        await Settle();
        _ = view.Model.Measures.Pin();
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef> { new(plate.Id.Value, Scene.ElementKind.Face, 0) }));
        await Settle();
        Look("a measurement pinned, another measured");

        var bore = Made("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40))).WithName("bore");
        var drilled = Made("op.cut", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(bore.Id))).WithName("drilled");
        var madeBy = Made("select.edges", ("select", new Selector(Core.Selection.Selects.Edges, new NodeReference(drilled.Id),
            Core.Selection.SelectorSteps.Of([new Core.Selection.MadeByStep(new NodeReference(drilled.Id))]), null))).WithName("cutEdges");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, bore, drilled, madeBy), "made.swarf") with { Selected = madeBy.Id });
        await Settle();
        Look("a selector with a made-by step");

        // Two bodies: the sidebar's list of them, each with its eye, and the view's Model switch, the rest of the model shown.
        var left = Made("part.box").WithName("left");
        var right = Made("part.box").WithName("right");
        var moved = Made("op.move", ("shape", new NodeReference(right.Id)), ("by", Core.Operations.Literals.Vector(40, 0, 0)));
        var pair = Made("op.join", ("target", new NodeReference(left.Id)), ("tool", new NodeReference(moved.Id))).WithName("pair");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(left, right, moved, pair), "pair.swarf") with { Selected = pair.Id });
        await Settle();
        if (!view.Model.BodiesPanel.IsEffectivelyVisible)
        {
            throw new InvalidOperationException("The bodies list didn't show for two bodies.");
        }

        Look("two bodies listed");

        // Several selected, the values they share shown once, one of them mixed (C15, 23 November 2026).
        view.Store.Dispatch(s => Selecting.Nodes(Commands.SetArgument(s, right.Id, "height", new Literal(new Core.Values.NumberValue(7, Core.Values.Dimension.Length))), [left.Id, right.Id]));
        await Settle();
        Look("two nodes selected, a value they share mixed");
        view.Store.Dispatch(s => Commands.Select(s, pair.Id));
        await Settle();

        // The menus where a maker points (C15, proposed), each open: a node's, the view's own, the picks', a vertex's, a
        // body's; then the keys page, a key being changed, and a clash asked about.
        view.ShowMenu("Menu for pair", view.NodeMenuEntries(), view.Graph);
        await Settle();
        Look("a node's menu");
        foreach (var kind in new[] { ViewMenuKind.View, ViewMenuKind.Vertex })
        {
            view.ShowMenu($"Menu, {kind}", view.ViewMenuEntries(kind), view.Model, new Avalonia.Point(20, 20));
            await Settle();
            Look($"the view's menu, {kind}");
        }

        view.Store.Dispatch(s => Commands.Pick(Commands.Select(s, pair.Id), new HashSet<Scene.ElementRef> { new(pair.Id.Value, Scene.ElementKind.Face, 0) }));
        await Settle();
        view.ShowMenu("Menu for what's picked", view.ViewMenuEntries(ViewMenuKind.Picks), view.Model, new Avalonia.Point(20, 20));
        await Settle();
        Look("the picks' menu");
        view.ShowMenu("Menu for a body", view.BodyMenuEntries(view.Model.BodiesShown.Bodies[0]), view.Model);
        await Settle();
        Look("a body's menu");
        view.OpenMenu?.Close();
        view.Store.Dispatch(s => Commands.Pick(s, new HashSet<Scene.ElementRef>()));
        view.ShowKeys();
        await Settle();
        Look("the keys page");
        view.KeysPage!.Change("view.fit");
        await Settle();
        Look("the keys page, a key being changed");
        view.KeysPage!.Give("view.fit", KeyChord.Parse("Shift+E")!);
        await Settle();
        Look("the keys page, a clash asked about");
        view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "KeysClose").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Settle();
        view.Store.Dispatch(s => Commands.View(Commands.Select(s, left.Id), v => v with { ModelBehind = true }));
        await Settle();
        Look("the rest of the model behind a step");

        // Recovered work, offered at start.
        var folder = Path.Combine(Path.GetTempPath(), "swarf-walk-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var crashed = new FileRecoveryStore(folder))
            {
                crashed.Write(crashed.Claim("untitled"), new RecoveryCopy(Core.Files.GraphFile.Write(Examples.Bracket()), null, null, DateTimeOffset.UnixEpoch, null).ToJson());
            }

            using var store = new FileRecoveryStore(folder);
            view.UseRecovery(store, new ManualTimer());
            await Settle();
            Look("recovered work");
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        window.Close();
    }
}
