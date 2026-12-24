using System.Globalization;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Whether a selection that went to other edges or faces is said (C14), counted over ordinary edits, one at a time and two at once, of
/// plates with holes and posts and of sketches with circles. Each part is described by its things, each with a name that every edit keeps, so
/// what was selected and what is can be told apart by name, whatever the comparison makes of them: a <b>silent change</b> is a selection of
/// other things with nothing said; a <b>false alarm</b> is one of the very same things that is said to have changed.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(40, "some hundreds of small parts, each built as it was and as it is.")]
public sealed class MovedSelectionSweepTests(ITestOutputHelper output)
{
    // A hole, or a post standing so high above the plate, by name.
    private sealed record Thing(string Id, double X, double Y, double D, double Post = 0, double Turned = 0);

    private sealed record Plate(string Name, double L, double W, double H, Thing[] Things)
    {
        public double X { get; init; }
        public double Y { get; init; }
        public double Z { get; init; } // its middle
        public double Corner { get; init; }
        public bool Round { get; init; }
        public bool Flat { get; init; } // a sketch
        public (string Kind, double[] By)[] Motion { get; init; } = [];

        public Plate Then(string kind, params double[] by) => this with { Motion = [.. Motion, (kind, by)] };
    }

    // ----- Built

    private static Node[] Nodes(Plate p)
    {
        var nodes = new List<Node>();
        Node Add(Node node)
        {
            nodes.Add(node with { Id = new NodeId($"s{nodes.Count}") });
            return nodes[^1];
        }

        if (p.Flat)
        {
            var (x, y) = (p.L / 2, p.W / 2);
            FormattableString outline = $"line a ({p.X - x}, {p.Y - y}) ({p.X + x}, {p.Y - y})\nline b ({p.X + x}, {p.Y - y}) ({p.X + x}, {p.Y + y})\nline c ({p.X + x}, {p.Y + y}) ({p.X - x}, {p.Y + y})\nline d ({p.X - x}, {p.Y + y}) ({p.X - x}, {p.Y - y})\ncoincident a.end b.start\ncoincident b.end c.start\ncoincident c.end d.start\ncoincident d.end a.start\n";
            Add(SketchNodes.Create(FormattableString.Invariant(outline) + string.Join("\n", p.Things.Select((c, i) => FormattableString.Invariant($"circle c{i} ({c.X}, {c.Y}) {c.D / 2}")))));
            return [.. nodes];
        }

        Node Pin(double d, double h) => Node("part.cylinder", ("diameter", Mm(d)), ("height", Mm(h)), ("align", Choice("centre")));
        var at = Add(p.Round ? Pin(p.L, p.H) : Node("part.box", ("length", Mm(p.L)), ("width", Mm(p.W)), ("height", Mm(p.H)), ("align", Choice("centre"))));
        if ((p.X, p.Y, p.Z) != (0, 0, 0))
        {
            at = Add(Node("op.move", ("shape", Ref(at)), ("by", Vector(p.X, p.Y, p.Z))));
        }

        if (p.Corner > 0)
        {
            at = Add(Node("op.fillet", ("edges", Select("select.edges", Ref(at), ".ParallelTo(Axis.Z)")), ("radius", Mm(p.Corner))));
        }

        foreach (var t in p.Things)
        {
            var tool = Add(Pin(t.D, t.Post > 0 ? p.H + t.Post : 200)); // a post from the plate's foot to its height above the top
            if (t.Turned != 0)
            {
                tool = Add(Node("op.rotate", ("shape", Ref(tool)), ("axis", AxisOf("Z")), ("angle", Deg(t.Turned))));
            }

            tool = Add(Node("op.move", ("shape", Ref(tool)), ("by", Vector(t.X, t.Y, t.Post > 0 ? p.Z + (t.Post / 2) : p.Z))));
            at = Add(t.Post > 0 ? Node("op.join", ("target", Ref(at)), ("tool", Ref(tool))) : Node("op.cut", ("target", Ref(at)), ("tool", Ref(tool))));
        }

        foreach (var (kind, by) in p.Motion)
        {
            at = Add(kind switch
            {
                "move" => Node("op.move", ("shape", Ref(at)), ("by", Vector(by[0], by[1], by[2]))),
                "mirror" => Node("op.mirror", ("shape", Ref(at)), ("plane", PlaneOf(by[0] == 0 ? "YZ" : by[0] == 1 ? "XZ" : "XY")), ("result", Choice("new"))),
                _ => Node("op.rotate", ("shape", Ref(at)), ("axis", AxisOf(kind)), ("angle", Deg(by[0]))),
            });
        }

        return [.. nodes];
    }

    // A place on the part as it stands, put back to where it was before the part was moved, turned and mirrored.
    private static double[] Undone(Plate p, double[] at, bool way = false)
    {
        foreach (var (kind, by) in p.Motion.Reverse())
        {
            if (kind == "move")
            {
                at = way ? at : [at[0] - by[0], at[1] - by[1], at[2] - by[2]];
            }
            else if (kind == "mirror")
            {
                at = [.. at.Select((x, i) => i == (int)by[0] ? -x : x)];
            }
            else
            {
                var (axis, a) = ("XYZ".IndexOf(kind, StringComparison.Ordinal), -by[0] * Math.PI / 180);
                var (i, j) = ((axis + 1) % 3, (axis + 2) % 3);
                var (u, v) = (at[i], at[j]);
                at = [.. at];
                (at[i], at[j]) = ((u * Math.Cos(a)) - (v * Math.Sin(a)), (u * Math.Sin(a)) + (v * Math.Cos(a)));
            }
        }

        return at;
    }

    // ----- Each edge and face by name

    private static string Name(Plate p, IShape element)
    {
        var box = element is Edge { GeometryKind: GeometryKind.Circle } round ? round.ArcCenter!.Value : element is Edge line ? line.PositionAt(0.5) : default;
        if (element is Face face)
        {
            if (face.GeometryKind == GeometryKind.Cylinder)
            {
                var axis = face.AxisOfRotation!.Value.Origin;
                return $"wall of {Of(p, Undone(p, [axis.X, axis.Y, axis.Z]))}";
            }

            var (n, c) = (face.NormalAt(0.5, 0.5), face.Center());
            var way = Undone(p, [n.X, n.Y, n.Z], way: true);
            var there = Undone(p, [c.X, c.Y, c.Z]);
            if (p.Flat)
            {
                return p.Things.FirstOrDefault(t => Math.Abs(face.Area - (Math.PI * t.D * t.D / 4)) < 1e-3 && Of(p, there) == t.Id) is { } disc ? $"disc {disc.Id}" : "the outline";
            }

            var high = there[2] - p.Z > (p.H / 2) + 1e-6;
            return $"flat {Side(way, [0, 0, 0], [1e-3, 1e-3, 1e-3])}{(high ? $" of {Of(p, there)}" : "")}";
        }

        var at = Undone(p, [box.X, box.Y, box.Z]);
        double[] middle = [p.X, p.Y, p.Z], half = [(p.L / 2) - 1e-4, (p.W / 2) - 1e-4, (p.H / 2) - 1e-4];
        if (((Edge)(object)element).GeometryKind == GeometryKind.Circle)
        {
            return $"rim {Side([0, 0, at[2]], [0, 0, p.Z], half)}{(at[2] - p.Z > (p.H / 2) + 1e-6 ? "+" : "")} of {Of(p, at)}";
        }

        // Inside the plate's outline, a line is where a round wall meets itself.
        var inside = Math.Abs(at[0] - p.X) < half[0] && Math.Abs(at[1] - p.Y) < half[1] && !p.Flat;
        return inside && p.Things.Any(t => Of(p, at, true) == t.Id) ? $"seam of {Of(p, at, true)}" : $"line {Side(at, middle, half)}";
    }

    private static string Side(double[] at, double[] middle, double[] half) =>
        string.Concat(Enumerable.Range(0, 3).Select(i => at[i] > middle[i] + half[i] ? "+" : at[i] < middle[i] - half[i] ? "-" : "0"));

    // The thing whose middle a place is over, or on whose wall it is (the seam); else a corner's rounding.
    private static string Of(Plate p, double[] at, bool on = false) =>
        p.Things.FirstOrDefault(t => Math.Abs(Math.Sqrt(((t.X - at[0]) * (t.X - at[0])) + ((t.Y - at[1]) * (t.Y - at[1]))) - (on ? t.D / 2 : 0)) < 1e-3)?.Id
        ?? (p.Round ? "the disc" : null) ?? $"corner {(at[0] > p.X ? "+" : "-")}{(at[1] > p.Y ? "+" : "-")}";

    // ----- The parts, the rules and the edits

    private static Plate[] Plates()
    {
        static Thing[] Row(int n, double from, double pitch, double y = 0, double d = 6) => [.. Enumerable.Range(0, n).Select(i => new Thing($"h{i}", from + (i * pitch), y, d))];
        return
        [
            new("one", 80, 50, 10, Row(1, 12, 0, 5)),
            new("two", 80, 50, 10, Row(2, -10, 25, 8)),
            new("row", 120, 40, 10, Row(5, -40, 20)),
            new("uneven", 120, 60, 8, [new("a", -45, 12, 6), new("b", -20, -14, 6), new("c", 8, 17, 6), new("d", 41, -9, 6)]),
            new("grid", 90, 70, 6, [.. Enumerable.Range(0, 6).Select(i => new Thing($"g{i}", -30 + (30 * (i % 3)), -17 + (34 * (i / 3)), 5))]),
            new("ring", 70, 70, 8, [.. Enumerable.Range(0, 5).Select(i => (i, a: (12 + (72 * i)) * Math.PI / 180)).Select(p => new Thing($"r{p.i}", 24 * Math.Cos(p.a), 24 * Math.Sin(p.a), 5))]) { Round = true },
            new("sizes", 100, 60, 10, [new("s", -30, 10, 5), new("m", 0, -12, 8), new("l", 28, 6, 12), new("l2", -8, 16, 12)]),
            new("posts", 100, 60, 6, [new("p", -30, 8, 10, 12), new("q", 5, -10, 10, 12), new("r", 33, 14, 10, 20), new("h", 14, 18, 6)]),
            new("sketched", 120, 60, 0, [new("a", -45, 12, 8), new("b", -20, -14, 8), new("c", 8, 17, 8), new("d", 41, -9, 8)]) { Flat = true },
            new("sketched row", 120, 40, 0, Row(4, -36, 16, 6, 8)) { Flat = true },
        ];
    }

    private static readonly (bool Faces, string Rule)[] Rules =
    [
        (false, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last()"),
        (false, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()"),
        (false, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()"),
        (false, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.Y).Last()"),
        (false, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.X)[1]"),
        (false, ".Where(GeomType.Circle).GroupBy(ShapeKey.Radius).Last()"),
        (false, ".Where(GeomType.Circle)"),
        (false, ".GroupBy(Axis.Z).Last()"),
        (false, ".Where(GeomType.Line).GroupBy(Axis.Z).Last()"),
        (false, ".Where(GeomType.Line).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()"),
        (false, ".ParallelTo(Axis.Z)"),
        (true, ".Where(GeomType.Cylinder).GroupBy(Axis.X).Last()"),
        (true, ".Where(GeomType.Cylinder)"),
        (true, ".GroupBy(Axis.Z).Last()"),
        (true, ".GroupBy(Axis.X).Last()"),
    ];

    private static IEnumerable<(string What, Func<Plate, Plate?> Made)> Edits(Plate p)
    {
        Plate? With(Plate q, string id, Func<Thing, Thing?> made) => q.Things.All(t => t.Id != id) ? null
            : q with { Things = [.. q.Things.Select(t => t.Id == id ? made(t) : t).OfType<Thing>()] };
        foreach (var t in p.Things)
        {
            yield return ($"off {t.Id}", q => q.Things.Length < 2 ? null : With(q, t.Id, _ => null));
            yield return ($"nudged {t.Id}", q => With(q, t.Id, x => x with { X = x.X + 3, Y = x.Y - 2 }));
            yield return ($"resized {t.Id}", q => With(q, t.Id, x => x with { D = x.D + 1.5 }));
        }

        yield return ("moved the last", q => With(q, p.Things[^1].Id, x => x with { X = x.X - 9, Y = x.Y + 4 }));
        yield return ("another added", q => q with { Things = [.. q.Things, new Thing("new", 25, -15, 6)] });
        yield return ("all resized", q => q with { Things = [.. q.Things.Select(t => t with { D = t.D - 1 })] });
        yield return ("pitch wider", q => q with { Things = [.. q.Things.Select(t => t with { X = q.Things[0].X + ((t.X - q.Things[0].X) * 1.1) })] });
        yield return ("longer about its middle", q => q with { L = q.L + 20, W = q.Round ? q.W + 20 : q.W });
        if (!p.Round)
        {
            yield return ("longer at one end", q => q with { L = q.L + 20, X = q.X + 10 });
            yield return ("longer, its things kept from the far end", q => q with { L = q.L + 20, X = q.X + 10, Things = [.. q.Things.Select(t => t with { X = t.X + 20 })] });
            yield return ("shorter, its things kept from the far end", q => q with { L = q.L - 12, X = q.X - 6, Things = [.. q.Things.Select(t => t with { X = t.X - 12 })] });
            yield return ("wider", q => q with { W = q.W + 14 });
        }

        if (p.Flat)
        {
            yield return ("drawn elsewhere", q => q with { X = q.X + 30, Y = q.Y + 11, Things = [.. q.Things.Select(t => t with { X = t.X + 30, Y = t.Y + 11 })] });
            yield break;
        }

        yield return ("thicker about its middle", q => q with { H = q.H + 4 });
        yield return ("thicker on top", q => q with { H = q.H + 4, Z = q.Z + 2 });
        yield return ("thinner on top", q => q with { H = q.H - 2, Z = q.Z - 1 });
        if (!p.Round)
        {
            yield return ("corners rounded", q => q with { Corner = q.Corner + 4 });
        }

        yield return ("moved", q => q.Then("move", 40, -25, 12));
        yield return ("moved a little", q => q.Then("move", 5, 3, 0));
        yield return ("turned a quarter", q => q.Then("Z", 90));
        yield return ("turned half round", q => q.Then("Z", 180));
        yield return ("turned 20", q => q.Then("Z", 20));
        yield return ("turned 3", q => q.Then("Z", 3));
        yield return ("stood up", q => q.Then("X", 90));
        yield return ("tipped", q => q.Then("Y", 35));
        yield return ("mirrored", q => q.Then("mirror", 0));
        yield return ("mirrored the other way", q => q.Then("mirror", 1));
        yield return ("cutters turned", q => q with { Things = [.. q.Things.Select(t => t with { Turned = t.Turned + 40 })] });
        if (p.Name == "ring")
        {
            // By more than half the way to the next, it is the very ring begun the other way by less.
            foreach (var by in new[] { 10.0, -20, 25, 33 })
            {
                yield return ($"ring begun {by} on", q => q with { Things = [.. q.Things.Select(t => (t, a: by * Math.PI / 180)).Select(x => x.t with { X = (x.t.X * Math.Cos(x.a)) - (x.t.Y * Math.Sin(x.a)), Y = (x.t.X * Math.Sin(x.a)) + (x.t.Y * Math.Cos(x.a)) })] });
            }
        }
    }

    // ----- Counted

    private sealed record Taken(string[] Names, Expectation Is);

    private sealed record Made(Plate Plate, ModelShape Shape, string Looks);

    private static async Task<Made?> Build(Plate plate)
    {
        var graph = Linked(Nodes(plate));
        var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        var shape = value switch { PartValue v => (ModelShape)v.Part, SketchValue s => s.Sketch, _ => null };
        return shape is null ? null : new Made(plate, shape, Looks(shape));
    }

    // How a shape looks, wherever its seams are: each edge's middle and length.
    private static string Looks(ModelShape shape) => string.Join("|", shape.Edges().Where(e => !shape.Faces().Any(f => e.IsSeam(f))).Select(e => (Of: e, At: e.GeometryKind == GeometryKind.Circle && e.IsClosed ? e.ArcCenter!.Value : e.PositionAt(0.5)))
        .Select(e => FormattableString.Invariant($"{Math.Round(e.At.X, 3) + 0.0},{Math.Round(e.At.Y, 3) + 0.0},{Math.Round(e.At.Z, 3) + 0.0},{Math.Round(e.Of.Length, 3)}")).Order(StringComparer.Ordinal));

    private static async Task<bool> LooksUnturned(Made made) =>
        made.Plate.Motion.Length > 0 && await Build(made.Plate with { Motion = [] }) is { } still && still.Looks == made.Looks;

    private static Taken? Take(Made made, bool faces, string rule)
    {
        var steps = SelectorSteps.Parse(rule);
        try
        {
            if (faces)
            {
                var some = steps.Faces(made.Shape);
                return some.Count == 0 ? null : new([.. some.Select(f => Name(made.Plate, f)).Order(StringComparer.Ordinal)], Expectation.Of(some, made.Shape));
            }

            var edges = steps.Edges(made.Shape);
            return edges.Count == 0 ? null : new([.. edges.Select(e => Name(made.Plate, e)).Order(StringComparer.Ordinal)], Expectation.Of(edges, made.Shape));
        }
        catch (SelectorException)
        {
            return null; // refused, and so said
        }
    }

    [Fact]
    public async Task What_is_silent_and_what_is_said_for_nothing()
    {
        var (silent, falsely) = (new List<string>(), new List<string>());
        var (same, changed, alike) = (0, 0, 0);
        var random = new Random(24);
        foreach (var plate in Plates())
        {
            var was = (await Build(plate))!;
            var taken = Rules.Select(r => Take(was, r.Faces, r.Rule)).ToArray();
            var edits = Edits(plate).ToArray();
            var pairs = Enumerable.Range(0, 60).Select(_ => (A: edits[random.Next(edits.Length)], B: edits[random.Next(edits.Length)])).Where(e => e.A.What != e.B.What);
            var all = edits.Select(e => (e.What, Now: e.Made(plate))).Concat(pairs.Select(e => (What: $"{e.A.What}, {e.B.What}", Now: e.A.Made(plate) is { } a ? e.B.Made(a) : null)));
            foreach (var (what, now) in all.DistinctBy(e => e.What))
            {
                if (now is null || await Build(now) is not { } made)
                {
                    continue;
                }

                // Turned or mirrored, and just as it would look had it not been: nothing there to tell.
                // One gone and another put in, in one edit, is one moved, for all that is there to see.
                var unseen = (what.Contains("another added", StringComparison.Ordinal) && what.Contains("off ", StringComparison.Ordinal)) || was.Looks == made.Looks || await LooksUnturned(made);
                for (var i = 0; i < Rules.Length; i++)
                {
                    if (taken[i] is not { } then || Take(made, Rules[i].Faces, Rules[i].Rule) is not { } isNow)
                    {
                        continue;
                    }

                    var said = then.Is.Differences(isNow.Is, Rules[i].Faces ? "faces" : "edges");
                    var here = $"{plate.Name}: {what}: {Rules[i].Rule}";
                    if (then.Names.SequenceEqual(isNow.Names))
                    {
                        same++;
                        if (said is not null)
                        {
                            falsely.Add($"{here}: {said}");
                        }
                    }
                    else if (unseen)
                    {
                        alike++;
                    }
                    else
                    {
                        changed++;
                        if (said is null)
                        {
                            silent.Add($"{here}: {string.Join(", ", then.Names.Except(isNow.Names))} became {string.Join(", ", isNow.Names.Except(then.Names))}");
                        }
                    }
                }
            }
        }

        var counted = string.Create(CultureInfo.InvariantCulture, $"{silent.Count} silent of {changed} real changes; {falsely.Count} false alarms of {same} unchanged ({falsely.Count(f => !f.Split(": ")[1].Contains(','))} at one edit); {alike} looked the same.");
        output.WriteLine(counted);
        if (Environment.GetEnvironmentVariable("SWARF_SWEEP_TO") is { } file)
        {
            await File.WriteAllLinesAsync(file, [counted, .. silent.Select(s => $"SILENT {s}"), .. falsely.Select(s => $"FALSE {s}")], TestContext.Current.CancellationToken);
        }

        Assert.True(silent.Count == 0, $"{counted}\n{string.Join("\n", silent.Take(40))}");
    }
}
