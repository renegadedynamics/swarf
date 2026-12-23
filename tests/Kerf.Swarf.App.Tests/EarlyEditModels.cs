using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.App.Tests;

/// <summary>How the early edits' models are written: nodes, selectors and sketch text, as a maker's would be.</summary>
internal static class Make
{
    public static string F(double x) => (Math.Round(x, 6) + 0.0).ToString("0.######", CultureInfo.InvariantCulture);

    public static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    public static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));

    public static Literal Choice(string key) => new(new ChoiceValue(key));

    public static NodeReference Ref(Node n) => new(n.Id);

    public static Node N(string name, string op, params (string, Argument)[] a) => Node.Create(op, Registry.Default.Find(op)!.Version, a).WithName(name);

    /// <summary>A selector by its steps in the tools' text: every rule here is one a maker or an assistant writes.</summary>
    public static Selector Edges(Node of, string steps) => new(Selects.Edges, Ref(of), SelectorSteps.Parse(steps), null);

    public static Selector Faces(Node of, string steps) => new(Selects.Faces, Ref(of), SelectorSteps.Parse(steps), null);

    /// <summary>Edges by steps after the ones written: an Of step's faces, or what a node made.</summary>
    public static Selector Edges(Node of, params SelectorStep[] steps) => new(Selects.Edges, Ref(of), SelectorSteps.Of(steps), null);

    public static SelectorStep Loop(Node of, string faces, EdgeLoop loop) => new OfStep(Faces(of, faces), loop);

    public static SelectorStep MadeBy(Node maker) => new MadeByStep(Ref(maker));

    public static SelectorStep[] Steps(string text) => [.. SelectorSteps.Parse(text).Steps];

    /// <summary>A sketch from its text, on a plane or a face if given.</summary>
    public static Node Sketch(string name, IEnumerable<string> lines, Argument? plane = null)
    {
        var sketch = SketchNodes.Create(string.Join('\n', lines)).WithName(name);
        return plane is null ? sketch : sketch.WithArgument("plane", plane);
    }

    /// <summary>A sketch holding model edges, then its lines, as the soak's held sketches are made.</summary>
    public static Node Held(string name, Argument plane, (string Name, Selector Edge)[] edges, IEnumerable<string> lines)
    {
        var sketch = Node.Create(Flow.Sketch, Registry.Default.Find(Flow.Sketch)!.Version, ("plane", plane)).WithBlocks(Block.Of(SketchNodes.Nodes)).WithName(name);
        foreach (var (edge, selector) in edges)
        {
            sketch = ModelEdges.Add(sketch, selector, edge).Sketch;
        }

        return SketchNodes.Add(sketch, lines).Sketch ?? throw new InvalidOperationException($"{name}'s lines don't read.");
    }

    /// <summary>A rectangle, constrained: its sides level and upright, its width and height dimensioned (named
    /// <c>{n}w</c>, <c>{n}h</c>), its first corner dimensioned from the origin (<c>{n}x</c>, <c>{n}y</c>), neither of them
    /// 0, or on it.</summary>
    public static IEnumerable<string> Rect(string n, double x0, double y0, double w, double h)
    {
        var (x1, y1) = (x0 + w, y0 + h);
        yield return $"line {n}b ({F(x0)}, {F(y0)}) ({F(x1)}, {F(y0)})";
        yield return $"line {n}r ({F(x1)}, {F(y0)}) ({F(x1)}, {F(y1)})";
        yield return $"line {n}t ({F(x1)}, {F(y1)}) ({F(x0)}, {F(y1)})";
        yield return $"line {n}l ({F(x0)}, {F(y1)}) ({F(x0)}, {F(y0)})";
        yield return $"coincident {n}b.end {n}r.start";
        yield return $"coincident {n}r.end {n}t.start";
        yield return $"coincident {n}t.end {n}l.start";
        yield return $"coincident {n}l.end {n}b.start";
        yield return $"horizontal {n}b";
        yield return $"horizontal {n}t";
        yield return $"vertical {n}l";
        yield return $"vertical {n}r";
        yield return $"{n}w: length {n}b = {F(w)} mm";
        yield return $"{n}h: length {n}l = {F(h)} mm";
        if (x0 == 0 && y0 == 0)
        {
            yield return $"coincident {n}b.start origin";
        }
        else
        {
            // A signed relation keeps the side it was drawn on: its value is how far, the drawing says which way.
            yield return $"{n}x: hdistance origin {n}b.start = {F(Math.Abs(x0))} mm";
            yield return $"{n}y: vdistance origin {n}b.start = {F(Math.Abs(y0))} mm";
        }
    }

    public static Graph Graph(params Node[] nodes) => Core.Graphs.Graph.Of(nodes) with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };
}

/// <summary>
/// A pocketed plate, as a maker draws one: an outline sketched and extruded, its corners rounded, pockets sketched on its
/// top face and cut, the pockets' upright edges rounded (what the cut made), their floors' edges rounded (the edges of the
/// faces a group along Z takes), the top's outer edge chamfered, four counterbored holes on a sketch held to the top's
/// edges, and every opening in the top softened.
/// </summary>
internal sealed class PocketedPlate : EarlyModel
{
    public override string Name => "pocketed-plate";

    public override P Start { get; } = P.Of(("L", 120), ("W", 80), ("T", 10), ("rc", 6), ("k", 3), ("pw", 20), ("ph", 40), ("gap", 8), ("m", 10),
        ("pd", 4), ("rw", 3), ("rf", 1), ("ch", 0.8), ("hi", 8), ("soft", 0.4));

    private static double Pocket(P p, int i) => p["m"] + i * (p["pw"] + p["gap"]);

    public override string SketchText(string sketch, P p) => sketch switch
    {
        "outline" => string.Join('\n', Make.Rect("o", 0, 0, p["L"], p["W"])),
        "pockets" => string.Join('\n', Enumerable.Range(0, (int)p["k"]).SelectMany(i => Make.Rect($"p{i}", Pocket(p, i), (p["W"] - p["ph"]) / 2, p["pw"], p["ph"]))),
        _ => base.SketchText(sketch, p),
    };

    public override Graph Build(P p)
    {
        var outline = Make.Sketch("outline", [SketchText("outline", p)]);
        var plate = Make.N("plate", "op.extrude", ("profile", Make.Ref(outline)), ("distance", Make.Mm(p["T"])));
        var corners = Make.N("corners", "op.fillet", ("edges", Make.Edges(plate, ".ParallelTo(Axis.Z)")), ("radius", Make.Mm(p["rc"])));
        var pockets = Make.Sketch("pockets", [SketchText("pockets", p)], Make.Faces(corners, ".GroupBy(Axis.Z).Last()"));
        var pocketed = Make.N("pocketed", "op.extrude", ("profile", Make.Ref(pockets)), ("distance", Make.Mm(p["pd"])), ("result", Make.Choice("cut")),
            ("target", Make.Ref(corners)));
        var walls = Make.N("walls", "op.fillet", ("edges", Make.Edges(pocketed, [Make.MadeBy(pocketed), .. Make.Steps(".ParallelTo(Axis.Z)")])), ("radius", Make.Mm(p["rw"])));
        var floors = Make.N("floors", "op.fillet", ("edges", Make.Edges(walls, Make.Loop(walls, ".GroupBy(Axis.Z)[2]", EdgeLoop.Outer))), ("radius", Make.Mm(p["rf"])));
        var rim = Make.N("rim", "op.chamfer", ("edges", Make.Edges(floors, Make.Loop(floors, ".GroupBy(Axis.Z).Last()", EdgeLoop.Outer))), ("length", Make.Mm(p["ch"])));
        var top = ".ParallelTo(Axis.{0}).GroupBy(Axis.Z).Last().GroupBy(Axis.{1}).{2}()";
        var marks = Make.Held("marks", Make.Faces(rim, ".GroupBy(Axis.Z).Last()"),
            [("left", Make.Edges(rim, string.Format(CultureInfo.InvariantCulture, top, "Y", "X", "First"))),
             ("right", Make.Edges(rim, string.Format(CultureInfo.InvariantCulture, top, "Y", "X", "Last"))),
             ("front", Make.Edges(rim, string.Format(CultureInfo.InvariantCulture, top, "X", "Y", "First"))),
             ("back", Make.Edges(rim, string.Format(CultureInfo.InvariantCulture, top, "X", "Y", "Last")))],
            [$"point h1 ({Make.F(p["hi"])}, {Make.F(p["hi"])})", $"point h2 ({Make.F(p["L"] - p["hi"])}, {Make.F(p["hi"])})",
             $"point h3 ({Make.F(p["hi"])}, {Make.F(p["W"] - p["hi"])})", $"point h4 ({Make.F(p["L"] - p["hi"])}, {Make.F(p["W"] - p["hi"])})",
             $"distance h1 left = {Make.F(p["hi"])} mm", $"distance h1 front = {Make.F(p["hi"])} mm",
             $"distance h2 right = {Make.F(p["hi"])} mm", $"distance h2 front = {Make.F(p["hi"])} mm",
             $"distance h3 left = {Make.F(p["hi"])} mm", $"distance h3 back = {Make.F(p["hi"])} mm",
             $"distance h4 right = {Make.F(p["hi"])} mm", $"distance h4 back = {Make.F(p["hi"])} mm"]);
        var holes = Make.N("holes", "op.hole", ("at", Make.Ref(marks)), ("target", Make.Ref(rim)), ("kind", Make.Choice("counterbored")), ("size", Make.Choice("M4")));
        var soft = Make.N("soft", "op.chamfer", ("edges", Make.Edges(holes, Make.Loop(holes, ".GroupBy(Axis.Z).Last()", EdgeLoop.Holes))), ("length", Make.Mm(p["soft"])));
        var nodes = new List<Node> { outline, plate, corners, pockets, pocketed, walls, floors, rim, marks, holes, soft };
        return Make.Graph([.. nodes]);
    }

    public override IReadOnlyDictionary<string, Intent> Intents(P p)
    {
        var (L, W, T) = (p["L"], p["W"], p["T"]);
        var (zb, zt) = (Math.Min(0, T), Math.Max(0, T));
        var corners = Kept(p, "corners");
        var k = (int)p["k"];
        var (y0, y1) = ((W - p["ph"]) / 2, (W + p["ph"]) / 2);
        var floor = zt - p["pd"];
        bool InPocket(El e) => Enumerable.Range(0, k).Any(i => e.Within(0, Pocket(p, i), Pocket(p, i) + p["pw"]) && e.Within(1, y0, y1));
        bool AtPocketCorner(El e) => Enumerable.Range(0, k).Any(i => (El.Near(e.Min[0], Pocket(p, i)) || El.Near(e.Min[0], Pocket(p, i) + p["pw"])) &&
                                                                     (El.Near(e.Min[1], y0) || El.Near(e.Min[1], y1)));
        bool Outer(El e) => e.Touches(0, 0) || e.Touches(0, L) || e.Touches(1, 0) || e.Touches(1, W);
        var ch = p["ch"];
        Intent TopEdge(int along, int across, double at) =>
            new(1, e => e.Type == GeometryKind.Line && e.Along(along) && e.FlatAt(2, zt) && e.FlatAt(across, at), $"the top's straight edge at {Make.F(at)}");
        return new Dictionary<string, Intent>(StringComparer.Ordinal)
        {
            ["corners:edges"] = new(4, e => e.Type == GeometryKind.Line && e.Along(2) && e.Spans(2, zb, zt) && (e.FlatAt(0, 0) || e.FlatAt(0, L)) && (e.FlatAt(1, 0) || e.FlatAt(1, W)),
                "the plate's four upright corners"),
            ["pockets:plane"] = new(1, e => e.Type == GeometryKind.Plane && e.FlatAt(2, zt) && e.Spans(0, 0, L) && e.Spans(1, 0, W), "the plate's top"),
            ["walls:edges"] = new(4 * k, e => e.Type == GeometryKind.Line && e.Along(2) && e.Spans(2, floor + (p.Has("splice:floors:walls") ? p["rf"] : 0), zt) && AtPocketCorner(e),
                "the pockets' upright corners"),
            ["floors:edges"] = new((p.Has("splice:floors:walls") ? 4 : 8) * k, e => e.FlatAt(2, floor) && InPocket(e), "the edges round the pockets' floors"),
            ["rim:edges"] = new(corners ? 8 : 4, e => e.FlatAt(2, zt) && Outer(e), "the top's outer edge"),
            ["marks:plane"] = new(1, e => e.Type == GeometryKind.Plane && e.FlatAt(2, zt) && e.Spans(0, ch, L - ch) && e.Spans(1, ch, W - ch), "the plate's top"),
            ["marks/left:of"] = TopEdge(1, 0, ch),
            ["marks/right:of"] = TopEdge(1, 0, L - ch),
            ["marks/front:of"] = TopEdge(0, 1, ch),
            ["marks/back:of"] = TopEdge(0, 1, W - ch),
            // The pockets' mouths (four sides and four rounded corners each) and the counterbores' rims: every opening.
            ["soft:edges"] = new(8 * k + 4, e => e.FlatAt(2, zt) && e.Within(0, ch + 0.1, L - ch - 0.1) && e.Within(1, ch + 0.1, W - ch - 0.1),
                "every opening in the top"),
        };
    }

    public override IEnumerable<Edit> Edits()
    {
        yield return Dimension("the outline 120 → 150 long", "ow", "value", "L", 150, from: "outline");
        yield return Dimension("the plate 10 → 12 thick", "plate", "distance", "T", 12);
        yield return Dimension("the pockets 4 → 6 deep (their floors now below the plate's middle)", "pocketed", "distance", "pd", 6);
        yield return Flip("the plate extruded down from the bed", "plate", "T");
        yield return Segment("a fourth pocket drawn", "pockets", Start.With("k", 4));
        yield return Segment("the last pocket taken away", "pockets", Start.With("k", 2));
        yield return Suppress("the corners' rounding suppressed", "corners");
        yield return Delete("the corners' rounding deleted", "corners", "pockets");
        yield return Splice("the floors rounded before the walls", "floors", "walls");
    }
}

/// <summary>
/// The app's bracket example (<c>Examples.Bracket</c>: a plate with rounded corners, a boss with a bore, the boss's top
/// edge rounded, a slot), the same model with its numbers as parameters, carried on as a maker would: two mounting holes
/// on a sketch on the plate's top, held to its edges and cut through, their mouths chamfered (what the cut made), and the
/// bottom's outer edge chamfered. The plate's top is taken by its place among the faces' heights, as a pick of it gives.
/// </summary>
internal sealed class Bracket : EarlyModel
{
    public override string Name => "bracket";

    public override P Start { get; } = P.Of(("L", 80), ("W", 50), ("H", 8), ("rc", 6), ("bd", 26), ("bh", 18), ("hd", 14), ("rr", 1.5), ("sy", -18),
        ("mi", 8), ("mf", 10), ("md", 5), ("mc", 0.5), ("bc", 0.6));

    public override Graph Build(P p)
    {
        var plate = Make.N("plate", "part.box", ("length", Make.Mm(p["L"])), ("width", Make.Mm(p["W"])), ("height", Make.Mm(p["H"])));
        var corners = Make.N("corners", "op.fillet", ("edges", Make.Edges(plate, ".ParallelTo(Axis.Z)")), ("radius", Make.Mm(p["rc"])));
        var boss = Make.N("boss", "part.cylinder", ("diameter", Make.Mm(p["bd"])), ("height", Make.Mm(p["bh"])));
        var body = Make.N("body", "op.join", ("target", Make.Ref(corners)), ("tool", Make.Ref(boss)));
        var bore = Make.N("bore", "part.cylinder", ("diameter", Make.Mm(p["hd"])), ("height", Make.Mm(60)), ("align", Make.Choice(BuiltIn.Centre)));
        var bored = Make.N("bored", "op.cut", ("target", Make.Ref(body)), ("tool", Make.Ref(bore)));
        var rounded = Make.N("rounded", "op.fillet", ("edges", Make.Edges(bored, Make.Loop(bored, ".GroupBy(Axis.Z).Last()", EdgeLoop.Outer))), ("radius", Make.Mm(p["rr"])));
        var slot = Make.N("slot", "part.box", ("length", Make.Mm(40)), ("width", Make.Mm(6)), ("height", Make.Mm(20)), ("align", Make.Choice(BuiltIn.Centre)));
        var placed = Make.N("placed", "op.move", ("shape", Make.Ref(slot)), ("by", Literals.Vector(0, p["sy"], 0)));
        var bracket = Make.N("bracket", "op.cut", ("target", Make.Ref(rounded)), ("tool", Make.Ref(placed)));
        var (L, W, mi, mf) = (p["L"], p["W"], p["mi"], p["mf"]);
        var mounts = Make.Held("mounts", Make.Faces(bracket, ".GroupBy(Axis.Z)[2]"),
            [("left", Make.Edges(bracket, ".ParallelTo(Axis.Y).GroupBy(Axis.X).First().GroupBy(Axis.Z).Last()")),
             ("right", Make.Edges(bracket, ".ParallelTo(Axis.Y).GroupBy(Axis.X).Last().GroupBy(Axis.Z).Last()")),
             ("front", Make.Edges(bracket, ".ParallelTo(Axis.X).GroupBy(Axis.Y).First().GroupBy(Axis.Z).Last()"))],
            [$"circle a ({Make.F(-L / 2 + mi)}, {Make.F(-W / 2 + mf)}) {Make.F(p["md"] / 2)}", $"circle b ({Make.F(L / 2 - mi)}, {Make.F(-W / 2 + mf)}) {Make.F(p["md"] / 2)}",
             $"al: distance a.center left = {Make.F(mi)} mm", $"af: distance a.center front = {Make.F(mf)} mm", $"diameter a = {Make.F(p["md"])} mm",
             $"br: distance b.center right = {Make.F(mi)} mm", $"bf: distance b.center front = {Make.F(mf)} mm", $"diameter b = {Make.F(p["md"])} mm"]);
        var drilled = Make.N("drilled", "op.extrude", ("profile", Make.Ref(mounts)), ("distance", Make.Mm(40)), ("extent", Make.Choice("symmetric")),
            ("result", Make.Choice("cut")), ("target", Make.Ref(bracket)));
        var mouths = Make.N("mouths", "op.chamfer", ("edges", Make.Edges(drilled, [Make.MadeBy(drilled), .. Make.Steps(".GroupBy(Axis.Z).Last()")])), ("length", Make.Mm(p["mc"])));
        var under = Make.N("under", "op.chamfer", ("edges", Make.Edges(mouths, Make.Loop(mouths, ".GroupBy(Axis.Z).First()", EdgeLoop.Outer))), ("length", Make.Mm(p["bc"])));
        return Make.Graph(plate, corners, boss, body, bore, bored, rounded, slot, placed, bracket, mounts, drilled, mouths, under);
    }

    public override IReadOnlyDictionary<string, Intent> Intents(P p)
    {
        var (L, W, H) = (p["L"], p["W"], p["H"]);
        var corners = Kept(p, "corners");
        Intent TopEdge(int along, int across, double at) =>
            new(1, e => e.Type == GeometryKind.Line && e.Along(along) && e.FlatAt(2, H) && e.FlatAt(across, at), $"the plate's top edge at {Make.F(at)}");
        return new Dictionary<string, Intent>(StringComparer.Ordinal)
        {
            ["corners:edges"] = new(4, e => e.Type == GeometryKind.Line && e.Along(2) && e.Spans(2, 0, H) && (e.FlatAt(0, -L / 2) || e.FlatAt(0, L / 2)) &&
                                         (e.FlatAt(1, -W / 2) || e.FlatAt(1, W / 2)), "the plate's upright corners"),
            ["rounded:edges"] = new(1, e => e.Type == GeometryKind.Circle && e.FlatAt(2, p["bh"]) && e.MeasureIs(Math.PI * p["bd"]), "the boss's top outer edge"),
            ["mounts:plane"] = new(1, e => e.Type == GeometryKind.Plane && e.FlatAt(2, H) && e.Spans(0, -L / 2, L / 2) && e.Spans(1, -W / 2, W / 2), "the plate's top"),
            ["mounts/left:of"] = TopEdge(1, 0, -L / 2),
            ["mounts/right:of"] = TopEdge(1, 0, L / 2),
            ["mounts/front:of"] = TopEdge(0, 1, -W / 2),
            ["mouths:edges"] = new(2, e => e.Type == GeometryKind.Circle && e.FlatAt(2, H) && e.MeasureIs(Math.PI * p["md"]), "the mounting holes' top rims"),
            ["under:edges"] = new(corners ? 8 : 4, e => e.FlatAt(2, 0) && (e.Touches(0, -L / 2) || e.Touches(0, L / 2) || e.Touches(1, -W / 2) || e.Touches(1, W / 2)),
                "the bottom's outer edge"),
        };
    }

    public override IEnumerable<Edit> Edits()
    {
        yield return Dimension("the plate 50 → 60 wide", "plate", "width", "W", 60);
        yield return Dimension("the plate 8 → 10 thick", "plate", "height", "H", 10);
        yield return Dimension("the boss 18 → 12 tall (its side's middle now below the plate's top)", "boss", "height", "bh", 12);
        yield return Dimension("the bore 14 → 18 across", "bore", "diameter", "hd", 18);
        yield return Suppress("the corners' rounding suppressed", "corners");
        yield return Delete("the corners' rounding deleted", "corners", "boss");
    }
}

/// <summary>
/// An enclosure: a box with its upright edges rounded, shelled with its top open, a port and a light's hole sketched on
/// its front face and cut through the wall, four screw bosses by two rows of a pattern, pilot holes sketched on a boss's
/// top, the bottom's outer edge chamfered and the top's rim rounded.
/// </summary>
internal sealed class Enclosure : EarlyModel
{
    public override string Name => "enclosure";

    public override P Start { get; } = P.Of(("L", 80), ("W", 50), ("H", 30), ("rc", 5), ("t", 2), ("bh", 20), ("bd", 7), ("bx", 32), ("by", 17), ("pd", 2.5), ("fc", 0.8), ("rr", 0.5));

    public override string SketchText(string sketch, P p) => sketch switch
    {
        "port" => string.Join('\n', Make.Rect("u", 4, 10, 12, 6).Concat(["circle led (-20, 15) 2.5", "diameter led = 5 mm", "lx: hdistance origin led.center = 20 mm",
            "ly: vdistance origin led.center = 15 mm"])),
        "pilots" => string.Join('\n', Bosses(p).SelectMany((b, i) => new[]
        {
            $"circle q{i} ({Make.F(b.X)}, {Make.F(b.Y)}) {Make.F(p["pd"] / 2)}", $"diameter q{i} = {Make.F(p["pd"])} mm",
            $"hdistance origin q{i}.center = {Make.F(Math.Abs(b.X))} mm", $"vdistance origin q{i}.center = {Make.F(Math.Abs(b.Y))} mm",
        })),
        _ => base.SketchText(sketch, p),
    };

    private static (double X, double Y)[] Bosses(P p)
    {
        // The bosses' places are their own numbers, written into their moves and the pilots' sketch, not worked out from
        // the box's size: an edit of the box doesn't move them, as it doesn't in the graph.
        var (x, y) = (p["bx"], p["by"]);
        return [(-x, -y), (x, -y), (-x, y), (x, y)];
    }

    public override Graph Build(P p)
    {
        var (L, W, H) = (p["L"], p["W"], p["H"]);
        var box = Make.N("box", "part.box", ("length", Make.Mm(L)), ("width", Make.Mm(W)), ("height", Make.Mm(H)));
        var corners = Make.N("corners", "op.fillet", ("edges", Make.Edges(box, ".ParallelTo(Axis.Z)")), ("radius", Make.Mm(p["rc"])));
        var shell = Make.N("shell", "op.shell", ("openings", Make.Faces(corners, ".GroupBy(Axis.Z).Last()")), ("thickness", Make.Mm(p["t"])));
        var port = Make.Sketch("port", [SketchText("port", p)], Make.Faces(shell, p.Has("port-at-back") ? ".GroupBy(Axis.Y).Last()" : ".GroupBy(Axis.Y).First()"));
        var cutport = Make.N("cutport", "op.extrude", ("profile", Make.Ref(port)), ("distance", Make.Mm(p["t"] + 1)), ("result", Make.Choice("cut")), ("target", Make.Ref(shell)));
        var boss = Make.N("boss", "part.cylinder", ("diameter", Make.Mm(p["bd"])), ("height", Make.Mm(p["bh"])));
        var b = Bosses(p);
        var front = Make.N("front", "op.move", ("shape", Make.Ref(boss)), ("by", Literals.Vector(b[0].X, b[0].Y, 0)));
        var frontRow = Make.N("frontrow", "op.pattern-line", ("shape", Make.Ref(front)), ("spacing", Make.Mm(b[1].X - b[0].X)), ("count", Make.Plain(2)),
            ("result", Make.Choice("join")), ("target", Make.Ref(cutport)));
        var back = Make.N("back", "op.move", ("shape", Make.Ref(boss)), ("by", Literals.Vector(b[2].X, b[2].Y, 0)));
        var backRow = Make.N("backrow", "op.pattern-line", ("shape", Make.Ref(back)), ("spacing", Make.Mm(b[3].X - b[2].X)), ("count", Make.Plain(2)),
            ("result", Make.Choice("join")), ("target", Make.Ref(frontRow)));
        var pilots = Make.Sketch("pilots", [SketchText("pilots", p)],
            Make.Faces(backRow, ".Where(GeomType.Plane).GroupBy(Axis.Z)[^2].GroupBy(Axis.X).First().GroupBy(Axis.Y).First()"));
        var drilled = Make.N("drilled", "op.extrude", ("profile", Make.Ref(pilots)), ("distance", Make.Mm(12)), ("result", Make.Choice("cut")), ("target", Make.Ref(backRow)));
        var feet = Make.N("feet", "op.chamfer", ("edges", Make.Edges(drilled, Make.Loop(drilled, ".GroupBy(Axis.Z).First()", EdgeLoop.Outer))), ("length", Make.Mm(p["fc"])));
        var rim = Make.N("rim", "op.fillet", ("edges", Make.Edges(feet, Make.Loop(feet, ".GroupBy(Axis.Z).Last()", EdgeLoop.All))), ("radius", Make.Mm(p["rr"])));
        return Make.Graph(box, corners, shell, port, cutport, boss, front, frontRow, back, backRow, pilots, drilled, feet, rim);
    }

    public override IReadOnlyDictionary<string, Intent> Intents(P p)
    {
        var (L, W, H) = (p["L"], p["W"], p["H"]);
        var corners = Kept(p, "corners");
        var b = Bosses(p);
        bool Outer(El e) => e.Touches(0, -L / 2) || e.Touches(0, L / 2) || e.Touches(1, -W / 2) || e.Touches(1, W / 2);
        var y = p.Has("port-at-back") ? W / 2 : -W / 2;
        return new Dictionary<string, Intent>(StringComparer.Ordinal)
        {
            ["corners:edges"] = new(4, e => e.Type == GeometryKind.Line && e.Along(2) && e.Spans(2, 0, H) && (e.FlatAt(0, -L / 2) || e.FlatAt(0, L / 2)) &&
                                         (e.FlatAt(1, -W / 2) || e.FlatAt(1, W / 2)), "the box's upright corners"),
            ["shell:openings"] = new(1, e => e.Type == GeometryKind.Plane && e.FlatAt(2, H), "the box's top"),
            ["port:plane"] = new(1, e => e.Type == GeometryKind.Plane && e.FlatAt(1, y) && e.Spans(2, 0, H), p.Has("port-at-back") ? "the back's outside" : "the front's outside"),
            ["pilots:plane"] = new(1, e => e.Type == GeometryKind.Plane && e.FlatAt(2, p["bh"]) && El.Near(e.Centre(0), b[0].X) && El.Near(e.Centre(1), b[0].Y),
                "the front left boss's top"),
            ["feet:edges"] = new(corners ? 8 : 4, e => e.FlatAt(2, 0) && Outer(e), "the bottom's outer edge"),
            ["rim:edges"] = new(corners ? 16 : 8, e => e.FlatAt(2, H) && (Outer(e) || e.Touches(0, -L / 2 + p["t"]) || e.Touches(0, L / 2 - p["t"]) ||
                                                                           e.Touches(1, -W / 2 + p["t"]) || e.Touches(1, W / 2 - p["t"])), "the rim's edges, inside and out"),
        };
    }

    public override IEnumerable<Edit> Edits()
    {
        yield return Dimension("the box 30 → 40 tall", "box", "height", "H", 40);
        yield return Dimension("the box 80 → 100 long", "box", "length", "L", 100);
        yield return Dimension("the walls 2 → 3 thick", "shell", "thickness", "t", 3);
        yield return Dimension("the bosses 20 → 34 tall (now above the rim)", "boss", "height", "bh", 34);
        yield return Plane("the port sketched on the back instead", "port", "shell", ".GroupBy(Axis.Y).Last()", "port-at-back");
        yield return Suppress("the corners' rounding suppressed", "corners");
    }
}

/// <summary>
/// A flange: a disc and a hub joined, bored, a ring of bolt holes by a circular pattern, the hub's root rounded (the
/// middle-sized circle at the disc's top), the bore's mouth chamfered, a keyway sketched on the hub's top and cut, and
/// the disc's rims chamfered.
/// </summary>
internal sealed class Flange : EarlyModel
{
    public override string Name => "flange";

    public override P Start { get; } = P.Of(("dd", 80), ("dt", 10), ("hd", 36), ("hh", 30), ("bore", 20), ("bolt", 8), ("pcd", 60), ("n", 6), ("rr", 2), ("mc", 0.8),
        ("kw", 6), ("ky", 9), ("kd", 3), ("oc", 0.6));

    public override string SketchText(string sketch, P p) => sketch switch
    {
        "key" => string.Join('\n', Make.Rect("k", -p["kw"] / 2, p["ky"], p["kw"], p["kd"] + 1)),
        _ => base.SketchText(sketch, p),
    };

    public override Graph Build(P p)
    {
        var disc = Make.N("disc", "part.cylinder", ("diameter", Make.Mm(p["dd"])), ("height", Make.Mm(p["dt"])));
        var hub = Make.N("hub", "part.cylinder", ("diameter", Make.Mm(p["hd"])), ("height", Make.Mm(p["hh"])));
        var body = Make.N("body", "op.join", ("target", Make.Ref(disc)), ("tool", Make.Ref(hub)));
        var bore = Make.N("bore", "part.cylinder", ("diameter", Make.Mm(p["bore"])), ("height", Make.Mm(100)), ("align", Make.Choice(BuiltIn.Centre)));
        var bored = Make.N("bored", "op.cut", ("target", Make.Ref(body)), ("tool", Make.Ref(bore)));
        var bolt = Make.N("bolt", "part.cylinder", ("diameter", Make.Mm(p["bolt"])), ("height", Make.Mm(40)), ("align", Make.Choice(BuiltIn.Centre)));
        var boltAt = Make.N("boltat", "op.move", ("shape", Make.Ref(bolt)), ("by", Literals.Vector(p["pcd"] / 2, 0, 0)));
        var ring = Make.N("ring", "op.pattern-circle", ("shape", Make.Ref(boltAt)), ("count", Make.Plain(p["n"])), ("result", Make.Choice("cut")), ("target", Make.Ref(bored)));
        var root = Make.N("root", "op.fillet", ("edges", Make.Edges(ring, ".Where(GeomType.Circle).GroupBy(Axis.Z)[1].GroupBy(ShapeKey.Length)[1]")), ("radius", Make.Mm(p["rr"])));
        var mouth = Make.N("mouth", "op.chamfer", ("edges", Make.Edges(root, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(ShapeKey.Length).First()")),
            ("length", Make.Mm(p["mc"])));
        var key = Make.Sketch("key", [SketchText("key", p)], Make.Faces(mouth, ".Where(GeomType.Plane).GroupBy(Axis.Z).Last()"));
        var keyed = Make.N("keyed", "op.extrude", ("profile", Make.Ref(key)), ("distance", Make.Mm(p["hh"] + 5)), ("result", Make.Choice("cut")), ("target", Make.Ref(mouth)));
        var outer = Make.N("outer", "op.chamfer", ("edges", Make.Edges(keyed, ".Where(GeomType.Circle).GroupBy(ShapeKey.Length).Last()")), ("length", Make.Mm(p["oc"])));
        return Make.Graph(disc, hub, body, bore, bored, bolt, boltAt, ring, root, mouth, key, keyed, outer);
    }

    public override IReadOnlyDictionary<string, Intent> Intents(P p)
    {
        return new Dictionary<string, Intent>(StringComparer.Ordinal)
        {
            ["root:edges"] = new(1, e => e.Type == GeometryKind.Circle && e.FlatAt(2, p["dt"]) && e.MeasureIs(Math.PI * p["hd"]), "the hub's root"),
            ["mouth:edges"] = new(1, e => e.Type == GeometryKind.Circle && e.FlatAt(2, p["hh"]) && e.MeasureIs(Math.PI * p["bore"]), "the bore's top mouth"),
            ["key:plane"] = new(1, e => e.Type == GeometryKind.Plane && e.FlatAt(2, p["hh"]) && El.Near(e.Centre(0), 0) && El.Near(e.Centre(1), 0) &&
                                       e.Spans(0, -p["hd"] / 2, p["hd"] / 2), "the hub's top"),
            ["outer:edges"] = new(2, e => e.Type == GeometryKind.Circle && (e.FlatAt(2, 0) || e.FlatAt(2, p["dt"])) && e.MeasureIs(Math.PI * p["dd"]),
                "the disc's two rims"),
        };
    }

    public override IEnumerable<Edit> Edits()
    {
        yield return Dimension("the hub 36 → 44 across", "hub", "diameter", "hd", 44);
        yield return Dimension("the disc 10 → 16 thick", "disc", "height", "dt", 16);
        yield return Dimension("the bore 20 → 26 across", "bore", "diameter", "bore", 26);
        yield return Dimension("eight bolt holes, not six", "ring", "count", "n", 8);
        yield return Suppress("the bolt holes suppressed", "ring");
    }
}

/// <summary>
/// A threaded knob: a head knurled by a circular pattern of grooves, a shank joined on it, the shank's end chamfered, and
/// an M8 thread on the shank's side. A thread costs seconds, so the knob's edits are few.
/// </summary>
internal sealed class Knob : EarlyModel
{
    public override string Name => "threaded-knob";

    public override P Start { get; } = P.Of(("hd", 30), ("hh", 10), ("n", 12), ("gd", 4), ("sl", 16), ("tc", 0.8), ("tl", 12));

    public override Graph Build(P p)
    {
        var head = Make.N("head", "part.cylinder", ("diameter", Make.Mm(p["hd"])), ("height", Make.Mm(p["hh"])));
        var groove = Make.N("groove", "part.cylinder", ("diameter", Make.Mm(p["gd"])), ("height", Make.Mm(40)), ("align", Make.Choice(BuiltIn.Centre)));
        var grooveAt = Make.N("grooveat", "op.move", ("shape", Make.Ref(groove)), ("by", Literals.Vector(p["hd"] / 2, 0, 0)));
        var knurl = Make.N("knurl", "op.pattern-circle", ("shape", Make.Ref(grooveAt)), ("count", Make.Plain(p["n"])), ("result", Make.Choice("cut")), ("target", Make.Ref(head)));
        var shank = Make.N("shank", "part.cylinder", ("diameter", Make.Mm(8)), ("height", Make.Mm(p["sl"])));
        var raised = Make.N("raised", "op.move", ("shape", Make.Ref(shank)), ("by", Literals.Vector(0, 0, 10)));
        var blank = Make.N("blank", "op.join", ("target", Make.Ref(knurl)), ("tool", Make.Ref(raised)));
        var tip = Make.N("tip", "op.chamfer", ("edges", Make.Edges(blank, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()")), ("length", Make.Mm(p["tc"])));
        var thread = Make.N("thread", "op.thread", ("face", Make.Faces(tip, ".Where(GeomType.Cylinder).GroupBy(Axis.Z).Last()")), ("thread", Make.Choice("M8")),
            ("allowance", Make.Mm(0.2)), ("extent", Make.Choice("to-length")), ("length", Make.Mm(p["tl"])));
        return Make.Graph(head, groove, grooveAt, knurl, shank, raised, blank, tip, thread);
    }

    public override IReadOnlyDictionary<string, Intent> Intents(P p)
    {
        var top = 10 + p["sl"];
        return new Dictionary<string, Intent>(StringComparer.Ordinal)
        {
            ["tip:edges"] = new(1, e => e.Type == GeometryKind.Circle && e.FlatAt(2, top) && e.MeasureIs(Math.PI * 8), "the shank's end"),
            ["thread:face"] = new(1, e => e.Type == GeometryKind.Cylinder && e.Spans(0, -4, 4) && e.Spans(2, Math.Max(10, p["hh"]), top - p["tc"]), "the shank's side"),
        };
    }

    public override IEnumerable<Edit> Edits()
    {
        yield return Dimension("the head 10 → 14 tall (into the shank)", "head", "height", "hh", 14);
        yield return Dimension("sixteen grooves, not twelve", "knurl", "count", "n", 16);
        yield return Dimension("the shank 16 → 20 long", "shank", "height", "sl", 20);
    }
}

/// <summary>
/// The soak's held plate (<c>own/plate-with-holes-held</c>: two holes held to the plate's left, right and front edges and
/// cut through), carried on: their mouths chamfered (what the cut made), counterbores sketched concentric with the
/// chamfered mouths and cut, the plate's upright corners rounded, and the bottom's outer edge chamfered.
/// </summary>
internal sealed class HeldPlate : EarlyModel
{
    public override string Name => "held-plate";

    public override P Start { get; } = P.Of(("L", 80), ("W", 50), ("T", 6), ("al", 10), ("ar", 10), ("af", 10), ("d", 6), ("mc", 0.5), ("cb", 11), ("cd", 2), ("rc", 5), ("bc", 0.5));

    private static (double X, double Y)[] Centres(P p) => [(-p["L"] / 2 + p["al"], -p["W"] / 2 + p["af"]), (p["L"] / 2 - p["ar"], -p["W"] / 2 + p["af"])];

    public override Graph Build(P p)
    {
        var (L, W, T) = (p["L"], p["W"], p["T"]);
        var c = Centres(p);
        var plate = Make.N("plate", "part.box", ("length", Make.Mm(L)), ("width", Make.Mm(W)), ("height", Make.Mm(T)));
        var holes = Make.Held("holes", Make.Faces(plate, ".GroupBy(Axis.Z).Last()"),
            [("left", Make.Edges(plate, ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()")),
             ("right", Make.Edges(plate, ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()")),
             ("front", Make.Edges(plate, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()"))],
            [$"circle a ({Make.F(c[0].X)}, {Make.F(c[0].Y)}) {Make.F(p["d"] / 2)}", $"al: distance a.center left = {Make.F(p["al"])} mm",
             $"af: distance a.center front = {Make.F(p["af"])} mm", $"diameter a = {Make.F(p["d"])} mm",
             $"circle b ({Make.F(c[1].X)}, {Make.F(c[1].Y)}) {Make.F(p["d"] / 2)}", $"br: distance b.center right = {Make.F(p["ar"])} mm",
             $"bf: distance b.center front = {Make.F(p["af"])} mm", $"diameter b = {Make.F(p["d"])} mm"]);
        var drilled = Make.N("drilled", "op.extrude", ("profile", Make.Ref(holes)), ("distance", Make.Mm(20)), ("extent", Make.Choice("symmetric")), ("result", Make.Choice("cut")),
            ("target", Make.Ref(plate)));
        var mouths = Make.N("mouths", "op.chamfer", ("edges", Make.Edges(drilled, [Make.MadeBy(drilled), .. Make.Steps(".GroupBy(Axis.Z).Last()")])), ("length", Make.Mm(p["mc"])));
        var rim = ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.X).{0}()";
        var bores = Make.Held("bores", Make.Faces(mouths, ".GroupBy(Axis.Z).Last()"),
            [("ra", Make.Edges(mouths, string.Format(CultureInfo.InvariantCulture, rim, "First"))), ("rb", Make.Edges(mouths, string.Format(CultureInfo.InvariantCulture, rim, "Last")))],
            [$"circle ca ({Make.F(c[0].X)}, {Make.F(c[0].Y)}) {Make.F(p["cb"] / 2)}", "concentric ca ra", $"diameter ca = {Make.F(p["cb"])} mm",
             $"circle cb ({Make.F(c[1].X)}, {Make.F(c[1].Y)}) {Make.F(p["cb"] / 2)}", "concentric cb rb", $"diameter cb = {Make.F(p["cb"])} mm"]);
        var counterbored = Make.N("counterbored", "op.extrude", ("profile", Make.Ref(bores)), ("distance", Make.Mm(p["cd"])), ("result", Make.Choice("cut")),
            ("target", Make.Ref(mouths)));
        var corners = Make.N("corners", "op.fillet", ("edges", Make.Edges(counterbored, ".ParallelTo(Axis.Z).GroupBy(Axis.X).First()")), ("radius", Make.Mm(p["rc"])));
        var under = Make.N("under", "op.chamfer", ("edges", Make.Edges(corners, Make.Loop(corners, ".GroupBy(Axis.Z).First()", EdgeLoop.Outer))), ("length", Make.Mm(p["bc"])));
        return Make.Graph(plate, holes, drilled, mouths, bores, counterbored, corners, under);
    }

    public override IReadOnlyDictionary<string, Intent> Intents(P p)
    {
        var (L, W, T) = (p["L"], p["W"], p["T"]);
        var c = Centres(p);
        Intent TopEdge(int along, int across, double at) =>
            new(1, e => e.Type == GeometryKind.Line && e.Along(along) && e.FlatAt(2, T) && e.FlatAt(across, at), $"the plate's top edge at {Make.F(at)}");
        Intent Rim(int i) => new(1, e => e.Type == GeometryKind.Circle && e.FlatAt(2, T) && El.Near(e.Centre(0), c[i].X) && El.Near(e.Centre(1), c[i].Y) &&
                                         e.MeasureIs(Math.PI * (p["d"] + (!Kept(p, "mouths") ? 0 : 2 * p["mc"]))), $"hole {i + 1}'s mouth");
        return new Dictionary<string, Intent>(StringComparer.Ordinal)
        {
            ["holes:plane"] = new(1, e => e.Type == GeometryKind.Plane && e.FlatAt(2, T), "the plate's top"),
            ["holes/left:of"] = TopEdge(1, 0, -L / 2),
            ["holes/right:of"] = TopEdge(1, 0, L / 2),
            ["holes/front:of"] = TopEdge(0, 1, -W / 2),
            ["mouths:edges"] = new(2, e => e.Type == GeometryKind.Circle && e.FlatAt(2, T) && e.MeasureIs(Math.PI * p["d"]), "the holes' top rims"),
            ["bores:plane"] = new(1, e => e.Type == GeometryKind.Plane && e.FlatAt(2, T), "the plate's top"),
            ["bores/ra:of"] = Rim(0),
            ["bores/rb:of"] = Rim(1),
            // The left end's two upright corners (a maker rounds one end of a plate).
            ["corners:edges"] = new(2, e => e.Type == GeometryKind.Line && e.Along(2) && e.Spans(2, 0, T) && e.FlatAt(0, -L / 2), "the left end's upright corners"),
            ["under:edges"] = new(6, e => e.FlatAt(2, 0) && (e.Touches(0, -L / 2) || e.Touches(0, L / 2) || e.Touches(1, -W / 2) || e.Touches(1, W / 2)),
                "the bottom's outer edge"),
        };
    }

    public override IEnumerable<Edit> Edits()
    {
        yield return Dimension("the plate 80 → 100 long", "plate", "length", "L", 100);
        yield return Dimension("the plate 6 → 9 thick", "plate", "height", "T", 9);
        yield return Dimension("the left hole 10 → 16 in from its end", "al", "value", "al", 16, from: "holes");
        yield return Dimension("the holes' chamfer 0.5 → 1", "mouths", "length", "mc", 1);
        yield return Suppress("the holes' chamfer suppressed", "mouths");
    }
}

/// <summary>
/// An organiser bin of many steps, as a generator or a patient maker makes one: a base with its upright corners rounded,
/// then for each compartment a box placed and cut and its floor's edges rounded (what that cut made, its lowest edges),
/// and the top's outer edge chamfered. Five by five compartments is 103 steps.
/// </summary>
internal sealed class Bin(int across, int deep) : EarlyModel
{
    public override string Name => $"organiser-bin-{across}x{deep}";

    public override P Start { get; } = P.Of(("pitch", 22), ("cw", 19), ("H", 25), ("floor", 5), ("depth", 20), ("rc", 4), ("rf", 1), ("lc", 0.5));

    private double Length(P p, int n) => n * p["pitch"] + (p["pitch"] - p["cw"]);

    private (double X, double Y) Cell(P p, int i, int j) =>
        (-Length(p, across) / 2 + (p["pitch"] - p["cw"]) + i * p["pitch"], -Length(p, deep) / 2 + (p["pitch"] - p["cw"]) + j * p["pitch"]);

    public override Graph Build(P p)
    {
        var (L, W, H) = (Length(p, across), Length(p, deep), p["H"]);
        var nodes = new List<Node>();
        var base_ = Make.N("base", "part.box", ("length", Make.Mm(L)), ("width", Make.Mm(W)), ("height", Make.Mm(H)));
        var corners = Make.N("corners", "op.fillet", ("edges", Make.Edges(base_, ".ParallelTo(Axis.Z)")), ("radius", Make.Mm(p["rc"])));
        nodes.AddRange([base_, corners]);
        var last = corners;
        for (var j = 0; j < deep; j++)
        {
            for (var i = 0; i < across; i++)
            {
                var (x, y) = Cell(p, i, j);
                // A box from the bed, its corner at the origin's side of the cell, moved up to the floor's height.
                var box = Make.N($"c{i}{j}", "part.box", ("length", Make.Mm(p["cw"])), ("width", Make.Mm(p["cw"])), ("height", Make.Mm(p["depth"] + 1)));
                var at = Make.N($"at{i}{j}", "op.move", ("shape", Make.Ref(box)), ("by", Literals.Vector(x + p["cw"] / 2, y + p["cw"] / 2, p["floor"])));
                var cut = Make.N($"cut{i}{j}", "op.cut", ("target", Make.Ref(last)), ("tool", Make.Ref(at)));
                var floor = Make.N($"f{i}{j}", "op.fillet", ("edges", Make.Edges(cut, [Make.MadeBy(cut), .. Make.Steps(".GroupBy(Axis.Z).First()")])), ("radius", Make.Mm(p["rf"])));
                nodes.AddRange([box, at, cut, floor]);
                last = floor;
            }
        }

        nodes.Add(Make.N("lip", "op.chamfer", ("edges", Make.Edges(last, Make.Loop(last, ".GroupBy(Axis.Z).Last()", EdgeLoop.Outer))), ("length", Make.Mm(p["lc"]))));
        return Make.Graph([.. nodes]);
    }

    public override IReadOnlyDictionary<string, Intent> Intents(P p)
    {
        var (L, W, H) = (Length(p, across), Length(p, deep), p["H"]);
        var corners = Kept(p, "corners");
        var intents = new Dictionary<string, Intent>(StringComparer.Ordinal)
        {
            ["corners:edges"] = new(4, e => e.Type == GeometryKind.Line && e.Along(2) && e.Spans(2, 0, H) && (e.FlatAt(0, -L / 2) || e.FlatAt(0, L / 2)) &&
                                         (e.FlatAt(1, -W / 2) || e.FlatAt(1, W / 2)), "the base's upright corners"),
            ["lip:edges"] = new(corners ? 8 : 4, e => e.FlatAt(2, H) && (e.Touches(0, -L / 2) || e.Touches(0, L / 2) || e.Touches(1, -W / 2) || e.Touches(1, W / 2)),
                "the top's outer edge"),
        };
        for (var j = 0; j < deep; j++)
        {
            for (var i = 0; i < across; i++)
            {
                var (x, y) = Cell(p, i, j);
                intents[$"f{i}{j}:edges"] = new(4, e => e.Type == GeometryKind.Line && e.FlatAt(2, p["floor"]) && e.Within(0, x, x + p["cw"]) && e.Within(1, y, y + p["cw"]),
                    $"compartment {i},{j}'s floor edges");
            }
        }

        return intents;
    }

    public override IEnumerable<Edit> Edits()
    {
        yield return Dimension("the base's corners 4 → 8 round", "corners", "radius", "rc", 8);
        yield return Dimension("the base 25 → 22 tall", "base", "height", "H", 22);
        yield return Delete("the base's corners' rounding deleted", "corners", "c00");
    }
}

/// <summary>
/// C14's own example of a change that fits more than one reading: a row of five holes held to a plate's left end and
/// front edge, a pitch apart, cut through, and the second hole's rim chamfered, picked as a maker picks one hole: the
/// edge nearest the pick's centre (<c>.Near</c>, a point anchored in space). The plate grown by two pitches moves the
/// row with its left end, so the point now lies on the third hole; the first and the third readings disagree.
/// </summary>
internal sealed class HoleRow : EarlyModel
{
    public override string Name => "hole-row";

    public override P Start { get; } = P.Of(("L", 60), ("W", 20), ("T", 6), ("d", 4), ("pitch", 10), ("first", 5), ("front", 10), ("mc", 0.5));

    private static double X(P p, int i) => -p["L"] / 2 + p["first"] + i * p["pitch"];

    public override Graph Build(P p)
    {
        var (L, W, T) = (p["L"], p["W"], p["T"]);
        var plate = Make.N("plate", "part.box", ("length", Make.Mm(L)), ("width", Make.Mm(W)), ("height", Make.Mm(T)));
        var lines = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            // Drawn where the row is at the start; held there by its distances from the left end and the front.
            var x = -Start["L"] / 2 + Start["first"] + i * Start["pitch"];
            lines.AddRange([$"circle h{i} ({Make.F(x)}, {Make.F(-W / 2 + p["front"])}) {Make.F(p["d"] / 2)}", $"diameter h{i} = {Make.F(p["d"])} mm",
                $"distance h{i}.center left = {Make.F(p["first"] + i * p["pitch"])} mm", $"distance h{i}.center front = {Make.F(p["front"])} mm"]);
        }

        var holes = Make.Held("holes", Make.Faces(plate, ".GroupBy(Axis.Z).Last()"),
            [("left", Make.Edges(plate, ".ParallelTo(Axis.Y).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()")),
             ("front", Make.Edges(plate, ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).First()"))], lines);
        var drilled = Make.N("drilled", "op.extrude", ("profile", Make.Ref(holes)), ("distance", Make.Mm(20)), ("extent", Make.Choice("symmetric")),
            ("result", Make.Choice("cut")), ("target", Make.Ref(plate)));
        // The pick's centre: the second hole's rim, where it was when picked.
        var at = $"{Make.F(X(Start, 1))}, {Make.F(-Start["W"] / 2 + Start["front"])}, {Make.F(Start["T"])}";
        var one = Make.N("one", "op.chamfer", ("edges", Make.Edges(drilled, $".Where(GeomType.Circle).Near({at})")), ("length", Make.Mm(p["mc"])));
        return Make.Graph(plate, holes, drilled, one);
    }

    public override IReadOnlyDictionary<string, Intent> Intents(P p)
    {
        var (L, W, T) = (p["L"], p["W"], p["T"]);
        Intent TopEdge(int along, int across, double at) =>
            new(1, e => e.Type == GeometryKind.Line && e.Along(along) && e.FlatAt(2, T) && e.FlatAt(across, at), $"the plate's top edge at {Make.F(at)}");
        return new Dictionary<string, Intent>(StringComparer.Ordinal)
        {
            ["holes:plane"] = new(1, e => e.Type == GeometryKind.Plane && e.FlatAt(2, T), "the plate's top"),
            ["holes/left:of"] = TopEdge(1, 0, -L / 2),
            ["holes/front:of"] = TopEdge(0, 1, -W / 2),
            ["one:edges"] = new(1, e => e.Type == GeometryKind.Circle && e.FlatAt(2, T) && El.Near(e.Centre(0), X(p, 1)) && El.Near(e.Centre(1), -W / 2 + p["front"]),
                "the second hole from the left end's top rim"),
        };
    }

    public override IEnumerable<Edit> Edits()
    {
        yield return Dimension("the plate 60 → 80 long (two pitches; the row keeps to its left end)", "plate", "length", "L", 80);
        yield return Dimension("the plate 6 → 8 thick", "plate", "height", "T", 8);
    }
}

/// <summary>
/// The organiser bin with each compartment a call of a function, Pocket(target, x, y): its box, moved to the cell, cut
/// from the target, and its floor's edges rounded, in the function's body (C14: each call remembers its own). Judged per
/// call against the bin written out step by step (<see cref="Bin"/>).
/// </summary>
internal sealed class FunctionBin(int across, int deep) : EarlyModel
{
    private readonly Bin _plain = new(across, deep);

    public override string Name => $"function-bin-{across}x{deep}";

    public override P Start => _plain.Start;

    public override EarlyModel Unrolled => _plain;

    public override string FreshName(string step, P p) => step.StartsWith('p') && step.Length == 3 ? "f" + step[1..] : step;

    private double Length(P p, int n) => n * p["pitch"] + (p["pitch"] - p["cw"]);

    public override Graph Build(P p)
    {
        var (L, W, H) = (Length(p, across), Length(p, deep), p["H"]);
        var base_ = Make.N("base", "part.box", ("length", Make.Mm(L)), ("width", Make.Mm(W)), ("height", Make.Mm(H)));
        var corners = Make.N("corners", "op.fillet", ("edges", Make.Edges(base_, ".ParallelTo(Axis.Z)")), ("radius", Make.Mm(p["rc"])));
        var box = Make.N("box", "part.box", ("length", Make.Mm(p["cw"])), ("width", Make.Mm(p["cw"])), ("height", Make.Mm(p["depth"] + 1)));
        var at = Make.N("at", "op.move", ("shape", Make.Ref(box)), ("by", Literals.Vector(new Input("x"), new Input("y"), Make.Mm(p["floor"]))));
        var cut = Make.N("cut", "op.cut", ("target", new Input("target")), ("tool", Make.Ref(at)));
        var floor = Make.N("floor", "op.fillet", ("edges", Make.Edges(cut, [Make.MadeBy(cut), .. Make.Steps(".GroupBy(Axis.Z).First()")])), ("radius", Make.Mm(p["rf"])));
        var pocket = new Function("fn.pocket", "Pocket",
            [new FunctionInput("target", ValueKind.Part), new FunctionInput("x", ValueKind.Number, Core.Values.Dimension.Length), new FunctionInput("y", ValueKind.Number, Core.Values.Dimension.Length)],
            [box, at, cut, floor]);
        var nodes = new List<Node> { base_, corners };
        var last = corners;
        for (var j = 0; j < deep; j++)
        {
            for (var i = 0; i < across; i++)
            {
                var x = -L / 2 + (p["pitch"] - p["cw"]) + i * p["pitch"] + p["cw"] / 2;
                var y = -W / 2 + (p["pitch"] - p["cw"]) + j * p["pitch"] + p["cw"] / 2;
                var call = Node.Create(pocket.Id, 1, ("target", Make.Ref(last)), ("x", Make.Mm(x)), ("y", Make.Mm(y))).WithName($"p{i}{j}");
                nodes.Add(call);
                last = call;
            }
        }

        nodes.Add(Make.N("lip", "op.chamfer", ("edges", Make.Edges(last, Make.Loop(last, ".GroupBy(Axis.Z).Last()", EdgeLoop.Outer))), ("length", Make.Mm(p["lc"]))));
        return Make.Graph([.. nodes]) with { Functions = [pocket] };
    }

    public override IReadOnlyDictionary<string, Intent> Intents(P p)
    {
        var plain = _plain.Intents(p);
        var intents = new Dictionary<string, Intent>(StringComparer.Ordinal) { ["corners:edges"] = plain["corners:edges"], ["lip:edges"] = plain["lip:edges"] };
        for (var j = 0; j < deep; j++)
        {
            for (var i = 0; i < across; i++)
            {
                intents[$"floor:edges@p{i}{j}"] = plain[$"f{i}{j}:edges"];
            }
        }

        return intents;
    }

    public override IEnumerable<Edit> Edits()
    {
        yield return Dimension("the base's corners 4 → 8 round", "corners", "radius", "rc", 8);
        yield return Dimension("the base 25 → 22 tall", "base", "height", "H", 22);
        yield return Delete("the base's corners' rounding deleted", "corners", "p00");
        // Inside the function: every call's floor rounded more, each checked against its own.
        yield return new Edit("the pockets' floors 1 → 1.5 round (in the function)", "body", "p00", g =>
        {
            var f = g.Function("fn.pocket")!;
            var floor = f.Body.Single(n => n.Name == "floor");
            return g.Replace(floor.WithArgument("radius", Make.Mm(1.5)));
        }, Start.With("rf", 1.5));
    }
}

/// <summary>
/// A plate with a Repeat of square pockets cut along it, a pitch apart, each pocket's top edges bevelled in the loop's body
/// (C14: each pass remembers its own), and the plate moved after. Judged per pass against the same written out step by step
/// (<see cref="Pockets"/>).
/// </summary>
internal sealed class LoopedPlate : EarlyModel
{
    private readonly Pockets _plain = new();

    public override string Name => "looped-plate";

    public override P Start => _plain.Start;

    public override EarlyModel Unrolled => _plain;

    public override string FreshName(string step, P p) => step == "again" ? $"rim{(int)p["n"] - 1}" : step;

    public override Graph Build(P p)
    {
        var plate = Make.N("plate", "part.box", ("length", Make.Mm(p["L"])), ("width", Make.Mm(p["W"])), ("height", Make.Mm(p["T"])));
        var loop = Make.N("again", Flow.Repeat, ("count", Make.Plain(p["n"])), ("from", Make.Ref(plate)));
        var x = new Call("math.add", 1, Node.Args(("a", Make.Mm(Pockets.X(p, 0))), ("b", new Call("math.multiply", 1, Node.Args(("a", Make.Mm(p["pitch"])), ("b", new LoopVariable(loop.Id)))))));
        var square = Make.N("square", "part.box", ("length", Make.Mm(p["s"])), ("width", Make.Mm(p["s"])), ("height", Make.Mm(p["T"] + 2)));
        var at = Make.N("at", "op.move", ("shape", Make.Ref(square)), ("by", Literals.Vector(x, Make.Mm(0), Make.Mm(-1))));
        var cut = Make.N("cut", "op.cut", ("target", Make.Ref(loop)), ("tool", Make.Ref(at)));
        var rim = Make.N("rim", "op.chamfer", ("edges", Make.Edges(cut, [Make.MadeBy(cut), .. Make.Steps(".GroupBy(Axis.Z).Last()")])), ("length", Make.Mm(p["mc"])));
        loop = loop.WithBlocks(Block.Of("body", square, at, cut, rim));
        var shift = Make.N("shift", "op.move", ("shape", Make.Ref(loop)), ("by", Literals.Vector(0, 0, 5)));
        return Make.Graph(plate, loop, shift);
    }

    public override IReadOnlyDictionary<string, Intent> Intents(P p)
    {
        var plain = _plain.Intents(p);
        var intents = new Dictionary<string, Intent>(StringComparer.Ordinal);
        for (var k = 0; k < (int)p["n"]; k++)
        {
            intents[$"rim:edges@again#{k}"] = plain[$"rim{k}:edges"];
        }

        return intents;
    }

    private Edit Count(string label, int to) => new(label, "count", "again", g => g.Replace(g.Named("again")!.WithArgument("count", Make.Plain(to))), Start.With("n", to));

    public override IEnumerable<Edit> Edits()
    {
        yield return Count("the loop's passes 3 → 1", 1);
        yield return Count("the loop's passes 3 → 4", 4);
        yield return Dimension("the plate 8 → 10 thick", "plate", "height", "T", 10);
        yield return new Edit("the pockets 6 → 8 square (in the loop)", "body", "again", g =>
        {
            var square = g.Named("square")!;
            return g.Replace(square.WithArgument("length", Make.Mm(8)).WithArgument("width", Make.Mm(8)));
        }, Start.With("s", 8));
    }
}

/// <summary><see cref="LoopedPlate"/> written out step by step: its oracle.</summary>
internal sealed class Pockets : EarlyModel
{
    public override string Name => "pockets";

    public override P Start { get; } = P.Of(("L", 80), ("W", 30), ("T", 8), ("s", 6), ("pitch", 15), ("n", 3), ("mc", 0.5));

    public static double X(P p, int k) => -p["L"] / 2 + 15 + k * p["pitch"];

    public override Graph Build(P p)
    {
        var plate = Make.N("plate", "part.box", ("length", Make.Mm(p["L"])), ("width", Make.Mm(p["W"])), ("height", Make.Mm(p["T"])));
        var nodes = new List<Node> { plate };
        var last = plate;
        for (var k = 0; k < (int)p["n"]; k++)
        {
            var square = Make.N($"square{k}", "part.box", ("length", Make.Mm(p["s"])), ("width", Make.Mm(p["s"])), ("height", Make.Mm(p["T"] + 2)));
            var at = Make.N($"at{k}", "op.move", ("shape", Make.Ref(square)), ("by", Literals.Vector(X(p, k), 0, -1)));
            var cut = Make.N($"cut{k}", "op.cut", ("target", Make.Ref(last)), ("tool", Make.Ref(at)));
            var rim = Make.N($"rim{k}", "op.chamfer", ("edges", Make.Edges(cut, [Make.MadeBy(cut), .. Make.Steps(".GroupBy(Axis.Z).Last()")])), ("length", Make.Mm(p["mc"])));
            nodes.AddRange([square, at, cut, rim]);
            last = rim;
        }

        nodes.Add(Make.N("shift", "op.move", ("shape", Make.Ref(last)), ("by", Literals.Vector(0, 0, 5))));
        return Make.Graph([.. nodes]);
    }

    public override IReadOnlyDictionary<string, Intent> Intents(P p)
    {
        var intents = new Dictionary<string, Intent>(StringComparer.Ordinal);
        for (var k = 0; k < (int)p["n"]; k++)
        {
            var x = X(p, k);
            intents[$"rim{k}:edges"] = new(4, e => e.Type == GeometryKind.Line && e.FlatAt(2, p["T"]) && e.Within(0, x - p["s"] / 2, x + p["s"] / 2) && e.Within(1, -p["s"] / 2, p["s"] / 2),
                $"pocket {k}'s top edges");
        }

        return intents;
    }

    public override IEnumerable<Edit> Edits() => [];
}
