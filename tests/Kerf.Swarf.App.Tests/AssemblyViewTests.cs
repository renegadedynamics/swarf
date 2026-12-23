using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>An assembly in the view (step 16 of docs/kerf-features.md): one item a part, in the colour of its shape or its own; a part selected
/// shown by itself with the rest ghosted; a part hidden, focused on and exploded.</summary>
public sealed class AssemblyViewTests
{
    private static readonly Node Pin = Assembled.Box("hinge pin", 2, 2, 10);
    private static readonly Node Lid = Assembled.Box("lid", 40, 30, 3);

    // A lid where it was drawn, two pins, and a third pin with a colour of its own.
    private static (Graph Graph, Node Assembly, Node[] Parts) Box(double at = 20)
    {
        Node[] parts =
        [
            Assembled.Part("top", Lid) , Assembled.Part("pin 1", Pin, Assembled.At(at, 0, 0)), Assembled.Part("pin 2", Pin, Assembled.At(-20, 0, 0)),
            Assembled.Part("pin 3", Pin, [Assembled.At(0, 40, 0), .. Assembled.Coloured("#d94a4a")]),
        ];
        var assembly = Assembled.Assembly("box", parts);
        return (Graph.Of(Pin, Lid, assembly), assembly, parts);
    }

    private static async Task<AppState> Again(AppState s, Graph graph)
    {
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return Commands.WithResults(s with { Graph = graph }, graph, results, evaluating: false);
    }

    private static BodyList Listed(AppState s) => Bodies.Of(s, Shown.For(s));

    [Fact]
    public async Task Each_part_is_an_item_named_for_it_and_coloured_by_its_shape_or_its_own()
    {
        var (graph, assembly, parts) = Box();
        var s = await Assembled.Evaluated(graph, assembly.Id);
        var shown = Shown.For(s)!;
        Assert.Equal(parts.Select(p => p.Id), shown.Items.Select(i => i.Node!.Value));
        Assert.True(shown.Shape is not Part and not Sketch); // never taken for a solid by what works on one
        Assert.Contains("4 parts, each in its place", shown.Note?.ToString());

        var list = Listed(s);
        Assert.Equal(["top", "pin 1", "pin 2", "pin 3"], list.Bodies.Select(b => b.Name));
        Assert.Equal([0, 1, 1, 1], list.Bodies.Select(b => b.Colour));
        Assert.Equal([null, null, null, "#d94a4a"], list.Bodies.Select(b => b.Own));

        // Nothing selected, the view shows the model, which it is.
        Assert.Equal(assembly.Id, Shown.End(s, graph.Nodes)!.Id);
        Assert.Equal(4, Shown.For(s with { Selected = null })!.Items.Count);
    }

    [Fact]
    public async Task A_part_selected_is_shown_in_its_place_in_its_colour_with_the_rest_ghosted()
    {
        var (graph, _, parts) = Box();
        var s = await Assembled.Evaluated(graph, parts[2].Id);
        var shown = Shown.For(s)!;
        Assert.False(shown.IsWhole);
        Assert.Equal((parts[2].Id, -20.0), (shown.Node, Math.Round(Boxes.Of(shown.Shape).Box.Center.X, 6)));
        Assert.Equal([parts[0].Id, parts[1].Id, parts[3].Id], shown.Context.Select(c => c.Node!.Value));
        var body = Assert.Single(Listed(s).Bodies);
        Assert.Equal(("pin 2", 1), (body.Name, body.Colour));
        Assert.Equal("#d94a4a", Assert.Single(Listed(s with { Selected = parts[3].Id }).Bodies).Own);
    }

    [Fact]
    public async Task A_hidden_part_stays_hidden_when_it_is_moved_and_alone_among_parts_of_its_shape()
    {
        var (graph, assembly, parts) = Box();
        var s = await Assembled.Evaluated(graph, assembly.Id);
        s = Bodies.Show(s, Listed(s).Bodies[1], shown: false);
        Assert.Equal(["pin 1"], Listed(s).Bodies.Where(b => b.Hidden).Select(b => b.Name));

        // Moved, and its shape made longer: it is still that part.
        s = await Again(s, graph.Replace(assembly.WithBlocks(Block.Of("nodes", parts[0], Assembled.Part("pin 1", Pin, Assembled.At(5, 6, 7)) with { Id = parts[1].Id }, parts[2], parts[3]))));
        Assert.Equal(["pin 1"], Listed(s).Bodies.Where(b => b.Hidden).Select(b => b.Name));
        Assert.Empty(Listed(s).Lost);
        s = await Again(s, s.Graph.Replace(Assembled.Box("hinge pin", 2, 2, 12) with { Id = Pin.Id }));
        Assert.Equal(["pin 1"], Listed(s).Bodies.Where(b => b.Hidden).Select(b => b.Name));
        Assert.Empty(Listed(s).Forget);

        s = Bodies.Show(s, Listed(s).Bodies[1], shown: true);
        Assert.DoesNotContain(Listed(s).Bodies, b => b.Hidden);
        Assert.Empty(s.View.HiddenBodies);
    }

    [Fact]
    public async Task One_solid_of_a_part_of_two_is_hidden_and_stays_so_when_the_part_is_moved()
    {
        var (one, two) = (Assembled.Box("one", 2, 2, 2), Assembled.Box("two", 3, 3, 3));
        var away = Assembled.N("op.move", ("shape", Assembled.Ref(two)), ("by", Literals.Vector(20, 0, 0))).WithName("away");
        var both = Assembled.N("op.join", ("tool", Assembled.Ref(away)), ("target", Assembled.Ref(one))).WithName("both");
        var part = Assembled.Part("pair", both);
        var assembly = Assembled.Assembly("box", part, Assembled.Part("other", both, Assembled.At(0, 50, 0)));
        var s = await Assembled.Evaluated(Graph.Of(one, two, away, both, assembly), assembly.Id);
        Assert.Equal([0, 0, 0, 0], Listed(s).Bodies.Select(b => b.Colour)); // one shape, one colour, however many solids
        var hide = Listed(s).Bodies[1];
        s = Bodies.Show(s, hide, shown: false);
        s = await Again(s, s.Graph.Replace(assembly.WithBlocks(Block.Of("nodes", Assembled.Part("pair", both, Assembled.At(0, 0, 9), ("angle", Assembled.Deg(30))) with { Id = part.Id }, assembly.Blocks[0].Nodes[1]))));
        var hidden = Assert.Single(Listed(s).Bodies, b => b.Hidden);
        Assert.Equal((hide.Item, hide.Index), (hidden.Item, hidden.Index));
    }

    [Fact]
    public async Task A_part_is_focused_on_among_the_others()
    {
        var (graph, assembly, parts) = Box();
        var s = await Assembled.Evaluated(graph, parts[1].Id);
        Assert.Equal(assembly.Id, Shown.FocusAmong(s, parts[1].Id));
        var shown = Shown.For(Commands.Focus(s, assembly.Id))!;
        Assert.Equal((parts[1].Id, 3), (shown.Node, shown.Others.Count));
    }

    [Fact]
    public async Task What_is_left_out_is_said_and_an_assembly_with_nothing_in_it_shows_what_is_above_and_says_so()
    {
        var (graph, assembly, parts) = Box();
        var s = await Assembled.Evaluated(graph.Replace(parts[0] with { Suppressed = true }), assembly.Id);
        Assert.Contains("top is left out", Shown.For(s)!.Note?.ToString());

        var empty = Assembled.Assembly("box");
        s = await Assembled.Evaluated(Graph.Of(Lid, empty), empty.Id);
        Assert.Equal(Lid.Id, Shown.For(s)!.Node);
        Assert.Contains("has no parts yet", Shown.For(s)!.Note?.ToString());
    }

    [Fact]
    public async Task In_a_list_with_a_solid_and_from_a_loop_every_part_is_shown_with_an_id_of_its_own()
    {
        var beside = Assembled.Box("beside", 5, 5, 5);
        var assembly = Assembled.Assembly("box", Assembled.Part("a", Pin), Assembled.Part("b", Lid));
        var list = Assembled.N(Flow.List).WithName("all").WithBlocks(Block.Of("items", assembly, beside));
        var s = await Assembled.Evaluated(Graph.Of(Pin, Lid, list), list.Id);
        Assert.Equal(["a", "b", "beside"], Listed(s).Bodies.Select(b => b.Name));
        Assert.Equal([0, 1, 2], Listed(s).Bodies.Select(b => b.Colour)); // what is beside them takes a colour they haven't

        var loop = Assembled.N(Flow.Repeat, ("count", new Literal(new NumberValue(2, Dimension.None)))).WithName("again").WithBlocks(Block.Of("body", assembly));
        s = await Assembled.Evaluated(Graph.Of(Pin, Lid, loop), loop.Id);
        var shown = Shown.For(s);
        Assert.NotNull(shown);
        Assert.Equal(shown.Items.Count, shown.Items.Select(i => i.Id).Distinct().Count());
        Assert.All(shown.Items, i => Assert.Null(i.Node));
    }

    [Fact]
    public void A_parts_colour_in_a_file_is_the_views_to_the_nearest_a_file_holds()
    {
        Assert.Equal(BodyPalette.Colours.Count, PartColours.All.Count);
        for (var i = 0; i < PartColours.All.Count + 3; i++)
        {
            var c = BodyPalette.Of(i);
            Assert.Equal($"#{(int)MathF.Round(c.X * 255):x2}{(int)MathF.Round(c.Y * 255):x2}{(int)MathF.Round(c.Z * 255):x2}", PartColours.Of(i));
        }
    }

    [Fact]
    public void Exploded_the_grounded_part_stays_and_the_others_go_as_far_apart_as_ever()
    {
        SceneItem Item(string id, float x) => SceneItem.FromMesh(id, (Kerf.Topology.Placement.Translation(x, 0, 0) * new Box(2, 2, 2)).Triangulate());
        List<SceneItem> items = [Item("a", -10), Item("b", 0), Item("c", 14)];
        var free = Exploding.Offsets(items, 0.5f);
        var held = Exploding.Offsets(items, 0.5f, "a");
        Assert.Equal(Vector3.Zero, held["a"]);
        Assert.All(items, i => Assert.True(Vector3.Distance(free.GetValueOrDefault(i.Id) - free["a"], held[i.Id]) < 1e-5f));
        Assert.Equal(free, Exploding.Offsets(items, 0.5f, null));
        Assert.Empty(Exploding.Offsets(items, 0, "a"));
    }

    // ----- In the app (headless)

    [AvaloniaFact]
    public async Task In_the_app_a_click_selects_the_part_the_grounded_part_stays_exploded_and_the_inspector_says_whether_parts_overlap()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        new Window { Width = 1440, Height = 900, Content = view }.Show();
        async Task Settle()
        {
            var deadline = DateTime.UtcNow.AddSeconds(60);
            do
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(10, TestContext.Current.CancellationToken);
                Dispatcher.UIThread.RunJobs();
                Assert.True(DateTime.UtcNow < deadline, "The app didn't settle.");
            }
            while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
        }

        var (graph, assembly, parts) = Box();
        graph = graph.Replace(Assembled.Part("pin 2", Pin, Assembled.At(-20, 0, 0), Assembled.Grounded) with { Id = parts[2].Id });
        view.Store.Dispatch(_ => Commands.Opened(graph, "box.swarf") with { Selected = assembly.Id });
        await Settle();
        var session = view.Model.Session;
        Assert.Equal(4, session.Scene.Items.Count);
        Assert.Equal(1, session.Bodies[parts[1].Id.Value].Colours[0]);
        Assert.NotNull(session.Bodies[parts[3].Id.Value].Own);

        string Said() => string.Join("\n", view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.DoesNotContain("not checked", Said());
        Assert.Contains("Overlaps\n", Said());
        Assert.Contains("its parts added up", Said());

        view.Store.Dispatch(s => Commands.View(s, v => v with { Exploded = (assembly.Id, 1f) }));
        await Settle();
        Assert.Equal(Vector3.Zero, session.Scene.OffsetOf(parts[2].Id.Value));
        Assert.True(session.Scene.OffsetOf(parts[1].Id.Value).Length() > 10);

        // Grounding another part alone, with nothing moved, holds that one still instead.
        view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(parts[2]).Replace(Assembled.Part("pin 1", Pin, Assembled.At(20, 0, 0), Assembled.Grounded) with { Id = parts[1].Id }), assembly.Id));
        await Settle();
        Assert.Equal(Vector3.Zero, session.Scene.OffsetOf(parts[1].Id.Value));

        view.Store.Dispatch(s => Commands.View(s, v => v with { Exploded = null }));
        await Settle();
        session.Resize(800, 600, 1);
        session.FitAll(animate: false);
        var at = session.Camera.Project(new Vector3(0, 40, 5), 800, 600)!.Value;
        session.PointerMove(at.X, at.Y);
        Assert.Equal(parts[3].Id.Value, session.Hover.Top?.Element.Item);
        view.Model.PickElement(session.Hover.Top!.Value.Element, adding: false);
        await Settle();
        Assert.Equal(parts[3].Id, view.Store.State.Selected);
        Assert.Contains(session.Ghosts.Keys, k => k == parts[0].Id.Value + Shown.ContextSuffix);

        // A bill of its parts, a line for each kind, and the assembly still what is in the view.
        view.Store.Dispatch(s => Commands.AddOn(s, view.Store.Registry, BuiltIn.BillId));
        await Settle();
        Assert.IsType<BillValue>(view.Store.State.ResultOf(view.Store.State.Selected!.Value));
        Assert.Contains("4, of ", Said());
        Assert.Contains("2 × ", Said());
        Assert.Contains("mm³", Said());
    }
}

/// <summary>What is made from a part of an assembly (ruling 6 of the assembly's design): on the part's shape, by a rule of the shape as it was drawn, never on
/// a guess where no one node makes it.</summary>
public sealed class AssemblyPickTests
{
    private static readonly Node Lid = Assembled.Box("lid", 40, 30, 3);

    private static int Top(ModelShape shape) => Enumerable.Range(0, shape.Faces().Count).MaxBy(i => shape.Faces()[i].Center().Z);

    private static AppState Pick(AppState s, Node part, ElementKind kind, params int[] numbers) =>
        Commands.Pick(s, numbers.Select(n => new ElementRef(part.Id.Value, kind, n)).ToHashSet());

    // The one part turned over and moved away, and another of the same shape as it was drawn.
    private static async Task<(AppState State, Node Over, Node Other, Node Assembly)> Two()
    {
        var over = Assembled.Part("over", Lid, Assembled.At(100, 0, 20), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", Assembled.Deg(180)));
        var other = Assembled.Part("other", Lid);
        var assembly = Assembled.Assembly("box", over, other);
        return (await Assembled.Evaluated(Graph.Of(Lid, assembly), over.Id), over, other, assembly);
    }

    [Fact]
    public async Task A_face_picked_on_a_part_turned_over_is_the_face_of_its_shape_as_it_was_drawn()
    {
        var (s, over, other, _) = await Two();
        s = Pick(s, over, ElementKind.Face, Top(Shown.For(s)!.Shape));
        var picks = Views.PicksPanel.Read(s).Picks!;
        Assert.Equal((Lid.Id, over.Id), (picks.Source, picks.On));
        Assert.Same(Shown.ShapeOf(s.ResultOf(Lid.Id)), picks.Part);
        // The top of the part as it stands is the bottom of the lid.
        Assert.Equal(picks.Part.Faces().Min(f => f.Center().Z), picks.Part.Faces()[picks.Numbers[0]].Center().Z, 6);
        Assert.Equal("What is made goes on its shape, lid, so it changes other too.", Views.PicksPanel.OnShape(s, picks));

        var at = PartPicks.AsDrawn(s, over.Id, new Vector3(105, 4, 20));
        Assert.True(Vector3.Distance(at, new Vector3(5, -4, 0)) < 1e-4f, at.ToString());
        Assert.NotEqual(other.Id, picks.On);
    }

    [Fact]
    public async Task A_fillet_from_a_part_goes_after_its_shape_and_every_part_of_it_has_it()
    {
        var (s, over, other, assembly) = await Two();
        s = Pick(s, over, ElementKind.Edge, 0, 1);
        var works = WorksOn.For(s, Assembled.Registry, Assembled.Registry.Find("op.fillet")!);
        Assert.Null(works.Refusal);
        var on = works.State;
        Assert.Equal((Lid.Id, 2), (on.Selected!.Value, on.Picked.Count));
        Assert.All(on.Picked, p => Assert.Equal(Lid.Id.Value, p.Item));

        foreach (var added in new[] { Choose.Added(on, Commands.AddNode(on, Assembled.Registry, "op.fillet"), Assembled.Registry), Commands.AddNode(s, Assembled.Registry, "op.fillet") })
        {
            Assert.Equal([Lid.Id, added.Selected!.Value, assembly.Id], added.Graph.Nodes.Select(n => n.Id));
            Assert.All(new[] { over, other }, p => Assert.Equal(new NodeReference(added.Selected.Value), added.Graph[p.Id].Arguments["shape"]));
            Assert.Contains("over", Telling.Text(added.Graph, Assembled.Registry, added.Told!)); // said, as any input changed is
            Assert.Contains("other", Telling.Text(added.Graph, Assembled.Registry, added.Told!));
        }
    }

    [Fact]
    public async Task Where_a_loop_or_a_list_makes_the_shape_nothing_is_added_and_it_says_why()
    {
        var (first, second) = (Assembled.N(Flow.List).WithName("first").WithBlocks(Block.Of("items", Assembled.Box("bolt", 2, 2, 9))), Assembled.Box("longer", 2, 2, 12));
        var bolts = Assembled.N("list.push", ("list", Assembled.Ref(first)), ("item", Assembled.Ref(second))).WithName("bolts");
        var spare = Assembled.Box("spare", 1, 1, 1);
        var part = Assembled.N(Flow.Part, ("shape", new PathReference(Assembled.Ref(bolts), Schematiq.Collections.SchematiqList.Create<PathStep>(new IndexStep(1))))).WithName("bolt 1");
        var s = await Assembled.Evaluated(Graph.Of(first, second, bolts, spare, Assembled.Assembly("box", part)), part.Id);
        Assert.IsType<PlacedValue>(s.ResultOf(part.Id));
        s = Pick(s, part, ElementKind.Edge, 0);
        Assert.Null(Views.PicksPanel.Read(s).Picks);
        Assert.Contains("no one step to add this to", Views.PicksPanel.Read(s).Problem);
        Assert.Contains("bolt 1's shape is made by a loop", WorksOn.For(s, Assembled.Registry, Assembled.Registry.Find("op.fillet")!).Refusal);
        var after = Commands.AddNode(s, Assembled.Registry, "op.fillet");
        Assert.Same(s.Graph, after.Graph);
        Assert.Contains("Nothing was added: bolt 1's shape", after.Refusal);
    }

    [Fact]
    public async Task A_shape_in_a_group_is_worked_on_in_the_group()
    {
        var inner = Assembled.Box("plate", 10, 10, 2);
        var group = Assembled.N(Flow.Group).WithName("design").WithBlocks(Block.Of("nodes", inner));
        foreach (var shape in new Argument[] { Assembled.Ref(group), new PathReference(Assembled.Ref(group), Schematiq.Collections.SchematiqList.Create<PathStep>(new NameStep("plate"))) })
        {
            var part = Assembled.N(Flow.Part, ("shape", shape)).WithName("plate");
            var s = await Assembled.Evaluated(Graph.Of(group, Assembled.Assembly("box", part)), part.Id);
            Assert.Equal(inner.Id, PartPicks.Shape(s, part.Id)!.Value.Node);
            var added = Commands.AddNode(s, Assembled.Registry, "op.move");
            var move = added.Graph[added.Selected!.Value];
            Assert.Equal((Argument)Assembled.Ref(inner), move.Arguments["shape"]);
            // The part has what was made, by the group's shape or by its new name: never the plate as it was, unsaid.
            added = added with { Graph = added.Graph.Replace(move.WithArgument("by", Literals.Vector(0, 0, 50))) };
            var after = await Assembled.Evaluated(added.Graph, part.Id);
            Assert.Equal(51, Boxes.Of(Shown.For(after)!.Shape).Box.Center.Z, 6);
        }
    }
}
