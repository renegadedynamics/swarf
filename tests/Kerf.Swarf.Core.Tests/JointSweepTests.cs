using System.Globalization;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.Asm;
using static Kerf.Swarf.Core.Tests.Jointed;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Random trees of joints of every kind, each part's place held to sums of the test's own (<see cref="M"/>): values, free ones, limits, offsets,
/// turns, both ways round, a joint walked from either end, shapes turned and mirrored as they are drawn, several fixed parts, two assemblies of
/// the same shapes, the nodes in any order, and joints, frames and parts suppressed. A tree that can't be placed must be refused, and nothing else may be.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(54, "Random trees of joints, each placed again by the test's own sums, and as compiled C#: 54 s a case, 2 min 9 s in all on a loaded machine (25 December 2026).")]
public sealed class JointSweepTests(ITestOutputHelper output)
{
    // A shape and where each of its picks is, worked out by hand: a block off its own middle, so nothing about it is where another of its places is.
    private sealed record Drawn(Node[] Nodes, Node Shape, M How, bool Mirrored);

    private const double L = 24, W = 14, H = 6, Dx = 7, Dy = -3, Dz = 2;

    private static readonly Drawn[] Shapes = [.. new[] { M.Identity, M.Turn('z', 25), M.Turn('x', 180) }.Select((how, k) => Draw(how, k, false)), Draw(M.Identity, 3, true)];

    private static Drawn Draw(M how, int k, bool mirrored)
    {
        var body = Node("part.box", ("length", Mm(L)), ("width", Mm(W)), ("height", Mm(H))) with { Id = new($"body-{k}") };
        var there = Node("op.move", ("shape", Ref(body)), ("by", Vector(Dx, Dy, Dz))) with { Id = new($"there-{k}") };
        List<Node> nodes = [body, there];
        if (mirrored)
        {
            nodes.Add(Node("op.mirror", ("shape", Ref(there)), ("plane", PlaneOf("YZ")), ("result", Choice("new"))) with { Id = new($"mirrored-{k}") });
        }
        else if (k > 0)
        {
            nodes.Add(Node("op.rotate", ("shape", Ref(there)), ("axis", AxisOf(k == 1 ? "Z" : "X")), ("angle", Deg(k == 1 ? 25 : 180))) with { Id = new($"turned-{k}") });
        }

        return new([.. nodes], nodes[^1], how, mirrored);
    }

    // A place on a shape as it is drawn: the face looking most the way of an axis, whichever that is of the block as it was made.
    private static (Node Frame, M Where, bool Out) Pick(Random r, string name, Node part, Drawn shape, int k)
    {
        var up = r.Next(2) == 0;
        // The block's own top is the shape's top, but where it was turned right over.
        var over = k == 2;
        var x = shape.Mirrored ? -Dx : Dx;
        var middle = shape.How.At([x, Dy, up != over ? Dz + H : Dz]);
        double[] z = [0, 0, up ? 1 : -1];
        var zero = r.Next(2) == 0 ? "x" : "y";
        // A kept way may point into the solid.
        var points = r.Next(3) switch { 0 => "plus-z", 1 => "minus-z", _ => "out" };
        z = points switch { "plus-z" => [0, 0, 1], "minus-z" => [0, 0, -1], _ => z };
        var where = M.Frame(middle, zero == "x" ? [1, 0, 0] : [0, 1, 0], z);
        List<(string, Argument)> more = [];
        if (r.Next(3) == 0)
        {
            var (ox, oy, oz, turn) = (Any(r, 9), Any(r, 9), Any(r, 9), Any(r, 200));
            more.AddRange([("offset", Vector(ox, oy, oz)), ("turn", Deg(turn))]);
            where = where * M.Move(ox, oy, oz) * M.Turn('z', turn);
        }

        return (Frame(name, part, up ? Top : Bottom, points, zero, [.. more]), where, points == "out");
    }

    private static double Any(Random r, double most) => r.Next(8) switch { 0 => 0, 1 => most, 2 => -most, _ => Math.Round((r.NextDouble() * 2 - 1) * most, 3) };

    private static readonly string[] Kinds = ["rigid", "revolute", "slider", "cylindrical", "planar", "ball"];

    // A joint's node, and where it puts the one frame in the other.
    private static (Node Joint, M Between) Join(Random r, string name, Node move, Node against, Node number, double numbered)
    {
        var type = Kinds[r.Next(Kinds.Length)];
        List<(string, Argument)> more = [];
        double Value(string input, bool turns)
        {
            Argument Of(double x) => turns ? Deg(x) : Mm(x);
            var most = turns ? 400 : 30;
            switch (r.Next(6))
            {
                case 0: // free, at nought or the nearest limit
                {
                    if (input.StartsWith("turn-", StringComparison.Ordinal) || r.Next(2) == 0)
                    {
                        return 0;
                    }

                    var least = r.Next(2) == 0;
                    var limit = Math.Abs(Any(r, most)) + 1;
                    more.Add(($"{input}-{(least ? "least" : "most")}", Of(least ? limit : -limit)));
                    return least ? limit : -limit;
                }

                case 1: // free, shown somewhere
                {
                    var at = Any(r, most);
                    more.Add(($"{input}-shown", Of(at)));
                    return at;
                }

                case 2 when turns: // an expression of a number in the assembly
                    more.Add((input, new Call("math.multiply", 1, Graphs.Node.Args(("a", Ref(number)), ("b", Plain(-3))))));
                    return numbered * -3;
                default:
                {
                    var given = Any(r, most);
                    more.Add((input, Of(given)));
                    if (!input.StartsWith("turn-", StringComparison.Ordinal) && r.Next(2) == 0)
                    {
                        more.AddRange([($"{input}-least", Of(given - r.Next(3))), ($"{input}-most", Of(given + r.Next(3)))]);
                    }

                    return given;
                }
            }
        }

        var motion = type switch
        {
            "revolute" => M.Turn('z', Value("angle", true)),
            "slider" => M.Move(0, 0, Value("along", false)),
            "cylindrical" => M.Move(0, 0, Value("along", false)) * M.Turn('z', Value("angle", true)),
            "planar" => M.Move(Value("across-x", false), Value("across-y", false), 0) * M.Turn('z', Value("angle", true)),
            // About ways that stay where they are, X first: so X is the innermost.
            "ball" => (Value("turn-x", true), Value("turn-y", true), Value("turn-z", true)) is var (x, y, z) ? M.Turn('z', z) * M.Turn('y', y) * M.Turn('x', x) : default,
            _ => M.Identity,
        };
        var hold = M.Identity;
        var turn = 0.0;
        if (r.Next(3) == 0)
        {
            var (ox, oy, oz) = (Any(r, 9), Any(r, 9), Any(r, 9));
            turn = Any(r, 200);
            hold = M.Move(ox, oy, oz);
            more.AddRange([("offset", Vector(ox, oy, oz)), ("turn", Deg(turn))]);
        }

        var facing = r.Next(3) switch { 0 => (bool?)null, 1 => true, _ => false };
        if (facing is { } said)
        {
            more.Add(("ways", Choice(said ? "facing" : "same")));
        }

        return (Joint(name, type, move, against, [.. more]), hold * motion * M.Turn('z', turn) * (facing != false ? M.Turn('x', 180) : M.Identity));
    }

    private sealed record Tree(Node Assembly, IReadOnlyDictionary<NodeId, M?> Places, bool Refused);

    // An assembly of a random tree, and where each part should be: null for one that is off.
    private static Tree Grow(Random r, string name, bool breaks)
    {
        var count = r.Next(2, 8);
        var fixedOnes = r.Next(1, 3);
        var number = Node("value.number", ("kind", Choice("angle")), ("value", Deg(17.5))).Named("open");
        var parts = new List<Node>();
        var shapes = new List<int>();
        var frames = new List<Node>();
        var joints = new List<(Node Joint, int Child, int Parent, NodeId[] Frames)>();
        var places = new List<M>();
        for (var i = 0; i < count; i++)
        {
            var k = r.Next(Shapes.Length);
            shapes.Add(k);
            var called = i % 3 == 2 ? null : $"part {(char)('a' + i)}"; // some with no name
            if (i < fixedOnes)
            {
                var (x, y, z, axis, angle) = (Any(r, 50), Any(r, 50), Any(r, 50), "XYZ"[r.Next(3)], Any(r, 200));
                parts.Add(Part(called, Ref(Shapes[k].Shape), At(x, y, z), About(axis.ToString()), Turn(angle)));
                places.Add(M.Move(x, y, z) * M.Turn(char.ToLowerInvariant(axis), angle));
                continue;
            }

            // Its own offset and angle, kept from before it was joined, mean nothing.
            parts.Add(Part(called, Ref(Shapes[k].Shape), r.Next(2) == 0 ? [ByJoints] : [ByJoints, At(99, 98, 97), Turn(33)]));
            var parent = r.Next(i);
            var (mine, at, _) = Pick(r, $"f{i}", parts[i], Shapes[k], k);
            var (its, there, _) = Pick(r, $"g{i}", parts[parent], Shapes[shapes[parent]], shapes[parent]);
            frames.AddRange([mine, its]);
            // The part nearer the fixed one may be the one the joint says moves: what it says is the same, walked the other way.
            var backwards = r.Next(3) == 0;
            var (joint, between) = backwards ? Join(r, $"j{i}", its, mine, number, 17.5) : Join(r, $"j{i}", mine, its, number, 17.5);
            joints.Add((joint, i, parent, [mine.Id, its.Id]));
            places.Add(backwards ? places[parent] * there * between.Inverse() * at.Inverse() : places[parent] * there * between * at.Inverse());
        }

        var off = new HashSet<int>();
        var cut = new HashSet<int>();
        if (breaks)
        {
            // One thing suppressed: a part, a frame or a joint.
            var which = r.Next(3);
            if (which == 0)
            {
                var i = r.Next(count);
                off.Add(i);
                parts[i] = parts[i] with { Suppressed = true };
                cut.UnionWith(joints.Where(j => j.Child == i || j.Parent == i).Select(j => j.Child));
            }
            else if (joints.Count > 0)
            {
                var at = r.Next(joints.Count);
                cut.Add(joints[at].Child);
                if (which == 1)
                {
                    var id = joints[at].Frames[r.Next(2)];
                    var f = frames.FindIndex(n => n.Id == id);
                    frames[f] = frames[f] with { Suppressed = true };
                }
                else
                {
                    joints[at] = joints[at] with { Joint = joints[at].Joint with { Suppressed = true } };
                }
            }
        }

        // Any part on, by joints, that no way back to a fixed one that is on.
        bool Held(int i) => !off.Contains(i) && (i < fixedOnes || !cut.Contains(i) && Held(joints.First(j => j.Child == i).Parent));
        var refused = Enumerable.Range(0, count).Any(i => !off.Contains(i) && !Held(i));
        Node[] Shuffled(IEnumerable<Node> nodes) => [.. nodes.OrderBy(_ => r.Next())];
        return new(Assembly(name, [number, .. Shuffled(parts), .. Shuffled(frames), .. Shuffled(joints.Select(j => j.Joint))]),
            Enumerable.Range(0, count).ToDictionary(i => parts[i].Id, i => off.Contains(i) ? (M?)null : places[i]), refused);
    }

    private static Graph Of(params Tree[] trees) => Linked([.. Shapes.SelectMany(s => s.Nodes), .. trees.Select(t => t.Assembly)]);

    [Fact]
    public async Task Every_part_of_every_tree_is_where_sums_of_the_tests_own_put_it()
    {
        var evaluator = new Evaluator();
        var (trees, placed, refusals, worst) = (0, 0, 0, 0.0);
        var wrong = new List<string>();
        for (var seed = 0; seed < 1500 && wrong.Count < 10; seed++)
        {
            var r = new Random(seed);
            // Two assemblies of the same shapes: neither may touch the other.
            Tree[] both = [Grow(r, "one", seed % 4 == 3), Grow(r, "two", seed % 8 == 7)];
            var results = await evaluator.Evaluate(Of(both), TestContext.Current.CancellationToken);
            foreach (var tree in both)
            {
                trees++;
                var whole = results[tree.Assembly.Id];
                if (tree.Refused || whole is ErrorValue)
                {
                    refusals++;
                    if (whole is not ErrorValue { Code: Joints.NotHeld } error || !tree.Refused)
                    {
                        wrong.Add($"{seed} {tree.Assembly.Name}: {(tree.Refused ? "should be refused" : "refused")}: {(whole as ErrorValue)?.Message ?? whole.Summary}");
                    }

                    // Nothing by joints is shown anywhere.
                    if (tree.Assembly.Blocks[0].Nodes.Any(n => results[n.Id] is PlacedValue { ByJoints: true }))
                    {
                        wrong.Add($"{seed} {tree.Assembly.Name}: a part is placed though its joints were refused");
                    }

                    continue;
                }

                foreach (var (id, expected) in tree.Places)
                {
                    if (expected is not { } where)
                    {
                        continue;
                    }

                    var part = (PlacedValue)results[id];
                    placed++;
                    // Where it is said to be, and where its corners are.
                    var out_ = Math.Max(where.Off(part.Place.Frame), ((PartValue)part.Shape).Part.Vertices().Zip(((PartValue)part.Placed).Part.Vertices(), (a, b) =>
                        where.At([a.Point.X, a.Point.Y, a.Point.Z]) is var p ? Math.Max(Math.Abs(p[0] - b.Point.X), Math.Max(Math.Abs(p[1] - b.Point.Y), Math.Abs(p[2] - b.Point.Z))) : 0).Max());
                    worst = Math.Max(worst, out_);
                    if (out_ > 1e-8)
                    {
                        wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{seed} {tree.Assembly.Name}: a part is {out_} out"));
                    }
                }
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{trees} trees, {placed} parts placed, {refusals} refused, the worst {worst:E2} mm out"));
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.True(placed > 8000 && refusals > 100);
    }

    [Fact]
    public async Task The_exported_code_places_them_the_same_and_refuses_the_same()
    {
        var graphs = Enumerable.Range(0, 60).Select(seed => Of(Grow(new Random(seed + 5000), "one", seed % 3 == 2))).ToList();
        var results = new List<IReadOnlyDictionary<NodeId, Value>>();
        foreach (var graph in graphs)
        {
            results.Add(await Run(graph));
        }

        var built = ExportSweep.Build([.. graphs.Select((g, i) => CSharpExport.Export(g, results: results[i]))]);
        var wrong = graphs.Select((g, i) => ExportSweep.Same(ExportSweep.Expected(g, results[i]), built[i], out var why) ? null : $"{i}: {why}").OfType<string>().ToList();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.Contains(results, r => r.Values.Any(v => v is ErrorValue { Code: Joints.NotHeld }));
    }

    /// <summary>What is kept from an edit to the next: the same evaluator over a run of edits, each undone or gone on from, gives what a new one does.</summary>
    [Fact]
    public async Task After_any_run_of_edits_undone_and_redone_each_part_is_where_a_fresh_look_puts_it()
    {
        var token = TestContext.Current.CancellationToken;
        var (compared, failed) = (0, 0);
        for (var seed = 0; seed < 60; seed++)
        {
            var r = new Random(seed + 9000);
            var kept = new Evaluator();
            var history = new List<Graph> { Of(Grow(r, "one", false)) };
            var at = 0;
            for (var edit = 0; edit < 14; edit++)
            {
                switch (r.Next(4))
                {
                    case 0 when at > 0:
                        at--;
                        break;
                    case 1 when at + 1 < history.Count:
                        at++;
                        break;
                    default:
                        history.RemoveRange(at + 1, history.Count - at - 1);
                        history.Add(Edited(r, history[at]));
                        at++;
                        break;
                }

                var (now, fresh) = (await kept.Evaluate(history[at], token), await new Evaluator().Evaluate(history[at], token));
                foreach (var node in history[at].Nodes[^1].Blocks[0].Nodes)
                {
                    var (a, b) = (now[node.Id], fresh[node.Id]);
                    Assert.Equal(b.GetType(), a.GetType());
                    if (a is PlacedValue one && b is PlacedValue other)
                    {
                        compared++;
                        Assert.Equal(other.Place.Frame, one.Place.Frame);
                        Assert.Equal(other.By, one.By);
                        Assert.Equal(((PartValue)other.Placed).Part.Vertices().Select(v => v.Point), ((PartValue)one.Placed).Part.Vertices().Select(v => v.Point));
                    }
                    else if (a is ErrorValue wrong && b is ErrorValue also)
                    {
                        failed++;
                        Assert.Equal((also.Code, also.Message), (wrong.Code, wrong.Message));
                    }
                }

                Assert.Equal(fresh[history[at].Nodes[^1].Id].Summary, now[history[at].Nodes[^1].Id].Summary);
            }
        }

        output.WriteLine($"{compared} places compared, {failed} failures the same");
        Assert.True(compared > 1500 && failed > 50);
    }

    // One thing changed as a maker would: a value, a kind, what is suppressed, how a part is placed, where a fixed one is.
    private static Graph Edited(Random r, Graph graph)
    {
        var block = graph.Nodes[^1].Blocks[0].Nodes;
        var node = block[r.Next(block.Count)];
        return graph.Replace(node.Operation switch
        {
            Flow.Joint => r.Next(5) switch
            {
                0 => node.WithArgument("type", Choice(Kinds[r.Next(Kinds.Length)])),
                1 => node with { Suppressed = !node.Suppressed },
                2 => node.WithArgument("ways", Choice(r.Next(2) == 0 ? "same" : "facing")),
                3 => node.WithArgument("angle", Deg(Any(r, 90))),
                _ => node.WithArgument("offset", Vector(Any(r, 5), Any(r, 5), Any(r, 5))),
            },
            Flow.Part => r.Next(4) switch
            {
                0 => node with { Suppressed = !node.Suppressed },
                1 => node.WithArgument("placed-by", Choice(r.Next(2) == 0 ? "joints" : "offset")),
                2 => node.WithArgument("shape", Ref(Shapes[r.Next(Shapes.Length)].Shape)),
                _ => node.WithArgument("offset", Vector(Any(r, 5), Any(r, 5), Any(r, 5))),
            },
            Flow.JointFrame => r.Next(3) == 0 ? node with { Suppressed = !node.Suppressed } : node.WithArgument("turn", Deg(Any(r, 90))),
            _ => node.WithArgument("value", Deg(Any(r, 90))),
        });
    }

    [Fact]
    public void A_joint_made_where_the_parts_are_leaves_them_there()
    {
        var r = new Random(7);
        var worst = 0.0;
        for (var n = 0; n < 6000; n++)
        {
            var type = Kinds[n % Kinds.Length];
            double[] Way() => [r.NextDouble() - 0.5, r.NextDouble() - 0.5, r.NextDouble() - 0.5];
            double[] Unit(double[] v) => Math.Sqrt(v.Sum(a => a * a)) is var l ? [.. v.Select(a => a / l)] : v;
            var x = Unit(Way());
            var way = Way();
            var z = Unit([x[1] * way[2] - x[2] * way[1], x[2] * way[0] - x[0] * way[2], x[0] * way[1] - x[1] * way[0]]);
            var against = M.Frame([Any(r, 50), Any(r, 50), Any(r, 50)], x, z);
            // Somewhere the kind can hold; a ball any way at all, straight up and down among them.
            var motion = type switch
            {
                "rigid" => M.Move(Any(r, 20), Any(r, 20), Any(r, 20)) * M.Turn('z', Any(r, 180)),
                "revolute" => M.Move(0, 0, Any(r, 20)) * M.Turn('z', Any(r, 180)),
                "slider" => M.Move(Any(r, 20), Any(r, 20), Any(r, 20)) * M.Turn('z', Any(r, 180)),
                "cylindrical" => M.Move(0, 0, Any(r, 20)) * M.Turn('z', Any(r, 180)),
                "planar" => M.Move(Any(r, 20), Any(r, 20), Any(r, 20)) * M.Turn('z', Any(r, 180)),
                _ => M.Turn('z', Any(r, 180)) * M.Turn('y', Any(r, 90)) * M.Turn('x', Any(r, 180)),
            };
            var move = against * motion * (r.Next(2) == 0 ? M.Turn('x', 180) : M.Identity);
            static Kerf.Geometry.Frame3D F(M m) => new(new(m.O[0], m.O[1], m.O[2]), new(m.Z[0], m.Z[1], m.Z[2]), new(m.X[0], m.X[1], m.X[2]));
            var built = Joints.AsBuilt(type, F(move), F(against));
            var world = Kerf.Topology.Placement.Identity;
            var put = world * Joints.Between(F(M.Identity), F(against), built.Facing, built.Offset, built.Turn, built.Moved, built.Turned);
            worst = Math.Max(worst, move.Off(put.Frame));
        }

        output.WriteLine($"the worst {worst:E2}");
        Assert.InRange(worst, 0, 1e-7);
    }

    [Theory]
    [InlineData("revolute", 0.5, 0, "0.5 mm apart")]
    [InlineData("cylindrical", 0.5, 0, "0.5 mm apart")]
    [InlineData("ball", 0.5, 0, "0.5 mm apart")]
    [InlineData("rigid", 0, 3, "3° out")]
    [InlineData("slider", 0, 3, "3° out")]
    [InlineData("planar", 0, 3, "3° out")]
    public void What_a_kind_cant_hold_where_the_parts_are_is_refused_with_its_size(string type, double across, double tipped, string says)
    {
        var c = Math.Cos(tipped / 180 * Math.PI);
        var s = Math.Sin(tipped / 180 * Math.PI);
        var refused = Assert.Throws<Refused>(() => Joints.AsBuilt(type, new(new(across, 0, 0), new(0, -s, c), new(1, 0, 0)), new(new(0, 0, 0), new(0, 0, 1), new(1, 0, 0))));
        Assert.Contains(says, refused.Said);
        Assert.NotEmpty(refused.Try);
    }
}
