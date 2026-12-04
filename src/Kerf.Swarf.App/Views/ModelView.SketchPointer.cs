using Kerf.Geometry;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The keyboard pointer on a sketch's plane (pick by keys, piece D; C15, C20): in sketch mode, once the plane is known, the
/// arrows move it over a grid on the plane whose step follows the zoom (about a key step of the screen, a round number in
/// the document's unit: 1, 2 or 5 of a power of ten), so it stands at exact points; Enter clicks at the exact point, through
/// the click the mouse makes (<see cref="SketchCommands.Click"/>, with the mouse's tolerance), so what snaps, joins and is
/// inferred comes out as a click's does; and J jumps among the sketch's points (and its origin), nearest first, as a click
/// there would join them. What the pointer is at, and what a click there would join, is said.
/// </summary>
public sealed partial class ModelView
{
    // The keyboard pointer's exact point on the sketch's plane, in the sketch's own XY, and the pixel it was put at: a click
    // by Enter there is at the point, not where the pixel's line of sight lands. Of no use once the pointer is anywhere else.
    private (Point2D Local, (double X, double Y) Pixel)? _sketchKeyAt;

    // J's order through the sketch's points, the view it was made from, the next to try, and where the last jump landed: a
    // move any other way, or the sketch changing, starts it afresh.
    private (IReadOnlyList<Point2D> Places, SketchView View, int Next, Point2D Landed)? _sketchJumps;

    // Whether the keyboard pointer is on a sketch's plane: sketch mode, its plane known, the pointer out.
    private bool OnSketchPlane => _store.State.Sketching is not null && Session.DrawingPlane is not null && Session.KeyPointer;

    /// <summary>The keyboard pointer's exact point on the sketch's plane, where the keys put it and it still is; null where it
    /// isn't (the mouse moved it, the view turned under it, it isn't out).</summary>
    internal Point2D? SketchKeyPoint() =>
        _sketchKeyAt is { } k && OnSketchPlane && Session.PointerAt == k.Pixel && PixelOf(k.Local) is { } now &&
        Math.Abs(now.X - k.Pixel.X) < 0.5 && Math.Abs(now.Y - k.Pixel.Y) < 0.5
            ? k.Local
            : null;

    // A point of the sketch's plane as seen, in the session's pixels; null where it can't be seen (behind the camera).
    private (double X, double Y)? PixelOf(Point2D local) =>
        Session.Camera.Project(World(local), Session.Width, Session.Height) is { } p ? (p.X, p.Y) : null;

    /// <summary>The grid's step on the sketch's plane now, in millimetres, round in the document's unit: the smallest 1, 2 or
    /// 5 of a power of ten that's at least a key step of the screen (<see cref="ViewerSession.PointerStep"/>) at the
    /// pointer, so zooming in makes it finer and zooming out coarser. Null off a sketch's plane.</summary>
    internal double? SketchGridStep()
    {
        if (!OnSketchPlane || Session.PointerAt is not { } at || (SketchKeyPoint() is { } exact ? World(exact) : Session.OnPlane(at.X, at.Y)) is not { } world)
        {
            return null;
        }

        var unit = _store.State.Graph.Settings.Length.Size; // millimetres in the document's unit
        var wanted = Session.WorldPerPixel(world) * ViewerSession.PointerStep * Session.Scale / unit;
        if (!(wanted > 0) || !double.IsFinite(wanted))
        {
            return null;
        }

        var decade = Math.Pow(10, Math.Floor(Math.Log10(wanted)));
        var step = new[] { 1, 2, 5, 10 }.Select(f => f * decade).First(s => s >= wanted * (1 - 1e-9));
        return step * unit;
    }

    // Where the pointer is on the sketch's plane: its exact point, or where its pixel's line of sight lands.
    private Point2D? SketchPointerNow() =>
        SketchKeyPoint() ?? (Session.PointerAt is { } at && Session.OnPlane(at.X, at.Y) is { } world ? Local(world) : null);

    /// <summary>
    /// An arrow on a sketch's plane: the pointer to the next line of the grid that way, on the screen's way (the sketch's
    /// axis that looks most that way, as it's seen); from where the mouse left it, its other coordinate onto the grid too.
    /// False off a sketch's plane, for the session's own step. At the view's edge it stays, and that's said.
    /// </summary>
    private bool SketchPointerMove(PointerWay way)
    {
        if (!OnSketchPlane || SketchPointerNow() is not { } from || SketchGridStep() is not { } step || PixelOf(from) is not { } seen)
        {
            return false;
        }

        var exact = SketchKeyPoint() is not null;
        var (wx, wy) = way switch { PointerWay.Left => (-1.0, 0.0), PointerWay.Right => (1.0, 0.0), PointerWay.Up => (0.0, -1.0), _ => (0.0, 1.0) };
        (double X, double Y, double Seen) Towards(double ax, double ay)
        {
            var p = PixelOf(new Point2D(from.X + ax * step, from.Y + ay * step)) ?? seen;
            var (dx, dy) = (p.X - seen.X, p.Y - seen.Y);
            var length = Math.Sqrt(dx * dx + dy * dy);
            return (ax, ay, length > 0 ? (dx * wx + dy * wy) / length : -1);
        }

        var axis = new[] { Towards(1, 0), Towards(-1, 0), Towards(0, 1), Towards(0, -1) }.MaxBy(a => a.Seen);
        static double Next(double v, double sign, double step) =>
            sign > 0 ? (Math.Floor(v / step + 1e-9) + 1) * step : sign < 0 ? (Math.Ceiling(v / step - 1e-9) - 1) * step : v;
        static double OnGrid(double v, double step) => Math.Round(v / step) * step;
        var to = new Point2D(
            axis.X != 0 ? Next(from.X, axis.X, step) : exact ? from.X : OnGrid(from.X, step),
            axis.Y != 0 ? Next(from.Y, axis.Y, step) : exact ? from.Y : OnGrid(from.Y, step));
        if (!PlaceSketchPointer(to))
        {
            ShowNote("The keyboard pointer is at the edge of the view: zoom out, or move the view, to go further.");
        }

        return true;
    }

    // The keyboard pointer put at an exact point of the sketch's plane; false (and it stays) where that isn't in the view.
    private bool PlaceSketchPointer(Point2D to)
    {
        if (PixelOf(to) is not { } pixel)
        {
            return false;
        }

        var was = _sketchKeyAt;
        _sketchKeyAt = (to, pixel); // before it moves, so the plane's pointer event finds the exact point
        if (!Session.PlacePointer(pixel.X, pixel.Y))
        {
            _sketchKeyAt = was;
            return false;
        }

        _pointer = World(to);
        ShowPreview();
        return true;
    }

    // Where the pointer is on the plane for the preview and a click: its exact point, where the keys put it.
    private System.Numerics.Vector3 ExactOnPlane(System.Numerics.Vector3 point) => SketchKeyPoint() is { } exact ? World(exact) : point;

    // The camera changed under a pointer the keys put at an exact point: it follows the point, so it's still on it.
    private void SketchPointerFollowsCamera()
    {
        if (_sketchKeyAt is not { } k || !OnSketchPlane || Session.PointerAt != k.Pixel || PixelOf(k.Local) is not { } now || now == k.Pixel)
        {
            return;
        }

        if (!PlaceSketchPointer(k.Local))
        {
            _sketchKeyAt = null; // turned out of the view: the next arrow starts from where the pointer is
        }
    }

    /// <summary>
    /// J on a sketch's plane: the pointer to the next of the sketch's points (each end, centre and point, and its origin)
    /// that can be seen, nearest first from where the first jump began, round again after the last; where Enter clicks,
    /// as a click there would join it. False where there's none to go to; null off a sketch's plane (the session's own J,
    /// for a model edge's).
    /// </summary>
    private bool? SketchJump()
    {
        if (!OnSketchPlane || _store.State.Sketching is not { } m || m.Tool == SketchTool.ModelEdge || SketchView.Of(_store.State, m.Node) is not { } view)
        {
            return null;
        }

        if (Session.KeyBoxing)
        {
            return false;
        }

        if (_sketchJumps is not { } jumps || !ReferenceEquals(jumps.View, view) || SketchKeyPoint() != jumps.Landed)
        {
            var here = SketchPointerNow() ?? new Point2D(0, 0);
            var places = SketchCommands.Points(view).Select(p => p.At).Append(new Point2D(0, 0))
                .DistinctBy(p => (Math.Round(p.X, 6), Math.Round(p.Y, 6)))
                .Where(p => Math.Abs(p.X - here.X) > 1e-9 || Math.Abs(p.Y - here.Y) > 1e-9)
                .OrderBy(p => (p.X - here.X) * (p.X - here.X) + (p.Y - here.Y) * (p.Y - here.Y)).ThenBy(p => p.X).ThenBy(p => p.Y)
                .ToList();
            jumps = (places, view, 0, here);
        }

        for (var tried = 0; tried < jumps.Places.Count; tried++)
        {
            var place = jumps.Places[jumps.Next];
            jumps = jumps with { Next = (jumps.Next + 1) % jumps.Places.Count };
            if (PlaceSketchPointer(place))
            {
                _sketchJumps = jumps with { Landed = place };
                return true;
            }
        }

        _sketchJumps = jumps;
        return false;
    }

    // The pointer on a sketch's plane in words: where it is, and what a click there would do with what's under it.
    private string? SketchPointerWords()
    {
        if (!OnSketchPlane || SketchPointerNow() is not { } at || _store.State.Sketching is not { } m)
        {
            return null;
        }

        var settings = _store.State.Graph.Settings;
        var words = $"Pointer at X {settings.ShowLength(at.X)}, Y {settings.ShowLength(at.Y)}";
        if (SketchKeyPoint() is null)
        {
            words += " (off the grid until an arrow moves it)";
        }

        if (SketchView.Of(_store.State, m.Node) is not { } view || World(at) is var world && Session.WorldPerPixel(world) * 8 is var tolerance && tolerance <= 0)
        {
            return words;
        }

        var under = m.Tool == SketchTool.Select
            ? SketchCommands.PointAt(view, at, tolerance) is { } point ? $"on {Named(point)}: Enter selects it"
            : SketchCommands.EntityAt(view, at, tolerance) is { } entity ? $"on {entity}: Enter selects it" : null
            : SketchCommands.Snap(view, at, tolerance, !AltHeld) switch
            {
                { Relation: "midpoint", Reference: { } r } => $"at the middle of {r}: a click here joins it",
                { Relation: "on", Reference: { } r } => $"on {r}: a click here lies on it",
                { Relation: "origin" } => "at the origin: a click here joins it",
                { Reference: { } r } => $"at {Named(r)}: a click here joins it",
                _ => null,
            };
        return under is null ? words : $"{words}, {under}";

        static string Named(string reference) => reference.Split('.') switch
        {
            [var id, "center"] => $"{id}'s centre",
            [var id, var part] => $"{id}'s {part}",
            _ => reference,
        };
    }
}
