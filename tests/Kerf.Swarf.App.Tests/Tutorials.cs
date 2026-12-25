using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The guide's tutorials (site/src/content/docs/tutorials), each followed step by step with the commands a maker's clicks
/// and typing run, reading its page as it goes (<see cref="GuidePage"/>): each area, volume, node number and degree of
/// freedom the page states is reached from what Swarf works out, and each claim in prose that is checked is named by
/// its sentence. A follower keeps the state after each numbered step, and after opening an example, so the pictures
/// can be checked against the step they follow (DocSceneTests).
/// </summary>
internal static class Tutorials
{
    private static readonly Registry Registry = Registry.Default;

    /// <summary>Every tutorial page a test follows, by its path under the guide's docs.</summary>
    public static IReadOnlyDictionary<string, Func<GuidePage, Task<Dictionary<string, AppState>>>> Followed { get; } =
        new Dictionary<string, Func<GuidePage, Task<Dictionary<string, AppState>>>>(StringComparer.Ordinal)
        {
            ["tutorials/a-bracket"] = Bracket,
            ["tutorials/a-link-from-a-sketch"] = Link,
            ["tutorials/a-constrained-sketch"] = ConstrainedSketch,
            ["tutorials/make-it-parametric"] = Parametric,
            ["tutorials/patterns-and-programs"] = Patterns,
        };

    /// <summary>The tutorial pages no test follows, each with the reason. Any other page must be followed.</summary>
    public static IReadOnlyDictionary<string, string> LeftOut { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["tutorials/designing-with-claude"] = "it is a conversation with an assistant, Claude, whose replies differ from one run to the next and which a test can't hold",
    };

    // ----- Doing what a maker does

    /// <summary>A node added after the selected one, as the palette adds it, each value typed into its box, and named.</summary>
    private static AppState Add(AppState s, string operation, string? name = null, params (string Parameter, string Typed)[] typed)
    {
        s = Commands.AddNode(s, Registry, operation);
        var id = s.Selected!.Value;
        s = typed.Aggregate(s, (st, t) => Type(st, id, t.Parameter, t.Typed));
        return name is null ? s : Commands.Rename(s, id, name);
    }

    /// <summary>Text typed into a parameter's box, read as the inspector reads it.</summary>
    private static AppState Type(AppState s, NodeId id, string parameter, string text)
    {
        var unit = s.Graph[id].Arguments.TryGetValue(parameter, out var current) && current is Literal { Value: NumberValue n } ? n.Dimension : (Dimension?)null;
        var parsed = Expressions.ParseField(s.Graph, id, text, unit);
        Assert.True(parsed.Argument is not null, $"\"{text}\" typed into {parameter} can't be read: {parsed.Problem}");
        return Commands.SetArgument(s, id, parameter, parsed.Argument!);
    }

    /// <summary>A starter sketch from the palette, its named dimensions typed, and named.</summary>
    private static AppState Starter(AppState s, string kind, string name, params (string Dimension, string Typed)[] sizes)
    {
        s = Commands.AddStarter(s, Registry, kind);
        var sketch = s.Selected!.Value;
        foreach (var (dimension, typed) in sizes)
        {
            s = Type(s, SketchNodes.NodesOf(s.Graph[sketch]).Single(n => n.Name == dimension).Id, "value", typed);
        }

        return Commands.Select(Commands.Rename(s, sketch, name), sketch);
    }

    private static AppState Select(AppState s, string name) => Commands.Select(s, Tree.AllNodes(s.Graph).Single(n => n.Name == name).Id);

    // ----- What Swarf works out

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Evaluate(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    public static async Task<double> Volume(Graph graph, NodeId? node = null) =>
        Assert.IsType<PartValue>((await Evaluate(graph))[node ?? graph.Nodes[^1].Id]).Part.Volume;

    public static async Task<double> Area(Graph graph, NodeId? node = null) =>
        Assert.IsType<SketchValue>((await Evaluate(graph))[node ?? graph.Nodes[^1].Id]).Sketch.Area;

    private static async Task<Sketch> SketchOf(Graph graph, NodeId node) => Assert.IsType<SketchValue>((await Evaluate(graph))[node]).Sketch;

    private static async Task<IReadOnlyList<Notice>> Warnings(Graph graph, NodeId node) => (await Evaluate(graph))[node].Warnings;

    private static async Task<string?> Problem(Graph graph)
    {
        var results = await Evaluate(graph);
        return Tree.AllNodes(graph).Select(n => results.TryGetValue(n.Id, out var v) ? v as ErrorValue : null).OfType<ErrorValue>().FirstOrDefault()?.Message;
    }

    /// <summary>A node's place in the graph from 1, as the pages number nodes.</summary>
    private static int Place(Graph graph, Argument reference) =>
        graph.Nodes.Select((n, i) => (n, i)).Single(x => x.n.Id == Assert.IsType<NodeReference>(reference).Node).i + 1;

    private static double Number(Node node, string parameter) =>
        Assert.IsType<NumberValue>(Assert.IsType<Literal>(node.Arguments[parameter]).Value).Number;

    /// <summary>A length as the pages write one: "10 mm", "1.5 mm".</summary>
    private static string Mm(double x) => $"{x.ToString("R", CultureInfo.InvariantCulture)} mm";

    private static string Word(int n) => n switch
    {
        2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven",
        _ => n.ToString(CultureInfo.InvariantCulture),
    };

    private static string Capital(string word) => char.ToUpperInvariant(word[0]) + word[1..];

    private static HashSet<ElementRef> Edges(NodeId node, IEnumerable<int> numbers) =>
        [.. numbers.Select(n => new ElementRef(node.Value, ElementKind.Edge, n))];

    // ----- 1. A bracket

    private static async Task<Dictionary<string, AppState>> Bracket(GuidePage page)
    {
        var at = new Dictionary<string, AppState>(StringComparer.Ordinal);

        // Step 1: a Box from the palette, "a 10 mm cube".
        var s = Commands.AddNode(AppState.Empty, Registry, "part.box");
        var plate = s.Selected!.Value;
        var sides = new[] { "length", "width", "height" }.Select(p => Number(s.Graph[plate], p)).Distinct().ToList();
        Assert.Single(sides);
        page.States($"A node appears: a {Mm(sides[0])} cube.");
        at["1"] = s;

        // Steps 2 and 3: its sizes typed, and named.
        s = Type(Type(Type(s, plate, "length", "80"), plate, "width", "50"), plate, "height", "8");
        at["2"] = s;
        s = Commands.Rename(s, plate, "plate");
        at["3"] = s;
        page.Figure(await Volume(s.Graph), "mm³");

        // Step 4: one upright corner edge clicked; step 5, Select similar, and the first description chosen.
        var part = Assert.IsType<PartValue>((await Evaluate(s.Graph))[plate]).Part;
        var upright = SelectorSearch.Selected(part, Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)"))[0];
        s = Commands.Pick(s, Edges(plate, [upright]));
        at["4"] = s;
        var similar = SelectorSearch.Similar(part, Selects.Edges, [upright]);
        s = Commands.Pick(s, Edges(plate, similar));
        at["5"] = s;
        page.States($"all {Word(similar.Length)} upright edges are picked");
        var described = SelectorSearch.Suggest(part, Selects.Edges, similar, count: 1)[0];
        page.States($"the first description, {Selectors.Describe(described, Selects.Edges)}, is chosen");

        // Step 6: Fillet, after the plate, "rounding those edges by 1 mm"; step 7, its radius.
        s = Commands.AddForSelection(s, Registry, "op.fillet", Selects.Edges, described, null, plate);
        var fillet = s.Selected!.Value;
        Assert.Equal(new NodeReference(plate), Sel.Of(s.Graph[fillet])); // the solid its edges are of: a fillet has no Shape of its own
        page.States($"A fillet node is added after the plate, rounding those edges by {Mm(Number(s.Graph[fillet], "radius"))}.");
        at["6"] = s;
        s = Type(s, fillet, "radius", "6");
        at["7"] = s;
        page.Figure(await Volume(s.Graph), "mm³");

        // Steps 8 and 9: the boss, and a Join: its tool the node before it, its target the rounded plate.
        s = Add(s, "part.cylinder", "boss", ("diameter", "26"), ("height", "18"));
        at["8"] = s;
        s = Add(s, "op.join");
        at["9"] = s;
        var join = s.Graph.Nodes[^1];
        Assert.Equal(s.Graph.Nodes.Count - 1, Place(s.Graph, join.Arguments["tool"]));
        page.Node(Place(s.Graph, join.Arguments["target"]));
        page.Figure(await Volume(s.Graph), "mm³");

        // Steps 10 and 11: the bore, and a Cut from the join.
        s = Add(s, "part.cylinder", "bore", ("diameter", "14"), ("height", "60"));
        s = Commands.SetArgument(s, s.Selected!.Value, "align", new Literal(new ChoiceValue("centre"))); // "set its Align to Centre"
        at["10"] = s;
        s = Add(s, "op.cut");
        at["11"] = s;
        var cut = s.Graph.Nodes[^1];
        Assert.Equal(s.Graph.Nodes.Count - 1, Place(s.Graph, cut.Arguments["tool"]));
        page.Node(Place(s.Graph, cut.Arguments["target"]));

        // Step 12: a Fillet after the cut, from the palette, with no edges chosen (D7): the view goes straight to choosing
        // them, on the cut's solid, in the fillet's own words.
        var cutPart = Assert.IsType<PartValue>((await Evaluate(s.Graph))[cut.Id]).Part;
        s = Choose.Added(s, Commands.AddNode(s, Registry, "op.fillet"), Registry);
        var rounding = s.Selected!.Value;
        Assert.Null(Sel.In(s.Graph[rounding]).Steps);
        Assert.Equal(rounding, s.Choosing?.Node);
        Assert.Equal(cut.Id, Choose.Source(s, s.Choosing!));
        page.States("the bar above the view says " + Choose.Prompt(s.Graph, Registry, s.Choosing!).TrimEnd('.'));
        // The boss's top rim clicked: of the top edges, the longest (the bore's mouth is the other).
        var rim = SelectorSearch.Selected(cutPart, Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last().GroupBy(ShapeKey.Length).Last()"));
        // The rule the picks make, found with the click on the shape the view shows, and kept: the outer edges of the top
        // faces, so not the bore's mouth, which the top edges would round too.
        s = Choose.Click(s, Assert.Single(Edges(cut.Id, rim)), cutPart);
        var found = SelectorSearch.Suggest(cutPart, Selects.Edges, rim);
        Assert.Equal("outer edges of the top faces", Selectors.Describe(found[0], Selects.Edges));
        Assert.Equal(found[0], s.Choosing!.Rule);
        page.States("a rule, the " + Selectors.Describe(s.Choosing!.Rule, Selects.Edges) + ", which still finds the rim");
        s = Choose.Finish(s);
        Assert.Null(s.Choosing);
        Assert.Equal(rim, SelectorSearch.Selected(cutPart, Selects.Edges, found[0]));
        s = Type(s, rounding, "radius", "1.5");
        var offered = Selectors.Suggestions(Registry.Find("op.fillet")!.Parameter("edges"), Selects.Edges, Sel.Of(s.Graph[rounding]));
        Assert.Equal("outer edges of the top faces", Selectors.Describe(offered[0], Selects.Edges));
        page.States("it offers Outer edges of the top faces first");
        at["12"] = s;

        // Steps 13 to 15: the slot, moved, and a Cut from the rounded bracket, named bracket.
        s = Add(s, "part.box", "slot", ("length", "40"), ("width", "6"), ("height", "20"));
        s = Commands.SetArgument(s, s.Selected!.Value, "align", new Literal(new ChoiceValue("centre")));
        at["13"] = s;
        s = Add(s, "op.move");
        s = Commands.SetArgument(s, s.Graph.Nodes[^1].Id, "by", Literals.Vector(0, -18, 0));
        at["14"] = s;
        s = Add(s, "op.cut", "bracket");
        at["15"] = s;
        page.Node(Place(s.Graph, s.Graph.Nodes[^1].Arguments["target"]));
        page.Figure(await Volume(s.Graph), "mm³");

        // "The finished graph is the palette's Example: a bracket": node for node, and to the cubic millimetre.
        var example = Examples.Bracket();
        Assert.Equal(example.Nodes.Select(n => n.Operation), s.Graph.Nodes.Select(n => n.Operation));
        Assert.Equal(await Volume(example), await Volume(s.Graph), 6);
        page.States("The finished graph is the palette's Example: a bracket");

        // Try changing it: the plate 100 long, and every node after it follows, with nothing failing.
        var longer = Type(Commands.Select(s, plate), plate, "length", "100");
        Assert.Null(await Problem(longer.Graph));
        Assert.True(await Volume(longer.Graph) > await Volume(s.Graph));
        page.States("Select the plate and set its Length to 100. Every node after it follows");

        // A Chamfer after the first fillet takes its place for the join, and says so; deleting it is asked, and puts the
        // bracket back.
        var built = s.Graph;
        page.Node(Place(s.Graph, new NodeReference(fillet)));
        s = Commands.AddNode(Commands.Select(s, fillet), Registry, "op.chamfer");
        page.States(Telling.Text(s.Graph, Registry, s.Told!)!.TrimEnd('.'));
        s = Sel.Ruled(s); // its top edges chosen, as the page says
        page.States("choose Top edges for it");
        var chamfer = s.Selected!.Value;
        page.States(Deleting.Question(s.Graph, Registry, Deleting.Plan(s.Graph, Registry, chamfer)!).TrimEnd('.'));
        s = Commands.DeleteNode(s, chamfer, Registry);
        Assert.Equal(await Volume(built), await Volume(s.Graph), 6);
        page.States("deleting it puts the bracket back as it was");
        return at;
    }

    // ----- 2. A link from a sketch

    private static async Task<Dictionary<string, AppState>> Link(GuidePage page)
    {
        var at = new Dictionary<string, AppState>(StringComparer.Ordinal);

        // Steps 1 and 2: a Slot, its centres and radius typed: "20 mm wide", "a sketch of 1,314 mm²".
        var s = Starter(AppState.Empty, "Slot", "outline");
        var outline = s.Selected!.Value;
        at["1"] = s;
        foreach (var (dimension, typed) in new[] { ("centres", "50"), ("radius", "10") })
        {
            s = Type(s, SketchNodes.NodesOf(s.Graph[outline]).Single(n => n.Name == dimension).Id, "value", typed);
        }

        s = Commands.Select(s, outline);
        at["2"] = s;
        var bounds = (await SketchOf(s.Graph, outline)).Bounds().Value;
        page.States($"The slot is now 50 mm between its ends' centres and {Mm(Math.Round(bounds.Maximum.Y - bounds.Minimum.Y, 9))} wide");
        page.Figure(await Area(s.Graph), "mm²");

        // Steps 3 to 5: a Circle, moved to the right end's centre, cut from the outline.
        s = Starter(s, "Circle", "circle", ("diameter", "10"));
        at["3"] = s;
        s = Add(s, "op.move", "hole");
        s = Commands.SetArgument(s, s.Selected!.Value, "by", Literals.Vector(25, 0, 0));
        at["4"] = s;
        s = Add(s, "op.cut", "profile");
        at["5"] = s;
        var cut = s.Graph.Nodes[^1];
        Assert.Equal(s.Graph.Nodes.Count - 1, Place(s.Graph, cut.Arguments["tool"]));
        page.Node(Place(s.Graph, cut.Arguments["target"]));
        page.Figure(await Area(s.Graph), "mm²");

        // Step 6: extruded.
        s = Add(s, "op.extrude", "link", ("distance", "8"));
        at["6"] = s;
        var link = s.Selected!.Value;
        page.Figure(await Volume(s.Graph), "mm³");

        // Steps 7 to 10: the top face picked and kept as a Selector node; a Rounded rectangle; its plane the selector (D11);
        // an Extrude, which starts as Join with the link as its target, followed back through the sketch's plane.
        var part = Assert.IsType<PartValue>((await Evaluate(s.Graph))[link]).Part;
        var top = SelectorSearch.Selected(part, Selects.Faces, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"));
        var described = SelectorSearch.Suggest(part, Selects.Faces, top, count: 1)[0];
        s = Commands.AddForSelection(s, Registry, "select.faces", Selects.Faces, described, null, link);
        at["7"] = s;
        var selector = s.Selected!.Value;
        page.States($"A node appears that selects {Capital(Selectors.Describe(described, Selects.Faces))}");
        s = Starter(s, "Rounded rectangle", "boss", ("width", "14"), ("height", "10"), ("radius", "3"));
        at["8"] = s;
        var boss = s.Selected!.Value;
        s = Commands.SetArgument(s, boss, "plane", new NodeReference(selector));
        at["9"] = s;
        page.Node(Place(s.Graph, s.Graph[boss].Arguments["plane"]));
        var onTop = (await SketchOf(s.Graph, boss)).Bounds().Value;
        Assert.Equal(8, onTop.Minimum.Z, 9);
        Assert.Equal(0, (onTop.Minimum.X + onTop.Maximum.X) / 2, 9);
        page.States("The sketch is now drawn on the top face, its origin over the model's origin");
        s = Add(s, "op.extrude", "part", ("distance", "4"));
        at["10"] = s;
        var extrusion = s.Graph.Nodes[^1];
        var result = Assert.IsType<Literal>(extrusion.Arguments["result"]).Value;
        Assert.Equal(link, Assert.IsType<NodeReference>(extrusion.Arguments["target"]).Node);
        page.States($"A new extrusion on a face starts as {Registry["op.extrude"].Parameter("result")!.Shown(result)}, with Target the solid the face belongs to");
        page.Figure(await Volume(s.Graph), "mm³");

        var example = Examples.SketchedLink();
        Assert.Equal(example.Nodes.Select(n => n.Operation), s.Graph.Nodes.Select(n => n.Operation));
        Assert.Equal(await Volume(example), await Volume(s.Graph), 6);
        page.States("the finished graph is the palette's Example: a link, sketched and extruded");
        return at;
    }

    // ----- 3. A constrained sketch

    private static async Task<Dictionary<string, AppState>> ConstrainedSketch(GuidePage page)
    {
        var at = new Dictionary<string, AppState>(StringComparer.Ordinal);

        // Steps 1 and 2: a Number named length; a Rectangle starter, already finished. (A plain Sketch starts empty: D11.)
        var s = Add(AppState.Empty, "value.number", "length", ("value", "50"));
        var length = s.Selected!.Value;
        at["1"] = s;
        var plain = Add(s, "sketch.drawn");
        Assert.Equal("an empty sketch", Assert.IsType<SketchValue>((await Evaluate(plain.Graph))[plain.Selected!.Value]).Summary);
        page.States("A plain Sketch starts empty");
        s = Commands.AddStarter(s, Registry, "Rectangle");
        var sketch = s.Selected!.Value;
        at["2"] = s;
        Assert.Empty(await Warnings(s.Graph, sketch));
        var bounds = (await SketchOf(s.Graph, sketch)).Bounds().Value;
        var (width, height) = (bounds.Maximum.X - bounds.Minimum.X, bounds.Maximum.Y - bounds.Minimum.Y);
        page.States($"Add a Rectangle from the palette: a sketch of a {Math.Round(width, 9)} × {Mm(Math.Round(height, 9))} rectangle, already finished");

        // Step 3: Draw in the view.
        s = SketchCommands.Enter(s, sketch);
        Assert.Equal(sketch, s.Sketching?.Node);
        at["3"] = s;

        // Step 4: the bottom line's length deleted, read as the graph shows it; one degree of freedom left.
        var bottom = SketchNodes.NodesOf(s.Graph[sketch]).Single(n => n.Operation == "dimension.length" && NodeText.Describe(s.Graph, Registry, n).StartsWith("Length: bottom ", StringComparison.Ordinal));
        page.States($"Select the one that reads {NodeText.Describe(s.Graph, Registry, bottom)} (the dimension named {bottom.Name})");
        // Selected in the graph, still in sketch mode, with the toolbar's offers worked out as the view works them out
        // (this threw once: a dimension isn't an entity); then Delete, which in sketch mode deletes the sketch's selection.
        s = Commands.Select(s, bottom.Id);
        Assert.Equal(sketch, s.Sketching?.Node);
        Assert.Contains("delete", SketchCommands.Offers(s).Select(o => o.Id));
        s = SketchCommands.Apply(s, Registry, "delete");
        Assert.Null(s.Graph.Find(bottom.Id));
        at["4"] = s;
        page.Freedom((await Warnings(s.Graph, sketch)).Single(w => w.Message.StartsWith("Not fully constrained", StringComparison.Ordinal)).Message);
        // The bar's count of what's free, clicked: what can still move selected, and only across.
        var results = s with { Results = await Evaluate(s.Graph), ResultsOf = s.Graph };
        var free = SketchCommands.Freedom(SketchView.Of(results, sketch)!);
        page.States($"The bar above the view says {free.Label}: click it, and what can still move is selected, with arrows showing it can only move across.");
        var shown = SketchCommands.ShowFree(results);
        Assert.Contains("right", shown.Sketching!.Selected);
        Assert.All(SketchCommands.FreeWays(SketchView.Of(shown, sketch)!), w => Assert.Equal(new Kerf.Geometry.Point2D(1, 0), w.Direction));

        // Step 5: the bottom line selected, and Length clicked: a dimension at the end of the sketch's nodes, finished again.
        s = SketchCommands.Selecting(s, s.Sketching!, ["bottom"]);
        Assert.Contains("length", SketchCommands.Offers(s).Select(o => o.Id));
        s = SketchCommands.Apply(s, Registry, "length");
        at["5"] = s;
        var dimension = SketchNodes.NodesOf(s.Graph[sketch])[^1];
        Assert.Equal("dimension.length", dimension.Operation);
        Assert.Empty(await Warnings(s.Graph, sketch));
        page.States("A Length dimension appears at the end of the sketch's nodes, set to the line's length now. The sketch is finished again, and the warning has gone.");

        // Step 6: its value double-clicked in the view and typed over with length, read as the inspector reads it: the
        // sketch as wide as length.
        var kerf = SketchText.Ids(s.Graph, s.Graph[sketch]).Single(kv => kv.Value == dimension.Id).Key;
        s = SketchCommands.EditDimension(s, Registry, kerf);
        Assert.True(s.Sketching!.Editing!.Whole);
        s = SketchCommands.EditApply(SketchCommands.EditType(s, "length"), Registry);
        Assert.Null(s.Sketching!.Editing);
        Assert.Equal(length, Assert.IsType<NodeReference>(s.Graph[dimension.Id].Arguments["value"]).Node);
        page.States("Type length and press Enter. The sketch is now");
        at["6"] = s;
        bounds = (await SketchOf(s.Graph, sketch)).Bounds().Value;
        page.States($"The sketch is now {Mm(Math.Round(bounds.Maximum.X - bounds.Minimum.X, 9))} wide.");

        // Step 7: Finish, and an Extrude. Then length changed: the sketch and the solid follow.
        s = SketchCommands.Exit(Commands.Select(s, sketch));
        s = Add(s, "op.extrude", null, ("distance", "4"));
        at["7"] = s;
        var before = await Volume(s.Graph);
        s = Type(Commands.Select(s, length), length, "value", "70");
        bounds = (await SketchOf(s.Graph, sketch)).Bounds().Value;
        Assert.Equal(70, bounds.Maximum.X - bounds.Minimum.X, 6);
        Assert.Equal(before * 70 / 50, await Volume(s.Graph), 6);
        page.States("Now select length, at the top, and change it to 70: the sketch and the solid follow.");

        // The example: the slot's right arc freed by removing equal, and held again by Equal on both arcs.
        s = AppState.Empty with { Graph = Examples.ConstrainedLink() };
        at["example"] = s;
        var outline = s.Graph.Nodes[1].Id;
        Assert.Empty(await Warnings(s.Graph, outline));
        var equal = SketchNodes.NodesOf(s.Graph[outline]).Single(n => n.Operation == "constraint.equal");
        s = Commands.DeleteNode(s, equal.Id, Registry);
        Assert.Contains(await Warnings(s.Graph, outline), w => w.Message.StartsWith("Not fully constrained", StringComparison.Ordinal));
        s = SketchCommands.Enter(s with { Results = await Evaluate(s.Graph), ResultsOf = s.Graph }, outline);
        s = SketchCommands.Selecting(s, s.Sketching!, ["left", "right"]);
        Assert.Contains("equal", SketchCommands.Offers(s).Select(o => o.Id));
        s = SketchCommands.Apply(s, Registry, "equal");
        Assert.Empty(await Warnings(s.Graph, outline));
        page.States("remove equal from the drawing's constraints, and the right arc's size becomes free; put it back with Equal, selecting both arcs.");

        // Drawing at a size: a line started, 30 typed and Enter: 30 mm long, towards the pointer, held by a Length.
        s = SketchCommands.Tool(s, SketchTool.Line);
        s = SketchCommands.Click(s, new Kerf.Geometry.Point2D(-40, -40), 0.1, snapping: true, adding: false);
        s = SketchCommands.SizeType(SketchCommands.SizeType(s, "3"), "0");
        s = SketchCommands.SizeApply(s, new Kerf.Geometry.Point2D(-40, 0), 0.1, snapping: true);
        var drawn = SketchNodes.NodesOf(s.Graph[outline]);
        var held = drawn[^1];
        Assert.Equal("dimension.length", held.Operation);
        Assert.Equal(30, Assert.IsType<NumberValue>(Assert.IsType<Literal>(held.Arguments["value"]).Value).Number);
        var line = drawn.Last(n => n.Operation == "geometry.line");
        Assert.Equal(new VectorValue(-40, -10, 0), Assert.IsType<Literal>(line.Arguments["end"]).Value); // straight up, towards the pointer
        page.States("Press Enter and the line is 30 mm long, towards the pointer, with a Length dimension that holds it.");
        return at;
    }

    // ----- 4. Make it parametric

    private static async Task<Dictionary<string, AppState>> Parametric(GuidePage page)
    {
        var at = new Dictionary<string, AppState>(StringComparer.Ordinal);

        // Steps 1 to 3: a group, inputs, with five numbers added inside it by its +.
        var s = Add(AppState.Empty, Flow.Group, "inputs");
        var inputs = s.Selected!.Value;
        at["1"] = s;
        AppState Inside(AppState st, NodeId group, string name, string value)
        {
            st = Commands.AddInto(st, Registry, "value.number", group, "nodes");
            var id = st.Selected!.Value;
            return Commands.Rename(Type(st, id, "value", value), id, name);
        }

        s = Inside(s, inputs, "length", "60");
        at["2"] = s;
        s = Inside(Inside(Inside(Inside(s, inputs, "width", "30"), inputs, "thickness", "5"), inputs, "corner", "4"), inputs, "hole", "8");
        at["3"] = s;

        // Steps 4 and 5: a second group after inputs, derived, with bore_length worked out: "It's 20 mm".
        s = Add(Commands.Select(s, inputs), Flow.Group, "derived");
        var derived = s.Selected!.Value;
        Assert.Equal(2, Place(s.Graph, new NodeReference(derived)));
        at["4"] = s;
        s = Inside(s, derived, "bore_length", "inputs.thickness + 15");
        at["5"] = s;
        var length = Assert.IsType<NumberValue>((await Evaluate(s.Graph))[s.Selected!.Value]);
        Assert.Equal(Dimension.Length, length.Dimension);
        page.States($"It's {Mm(length.Number)}, shown under the box: a length and a length make a length.");

        // Step 6: a Box after derived, each size chosen from inputs, named plate.
        s = Add(Commands.Select(s, derived), "part.box", "plate", ("length", "inputs.length"), ("width", "inputs.width"), ("height", "inputs.thickness"));
        var plate = s.Selected!.Value;
        at["6"] = s;

        // Step 7: one upright edge picked, Select similar, Fillet, its radius inputs.corner.
        var part = Assert.IsType<PartValue>((await Evaluate(s.Graph))[plate]).Part;
        var upright = SelectorSearch.Selected(part, Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)"))[0];
        var similar = SelectorSearch.Similar(part, Selects.Edges, [upright]);
        var described = SelectorSearch.Suggest(part, Selects.Edges, similar, count: 1)[0];
        s = Commands.AddForSelection(Commands.Pick(s, Edges(plate, similar)), Registry, "op.fillet", Selects.Edges, described, null, plate);
        s = Type(s, s.Selected!.Value, "radius", "inputs.corner");
        at["7"] = s;

        // Steps 8 and 9: the bore, and a Cut: its tool the bore, its target the fillet.
        s = Add(s, "part.cylinder", "bore", ("diameter", "inputs.hole"), ("height", "derived.bore_length"));
        s = Commands.SetArgument(s, s.Selected!.Value, "align", new Literal(new ChoiceValue("centre")));
        at["8"] = s;
        s = Add(s, "op.cut", "spacer");
        at["9"] = s;
        var cut = s.Graph.Nodes[^1];
        Assert.Equal(s.Graph.Nodes.Count - 1, Place(s.Graph, cut.Arguments["tool"]));
        Assert.Equal("op.fillet", s.Graph.Nodes[Place(s.Graph, cut.Arguments["target"]) - 1].Operation);
        page.States("Its Tool is the bore, the node before it, and its Target the fillet");
        page.Node(Place(s.Graph, cut.Arguments["target"]));
        page.Figure(await Volume(s.Graph), "mm³");

        // The example, with the names Swarf gives on demand to a maker who builds it (fillet1, which the cut refers to).
        var example = Names.OnDemand(Examples.Spacer(), Registry);
        Assert.Equal(Tree.AllNodes(example).Select(n => (n.Operation, n.Name)), Tree.AllNodes(s.Graph).Select(n => (n.Operation, n.Name)));
        Assert.Equal(await Volume(example), await Volume(s.Graph), 6);
        page.States("the finished graph is the palette's Example: a parametric spacer");

        // Step 10: length inside inputs selected, and set to 100.
        s = Select(s, "length");
        s = Type(s, s.Selected!.Value, "value", "100");
        at["10"] = s;
        // Step 11: the part looked at again, as a number shows none.
        s = Select(s, "spacer");
        at["11"] = s;
        page.Figure(await Volume(s.Graph), "mm³");
        return at;
    }

    // ----- 5. Patterns and programs

    private static async Task<Dictionary<string, AppState>> Patterns(GuidePage page)
    {
        var at = new Dictionary<string, AppState>(StringComparer.Ordinal);

        // Steps 1 to 4: a plate, a cylinder moved to the first hole's place, patterned, cut from the plate.
        var s = Add(AppState.Empty, "part.box", "plate", ("length", "90"), ("width", "24"), ("height", "6"));
        var plate = s.Selected!.Value;
        at["1"] = s;
        s = Add(s, "part.cylinder", null, ("diameter", "6"), ("height", "20"));
        s = Commands.SetArgument(s, s.Selected!.Value, "align", new Literal(new ChoiceValue("centre")));
        at["2"] = s;
        s = Add(s, "op.move");
        s = Commands.SetArgument(s, s.Selected!.Value, "by", Literals.Vector(-36, 0, 0));
        at["3"] = s;
        s = Add(s, "op.pattern-line", null, ("count", "5"));
        var pattern = s.Selected!.Value;
        s = Commands.SetArgument(s, pattern, "spacing", new Literal(new NumberValue(18, Dimension.Length)));
        var cutOption = Registry["op.pattern-line"].Parameter("result")!.OptionNamed("Cut")!;
        s = Commands.SetArgument(s, pattern, "result", new Literal(new ChoiceValue(cutOption.Key)));
        s = Commands.SetArgument(s, pattern, "target", new NodeReference(plate));
        at["4"] = s;

        // "Five holes, 18 mm apart": whole holes, none overlapping, take that many cylinders' worth from the plate.
        var plateVolume = await Volume(s.Graph, plate);
        var hole = Math.PI * 3 * 3 * 6;
        var holes = (plateVolume - await Volume(s.Graph)) / hole;
        Assert.Equal(Math.Round(holes), holes, 6);
        page.States($"{Capital(Word((int)Math.Round(holes)))} holes, 18 mm apart, cut from the plate in one node.");

        // The example: length and holes are parameters; changed, the loop runs again and the holes stay evenly spread.
        var example = Examples.HolePlate();
        s = AppState.Empty with { Graph = example };
        at["example"] = s;
        Assert.All(new[] { "length", "holes" }, n => Assert.True(example.Nodes.Single(x => x.Name == n).IsParameter));
        page.States("length and holes are marked as parameters");
        static double Plate(double length, int holes) => length * 24 * 6 - holes * Math.PI * 3 * 3 * 6;
        Assert.Equal(Plate(90, 5), await Volume(example), 3);
        var seven = Type(s, example.Nodes.Single(n => n.Name == "holes").Id, "value", "7");
        Assert.Equal(Plate(90, 7), await Volume(seven.Graph), 3);
        var longer = Type(s, example.Nodes.Single(n => n.Name == "length").Id, "value", "120");
        Assert.Equal(Plate(120, 5), await Volume(longer.Graph), 3);
        page.States("Now change holes to 7, or length to 120: the loop runs again with the new numbers");
        return at;
    }
}
