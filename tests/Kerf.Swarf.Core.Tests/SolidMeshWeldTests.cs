using Kerf.Swarf.Core.Export;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The weld's sets of points against the plainest weld there is (every pair compared), on clusters of nodes laid across
/// the grid's cell sides and corners, a bound exactly apart and a hair over, at the origin and a million millimetres off,
/// in several orders; and its work on a crowded point counted. From the review of 23 November 2026, whose comparison
/// found a pair within the bound that the grid missed, depending on the order the nodes came in.
/// </summary>
public sealed class SolidMeshWeldTests
{
    // Each node's set, named by its lowest node: two maps of the same sets give the same names.
    private static int[] Sets(int[] map)
    {
        var first = new Dictionary<int, int>();
        var named = new int[map.Length];
        for (var i = 0; i < map.Length; i++)
        {
            named[i] = first.TryGetValue(map[i], out var f) ? f : first[map[i]] = i;
        }

        return named;
    }

    // Every pair compared: one where single precision agrees, or within the bound along each axis in double precision.
    private static int[] Plainest(float[] single, double[] exact, double bound)
    {
        var n = single.Length / 3;
        var parent = Enumerable.Range(0, n).ToArray();
        int Find(int i)
        {
            while (parent[i] != i)
            {
                i = parent[i] = parent[parent[i]];
            }

            return i;
        }

        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < i; j++)
            {
                var same = single[3 * i] + 0f == single[3 * j] + 0f && single[3 * i + 1] + 0f == single[3 * j + 1] + 0f && single[3 * i + 2] + 0f == single[3 * j + 2] + 0f;
                var apart = Math.Max(Math.Abs(exact[3 * i] - exact[3 * j]), Math.Max(Math.Abs(exact[3 * i + 1] - exact[3 * j + 1]), Math.Abs(exact[3 * i + 2] - exact[3 * j + 2])));
                if (same || apart <= bound)
                {
                    var (a, b) = (Find(i), Find(j));
                    if (a != b)
                    {
                        parent[Math.Max(a, b)] = Math.Min(a, b);
                    }
                }
            }
        }

        return [.. Enumerable.Range(0, n).Select(Find)];
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_weld_makes_the_sets_every_pair_compared_makes_in_any_order(bool steps)
    {
        // A fixed seed: the same nodes every run.
        var random = new Random(12345);
        foreach (var scale in new[] { 1.0, 1000.0, 1e6 })
        {
            for (var trial = 0; trial < 40; trial++)
            {
                var bound = Math.Max(SolidMesh.Share * scale, SolidMesh.Least);
                var size = 64 * bound;
                var exact = new List<double> { scale, 0, 0 }; // the far node sets the size
                for (var cluster = 0; cluster < 60; cluster++)
                {
                    int[] corner = [random.Next(-3, 4), random.Next(-3, 4), random.Next(-3, 4)];
                    var shift = random.Next(3) == 0 ? scale * 0.3 : 0;
                    for (var member = random.Next(1, 9); member > 0; member--)
                    {
                        for (var axis = 0; axis < 3; axis++)
                        {
                            var at = Math.Floor((axis == 0 ? shift : 0) / size) * size + corner[axis] * size;
                            var off = random.Next(6) == 0 ? 0
                                : random.Next(10) == 0 ? (random.Next(2) == 0 ? bound : -bound)
                                : (random.NextDouble() * 2 - 1) * 1.3 * bound;
                            if (steps)
                            {
                                off = random.Next(-4, 5) * 0.3 * bound;
                            }

                            var v = at + off;
                            exact.Add(v == 0 && random.Next(2) == 0 ? -0.0 : v);
                        }
                    }
                }

                double[] e = [.. exact];
                float[] s = [.. e.Select(v => (float)v)];
                var weld = SolidMesh.Weld(s, e);
                Assert.Equal(bound, weld.Bound);
                Assert.Equal(Sets(Plainest(s, e, bound)), Sets(weld.Map));

                // The same nodes in another order make the same sets.
                var n = s.Length / 3;
                int[] order = [.. Enumerable.Range(0, n).OrderBy(_ => random.Next())];
                double[] se = [.. order.SelectMany(i => new[] { e[3 * i], e[3 * i + 1], e[3 * i + 2] })];
                var shuffled = SolidMesh.Weld([.. se.Select(v => (float)v)], se);
                for (var a = 0; a < n; a++)
                {
                    for (var b = 0; b < a; b++)
                    {
                        Assert.Equal(weld.Map[order[a]] == weld.Map[order[b]], shuffled.Map[a] == shuffled.Map[b]);
                    }
                }
            }
        }
    }

    [Fact]
    public void A_crowded_point_is_compared_once_not_once_a_pair()
    {
        // Forty thousand nodes at one point (as many faces meeting at one vertex give): compared with the one point once
        // each, not with each other, so the work grows as the count, not its square.
        const int count = 40_000;
        var exact = new double[3 * count];
        Array.Fill(exact, 5.0);
        exact[0] = 100;
        var weld = SolidMesh.Weld([.. exact.Select(v => (float)v)], exact);
        Assert.Equal(2, weld.Positions.Length / 3);
        Assert.InRange(weld.Compared, 0, 4L * count);
    }

    [Fact]
    public void A_run_of_nodes_each_within_the_bound_of_the_next_is_one_point_and_Kerf_never_makes_one()
    {
        // Forty nodes 0.9 of the bound apart in a row join as one point, though the ends are 35 bounds apart: points are
        // connected sets. Harmless at Kerf's spacing: Kerf takes points nearer than 1e-7 mm as one itself, and the bound is
        // 1e-9 mm on a part a metre long.
        var exact = new List<double> { 1000, 0, 0 };
        for (var i = 0; i < 40; i++)
        {
            exact.AddRange([1e-3 + i * 0.9e-9, 0, 0]);
        }

        double[] e = [.. exact];
        var weld = SolidMesh.Weld([.. e.Select(v => (float)v)], e);
        Assert.Equal(1e-9, weld.Bound);
        Assert.Single(weld.Map.Skip(1).Distinct());
    }
}
