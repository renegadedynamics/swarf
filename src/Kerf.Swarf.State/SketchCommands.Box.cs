using Kerf.Geometry;
using Kerf.Sketching;
using Kerf.Swarf.Core.Sketching;

namespace Kerf.Swarf.State;

public static partial class SketchCommands
{
    /// <summary>
    /// The sketch's lines, curves and points a box on screen catches (sketch mode's left drag with the Select tool; Keys
    /// 3): dragged left to right (<paramref name="inside"/>), what is wholly inside it; right to left, what it crosses or
    /// is inside. Each entity is judged by its run of points as drawn (<c>SketchGeometry.Path</c>), a point by where it
    /// is; one with any part behind the eye (<paramref name="onScreen"/> null) is never wholly inside. In the drawing's
    /// order, so what a box selects is always the same.
    /// </summary>
    /// <param name="onScreen">Where a point of the sketch's own XY falls on screen, in pixels, or null behind the eye.</param>
    /// <param name="box">The box: its smaller and larger corners, in pixels.</param>
    public static IReadOnlyList<string> InBox(SketchView view, Func<Point2D, (double X, double Y)?> onScreen,
                                              (double X0, double Y0, double X1, double Y1) box, bool inside)
    {
        bool In((double X, double Y) p) => p.X >= box.X0 && p.X <= box.X1 && p.Y >= box.Y0 && p.Y <= box.Y1;
        var caught = new List<string>();
        foreach (var entity in Core.Sketching.SketchGeometry.Drawn(view.Solution))
        {
            IReadOnlyList<Point2D> path = entity is SketchPoint point ? [point.Position] : SketchGeometry.Path(entity);
            var screen = path.Select(onScreen).ToList();
            if (screen.Count == 0)
            {
                continue;
            }

            var taken = inside
                ? screen.All(p => p is { } q && In(q))
                : screen.Any(p => p is { } q && In(q)) ||
                  screen.Zip(screen.Skip(1)).Any(pair => pair.First is { } a && pair.Second is { } b && Crosses(a, b, box));
            if (taken)
            {
                caught.Add(entity.Id);
            }
        }

        return caught;
    }

    /// <summary>Sketch mode's selection as a box leaves it: <paramref name="selected"/>, as the keys held when it began
    /// had it (replaced, added to or toggled), said as any selection is.</summary>
    public static AppState BoxSelected(AppState s, IReadOnlyList<string> selected) =>
        s.Sketching is { Tool: SketchTool.Select } m ? Selecting(s, m, selected) : s;

    // Whether a segment crosses a box's edges (both ends outside it, so the rest was asked already): Liang and Barsky's
    // clip, the segment kept wherever any of it is in the box.
    private static bool Crosses((double X, double Y) a, (double X, double Y) b, (double X0, double Y0, double X1, double Y1) box)
    {
        var (t0, t1) = (0.0, 1.0);
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        foreach (var (p, q) in new[] { (-dx, a.X - box.X0), (dx, box.X1 - a.X), (-dy, a.Y - box.Y0), (dy, box.Y1 - a.Y) })
        {
            if (p == 0)
            {
                if (q < 0)
                {
                    return false;
                }

                continue;
            }

            var r = q / p;
            if (p < 0)
            {
                t0 = Math.Max(t0, r);
            }
            else
            {
                t1 = Math.Min(t1, r);
            }

            if (t0 > t1)
            {
                return false;
            }
        }

        return true;
    }
}
