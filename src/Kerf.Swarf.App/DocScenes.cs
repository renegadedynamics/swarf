using Avalonia.Styling;
using Kerf.Modeling;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App;

/// <summary>
/// The user guide's screenshots (docs/user-guide.md: screenshots are made, not taken): each scene puts the app in a state
/// the guide shows, in the light theme. The browser build runs one when its address asks (?scene=window), and says when
/// it's ready; tools/web/guide-screens.mjs photographs it in headless Chrome, view and all.
/// </summary>
public static class DocScenes
{
    public const string Ready = "Swarf docs: ready";

    private static readonly Dictionary<string, Func<MainView, Task>> Scenes = new(StringComparer.Ordinal)
    {
        // Getting started: the window with an example open and a node selected.
        ["window"] = async v =>
        {
            await v.OpenExampleAsync();
            Select(v, "bracket");
        },
        // The welcome, as a first run shows it.
        ["welcome"] = v =>
        {
            v.ShowWelcome();
            return Task.CompletedTask;
        },
        // Tutorial 1, a bracket (Examples.Bracket): the graph as it grows, node by node.
        ["bracket-plate"] = v => Example(v, Examples.Bracket(), nodes: 1, select: 1),
        ["bracket-corners-picked"] = async v =>
        {
            await Example(v, Examples.Bracket(), nodes: 1, select: 1);
            Pick(v, 1, Selects.Edges, ".ParallelTo(Axis.Z)");
        },
        ["bracket-corners"] = v => Example(v, Examples.Bracket(), nodes: 2, select: 2),
        ["bracket-boss"] = v => Example(v, Examples.Bracket(), nodes: 4, select: 4),
        ["bracket-bore"] = v => Example(v, Examples.Bracket(), nodes: 6, select: 6),
        ["bracket-rounded"] = v => Example(v, Examples.Bracket(), nodes: 7, select: 7),
        ["bracket-finished"] = v => Example(v, Examples.Bracket(), nodes: 10, select: 10),

        // Tutorial 2, a link from a sketch (Examples.SketchedLink).
        ["link-outline"] = v => Example(v, Examples.SketchedLink(), nodes: 1, select: 1),
        ["link-profile"] = v => Example(v, Examples.SketchedLink(), nodes: 4, select: 4),
        ["link-extruded"] = v => Example(v, Examples.SketchedLink(), nodes: 5, select: 5),
        ["link-finished"] = v => Example(v, Examples.SketchedLink(), nodes: 8, select: 8),

        // Tutorial 3, a constrained sketch, as its steps build it: a Number and a Rectangle starter, in sketch mode (step
        // 3); then with the rectangle's width deleted (step 4), one degree of freedom left.
        ["sketch-rectangle"] = async v =>
        {
            await Script(v, "value.number | value=50 | length", "Rectangle | | rectangle1"); // named as the palette names it
            v.Store.Dispatch(s => SketchCommands.Enter(s, s.Graph.Nodes[1].Id));
        },
        ["sketch-rectangle-free"] = async v =>
        {
            // Built as the palette adds them, then opened, rather than through the window, which would ask whether to
            // keep the changes before opening another graph.
            var registry = v.Store.Registry;
            var s = Commands.AddNode(AppState.Empty, registry, "value.number");
            s = Commands.Rename(Commands.SetArgument(s, s.Selected!.Value, "value", new Literal(new NumberValue(50, Dimension.Length))), s.Selected!.Value, "length");
            s = Commands.AddStarter(s, registry, "Rectangle");
            var graph = s.Graph;
            var sketch = graph.Nodes[1];
            var drawing = Core.Sketching.SketchNodes.Text(sketch).Text;
            var free = string.Join('\n', drawing.Split('\n').Where(line => !line.Trim().StartsWith("width: length bottom", StringComparison.Ordinal)));
            if (free == drawing)
            {
                throw new InvalidOperationException("The Rectangle starter has no width to delete.");
            }

            graph = graph with { Nodes = graph.Nodes.SetItem(1, Core.Sketching.SketchNodes.WithText(sketch, free).Sketch!) };
            await Example(v, graph, nodes: 2, select: 2);
            v.Store.Dispatch(s => SketchCommands.Enter(s, s.Graph.Nodes[1].Id));
        },
        // The example (Examples.ConstrainedLink): sketch mode on its slot (concepts/sketches), and the finished link.
        ["sketch-mode"] = async v =>
        {
            await Example(v, Examples.ConstrainedLink(), nodes: 2, select: 2);
            v.Store.Dispatch(s => SketchCommands.Enter(s, s.Graph.Nodes[1].Id));
        },
        ["constrained-link"] = v => Example(v, Examples.ConstrainedLink(), nodes: 3, select: 3),

        // The model behind a sketch (F11b), for looking at how it is drawn: ghosted while drawing; solid with Model edge
        // chosen; a boss standing in front of the sketch; and a sketch on the plate's bottom face, seen from above.
        ["model-edge-ghosted"] = v => ModelEdgeScene(v, boss: false, bottom: false, tool: false),
        ["model-edge-tool"] = v => ModelEdgeScene(v, boss: false, bottom: false, tool: true),
        ["model-edge-boss"] = v => ModelEdgeScene(v, boss: true, bottom: false, tool: false),
        ["model-edge-boss-tool"] = v => ModelEdgeScene(v, boss: true, bottom: false, tool: true),
        ["model-edge-bottom"] = v => ModelEdgeScene(v, boss: false, bottom: true, tool: false),

        // Editing a sketch in the view (concepts/sketches): a dimension typed over where it's drawn; a size typed while a
        // line is drawn; what a click will infer; what's still free, selected, with the legend.
        ["sketch-dimension"] = async v =>
        {
            await Script(v, Rectangle);
            v.Store.Dispatch(s => SketchCommands.Enter(s, s.Graph.Nodes[0].Id));
            await Settled(v);
            var bottom = SketchView.Of(v.Store.State, v.Store.State.Graph.Nodes[0].Id)!.Constraints.Single(c => c.Line.StartsWith("length bottom", StringComparison.Ordinal)).Id;
            v.Store.Dispatch(s => SketchCommands.EditType(SketchCommands.EditType(SketchCommands.EditDimension(s, v.Store.Registry, bottom), "5"), "5"));
        },
        ["sketch-size"] = async v =>
        {
            await Script(v, Rectangle);
            v.Store.Dispatch(s => SketchCommands.Tool(SketchCommands.Enter(s, s.Graph.Nodes[0].Id), SketchTool.Line));
            await Settled(v);
            v.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(40, 20), 0.5, snapping: true, adding: false));
            await Settled(v);
            v.Store.Dispatch(s => SketchCommands.SizeType(SketchCommands.SizeType(s, "1"), "5"));
            v.Model.Session.Fit(new Bounds(new System.Numerics.Vector3(-5, -5, 0), new System.Numerics.Vector3(60, 35, 0)), animate: false);
            v.Model.Point(new System.Numerics.Vector3(52, 31, 0));
        },
        ["sketch-inference"] = async v =>
        {
            await Script(v, "sketch.drawn | drawing=\"line a (0, 0) (30, 30)\nfix a\" | guide");
            v.Store.Dispatch(s => SketchCommands.Tool(SketchCommands.Enter(s, s.Graph.Nodes[0].Id), SketchTool.Line));
            await Settled(v);
            v.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(30, 30), 0.5, snapping: true, adding: false));
            await Settled(v);
            v.Model.Session.Fit(new Bounds(new System.Numerics.Vector3(-5, -5, 0), new System.Numerics.Vector3(50, 35, 0)), animate: false);
            v.Model.Point(new System.Numerics.Vector3(42, 18.3f, 0));
        },
        ["sketch-free"] = async v =>
        {
            await Script(v, Rectangle);
            var sketch = v.Store.State.Graph.Nodes[0];
            var free = string.Join('\n', Core.Sketching.SketchNodes.Text(sketch).Text.Split('\n').Where(line => !line.Trim().StartsWith("length bottom", StringComparison.Ordinal)));
            v.Store.Dispatch(s => SketchCommands.Enter(Commands.Edit(s, s.Graph.Replace(Core.Sketching.SketchNodes.WithText(sketch, free).Sketch!), s.Selected), sketch.Id));
            await Settled(v);
            v.Store.Dispatch(SketchCommands.ShowFree);
        },

        // The sketch tools every rival has (concepts/sketches): each with what its next click will do, drawn dotted.
        ["sketch-three-point-arc"] = v => ToolScene(v, null, SketchTool.ThreePointArc, [new(0, 20), new(40, 20)], new(22, 31), new(-5, -5), new(45, 36)),
        ["sketch-ellipse"] = v => ToolScene(v, "circle c (0, 0) 25\nfix c.center\nradius c = 25 mm", SketchTool.Ellipse, [new(0, 0), new(20, 0)], new(6, 9), new(-28, -28), new(28, 28)),
        ["sketch-spline"] = v => ToolScene(v, null, SketchTool.Spline, [new(0, 20), new(12, 34), new(28, 8)], new(40, 20), new(-5, -5), new(45, 36)),
        ["sketch-centre-rectangle"] = v => ToolScene(v, "circle c (0, 0) 25\nfix c.center\nradius c = 25 mm", SketchTool.CentreRectangle, [new(0, 0)], new(18, 11), new(-28, -28), new(28, 28)),
        ["sketch-polygon"] = v => ToolScene(v, "circle c (0, 0) 25\nfix c.center\nradius c = 25 mm", SketchTool.Polygon, [new(0, 0)], new(17, 5), new(-28, -28), new(28, 28), sides: 8),
        ["sketch-fillet"] = v => ToolScene(v, null, SketchTool.Fillet, [new(40, 0)], new(32, 0), new(-5, -5), new(45, 25)),
        ["sketch-mirror"] = async v =>
        {
            await Script(v, "sketch.drawn | drawing=\"line axis (0, -20) (0, 25) construction\nfix axis\nline a (0, 0) (25, 0)\nline b (25, 0) (15, 15)\nline c (15, 15) (0, 15)\ncircle h (10, 6) 3\ncoincident a.end b.start\ncoincident b.end c.start\non a.start axis\non c.end axis\" | half");
            v.Store.Dispatch(s => SketchCommands.Enter(s, s.Graph.Nodes[0].Id));
            await Settled(v);
            v.Store.Dispatch(s => SketchCommands.Tool(SketchCommands.Selecting(s, s.Sketching!, ["a", "b", "c", "h"]), SketchTool.Mirror));
            v.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(0, 20), 0.5, snapping: true, adding: false));
            await Settled(v);
            v.Store.Dispatch(s => SketchCommands.Selecting(s, s.Sketching!, [])); // the copies seen as drawn, not selected
            v.Model.Session.Fit(new Bounds(new System.Numerics.Vector3(-30, -22, 0), new System.Numerics.Vector3(30, 27, 0)), animate: false);
        },
        ["sketch-trim"] = v => ToolScene(v, "line top (-5, 20) (40, 20)\nline bottom (-5, 0) (40, 0)\nline left (0, -5) (0, 25)\nline right (30, -5) (30, 25)\nfix left\nfix right", SketchTool.Trim, [], new(36, 20), new(-8, -8), new(43, 28)),
        ["sketch-extend"] = v => ToolScene(v, "line a (0, 0) (15, 0)\nline wall (35, -10) (35, 10)\nfix wall\nfix a.start\nhorizontal a", SketchTool.Extend, [], new(14, 0), new(-5, -12), new(40, 12)),

        // Tutorial 4, make it parametric (Examples.Spacer).
        ["spacer"] = v => Example(v, Examples.Spacer(), nodes: 6, select: 6),
        ["spacer-longer"] = async v =>
        {
            await Example(v, Examples.Spacer(), nodes: 6, select: 6);
            // Step 10: length, inside inputs, selected and set to 100.
            var length = v.Store.State.Graph.Nodes[0].Block("nodes")!.Nodes.Single(r => r.Name == "length");
            // Then the last node selected again, as the step says: a number has no shape to show.
            v.Store.Dispatch(s => Commands.Select(Commands.SetArgument(s, length.Id, "value", new Literal(new NumberValue(100, Dimension.Length))), s.Graph.Nodes[^1].Id));
        },

        // Tutorial 5, patterns and programs (Examples.HolePlate).
        ["hole-plate"] = v => Example(v, Examples.HolePlate(), nodes: 6, select: 6),

        // The examples page's sample models, each opened as the palette opens it, then its last node selected.
        ["gridfinity-bin"] = v => Sample(v, Examples.GridfinityBin()),
        ["insert-mount"] = v => Sample(v, Examples.InsertMount()),
        ["lidded-box"] = v => Sample(v, Examples.LiddedBox()),
        ["hinged-box"] = v => Sample(v, Examples.HingedBox()),

        // The how-to pages: each scene is the page's own recipe, step by step, as the assistants' tools take it.
        ["shell-open-box"] = v => Script(v, "part.box | length=60 mm; width=40 mm; height=25 mm", "op.shell | openings=faces(.GroupBy(Axis.Z).Last()); thickness=2 mm"),
        ["engraved-plate"] = v => Script(v,
            "part.box | length=60 mm; width=20 mm; height=5 mm | plate",
            "select.faces | select=faces(.GroupBy(Axis.Z).Last())",
            "sketch.text | text=\"Swarf\"; size=10 mm; plane=@2",
            "op.extrude | distance=1 mm; result=Cut; target=@plate"),
        ["swept-pipe"] = v => Script(v,
            "Circle | diameter=6 mm | rod",
            "sketch.drawn | drawing=\"line a (0, 0) (40, 0)\narc b (40, 20) (40, 0) (60, 20)\nline c (60, 20) (60, 60)\ncoincident a.end b.start\ncoincident b.end c.start\ntangent a b\ntangent b c\nfix a.start\nhorizontal a\nvertical c\nlength a = 40 mm\nradius b = 20 mm\nlength c = 40 mm\" | path",
            "op.sweep | sketch=@rod"),
        ["loft-square-to-round"] = v => Script(v,
            "part:Rectangle | width=20 mm; height=20 mm | square",
            "Circle | diameter=10 mm | round",
            "value.list",
            "sketch.place | sketch=@square; plane=XY | | 3.items",
            "sketch.place | sketch=@round; plane=XY + 15 mm | | 3.items",
            "op.loft | | | after:3"),
        ["thickened-skin"] = v => Script(v,
            "part.cylinder | diameter=10 mm; height=10 mm",
            "op.thicken | faces=faces(.Where(GeomType.Cylinder)); thickness=1 mm; direction=Out; result=New solid"),
        ["drafted-block"] = v => Script(v,
            "part.box | length=20 mm; width=20 mm; height=10 mm",
            "op.draft | faces=faces(.GroupBy(Axis.Z)[1]); angle=3°; plane=XY"),
        ["split-box-both"] = v => Script(v,
            "part.box | length=20 mm; width=20 mm; height=10 mm",
            "op.split | plane=XY + 7 mm; keep=Both"),
        ["mirrored-half"] = v => Script(v,
            "part.box | length=10 mm; width=20 mm; height=8 mm",
            "op.move | by=(5, 0, 0)",
            "op.mirror | plane=YZ"),
        ["plate-row-of-holes"] = v => Script(v,
            "part.box | length=80 mm; width=20 mm; height=4 mm | plate",
            "part.cylinder | diameter=4 mm; height=10 mm; align=Centre",
            "op.move | by=(-30, 0, 0)",
            "op.pattern-line | direction=X; spacing=20 mm; count=4; result=Cut; target=@plate"),
        ["disc-ring-of-holes"] = v => Script(v,
            "part.cylinder | diameter=60 mm; height=4 mm | disc",
            "part.cylinder | diameter=5 mm; height=10 mm; align=Centre",
            "op.move | by=(20, 0, 0)",
            "op.pattern-circle | count=6; result=Cut; target=@disc"),
        // The page's steps: a sketch on the plate's top face (Sketch here), its four points, and a Hole after it.
        ["plate-screw-holes"] = v => Script(v,
            "part.box | length=60 mm; width=30 mm; height=8 mm | plate",
            "sketch.drawn | plane=faces(@plate: .GroupBy(Axis.Z).Last()); drawing=\"point a (-20, -7)\npoint b (20, -7)\npoint c (-20, 7)\npoint d (20, 7)\nfix a\nfix b\nfix c\nfix d\" | points",
            "op.hole | kind=Counterbored; size=M5"),
        ["filleted-box"] = v => Script(v,
            "part.box | length=30 mm; width=20 mm; height=10 mm",
            "op.fillet | edges=edges(.ParallelTo(Axis.Z)); radius=3 mm",
            "op.chamfer | edges=edges(.GroupBy(Axis.Z).Last()); length=1 mm"),
        // A smooth run taken while choosing a chamfer's edges: one straight edge clicked, then the rest of the outline.
        ["smooth-run"] = async v =>
        {
            await Script(v, "part.box | length=60 mm; width=40 mm; height=6 mm | plate", "op.fillet | edges=edges(.ParallelTo(Axis.Z)); radius=10 mm | rounded");
            v.Store.Dispatch(s => Choose.Added(s, Commands.AddNode(s, v.Store.Registry, "op.chamfer"), v.Store.Registry, v.Store.Search));
            await Settled(v);
            var rounded = v.Store.State.Graph.Nodes[1];
            var part = ((PartValue)v.Store.State.ResultOf(rounded.Id)!).Part;
            var edge = SelectorSearch.Selected(part, Selects.Edges, SelectorSteps.Parse(".Where(GeomType.Line).ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()"))[0];
            v.Store.Dispatch(s => Choose.Click(s, new ElementRef(rounded.Id.Value, ElementKind.Edge, edge), search: v.Store.Search));
            await Settled(v);
            v.Store.Dispatch(s => SmoothRuns.Choosing(s, v.Store.Search));
            await Settled(v);
        },
        // A boss on a plate, its foot rounded, its side moved out 3 mm and the round with it.
        ["move-faces-boss"] = v => Script(v,
            "part.box | length=60 mm; width=40 mm; height=8 mm | plate",
            "part.cylinder | diameter=16 mm; height=20 mm | boss",
            "op.join | target=@plate; tool=@boss",
            "op.fillet | edges=edges(.Where(GeomType.Circle).GroupBy(Axis.Z).First()); radius=3 mm",
            "op.move-faces | faces=faces(.Where(GeomType.Cylinder)); distance=3 mm"),
        ["export-palette"] = async v =>
        {
            await v.OpenExampleAsync();
            v.ShowPalette("export");
        },

        // The concept pages.
        ["inputs-derived"] = async v =>
        {
            await Example(v, Examples.Spacer(), nodes: 2, select: 1);
            await Steps(v, accept: true,
                "value.group | | base",
                "part.box | length=60 mm; width=40 mm; height=20 mm | body | 3.nodes",
                "value.group | | lid | after:3",
                "part.box | length=60 mm; width=40 mm; height=3 mm | body | 4.nodes");
            var lidBody = v.Store.State.Graph.Nodes[3].Block("nodes")!.Nodes[0];
            v.Store.Dispatch(st => Commands.Select(st, lidBody.Id));
        },
        // A list selected: its items shown together, each where it is (C8, 0.2.0).
        ["list-shown-together"] = v => Script(v,
            "value.list | | parts",
            "part.box | length=40 mm; width=30 mm; height=6 mm | plate | 1.items",
            "part.cylinder | diameter=10 mm; height=24 mm | peg | 1.items"),
        // A Fillet added from the palette goes straight to choosing its edges (D7): the two long top edges clicked, and the
        // bar above the view saying the rule they make.
        ["choosing-edges"] = async v =>
        {
            await Script(v, "part.box | length=30 mm; width=20 mm; height=10 mm");
            v.Store.Dispatch(s => Choose.Added(s, Commands.AddNode(s, v.Store.Registry, "op.fillet"), v.Store.Registry, v.Store.Search));
            await Settled(v);
            var box = v.Store.State.Graph.Nodes[0];
            var part = ((PartValue)v.Store.State.ResultOf(box.Id)!).Part;
            foreach (var edge in SelectorSearch.Selected(part, Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()")))
            {
                v.Store.Dispatch(s => Choose.Click(s, new ElementRef(box.Id.Value, ElementKind.Edge, edge), search: v.Store.Search));
            }

            await Settled(v);
        },
        ["picks-panel"] = async v =>
        {
            await Script(v, "part.box | length=30 mm; width=20 mm; height=10 mm");
            Pick(v, 1, Selects.Edges, ".GroupBy(Axis.Z).Last()");
        },
        ["errors-and-warnings"] = v => Script(v,
            "part.box | length=30 mm; width=20 mm; height=10 mm",
            "op.fillet | edges=edges(.ParallelTo(Axis.Z)); radius=50 mm",
            "op.chamfer | edges=edges(.GroupBy(Axis.Z).Last()); length=1 mm",
            "op.move | by=(0, 0, 5)"),
        // A failure drawn on the model, and the problems list with what waits on it (the roadmap's "Legible failure").
        ["failure-on-the-model"] = v => Failure(v, "failure-named"),
        ["problems-list"] = v => Failure(v, "failure-chain", open: true),
        ["assistant-marks"] = async v =>
        {
            // Left as the assistant made them: marked until the maker looks them over.
            await Steps(v, accept: false,
                "part.box | length=60 mm; width=40 mm; height=6 mm | plate",
                "op.fillet | edges=edges(.ParallelTo(Axis.Z)); radius=5 mm",
                "op.chamfer | edges=edges(.GroupBy(Axis.Z).Last()); length=1 mm");
            Select(v, "plate");
        },
        ["assistant-banner"] = async v =>
        {
            await v.OpenExampleAsync();
            v.ShowAssistants(1, () => { });
        },

        // The palette, searching.
        ["palette"] = async v =>
        {
            await v.OpenExampleAsync();
            v.ShowPalette("fillet");
        },

        // Measuring (the roadmap's "Measure and context"): two holes picked, centre to centre, as a maker checks a bolt pattern.
        ["measure-holes"] = v => Measure(v, "measure-holes"),

        // The rest of the model behind the selected node (the roadmap's "Measure and context"): the bracket's boss
        // selected, the finished bracket ghosted round it.
        ["view-model-behind"] = async v =>
        {
            await v.OpenExampleAsync();
            Select(v, "boss");
        },

        // A box selected, its three size arrows drawn over everything (the width's runs behind the box in this view, and is
        // seen through it); and the triad asked for on it (Move in the view).
        ["view-box-sizes"] = v => Script(v, "part.box | length=40 mm; width=20 mm; height=10 mm | plate"),
        ["view-triad"] = async v =>
        {
            await Script(v, "part.box | length=40 mm; width=20 mm; height=10 mm | plate");
            v.PaletteCommands().Single(c => c.Title == "Move in the view").Run();
            await Settled(v);
        },

        // The view's surroundings: the grid, the origin's axes, and a printer's bed with a part on it.
        ["view-bed"] = async v =>
        {
            await Script(v, "part.box | length=60 mm; width=40 mm; height=30 mm");
            Bed(v, "prusa-mk4", BedOrigin.Centre); // centred, so the part sits on it, as the guide's picture says
        },
    };

    /// <summary>
    /// Scenes for looking at the view's surroundings (the grid, the origin, the printer's bed) when they change, in both
    /// themes and from the angles in <see cref="Cameras"/>: run as any scene is, but not photographed for the guide.
    /// </summary>
    private static readonly Dictionary<string, Func<MainView, Task>> Looks = new(StringComparer.Ordinal)
    {
        ["view-small"] = v => Script(v, "part.box | length=20 mm; width=20 mm; height=20 mm"),
        ["view-large"] = v => Script(v, "part.box | length=300 mm; width=200 mm; height=40 mm"),
        ["view-above"] = v => Script(v, "part.box | length=20 mm; width=20 mm; height=20 mm"),
        ["view-grazing"] = v => Script(v, "part.box | length=300 mm; width=200 mm; height=40 mm"),
        ["view-below"] = v => Script(v, "part.box | length=20 mm; width=20 mm; height=20 mm"),
        ["view-section-box"] = async v =>
        {
            await Script(v, "part.box | length=40 mm; width=30 mm; height=20 mm", "op.shell | openings=faces(.GroupBy(Axis.Z).Last()); thickness=2 mm");
            v.Store.Dispatch(s => Commands.View(s, o => o with { SectionBox = (new(-25, -20, -15), new(5, 20, 15)) }));
        },
        // Too big for a Prusa MINI+: a warning in the view.
        ["view-bed-misfit"] = async v =>
        {
            await Script(v, "part.box | length=300 mm; width=200 mm; height=40 mm");
            Bed(v, "prusa-mini");
        },
        // Fits a Prusa MK4 only turned a quarter turn: a quiet note.
        ["view-bed-turned"] = async v =>
        {
            await Script(v, "part.box | length=200 mm; width=240 mm; height=20 mm");
            Bed(v, "prusa-mk4");
        },
    };

    /// <summary>
    /// Models that fail, for looking at how failure is shown (the roadmap's "Legible failure") and for its tests: each a
    /// recipe in the assistants' words, as <see cref="Steps"/> takes them, with the node to select after (by place, from 1).
    /// </summary>
    public static IReadOnlyDictionary<string, (string[] Steps, int Select)> Failures { get; } = new Dictionary<string, (string[], int)>(StringComparer.Ordinal)
    {
        // A fillet too large: Kerf names the box's top long edges, 9 and 11.
        ["failure-named"] = ([
            "part.box | length=40 mm; width=30 mm; height=20 mm | block",
            "op.fillet | edges=edges(.GroupBy(Axis.Z).Last()); radius=16 mm | round",
        ], 2),
        // Three fillets at a corner, each in a node of its own: the third fails, and Kerf names no edge, so the edge it was
        // given is shown as only that.
        ["failure-given"] = ([
            "part.box | length=40 mm; width=30 mm; height=20 mm | block",
            "op.fillet | edges=edges(.ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()); radius=8 mm",
            "op.fillet | edges=edges(.Where(GeomType.Line).ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()); radius=6 mm",
            "op.fillet | edges=edges(.Where(GeomType.Line).ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()); radius=4 mm | corner",
        ], 4),
        // The same, the third fillet on an edge along X, looked at so that it runs at 45 degrees down the screen: a given
        // edge is dashed the same at every angle (it was once drawn unbroken here, and read as named).
        ["failure-given-diagonal"] = ([
            "part.box | length=40 mm; width=30 mm; height=20 mm | block",
            "op.fillet | edges=edges(.Where(GeomType.Line).ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()); radius=8 mm",
            "op.fillet | edges=edges(.Where(GeomType.Line).ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()); radius=6 mm",
            "op.fillet | edges=edges(.Where(GeomType.Line).ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()); radius=4 mm | corner",
        ], 4),
        // A shell thicker than the fillets it hollows: Kerf finds the result wrong and names no place.
        ["failure-shell"] = ([
            "part.box | length=40 mm; width=30 mm; height=20 mm | block",
            "op.fillet | edges=edges(); radius=3 mm | rounded",
            "op.shell | openings=faces(.GroupBy(Axis.Z).Last()); thickness=4 mm | hollow",
        ], 3),
        // One failure and three nodes waiting on it.
        ["failure-chain"] = ([
            "part.box | length=40 mm; width=30 mm; height=20 mm | block",
            "op.fillet | edges=edges(.GroupBy(Axis.Z).Last()); radius=16 mm | round",
            "op.move | by=(0, 0, 5) | lifted",
            "op.rotate | angle=90° | turned",
            "op.move | by=(10, 0, 0) | placed",
        ], 5),
        // Two failures that have nothing to do with each other, and a warning.
        ["failure-several"] = ([
            "part.box | length=40 mm; width=30 mm; height=20 mm | block",
            "op.fillet | edges=edges(.GroupBy(Axis.Z).Last()); radius=16 mm | round",
            "part.box | length=30 mm; width=20 mm; height=10 mm | lid",
            "op.shell | openings=faces(.GroupBy(Axis.Z).Last()); thickness=40 mm | hollow",
            "part.cylinder | diameter=4 mm; height=4 mm | pin",
            "op.move | shape=@pin; by=(80, 0, 0)",
            "op.cut | target=@lid; tool=above | missed",
        ], 2),
        // Nothing wrong.
        ["failure-none"] = ([
            "part.box | length=40 mm; width=30 mm; height=20 mm | block",
            "op.fillet | edges=edges(.GroupBy(Axis.Z).Last()); radius=4 mm | round",
        ], 2),
    };

    // ----- Measuring

    /// <summary>A 40 × 30 × 20 block.</summary>
    private static readonly string[] BlockSteps = ["part.box | length=40 mm; width=30 mm; height=20 mm | block"];

    /// <summary>A plate 60 × 30 × 10 with two holes of diameter 6, 25 apart centre to centre: a bolt pattern.</summary>
    private static readonly string[] PlateSteps =
    [
        "part.box | length=60 mm; width=30 mm; height=10 mm | plate",
        "part.cylinder | diameter=6 mm; height=30 mm; align=Centre | pin",
        "op.move | by=(-12.5, 0, 0)",
        "op.pattern-line | direction=X; spacing=25 mm; count=2; result=Cut; target=@plate | drilled",
    ];

    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;

    /// <summary>A flat face whose normal is this one.</summary>
    private static Func<Kerf.Topology.Shape, bool> Facing(double x, double y, double z) => s =>
        s.TryAs<Kerf.Topology.Face>(out var f) && f.GeometryKind == GeometryKind.Plane && f.NormalAt() is var n && Near(n.X, x) && Near(n.Y, y) && Near(n.Z, z);

    private static Func<Kerf.Topology.Shape, bool> Hole(bool left) => s =>
        s.TryAs<Kerf.Topology.Face>(out var f) && f.GeometryKind == GeometryKind.Cylinder && (f.Center().X < 0) == left;

    /// <summary>
    /// Scenes of measuring, for the guide's picture and for looking at in both themes: each a recipe, the node selected
    /// (by its place, from 1), and the picks to make in turn, each set kept on screen (as M does) before the next, the last
    /// left picked; none to show the shape's overall size.
    /// </summary>
    public static IReadOnlyDictionary<string, (string[] Steps, int Select, (ElementKind Kind, Func<Kerf.Topology.Shape, bool> Which)[][] Picks)> Measures { get; } =
        new Dictionary<string, (string[], int, (ElementKind, Func<Kerf.Topology.Shape, bool>)[][])>(StringComparer.Ordinal)
        {
            // One edge: its length.
            ["measure-edge"] = (BlockSteps, 1, [[(ElementKind.Edge, s => s.TryAs<Kerf.Topology.Edge>(out var e) && e.GeometryKind == GeometryKind.Line &&
                                                                               Near(Math.Abs(e.EndPoint().X - e.StartPoint().X), 40) && Near(e.Center().Z, 20) && Near(e.Center().Y, -15))]]),
            // Two holes, centre to centre.
            ["measure-holes"] = (PlateSteps, 4, [[(ElementKind.Face, Hole(true)), (ElementKind.Face, Hole(false))]]),
            // Two faces, parallel: their distance.
            ["measure-faces-distance"] = (BlockSteps, 1, [[(ElementKind.Face, Facing(0, 0, 1)), (ElementKind.Face, Facing(0, 0, -1))]]),
            // Two faces at 60°: a ramp whose slope rises 60° from its base.
            ["measure-faces-angle"] = (["part.wedge | length=20 mm; width=30 mm; height=34.64102 mm; top=0 mm | ramp"], 1,
                                       [[(ElementKind.Face, Facing(0, 0, -1)), (ElementKind.Face, s => s.TryAs<Kerf.Topology.Face>(out var f) && f.GeometryKind == GeometryKind.Plane &&
                                                                                                         f.NormalAt() is var n && n.X > 0.1 && n.Z > 0.1)]]),
            // Three kept: the holes centre to centre, a hole's axis from the side, and the plate's thickness; a fourth picked.
            ["measure-pinned"] = (PlateSteps, 4,
            [
                [(ElementKind.Face, Hole(true)), (ElementKind.Face, Hole(false))],
                [(ElementKind.Face, Hole(true)), (ElementKind.Face, Facing(-1, 0, 0))],
                [(ElementKind.Face, Facing(0, 0, 1)), (ElementKind.Face, Facing(0, 0, -1))],
                [(ElementKind.Face, Facing(0, 1, 0))],
            ]),
            // The three kept, then the plate made thicker: its faces made afresh, the pins followed by their numbers, so
            // shown as warnings.
            ["measure-followed"] = (PlateSteps, 4,
            [
                [(ElementKind.Face, Hole(true)), (ElementKind.Face, Hole(false))],
                [(ElementKind.Face, Hole(true)), (ElementKind.Face, Facing(-1, 0, 0))],
                [(ElementKind.Face, Facing(0, 0, 1)), (ElementKind.Face, Facing(0, 0, -1))],
                [],
            ]),
            // Nothing picked: the bracket's overall size.
            ["measure-overall"] = ([], 0, []),
        };

    /// <summary>Measuring scenes that end with an edit, made after their picks: the plate's height, 10 mm to 14 mm.</summary>
    private static readonly Dictionary<string, (string Node, string Parameter, double Value)> EditedAfter = new(StringComparer.Ordinal)
    {
        ["measure-followed"] = ("plate", "height", 14),
    };

    /// <summary>A measuring scene: its recipe built, its node selected, and each set of picks made, all but the last kept
    /// on screen.</summary>
    public static async Task Measure(MainView view, string name)
    {
        var (steps, select, picks) = Measures[name];
        if (steps.Length == 0)
        {
            await view.OpenExampleAsync();
            view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[^1].Id));
            await Settled(view);
            return;
        }

        await view.OpenExampleAsync(Graph.Empty, "Example");
        await Steps(view, accept: true, steps);
        var node = view.Store.State.Graph.Nodes[select - 1];
        view.Store.Dispatch(s => Commands.Select(s, node.Id));
        await Settled(view);
        var shape = Shown.ShapeOf(view.Store.State.ResultOf(node.Id)) ?? throw new InvalidOperationException($"Node {select} has no shape to measure.");
        for (var i = 0; i < picks.Length; i++)
        {
            var set = picks[i].Select(p => new ElementRef(node.Id.Value, p.Kind, Index(shape, p.Kind, p.Which))).ToHashSet();
            view.Store.Dispatch(s => Commands.Pick(s, set));
            await Settled(view);
            if (i < picks.Length - 1 && view.Model.PinMeasurement() is { } problem)
            {
                throw new InvalidOperationException($"The scene couldn't keep its measurement: {problem}");
            }
        }

        if (EditedAfter.TryGetValue(name, out var edit))
        {
            var edited = view.Store.State.Graph.Nodes.Single(n => n.Name == edit.Node);
            view.Store.Dispatch(s => Commands.SetArgument(s, edited.Id, edit.Parameter, new Literal(new NumberValue(edit.Value, Dimension.Length))));
            await Settled(view);
        }
    }

    private static int Index(Kerf.Modeling.ModelShape shape, ElementKind kind, Func<Kerf.Topology.Shape, bool> which)
    {
        IReadOnlyList<Kerf.Topology.Shape> all = kind switch
        {
            ElementKind.Edge => [.. shape.Edges()],
            ElementKind.Face => [.. shape.Faces()],
            _ => [.. shape.Vertices()],
        };
        for (var i = 0; i < all.Count; i++)
        {
            if (which(all[i]))
            {
                return i;
            }
        }

        throw new InvalidOperationException("The scene's pick isn't on the shape.");
    }

    /// <summary>A failure's recipe built in a new graph, its node selected, and its places framed when asked.</summary>
    public static async Task Failure(MainView view, string name, bool open = false)
    {
        var (steps, select) = Failures[name];
        await view.OpenExampleAsync(Graph.Empty, "Example");
        await Steps(view, accept: true, steps);
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[select - 1].Id));
        await Settled(view);
        if (open)
        {
            view.Model.Problems.IsVisible = true;
        }
    }

    /// <summary>The bed on, a common printer's by its key, placed where it counts from unless said.</summary>
    private static void Bed(MainView view, string key, BedOrigin? origin = null)
    {
        var printer = PrinterBed.Find(key) ?? throw new InvalidOperationException($"No printer {key} in printers.tsv.");
        view.Model.Surroundings = view.Model.Surroundings with { Bed = true, Printer = printer with { Origin = origin ?? printer.Origin } };
    }

    /// <summary>Where scenes look from, once the model is shown: along these directions, from the eye to the model.</summary>
    private static readonly Dictionary<string, System.Numerics.Vector3> Cameras = new(StringComparer.Ordinal)
    {
        ["view-above"] = new(0, 0, -1),
        ["view-grazing"] = new(-1, 0.6f, -0.12f),
        ["view-below"] = new(-1, 1, 0.7f),
        // The corner whose fillet fails is at the back right from the usual angle: looked at from behind it.
        ["failure-given"] = new(-1, -0.8f, -0.7f),
        // Along X, an edge runs at about 45 degrees down and to the right from here, in perspective.
        ["failure-given-diagonal"] = new(-1, 0.49f, -1),
    };

    /// <summary>Guide scenes drawn without the origin's axes: in each the model covers the origin, and the axes and their
    /// letters crowd a sketch's own marks, or the text cut into a plate, that the picture is about.</summary>
    private static readonly HashSet<string> WithoutOrigin = new(StringComparer.Ordinal)
    {
        "sketch-mode", "sketch-rectangle", "sketch-rectangle-free", "link-outline", "link-profile", "engraved-plate",
        "sketch-dimension", "sketch-size", "sketch-free", "sketch-three-point-arc", "sketch-ellipse", "sketch-spline", "sketch-centre-rectangle", "sketch-polygon", "sketch-fillet",
        "sketch-mirror", "sketch-trim", "sketch-extend", "model-edge-ghosted", "model-edge-tool", "model-edge-boss", "model-edge-boss-tool", "model-edge-bottom",
    };

    public static IReadOnlyCollection<string> Names => Scenes.Keys;

    /// <summary>
    /// Runs a scene, waits until the graph is evaluated and the view shows it, and says so on the console. A name ending
    /// "-dark" runs the scene in the dark theme.
    /// </summary>
    /// <returns>Null when the scene is ready; otherwise what went wrong, as said on the console. The screenshot tool reads
    /// the console; a test reads this, so a scene that failed fails the test with its reason, rather than with whatever
    /// the test then finds missing.</returns>
    public static async Task<string?> Run(MainView view, string name)
    {
        var full = name;
        var dark = name.EndsWith("-dark", StringComparison.Ordinal);
        name = dark ? name[..^"-dark".Length] : name;
        if (!Scenes.TryGetValue(name, out var scene) && !Looks.TryGetValue(name, out scene))
        {
            if (Measures.ContainsKey(name))
            {
                var measure = name;
                scene = v => Measure(v, measure);
            }
            else if (!Failures.ContainsKey(name))
            {
                var unknown = $"Swarf docs: no scene \"{full}\"; there are {string.Join(", ", Scenes.Keys.Concat(Looks.Keys).Concat(Failures.Keys).Concat(Measures.Keys))}.";
                Console.WriteLine(unknown);
                return unknown;
            }
            else
            {
                // The problems list open where there's more than one node's worth to see in it.
                var failure = name;
                scene = v => Failure(v, failure, open: failure is "failure-chain" or "failure-several" or "failure-none");
            }
        }

        MainView.ApplyTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        if (WithoutOrigin.Contains(name))
        {
            view.Model.Surroundings = view.Model.Surroundings with { Origin = false };
        }

        try
        {
            await scene(view);
            await Settled(view);
            // The whole model in view, as F does: a change can leave the camera where the old model was.
            if (view.Store.State.Sketching is null)
            {
                if (Cameras.TryGetValue(name, out var direction))
                {
                    view.Model.Session.LookAlong(direction, animate: false);
                }
                else if (view.Model.Surroundings.Bed)
                {
                    // The bed in view too, as the scene is about it.
                    view.Model.Session.Fit(view.Model.Session.ModelBounds.Union(view.Model.Surroundings.Printer.Volume), animate: false);
                }
                else
                {
                    view.Model.FitAll();
                }

                await Settled(view);
            }
        }
        catch (Exception e)
        {
            // Loud: the screenshot tool stops on this rather than waiting, and says why.
            var failed = $"Swarf docs: failed {full}: {e}";
            Console.WriteLine($"Swarf docs: failed {full}: {e.Message}");
            return failed;
        }

        Console.WriteLine($"{Ready} {full}");
        return null;
    }

    /// <summary>A sketch (a drawing, or a new sketch's rectangle for null) in sketch mode with a tool chosen (a polygon's
    /// sides set), its clicks so far made, framed, and the pointer where its next click would go, so the preview shows what
    /// that click will do.</summary>
    private static async Task ToolScene(MainView v, string? drawing, SketchTool tool, Kerf.Geometry.Point2D[] clicks, Kerf.Geometry.Point2D pointer,
        Kerf.Geometry.Point2D from, Kerf.Geometry.Point2D to, int sides = 6)
    {
        await Script(v, $"sketch.drawn | drawing=\"{drawing ?? Core.Sketching.Drawing.Rectangle}\" | sketch");
        v.Store.Dispatch(s => SketchCommands.Sides(SketchCommands.Tool(SketchCommands.Enter(s, s.Graph.Nodes[0].Id), tool), sides));
        await Settled(v);
        foreach (var click in clicks)
        {
            v.Store.Dispatch(s => SketchCommands.Click(s, click, 0.5, snapping: true, adding: false));
            await Settled(v);
        }

        v.Model.Session.Fit(new Bounds(new System.Numerics.Vector3((float)from.X, (float)from.Y, 0), new System.Numerics.Vector3((float)to.X, (float)to.Y, 0)), animate: false);
        v.Model.Point(new System.Numerics.Vector3((float)pointer.X, (float)pointer.Y, 0));
    }

    // A sketch holding the 40 × 20 rectangle a new sketch held until it started empty (D11 of docs/format-4.md), as the
    // tools add one: what the pictures of editing a sketch draw on.
    private static string Rectangle => $"sketch.drawn | drawing=\"{Core.Sketching.Drawing.Rectangle}\"";

    /// <summary>A new graph built by a recipe, as a page gives it, the last node selected, accepted as the maker's own.</summary>
    private static async Task Script(MainView view, params string[] steps)
    {
        await view.OpenExampleAsync(Graph.Empty, "Example");
        await Steps(view, accept: true, steps);
        var nodes = view.Store.State.Graph.Nodes;
        view.Store.Dispatch(s => Commands.Select(s, nodes[^1].Id));
        await Settled(view);
    }

    /// <summary>
    /// Adds nodes through the assistants' tools, the command line's words: "operation | name=value; … | name | where",
    /// where is a block to add into (3.items) or after:3. A "part:" before the operation is ignored (readability).
    /// </summary>
    private static async Task Steps(MainView view, bool accept, params string[] steps)
    {
        var tools = new AssistantTools(new StoreWorkspace(view.Store, a => a()));
        foreach (var step in steps)
        {
            var parts = step.Split('|').Select(p => p.Trim()).ToArray();
            var op = parts[0].StartsWith("part:", StringComparison.Ordinal) ? parts[0]["part:".Length..] : parts[0];
            var arguments = parts.Length > 1 && parts[1].Length > 0
                ? parts[1].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(a => a.Split('=', 2)).ToDictionary(a => a[0].Trim(), a => a[1].Trim(), StringComparer.Ordinal)
                : null;
            var name = parts.Length > 2 && parts[2].Length > 0 ? parts[2] : null;
            var where = parts.Length > 3 && parts[3].Length > 0 ? parts[3] : null;
            var after = where?.StartsWith("after:", StringComparison.Ordinal) == true ? where["after:".Length..] : null;
            var into = where is not null && after is null ? where : null;
            await tools.Add(op, arguments, after: after, into: into, name: name);
            await Settled(view);
        }

        if (accept)
        {
            view.Store.Dispatch(Commands.AcceptAll);
        }
    }

    // A 60 × 40 × 10 plate (with a 16 × 16 × 12 boss joined on its top, if asked), a sketch on its top face (or its bottom)
    // holding its left and front edges as model edges and a hole 10 mm in from each, in sketch mode; Model edge chosen if
    // asked; the bottom one looked at from above, through the plate.
    private static async Task ModelEdgeScene(MainView view, bool boss, bool bottom, bool tool)
    {
        static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));
        static Selector Edges(Node of, string steps) => new(Selects.Edges, new NodeReference(of.Id), SelectorSteps.Parse(steps), null);
        var plate = Node.Create("part.box", 1, ("length", Mm(60)), ("width", Mm(40)), ("height", Mm(10))).WithName("plate");
        var block = Node.Create("part.box", 1, ("length", Mm(16)), ("width", Mm(16)), ("height", Mm(12))).WithName("block");
        var placed = Node.Create("op.move", 1, ("shape", new NodeReference(block.Id)), ("by", Core.Operations.Literals.Vector(12, 4, 10))).WithName("placed");
        var body = Node.Create("op.join", 1, ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(placed.Id))).WithName("body");
        var of = boss ? body : plate;
        var z = bottom ? "First" : "Last";
        var sketch = Node.Create(Core.Operations.Flow.Sketch, 1,
                ("plane", new Selector(Selects.Faces, new NodeReference(plate.Id), SelectorSteps.Parse($".GroupBy(Axis.Z).{z}()"), null)))
            .WithBlocks(Block.Of(Core.Sketching.SketchNodes.Nodes)).WithName("holes");
        sketch = Core.Sketching.ModelEdges.Add(sketch, Edges(of, $".ParallelTo(Axis.Y).GroupBy(Axis.Z).{z}().GroupBy(Axis.X).First()"), "left").Sketch;
        sketch = Core.Sketching.ModelEdges.Add(sketch, Edges(of, $".ParallelTo(Axis.X).GroupBy(Axis.Z).{z}().GroupBy(Axis.Y).First()"), "front").Sketch;
        sketch = Core.Sketching.SketchNodes.Add(sketch, ["circle hole (-20, -10) 4", "distance hole.center left = 10 mm", "distance hole.center front = 10 mm",
            "radius hole = 4 mm", "line slot (-5, 12) (20, 12)", "horizontal slot", "distance slot.start left = 25 mm"]).Sketch!;
        // Filled before it is opened, as the examples and kept files are (D11): built here with no places, it would otherwise
        // be filled on opening and the picture would show the fill's notice in the message bar, where nothing is wrong.
        var graph = await Kerf.Swarf.State.Selectors.Filled(boss ? Graph.Of(plate, block, placed, body, sketch) : Graph.Of(plate, sketch), new Core.Evaluation.Evaluator());
        await view.OpenExampleAsync(graph, "Model edges");
        await Settled(view);
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settled(view);
        if (tool)
        {
            view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.ModelEdge));
            await Settled(view);
        }

        if (bottom)
        {
            view.Model.Session.LookAlong(new System.Numerics.Vector3(0, 0, -1), animate: false);
        }
    }

    /// <summary>How long a scene's step may take to settle before the scene fails, saying so.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(120);

    /// <summary>Until the graph is evaluated, the view shows it and its measurements are made, and nothing has started
    /// again: each can start the other, so it is settled only once a pass of everything the UI thread has queued (a result
    /// posted back, a layout) leaves all three the same finished work. One that doesn't settle in time fails, loudly.</summary>
    // It waited 200 ms three times (until 25 November 2026), so each step of a scene cost at least 600 ms: most of the time
    // of the many tests that start from a failure scene. The store and the measurements each start a new task for new work,
    // and the view one for each load, so the same finished tasks either side of the pass mean nothing began in between. A
    // camera move is drawn frame by frame, and the screenshot tool waits for frames itself (tools/web/guide-screens.mjs).
    private static async Task Settled(MainView view)
    {
        var deadline = DateTime.UtcNow + Patience;
        while (true)
        {
            var (idle, shown, measured) = (view.Store.Idle, view.Model.Shown, view.Model.Measures.Idle);
            var left = deadline - DateTime.UtcNow;
            try
            {
                await Task.WhenAll(idle, shown, measured).WaitAsync(left > TimeSpan.Zero ? left : TimeSpan.Zero);
            }
            catch (TimeoutException)
            {
                var waiting = new[] { (idle, "the graph being worked out"), (shown, "the view loading"), (measured, "a measurement being made") }
                    .Where(w => !w.Item1.IsCompleted).Select(w => w.Item2);
                throw new TimeoutException($"The scene didn't settle in {Patience.TotalSeconds:0} s, still waiting on {string.Join(" and ", waiting)}.");
            }

            // Below every other priority, so what was queued (results posted back, layout, input) has run first.
            await view.Dispatcher.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.ApplicationIdle);
            if (ReferenceEquals(idle, view.Store.Idle) && ReferenceEquals(shown, view.Model.Shown) && ReferenceEquals(measured, view.Model.Measures.Idle))
            {
                return;
            }
        }
    }

    /// <summary>An example's first nodes (each refers only to nodes before it), opened as a maker would have them, with one
    /// selected (by its place, from 1) so the view and the inspector show it. Expanded and named, as a maker who built
    /// them in a tutorial has them (nodes added with blocks start expanded, and only an opened graph starts collapsed;
    /// a node something further down refers to is named when that reference is made).</summary>
    private static async Task Example(MainView view, Graph example, int nodes, int select)
    {
        // With the names Swarf gives on demand (fillet1, join1), which the maker who built them has and an opened example
        // hasn't: a picture of a tutorial's step shows the graph the steps build.
        var graph = State.Names.OnDemand(example with { Nodes = [.. example.Nodes.Take(nodes)] }, view.Store.Registry);
        await view.OpenExampleAsync(graph, "Example");
        view.Store.Dispatch(Commands.ExpandAll);
        var node = view.Store.State.Graph.Nodes[select - 1];
        view.Store.Dispatch(s => Commands.Select(s, node.Id));
        await Settled(view);
    }

    /// <summary>A sample model opened as the palette opens it (collapsed, and nothing selected, as an opened graph starts),
    /// then its last node, the part, selected so the view shows it whole and the inspector its result.</summary>
    private static async Task Sample(MainView view, Graph sample)
    {
        await view.OpenExampleAsync(sample, "Example");
        var last = view.Store.State.Graph.Nodes[^1];
        view.Store.Dispatch(s => Commands.Select(s, last.Id));
        await Settled(view);
    }

    /// <summary>Picks a node's edges or faces in the view by a selector, as clicking them does: the picks panel shows
    /// what's picked and what can be done with it.</summary>
    private static void Pick(MainView view, int place, Selects of, string steps)
    {
        var node = view.Store.State.Graph.Nodes[place - 1];
        if (view.Store.State.ResultOf(node.Id) is not PartValue { Part: var part })
        {
            throw new InvalidOperationException($"Node {place} has no solid to pick on.");
        }

        var selector = SelectorSteps.Parse(steps);
        var numbers = of == Selects.Edges
            ? part.Edges().Select((e, i) => (Picked: selector.Edges(part).Any(x => x.IsSame(e)), i)).Where(x => x.Picked).Select(x => x.i)
            : part.Faces().Select((f, i) => (Picked: selector.Faces(part).Any(x => x.IsSame(f)), i)).Where(x => x.Picked).Select(x => x.i);
        var kind = of == Selects.Edges ? ElementKind.Edge : ElementKind.Face;
        view.Store.Dispatch(s => Commands.Pick(s, numbers.Select(n => new ElementRef(node.Id.Value, kind, n)).ToHashSet()));
    }

    /// <summary>Selects the node of a name, as clicking it in the graph does.</summary>
    private static void Select(MainView view, string name)
    {
        var node = view.Store.State.Graph.Nodes.FirstOrDefault(r => r.Name == name)
                  ?? throw new InvalidOperationException($"No node named {name} for the scene.");
        view.Store.Dispatch(s => Commands.Select(s, node.Id));
    }
}
