using System.Collections.Concurrent;
using System.Globalization;
using Kerf.Geometry;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Joint frames through runs of ordinary edits, in a real store, with the file saved and opened again between some of them (C34): once an edit
/// has left a frame on another face, hole or corner of its part, or on the same one turned, it is said, and goes on being said whatever is
/// changed next. The oracle knows each edit, and so which of the part's own surfaces the frame is on; it never looks at what Swarf remembers.
/// <para>
/// A few runs here, in a fixed order. <c>SWARF_FRAME_RUNS=2000</c> tries as many, and writes what each gave to <c>SWARF_FRAME_OUT</c>.
/// </para>
/// </summary>
[Kerf.Swarf.Tests.RunsLong(60, "models rebuilt after each of several edits, saved and opened again between them")]
public sealed class FrameSweepTests
{
    private static readonly int Runs = int.TryParse(Environment.GetEnvironmentVariable("SWARF_FRAME_RUNS"), out var n) ? n : 60;

    [Fact]
    public async Task A_frame_left_on_another_place_is_said_until_it_is_answered()
    {
        var (tally, lines) = (new ConcurrentDictionary<string, int>(), new ConcurrentBag<string>());
        await Parallel.ForEachAsync(Enumerable.Range(0, Runs), new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = TestContext.Current.CancellationToken }, async (seed, _) =>
        {
            var (what, told) = await Run(seed);
            tally.AddOrUpdate(what, 1, (_, c) => c + 1);
            lines.Add($"{what} | {seed} {told}");
        });
        if (Environment.GetEnvironmentVariable("SWARF_FRAME_OUT") is { } path)
        {
            await File.WriteAllLinesAsync(path, [.. tally.OrderBy(t => t.Key).Select(t => $"{t.Value,6} {t.Key}"), .. lines.Order()], TestContext.Current.CancellationToken);
        }

        Assert.True(tally.ContainsKey("wrong, said"), "no run went wrong, so nothing was tried");
        Assert.True(tally.ContainsKey("right, quiet"), "every run went wrong, so nothing was followed");
        Assert.DoesNotContain(lines, l => (l.StartsWith("WRONG, SILENT", StringComparison.Ordinal) && !l.StartsWith("WRONG, SILENT but for its selector", StringComparison.Ordinal)) || l.StartsWith("THREW", StringComparison.Ordinal));
    }

    private static async Task<(string What, string Told)> Run(int seed)
    {
        var r = new Random(seed);
        var story = new List<string>();
        try
        {
            var part = Made.Start(r);
            var (name, frame) = Frames[r.Next(Frames.Length)];
            story.Add($"{name}: {part}");
            var walk = new Walk();
            await walk.Open(Of(part, [Lid, frame() with { Id = Hinge }]));
            if (walk.Frame is not { } was)
            {
                return ("no such frame", string.Join(" ", story));
            }

            var (wrongSince, right, last) = ((Made?)null, part, was);
            var (gap, said) = (false, walk.Said);
            Assert.Equal("", said);
            var (falseAlarm, answered) = ("", false);
            for (var e = r.Next(1, 5); e > 0; e--)
            {
                var (next, how) = part.Edited(r);
                story.Add($"-> {how}: {next}");
                await walk.Edit(s => Commands.Edit(s, Of(next, [.. s.Graph.EveryNode().Single(n => n.Operation == Flow.Assembly).Blocks[0].Nodes])));
                switch (r.Next(5))
                {
                    case 0:
                        await walk.Open(GraphFile.Read(GraphFile.Write(walk.Graph)));
                        story.Add("(reopened)");
                        break;
                    case 1:
                        await walk.Edit(s => Commands.Rename(s, Hinge, $"hinge{e}"));
                        story.Add("(renamed)");
                        break;
                    case 2:
                        await walk.Edit(Commands.Undo);
                        await walk.Edit(Commands.Redo);
                        story.Add("(undone, redone)");
                        break;
                }

                if (walk.Frame is not { } now)
                {
                    part = next;
                    gap = true; // an error, and loud; what comes after it is compared over more than one edit
                    continue;
                }

                var wrong = Wrong(part, last, next, now, name);
                if (gap)
                {
                    return (walk.Said != "" ? "after an error, said" : "after an error, quiet", string.Join(" ", story));
                }

                if (wrong != "" && wrongSince is null)
                {
                    (wrongSince, right) = (next, part);
                    story.Add($"[{wrong}]");
                }

                (part, last) = (next, now);
                if (wrongSince is not null && walk.Said == "" && !part.Same(right))
                {
                    return ($"WRONG, SILENT {(walk.All == "" ? "" : "but for its selector ")}{(ReferenceEquals(wrongSince, next) ? "at once" : "later")}", string.Join(" ", story));
                }

                if (wrongSince is not null && walk.Said == "")
                {
                    (wrongSince, answered) = (null, true); // as it was, which answers it
                }

                if (wrongSince is null && walk.Said != "" && falseAlarm == "")
                {
                    falseAlarm = $"{how}: {walk.Said}";
                }
            }

            return wrongSince is not null || answered ? ("wrong, said", string.Join(" ", story)) : falseAlarm == "" ? ("right, quiet", string.Join(" ", story)) : (falseAlarm.Contains("mirrored", StringComparison.Ordinal) ? "right, said mirrored" : falseAlarm.Contains("has turned by", StringComparison.Ordinal) ? "right, said tilted" : "right, said", string.Join(" ", story) + " :: " + falseAlarm);
        }
        catch (Exception e)
        {
            return ("THREW", $"{string.Join(" ", story)} {e.GetType().Name} {e.Message}");
        }
    }

    // How the frame is wrong once the part was edited so, by its place among the part's own surfaces; "" if it isn't, or if the part looks the same
    // turned so, which no shape can tell.
    private static string Wrong(Made was, Frame3D old, Made now, Frame3D frame, string name)
    {
        var (a, b) = (was.In(old), now.In(frame));
        var on = (Was: was.On(a.O, a.Z, name), Now: now.On(b.O, b.Z, name));
        if (was.Round is { } ring && now.Round is { } since && ring.Count != since.Count && ring.Holes.Any(h => on.Was.Contains($"hole{h.Id}")))
        {
            // Of another count, no hole is one of those there were: the nearest to where it was is the one it should be on.
            double From(Way p) => new Way(p.X - a.O.X, p.Y - a.O.Y, 0).Length;
            on.Now = From(b.O) <= since.Holes.Min(h => From(h.At)) + 1e-3 ? on.Was : ["farther"];
        }

        var wrong = Way.Angle(a.Z, b.Z) > 0.1 ? "Z" : Way.Angle(a.X, b.X) > 0.1 ? "X" : on.Was.Count > 0 && on.Now.Count > 0 && !on.Was.Overlaps(on.Now) ? "place" : "";
        var turn = was.Lies.Undone.After(now.Lies) with { By = default };
        return wrong == "" || (turn.IsTurn && (was.LooksTheSame(turn) || now.LooksTheSame(turn))) ? "" : $"{wrong} {string.Join("/", on.Was)} to {string.Join("/", on.Now)}";
    }

    // A document in a store of its own, worked out after each change.
    private sealed class Walk
    {
        private AppStore _store = new(a => a());

        public Graph Graph => _store.State.Graph;

        public Frame3D? Frame => _store.State.ResultOf(Hinge) is JointFrameValue f ? f.Frame : null;

        public string All => string.Join(" | ", _store.State.ResultOf(Hinge)!.Warnings.Select(w => w.Message));

        // What the frame itself says, not its selector.
        public string Said => string.Join(" | ", _store.State.ResultOf(Hinge)!.Warnings.Select(w => w.Message).Where(m => !m.StartsWith("Face or edge: ", StringComparison.Ordinal)));

        public Task Open(Graph graph)
        {
            _store = new AppStore(a => a());
            return Edit(_ => Commands.Opened(graph, "swept.swarf"));
        }

        public async Task Edit(Func<AppState, AppState> command)
        {
            _store.Dispatch(command);
            await Settled(_store);
        }
    }

    /// <summary>Waits until a store has worked out what it holds, and given what was owed, which it does a moment after its results.</summary>
    internal static async Task Settled(AppStore store)
    {
        await Idle(store);
        for (var i = 0; i < 100 && store.State.Graph.EveryNode().Any(n => store.State.ResultOf(n.Id) is JointFrameValue f && f.Warnings.Any(w => w.Code == BuiltIn.NotRemembered)); i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
            await Idle(store);
        }
    }

    private static async Task Idle(AppStore store)
    {
        for (var idle = (Task?)null; !ReferenceEquals(idle, store.Idle);)
        {
            idle = store.Idle;
            await idle.WaitAsync(TimeSpan.FromSeconds(120), TestContext.Current.CancellationToken);
        }
    }

    private static readonly NodeId Hinge = new("hinge"), Shape = new("lid-shape");
    private static readonly Node Lid = Assembled.N(Flow.Part, ("shape", new NodeReference(Shape)), Assembled.At(100, 0, 0)) with { Id = new NodeId("lid"), Name = "lid" };

    private static Graph Of(Made part, IReadOnlyList<Node> nodes) => Graph.Of([.. part.Nodes(Shape), Assembled.Assembly("box", [.. nodes]) with { Id = new NodeId("box") }]);

    private static Node Frame(Selects of, string rule, string points = "out", string at = "middle", string zero = "x") =>
        Assembled.N(Flow.JointFrame, ("pick", new Selector(of, new NodeReference(Lid.Id), SelectorSteps.Parse(rule), null)), ("points", Word(points)), ("at", Word(at)), ("zero", Word(zero))) with { Name = "hinge" };

    private static Literal Word(string choice) => new(new ChoiceValue(choice));

    private static readonly (string Name, Func<Node> Of)[] Frames =
    [
        ("top", () => Frame(Selects.Faces, ".Where(GeomType.Plane).GroupBy(Axis.Z).Last()")),
        ("end", () => Frame(Selects.Faces, ".Where(GeomType.Plane).GroupBy(Axis.X).Last()", zero: "y")),
        ("last hole", () => Frame(Selects.Faces, ".Where(GeomType.Cylinder).GroupBy(Axis.X).Last()", "plus-z")),
        ("first hole", () => Frame(Selects.Faces, ".Where(GeomType.Cylinder).GroupBy(Axis.Y).First()", "plus-z")),
        ("rim", () => Frame(Selects.Edges, ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()")),
        ("corner", () => Frame(Selects.Edges, ".Where(GeomType.Line).ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).Last()", "plus-z", "end")),
    ];

    private readonly record struct Way(double X, double Y, double Z)
    {
        public static Way operator +(Way a, Way b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        public static Way operator -(Way a, Way b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        public static Way operator *(Way a, double k) => new(a.X * k, a.Y * k, a.Z * k);

        public double Dot(Way b) => (X * b.X) + (Y * b.Y) + (Z * b.Z);

        public double Length => Math.Sqrt(Dot(this));

        public Way Sizes => new(Math.Abs(X), Math.Abs(Y), Math.Abs(Z));

        public static double Angle(Way a, Way b) => Math.Acos(Math.Clamp(a.Dot(b) / a.Length / b.Length, -1, 1)) * 180 / Math.PI;
    }

    // A turn or a mirroring, by its rows, and then a move.
    private sealed record Lie(Way A, Way B, Way C, Way By)
    {
        public static readonly Lie Drawn = new(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1), default);

        public static Lie Turned(string axis, double angle)
        {
            var (s, c) = Math.SinCos(angle * Math.PI / 180);
            return axis switch
            {
                "X" => Drawn with { B = new(0, c, -s), C = new(0, s, c) },
                "Y" => Drawn with { A = new(c, 0, s), C = new(-s, 0, c) },
                _ => Drawn with { A = new(c, -s, 0), B = new(s, c, 0) },
            };
        }

        public static Lie Mirrored(string plane) => plane switch { "XY" => Drawn with { C = new(0, 0, -1) }, "XZ" => Drawn with { B = new(0, -1, 0) }, _ => Drawn with { A = new(-1, 0, 0) } };

        public bool IsTurn => A.X + B.Y + C.Z < 2.99999;

        public Way Direction(Way p) => new(A.Dot(p), B.Dot(p), C.Dot(p));

        public Way At(Way p) => Direction(p) + By;

        public Lie Undone => new Lie(new(A.X, B.X, C.X), new(A.Y, B.Y, C.Y), new(A.Z, B.Z, C.Z), default) is var t ? t with { By = t.Direction(By) * -1 } : null!;

        /// <summary>This, made after another.</summary>
        public Lie After(Lie first)
        {
            var (x, y, z) = (Direction(first.Direction(new(1, 0, 0))), Direction(first.Direction(new(0, 1, 0))), Direction(first.Direction(new(0, 0, 1))));
            return new(new(x.X, y.X, z.X), new(x.Y, y.Y, z.Y), new(x.Z, y.Z, z.Z), At(first.By));
        }
    }

    // A hole or a post has its diameter in Size's X; all are along the part's own X, Y and Z.
    private sealed record Thing(int Id, string Kind, Way At, Way Size)
    {
        public bool IsRound => Kind is "hole" or "post";

        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Kind}{Id}({At.X:0.##},{At.Y:0.##},{At.Z:0.##};{Size.X:0.##},{Size.Y:0.##},{Size.Z:0.##})");
    }

    // Like holes round the middle, each placed by itself or as a pattern of one.
    private sealed record Ring(int Count, double Radius, double From, double Across, bool Pattern)
    {
        public IEnumerable<Thing> Holes => Enumerable.Range(0, Count).Select(i => new Thing(100 + i, "hole", At(i), new(Across, 0, 0)));

        public Way At(int i)
        {
            var (s, c) = Math.SinCos((From + (360.0 * i / Count)) * Math.PI / 180);
            return new(Math.Round(Radius * c, 6), Math.Round(Radius * s, 6), 0);
        }

        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $" ring({Count} at {Radius:0.##} from {From:0.##} of {Across:0.##}{(Pattern ? " as a pattern" : "")})");
    }

    private sealed record Done(string How, string About, double Angle, Way By);

    // A part: a plate or a disc, the things on it, and how it was then turned, mirrored and moved.
    private sealed record Made(bool Disc, Way Size, IReadOnlyList<Thing> Things, bool Rounded, IReadOnlyList<Done> Steps)
    {
        public Ring? Round { get; init; }

        private IReadOnlyList<Thing> All => [.. Things, .. Round?.Holes ?? []];

        public Lie Lies => Steps.Aggregate(Lie.Drawn, (lie, s) => (s.How switch { "turn" => Lie.Turned(s.About, s.Angle), "mirror" => Lie.Mirrored(s.About), _ => Lie.Drawn with { By = s.By } }).After(lie));

        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{(Disc ? "disc" : "box")} {Size.X:0.##}x{Size.Y:0.##}x{Size.Z:0.##} [{string.Join(" ", Things)}]{Round}{(Rounded ? " rounded" : "")}{string.Concat(Steps.Select(s => $" {s.How} {s.About}{s.Angle:0.##}{(s.How == "move" ? $"({s.By.X},{s.By.Y},{s.By.Z})" : "")}"))}");

        // The same part lying the same way, however it came to: turned half round twice, it is as it was.
        public bool Same(Made other)
        {
            var (a, b) = (this with { Steps = [] }, other with { Steps = [] });
            static bool Near(Way x, Way y) => (x - y).Length < 1e-6;
            return a.ToString() == b.ToString() && Near(Lies.A, other.Lies.A) && Near(Lies.B, other.Lies.B) && Near(Lies.C, other.Lies.C) && Near(Lies.By, other.Lies.By);
        }

        public (Way O, Way Z, Way X) In(Frame3D f)
        {
            var back = Lies.Undone;
            return (back.At(new(f.Origin.X, f.Origin.Y, f.Origin.Z)), back.Direction(new(f.ZDirection.X, f.ZDirection.Y, f.ZDirection.Z)), back.Direction(new(f.XDirection.X, f.XDirection.Y, f.XDirection.Z)));
        }

        public IEnumerable<Node> Nodes(NodeId last)
        {
            var (made, k) = (new List<Node>(), 0);
            Node Add(Node node)
            {
                made.Add(node with { Id = new NodeId($"s{k++}") });
                return made[^1];
            }

            Node Block(Way s) => Assembled.N("part.box", ("length", Assembled.Mm(s.X)), ("width", Assembled.Mm(s.Y)), ("height", Assembled.Mm(s.Z)), ("align", Word("centre")));
            Node Pin(double d, double h) => Assembled.N("part.cylinder", ("diameter", Assembled.Mm(d)), ("height", Assembled.Mm(h)), ("align", Word("centre")));
            var at = Add(Disc ? Pin(Size.X, Size.Z) : Block(Size));
            if (Round is { Pattern: true } ring)
            {
                var first = Add(Assembled.N("op.move", ("shape", Assembled.Ref(Add(Pin(ring.Across, 200)))), ("by", Literals.Vector(ring.At(0).X, ring.At(0).Y, 0))));
                at = Add(Assembled.N("op.pattern-circle", ("shape", Assembled.Ref(first)), ("count", new Literal(new NumberValue(ring.Count, Dimension.None))), ("axis", new Literal(AxisValue.Named("Z")!)), ("angle", Assembled.Deg(360)),
                    ("result", Word("cut")), ("target", Assembled.Ref(at))));
            }

            foreach (var t in Round is { Pattern: false } ? All : Things)
            {
                var tool = Add(t.Kind switch { "hole" => Pin(t.Size.X, 200), "post" => Pin(t.Size.X, t.Size.Z), _ => Block(t.Size) });
                var there = Add(Assembled.N("op.move", ("shape", Assembled.Ref(tool)), ("by", Literals.Vector(t.At.X, t.At.Y, t.At.Z))));
                at = Add(Assembled.N(t.Kind is "hole" or "pocket" ? "op.cut" : "op.join", ("target", Assembled.Ref(at)), ("tool", Assembled.Ref(there))));
            }

            if (Rounded)
            {
                at = Add(Assembled.N("op.fillet", ("edges", new Selector(Selects.Edges, Assembled.Ref(at), SelectorSteps.Parse(".ParallelTo(Axis.Z).Where(GeomType.Line).GroupBy(Axis.X).First()"), null)), ("radius", Assembled.Mm(2))));
            }

            foreach (var s in Steps)
            {
                at = Add(s.How switch
                {
                    "turn" => Assembled.N("op.rotate", ("shape", Assembled.Ref(at)), ("axis", new Literal(AxisValue.Named(s.About)!)), ("angle", Assembled.Deg(s.Angle))),
                    "mirror" => Assembled.N("op.mirror", ("shape", Assembled.Ref(at)), ("plane", new Literal(PlaneValue.Named(s.About)!)), ("result", Word("new"))),
                    _ => Assembled.N("op.move", ("shape", Assembled.Ref(at)), ("by", Literals.Vector(s.By.X, s.By.Y, s.By.Z))),
                });
            }

            return [.. made, Assembled.N("op.move", ("shape", Assembled.Ref(at)), ("by", Literals.Vector(0, 0, 0))) with { Id = last, Name = "lid shape" }];
        }

        // Which of the part's own surfaces a place is on, by name.
        public HashSet<string> On(Way o, Way z, string frame)
        {
            var on = new HashSet<string>();
            var round = frame is "last hole" or "first hole" or "rim";
            if (round)
            {
                on.UnionWith(All.Where(t => t.IsRound && Near(o.X, t.At.X) && Near(o.Y, t.At.Y)).Select(t => $"{t.Kind}{t.Id}"));
                if (Disc && Near(o.X, 0) && Near(o.Y, 0))
                {
                    on.Add("disc");
                }

                return on;
            }

            foreach (var (name, at, size, sign) in Things.Where(t => t.Kind != "hole").Select(t => ($"{t.Kind}{t.Id}", t.At, t.IsRound ? new Way(t.Size.X, t.Size.X, t.Size.Z) : t.Size, t.Kind == "pocket" ? -1 : 1)).Prepend(("base", default, Size, 1)))
            {
                foreach (var (side, way) in new[] { ("+X", new Way(1, 0, 0)), ("-X", new Way(-1, 0, 0)), ("+Y", new Way(0, 1, 0)), ("-Y", new Way(0, -1, 0)), ("+Z", new Way(0, 0, 1)), ("-Z", new Way(0, 0, -1)) })
                {
                    var from = o - at;
                    if ((frame == "corner" || (way * sign).Dot(z) > 0.999) && Near(from.Dot(way), Math.Abs(size.Dot(way)) / 2) && Within(from.X, size.X) && Within(from.Y, size.Y) && Within(from.Z, size.Z))
                    {
                        on.Add(name + side);
                    }
                }
            }

            return frame == "corner" && on.Count > 0 ? [string.Join("&", on.Order(StringComparer.Ordinal))] : on;
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-3;

        private static bool Within(double x, double size) => Math.Abs(x) < (size / 2) + 1e-3;

        // Whether it is as it was once turned so about its own middle.
        public bool LooksTheSame(Lie turn)
        {
            bool Box(Way at, Way size, Way like, Way likeSize)
            {
                Way[] sides = [turn.Direction(new(size.X, 0, 0)).Sizes, turn.Direction(new(0, size.Y, 0)).Sizes, turn.Direction(new(0, 0, size.Z)).Sizes];
                return sides.All(s => Math.Max(s.X, Math.Max(s.Y, s.Z)) > s.Length * (1 - 1e-9)) && (turn.At(at) - like).Length < 1e-3 && (sides[0] + sides[1] + sides[2] - likeSize).Length < 1e-3;
            }

            var upright = Math.Abs(Math.Abs(turn.C.Z) - 1) < 1e-9;
            return (!Rounded || turn.A.X > 0.999999) && (Disc ? upright : Box(default, Size, default, Size)) &&
                   All.All(t => All.Any(u => u.Kind == t.Kind && (t.IsRound
                       ? upright && Near(t.Size.X, u.Size.X) && Near(t.Size.Z, u.Size.Z) && (turn.At(t.At) - u.At).Length < 1e-3
                       : Box(t.At, t.Size, u.At, u.Size))));
        }

        private static double Pick(Random r, double low, double high, double step) => Math.Round((low + (r.NextDouble() * (high - low))) / step) * step;

        private static T One<T>(Random r, params T[] of) => of[r.Next(of.Length)];

        public static Made Start(Random r)
        {
            var things = new List<Thing>();
            void Hole(double x, double y, double d) => things.Add(new(things.Count, "hole", new(x, y, 0), new(d, 0, 0)));
            var size = new Way(Pick(r, 50, 120, 5), Pick(r, 30, 48, 2), Pick(r, 6, 14, 1));
            var disc = false;
            switch (r.Next(9))
            {
                case 0: // a square one, its holes at the corners
                    size = size with { Y = size.X };
                    foreach (var (x, y) in new[] { (1, 1), (-1, 1), (-1, -1), (1, -1) })
                    {
                        Hole(x * ((size.X / 2) - 8), y * ((size.X / 2) - 8), 5);
                    }

                    break;
                case 1: // a flange
                    (disc, size) = (true, size with { Y = size.X });
                    Hole(0, 0, 16);
                    if (r.Next(2) == 0)
                    {
                        things.Add(new(1, "pocket", new(0, 13, size.Z / 2), new(8, 6, 4)));
                    }

                    return new(disc, size, things, false, []) { Round = new(r.Next(1, 9), (size.X / 2) - 7, One(r, 0.0, 10, 15, 45), 5, r.Next(2) == 0) };
                case 2: // a bracket
                    things.Add(new(0, "boss", new((-size.X / 2) + 4, 0, (size.Z / 2) + 10), new(8, size.Y, 20)));
                    Hole(Pick(r, 0, 18, 1), Pick(r, -8, 8, 4), 6);
                    break;
                case 3: // a shaft on its flange
                    (disc, size) = (true, size with { Y = size.X });
                    things.Add(new(0, "post", new(0, 0, (size.Z / 2) + 9), new(Pick(r, 16, 30, 2), 0, 20)));
                    break;
                case 4: // a pocketed one
                    size = size with { Z = 14 };
                    things.Add(new(0, "pocket", new(Pick(r, -8, 8, 2), Pick(r, -4, 4, 2), 6), new(16, 12, 12)));
                    Hole((-size.X / 2) + 6, 0, 5);
                    break;
                case 5: // four holes, one bigger
                    size = new(60, 40, 10);
                    Hole(20, 10, 5);
                    Hole(-20, -10, 5);
                    Hole(-20, 10, 5);
                    Hole(20, One(r, -9, -10, -8), One(r, 5, 5, 6));
                    break;
                case 6: // full of holes, but for one: more places than are remembered
                    size = new(92, 52, 6);
                    var gap = r.Next(32);
                    for (var i = 0; i < 32; i++)
                    {
                        if (i != gap)
                        {
                            Hole(((i % 8) - 3.5) * 10, ((i / 8) - 1.5) * 10, 5);
                        }
                    }

                    break;
                default:
                    for (var i = r.Next(4); i > 0; i--)
                    {
                        Hole(Pick(r, (-size.X / 2) + 6, (size.X / 2) - 6, 1), Pick(r, (-size.Y / 2) + 6, (size.Y / 2) - 6, 1), One(r, 4.0, 5, 6));
                    }

                    break;
            }

            return new(disc, size, things, false, []);
        }

        public (Made Now, string How) Edited(Random r)
        {
            Made Turned(string how, string about, double angle, Way by = default) => this with { Steps = [.. Steps, new(how, about, angle, by)] };
            while (true)
            {
                var i = Things.Count > 0 ? r.Next(Things.Count) : -1;
                var t = i < 0 ? null : Things[i];
                Made With(Thing? now) => this with { Things = [.. Things.Where((_, j) => j != i), .. now is null ? Array.Empty<Thing>() : [now]] };
                Made In(Thing now) => this with { Things = [.. Things.Select((x, j) => j == i ? now : x)] };
                var next = Things.Select(x => x.Id).Where(id => id < 100).DefaultIfEmpty(-1).Max() + 1;
                bool Fits(Way at) => Disc ? new Way(at.X, at.Y, 0).Length < (Size.X / 2) - 4 : Math.Abs(at.X) < (Size.X / 2) - 4 && Math.Abs(at.Y) < (Size.Y / 2) - 4;
                switch (r.Next(Round is null ? 17 : 25))
                {
                    case 0 or 1 when t?.Kind == "hole":
                        var at = t.At + new Way(Pick(r, -8, 8, 1), Pick(r, -5, 5, 1), 0);
                        if (at == t.At || !Fits(at))
                        {
                            continue;
                        }

                        return (In(t with { At = at }), "hole moved");
                    case 2 when t?.Kind == "hole":
                        return (In(t with { Size = new(t.Size.X + One(r, -1, 1, 2), 0, 0) }), "hole resized");
                    case 3 when t is not null:
                        return (With(null), $"{t.Kind} deleted");
                    case 4:
                        var put = new Way(Pick(r, (-Size.X / 2) + 6, (Size.X / 2) - 6, 1), Pick(r, (-Size.Y / 2) + 6, (Size.Y / 2) - 6, 1), 0);
                        if (!Fits(put))
                        {
                            continue;
                        }

                        return (this with { Things = [.. Things, new(next, "hole", put, new(One(r, 4, 5, 6), 0, 0))] }, "hole added");
                    case 5:
                        var by = Disc ? 5 : One(r, -4, 4, 6, 12);
                        return (this with { Size = new(Size.X + by, Disc ? Size.Y + by : Size.Y, Size.Z) }, "longer");
                    case 6 when !Disc:
                        return (this with { Size = Size with { Y = Size.Y + One(r, -2, 4, 6) } }, "wider");
                    case 7:
                        return (this with { Size = Size with { Z = Size.Z + One(r, -1, 2, 3) } }, "thicker");
                    case 8 when !Disc && !Rounded:
                        return (this with { Rounded = true }, "rounded");
                    case 9:
                        var kind = One(r, "boss", "pocket");
                        return (this with { Things = [.. Things, new(next, kind, new(Pick(r, -Size.X / 4, Size.X / 4, 1), Pick(r, -Size.Y / 4, Size.Y / 4, 1), One(r, 1, -1) * Size.Z / 2), new(8, 8, 6))] }, $"{kind} added");
                    case 10 or 11:
                        return (Turned("turn", "Z", One(r, 5, 10, 20, 30, 45, 60, 90, 90, 120, 180, 180, -90, 0.5, 2)), "turned");
                    case 12:
                        return (Turned("turn", One(r, "X", "Y"), One(r, 180, 180, 180, 90, 45)), "turned over");
                    case 13:
                        return (Turned("mirror", One(r, "XZ", "YZ", "XY"), 0), "mirrored");
                    case 17 or 18 or 19 when Round is { Count: > 1 } ring: // by less than half the way to its next: further, it is as near another
                        return (this with { Round = ring with { From = ring.From + (One(r, 0.2, 0.35, 0.45, -0.3, -0.45) * 360 / ring.Count) } }, "ring begun elsewhere");
                    case 20 when Round is { } ring:
                        return (this with { Round = ring with { Radius = ring.Radius + One(r, -4, -2, 2) } }, "ring made wider or narrower");
                    case 21 or 22 when Round is { } ring:
                        return (this with { Round = ring with { Count = Math.Max(1, ring.Count + One(r, -1, 1, 2)) } }, "ring of another count");
                    case 23 when Round is { } ring:
                        return (this with { Round = ring with { Across = ring.Across + 1 } }, "ring's holes resized");
                    case 24 when Round is { Pattern: false } ring:
                        return (this with { Round = null, Things = [.. Things, .. ring.Holes.Select((h, k) => k == 0 ? h with { At = h.At + new Way(One(r, -2, 2), 1, 0) } : h)] }, "ring's first hole moved");
                    case 14:
                        return (Turned("move", "", 0, new(Pick(r, -30, 30, 1), Pick(r, -30, 30, 1), Pick(r, -30, 30, 1))), "moved");
                }
            }
        }
    }
}
