using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// How a sketch follows its model edges when the model changes (owner's decision, D11 and C20): <b>geometry keeps its side
/// of a model edge.</b> What was on one side of a model edge when the sketch was last drawn is on that side after any
/// change to the model. A distance from a point to a line has no side, and the solve starts from the drawing, so an edge
/// that moved past where the geometry was drawn would take the geometry to its other side, outside the part, without a
/// word. So:
/// <list type="number">
/// <item>The solve starts from the drawing <b>moved with its model edges</b> (<see cref="Carry"/>): each model edge's
/// displacement since the sketch was last drawn is known from where its node stored it then and where it is now, and the
/// geometry held to it is carried along.</item>
/// <item>After the solve, the <b>side</b> of every point that a constraint or dimension relates to a model edge's line is
/// checked against the stored drawing (<see cref="Sides"/>). If one has changed, the solve is tried once more from a
/// drawing with that geometry put back on its side (<see cref="PutBack"/>); if it still can't keep it, the sketch warns,
/// naming the geometry and the edge, never silence.</item>
/// </list>
/// </summary>
/// <remarks>
/// <para>
/// <b>How a piece of geometry held to several edges is carried</b>, where they moved differently: by the one translation
/// that best fits what each hold asks of it, in least squares. A hold by one of an edge's points (<c>edge1.start</c>, a rim's
/// centre) asks the geometry to move as that point moved, both ways; a hold to a line (a distance, a tangent) asks only that
/// it keep its distance across the line, so it says nothing along the line; a hold to a circle or an arc asks it to keep
/// its distance from the rim, about the centre. A hole held 10 mm from a plate's left and front edges moves as the left
/// edge moved across and as the front edge moved up and down, exactly; one held between two parallel edges that moved
/// apart goes to the middle of their moves, and the solve does the rest. A translation, not a turn: a plate turned in
/// the sketch's plane is left to the solve and the check of sides.
/// </para>
/// <para>
/// Geometry not held to a model edge itself, but joined by the maker's constraints to geometry that is (a rectangle one
/// of whose sides is 10 mm from an edge), is carried by the same fit over every hold in what it is joined to, so a shape
/// moves whole; one that a <c>fix</c> holds where it was drawn isn't carried at all, nor is what it is joined to, since
/// <c>fix</c> without a place holds a point where the drawing has it. A driven dimension holds nothing, so it carries
/// nothing; its points' sides are checked all the same.
/// </para>
/// <para>
/// Nothing is carried where nothing was stored (a model edge added and the sketch not drawn since, or one made by the
/// tools): the drawing is then the start, as it was.
/// </para>
/// </remarks>
internal static class ModelEdgeFollowing
{
    // How far from a line a point must be to be on a side of it: within this, it is on the line and has no side to keep.
    private const double OnTheLine = 1e-6;

    /// <summary>A point that has gone to the other side of a model edge's line: the geometry it is of, the model edge, and
    /// the move across the line, from where it is solved now, that would put it back where it was across it.</summary>
    public sealed record Lost(string Geometry, string Edge, double Dx, double Dy);

    private static string Head(string reference) => reference.Split('.')[0];

    private static Point2D P(VectorValue v) => new(v.X, v.Y);

    /// <summary>The model edges that can be followed: each that is where the model puts it now and was stored, as the same
    /// shape, when the sketch was last drawn.</summary>
    private static Dictionary<string, SketchInput.Item> Followed(IEnumerable<SketchInput.Item> items) =>
        items.Where(i => i.Kind == ModelEdges.Kind && i.Projected is { } now && i.Stored is { } then && now.Shape == then.Shape)
             .ToDictionary(i => i.Id, StringComparer.Ordinal);

    /// <summary>The maker's own geometry, by its id.</summary>
    private static Dictionary<string, SketchInput.Item> Drawn(IEnumerable<SketchInput.Item> items) =>
        items.Where(i => i.IsEntity && i.Kind != ModelEdges.Kind).ToDictionary(i => i.Id, StringComparer.Ordinal);

    /// <summary>The point of the maker's geometry a reference names, where the drawing has it: a point, a line's end, a
    /// circle's or arc's centre or end; the whole of a circle or an arc by its centre, and of a line by its middle.</summary>
    private static Point2D? DrawnPoint(SketchInput.Item entity, string reference, bool before)
    {
        var p = before ? entity.Drawn ?? entity.Points : entity.Points;
        var part = reference.Contains('.', StringComparison.Ordinal) ? reference[(reference.IndexOf('.', StringComparison.Ordinal) + 1)..] : null;
        return (entity.Kind, part) switch
        {
            ("point", null) => P(p[0]),
            ("line", "start") => P(p[0]),
            ("line", "end") => P(p[1]),
            ("line", null) => new Point2D((p[0].X + p[1].X) / 2, (p[0].Y + p[1].Y) / 2),
            ("circle", "center" or null) => P(p[0]),
            ("arc", "center" or null) => P(p[0]),
            ("arc", "start") => P(p[1]),
            ("arc", "end") => P(p[2]),
            _ => null,
        };
    }

    /// <summary>The same point where a solution put it.</summary>
    private static Point2D? SolvedPoint(SketchSolution solution, SketchInput.Item entity, string reference)
    {
        try
        {
            if (reference.Contains('.', StringComparison.Ordinal) || entity.Kind == "point")
            {
                return solution.Position(reference);
            }

            return solution.Entity(entity.Id) switch
            {
                SketchCircle c => c.Center,
                SketchArc a => a.Center,
                SketchLine l => new Point2D((l.Start.X + l.End.X) / 2, (l.Start.Y + l.End.Y) / 2),
                _ => null,
            };
        }
        catch (ArgumentException)
        {
            return null; // a point the solution hasn't got: nothing to check
        }
    }

    // A model edge's named point, then and now.
    private static (Point2D Then, Point2D Now)? EdgePoint(SketchInput.Item edge, string part)
    {
        var (then, now) = (edge.Stored!, edge.Projected!);
        int? at = (then.Shape, part) switch
        {
            ("line", "start") => 0,
            ("line", "end") => 1,
            ("circle" or "arc", "center") => 0,
            ("arc", "start") => 1,
            ("arc", "end") => 2,
            _ => null,
        };
        return at is { } i ? (then.Points[i], now.Points[i]) : null;
    }

    /// <summary>A line's direction, unit length.</summary>
    private static (double X, double Y) Along(Point2D a, Point2D b)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var length = Math.Sqrt(dx * dx + dy * dy);
        return length == 0 ? (1, 0) : (dx / length, dy / length);
    }

    /// <summary>A line now, turned to run as it ran then, so a side then and a side now are the same side of the same edge
    /// whatever the rule for its ends made of it.</summary>
    private static (Point2D A, (double X, double Y) U) LineNow(SketchInput.Item edge)
    {
        var (then, now) = (edge.Stored!, edge.Projected!);
        var u0 = Along(then.Points[0], then.Points[1]);
        var u1 = Along(now.Points[0], now.Points[1]);
        return (now.Points[0], u0.X * u1.X + u0.Y * u1.Y < 0 ? (-u1.X, -u1.Y) : u1);
    }

    // Which side of a line through a, along u, a point is: positive to the left (anticlockwise of u).
    private static double Side(Point2D a, (double X, double Y) u, Point2D p) => u.X * (p.Y - a.Y) - u.Y * (p.X - a.X);

    /// <summary>What a hold of a point (drawn at <paramref name="p"/>) to a model edge, by <paramref name="reference"/> (the
    /// edge, or one of its points), asks of the point's move: rows of (n, d), each asking n · move = d.</summary>
    private static IEnumerable<(double Nx, double Ny, double D)> Asks(SketchInput.Item edge, string reference, Point2D p)
    {
        var part = reference.Contains('.', StringComparison.Ordinal) ? reference[(reference.IndexOf('.', StringComparison.Ordinal) + 1)..] : null;
        var (then, now) = (edge.Stored!, edge.Projected!);
        if (part is not null)
        {
            if (EdgePoint(edge, part) is not var (a, b))
            {
                yield break;
            }

            yield return (1, 0, b.X - a.X);
            yield return (0, 1, b.Y - a.Y);
            yield break;
        }

        if (then.Shape == "line")
        {
            // Its distance across the line kept: the same distance from the line now, on the same side.
            var u0 = Along(then.Points[0], then.Points[1]);
            var across = Side(then.Points[0], u0, p);
            var (a1, u1) = LineNow(edge);
            var (nx, ny) = (-u1.Y, u1.X);
            yield return (nx, ny, nx * (a1.X - p.X) + ny * (a1.Y - p.Y) + across);
            yield break;
        }

        // A circle or an arc: as far from the rim as it was, in the same direction from the centre.
        var (c0, c1) = (then.Points[0], now.Points[0]);
        var (vx, vy) = (p.X - c0.X, p.Y - c0.Y);
        var rho = Math.Sqrt(vx * vx + vy * vy);
        var target = rho < OnTheLine ? c1 : new Point2D(c1.X + vx / rho * (rho + now.Radius - then.Radius), c1.Y + vy / rho * (rho + now.Radius - then.Radius));
        yield return (1, 0, target.X - p.X);
        yield return (0, 1, target.Y - p.Y);
    }

    /// <summary>The one move that best fits what the rows ask, in least squares; along a direction none of them says
    /// anything about, no move.</summary>
    private static (double X, double Y) Fit(IReadOnlyList<(double Nx, double Ny, double D)> rows)
    {
        double a = 0, b = 0, c = 0, bx = 0, by = 0;
        foreach (var (nx, ny, d) in rows)
        {
            (a, b, c, bx, by) = (a + nx * nx, b + nx * ny, c + ny * ny, bx + nx * d, by + ny * d);
        }

        var trace = a + c;
        if (trace < 1e-12)
        {
            return (0, 0);
        }

        var det = a * c - b * b;
        if (det > 1e-9 * trace * trace)
        {
            return ((c * bx - b * by) / det, (a * by - b * bx) / det);
        }

        // Every row asks along one direction (all the lines are parallel): move along it only.
        var (ux, uy) = a >= c ? (a, b) : (b, c);
        var length = Math.Sqrt(ux * ux + uy * uy);
        (ux, uy) = (ux / length, uy / length);
        var along = (ux * bx + uy * by) / trace;
        return (ux * along, uy * along);
    }

    // The constraints and dimensions that hold (all but a fix, and a dimension that only measures), and those that relate
    // geometry to an edge at all (the driven ones too), for the check of sides.
    private static bool Holds(SketchInput.Item item) =>
        !item.IsEntity && item.Kind != "fix" && !(Drawing.Dimensions.Contains(item.Kind) && item.Value is null && item.Key is null);

    /// <summary>
    /// The items with the maker's geometry moved with the model edges it is held to, as the solve's start (the type's
    /// remarks say how); as they were where no model edge can be followed.
    /// </summary>
    public static List<SketchInput.Item> Carry(List<SketchInput.Item> items)
    {
        var edges = Followed(items);
        if (edges.Count == 0)
        {
            return items;
        }

        var drawn = Drawn(items);
        var asks = drawn.Keys.ToDictionary(k => k, _ => new List<(double, double, double)>(), StringComparer.Ordinal);
        var joined = new Joined(drawn.Keys);
        var fixedHere = Fixed(items, drawn);
        foreach (var item in items.Where(i => !i.IsEntity))
        {
            var mine = item.References.Where(r => drawn.ContainsKey(Head(r))).ToList();
            for (var k = 1; k < mine.Count; k++)
            {
                joined.Join(Head(mine[0]), Head(mine[k]));
            }

            if (!Holds(item))
            {
                continue;
            }

            foreach (var held in item.References.Where(r => edges.ContainsKey(Head(r))))
            {
                foreach (var m in mine)
                {
                    if (DrawnPoint(drawn[Head(m)], m, before: true) is { } p)
                    {
                        asks[Head(m)].AddRange(Asks(edges[Head(held)], held, p));
                    }
                }
            }
        }

        var groups = drawn.Keys.GroupBy(joined.Of, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var moves = new Dictionary<string, (double X, double Y)>(StringComparer.Ordinal);
        foreach (var id in drawn.Keys)
        {
            var group = groups[joined.Of(id)];
            if (fixedHere.Contains(id))
            {
                continue;
            }

            if (asks[id].Count > 0)
            {
                moves[id] = Fit(asks[id]);
            }
            else if (!group.Any(fixedHere.Contains) && group.SelectMany(g => asks[g]).ToList() is { Count: > 0 } all)
            {
                moves[id] = Fit(all);
            }
        }

        return [.. items.Select(i => moves.TryGetValue(i.Id, out var move) && drawn.ContainsKey(i.Id) && (move.X != 0 || move.Y != 0) ? Moved(i, move) : i)];
    }

    // The maker's geometry a fix holds where the drawing has it (a fix with no place of its own).
    private static HashSet<string> Fixed(IEnumerable<SketchInput.Item> items, Dictionary<string, SketchInput.Item> drawn) =>
        items.Where(i => i.Kind == "fix" && i.At is null).SelectMany(i => i.References).Where(r => drawn.ContainsKey(Head(r))).Select(Head).ToHashSet(StringComparer.Ordinal);

    // An entity's points moved together: its shape and size unchanged.
    private static SketchInput.Item Moved(SketchInput.Item item, (double X, double Y) by) =>
        item with { Points = [.. item.Points.Select(p => new VectorValue(p.X + by.X, p.Y + by.Y, 0))] };

    /// <summary>
    /// Every point a constraint or dimension relates to a model edge's line that is now on the other side of it from
    /// where the stored drawing had it, by the line as it ran then: each once, by its geometry and edge.
    /// </summary>
    public static IReadOnlyList<Lost> Sides(IReadOnlyList<SketchInput.Item> items, SketchSolution solution)
    {
        var edges = Followed(items).Where(e => e.Value.Stored!.Shape == "line").ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal);
        if (edges.Count == 0)
        {
            return [];
        }

        var drawn = Drawn(items);
        var lost = new List<Lost>();
        foreach (var item in items.Where(i => !i.IsEntity))
        {
            foreach (var held in item.References.Where(r => !r.Contains('.', StringComparison.Ordinal) && edges.ContainsKey(r)))
            {
                var edge = edges[held];
                var then = edge.Stored!;
                var u0 = Along(then.Points[0], then.Points[1]);
                var (a1, u1) = LineNow(edge);
                foreach (var m in item.References.Where(r => drawn.ContainsKey(Head(r))))
                {
                    var entity = drawn[Head(m)];
                    if (DrawnPoint(entity, m, before: true) is not { } before || SolvedPoint(solution, entity, m) is not { } now)
                    {
                        continue;
                    }

                    var (sideThen, sideNow) = (Side(then.Points[0], u0, before), Side(a1, u1, now));
                    if (Math.Abs(sideThen) <= OnTheLine || Math.Abs(sideNow) <= OnTheLine || sideThen > 0 == sideNow > 0 ||
                        lost.Any(l => l.Geometry == entity.Id && l.Edge == held))
                    {
                        continue;
                    }

                    // Back across the line by twice its distance from it, as a mirror in the line would put it.
                    lost.Add(new Lost(entity.Id, held, 2 * sideNow * u1.Y, -2 * sideNow * u1.X));
                }
            }
        }

        return lost;
    }

    /// <summary>The items drawn where a solution put them, the geometry that went to the other side of an edge moved back
    /// across it: the start for one more try.</summary>
    public static List<SketchInput.Item> PutBack(IReadOnlyList<SketchInput.Item> items, SketchSolution solution, IReadOnlyList<Lost> lost)
    {
        static VectorValue V(Point2D p) => new(p.X, p.Y, 0);
        // What a fix holds where the drawing has it stays there: moved, the fix would hold it somewhere else.
        var drawn = Drawn(items);
        var held = Fixed(items, drawn);
        lost = [.. lost.Where(l => !held.Contains(l.Geometry))];
        return [.. items.Select(i =>
        {
            if (!i.IsEntity || i.Kind == ModelEdges.Kind)
            {
                return i;
            }

            var solved = solution.Entities.FirstOrDefault(e => e.Id == i.Id) switch
            {
                SketchPoint e => i with { Points = [V(e.Position)] },
                SketchLine e => i with { Points = [V(e.Start), V(e.End)] },
                SketchCircle e => i with { Points = [V(e.Center)] },
                SketchArc e => i with { Points = [V(e.Center), V(e.Start), V(e.End)] },
                _ => i,
            };
            return lost.FirstOrDefault(l => l.Geometry == i.Id) is { } back ? Moved(solved, (back.Dx, back.Dy)) : solved;
        })];
    }

    /// <summary>The warning for a side that couldn't be kept, on the sketch.</summary>
    public static Notice Warning(Lost lost) =>
        new(ModelEdges.SideChanged, $"{lost.Geometry} is now on the other side of {lost.Edge} from where it was drawn: the model has changed, and the " +
                                    $"sketch couldn't keep {lost.Geometry} on its side.")
        {
            Try = $"Look at {lost.Geometry}: if it should be on the side it was, hold it there (a dimension from another edge, or drag it back), or " +
                  "change the model so it fits.",
            Where = [Explain.Sketch(lost.Geometry), Explain.Sketch(lost.Edge)],
        };

    // The maker's geometry joined by constraints into groups that move together, by a representative of each.
    private sealed class Joined(IEnumerable<string> ids)
    {
        private readonly Dictionary<string, string> _parent = ids.ToDictionary(i => i, i => i, StringComparer.Ordinal);

        public string Of(string id)
        {
            while (_parent[id] != id)
            {
                (_parent[id], id) = (_parent[_parent[id]], _parent[id]);
            }

            return id;
        }

        public void Join(string a, string b)
        {
            var (x, y) = (Of(a), Of(b));
            if (x != y)
            {
                // The one first in the ordinal order leads, so the same drawing groups the same way every time.
                (x, y) = string.CompareOrdinal(x, y) < 0 ? (x, y) : (y, x);
                _parent[y] = x;
            }
        }
    }
}
