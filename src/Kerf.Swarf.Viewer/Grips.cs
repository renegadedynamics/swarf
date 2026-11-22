using System.Numerics;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.Viewer;

/// <summary>How a handle is drawn and dragged (C17, the roadmap's phase 3): an arrow along a line, or a ring about an axis.</summary>
public enum GripShape
{
    /// <summary>An arrow from <see cref="GripMark.From"/> along <see cref="GripMark.Way"/>, its tip <see cref="GripMark.Along"/>
    /// millimetres out, and a head beyond the tip of a fixed size on screen.</summary>
    Arrow,

    /// <summary>A ring about the axis through <see cref="GripMark.From"/> along <see cref="GripMark.Way"/>, of
    /// <see cref="GripMark.Radius"/>, with a knob <see cref="GripMark.Along"/> degrees round from <see cref="GripMark.Zero"/>,
    /// anticlockwise seen from the axis's tip, and the arc from nought to it drawn heavier.</summary>
    Ring,
}

/// <summary>
/// A handle the host asks the viewer to draw (a host command, <see cref="ViewerSession.Grips"/>): its id, which the viewer
/// says back when it is pressed and dragged; its shape and where it is; its value's words, shown beside it; and whether
/// what it now shows is refused (drawn in the error colour) or it is the one the keys act on (drawn heavier). The viewer
/// draws it over everything and reads a drag of it; the host has its meaning.
/// </summary>
public sealed record GripMark(string Id, GripShape Shape, Vector3 From, Vector3 Way, float Along)
{
    /// <summary>A ring's: the unit direction of nought degrees, square to <see cref="Way"/>.</summary>
    public Vector3 Zero { get; init; }

    /// <summary>A ring's radius, in the scene's units.</summary>
    public float Radius { get; init; }

    /// <summary>What is shown beside it: the value as the maker reads it, and while held what it would do.</summary>
    public string? Label { get; init; }

    /// <summary>Whether what it shows is refused (the node's error at this value): drawn in the error colour.</summary>
    public bool Refused { get; init; }

    /// <summary>Whether it is the handle the keys act on (or the one being dragged): drawn heavier.</summary>
    public bool Active { get; init; }

    /// <summary>A ring's: the direction a quarter turn on from <see cref="Zero"/>.</summary>
    public Vector3 Side => Vector3.Cross(Way, Zero);

    /// <summary>The tip of an arrow, or a ring's knob.</summary>
    public Vector3 Tip => Shape == GripShape.Arrow
        ? From + Way * Along
        : From + (Zero * MathF.Cos(Along * MathF.PI / 180) + Side * MathF.Sin(Along * MathF.PI / 180)) * Radius;
}

public sealed partial class ViewerSession
{
    /// <summary>How far from a handle's shape a press still takes it, in device-independent pixels: generous, as a
    /// handle is thin, and bounded, so a press beside it is still the model's.</summary>
    public const float GripReach = 8;

    /// <summary>How long an arrow's head is on screen, in device-independent pixels.</summary>
    public const float GripHead = 36;

    /// <summary>How far beyond its tip an arrow's head begins, in device-independent pixels: so the head never covers
    /// the face or edge it measures, and a click there is still a pick of it.</summary>
    public const float GripGap = 12;

    private IReadOnlyList<GripMark> _grips = [];
    private string? _gripDown, _gripHover;
    private bool _gripMoved;
    private float _gripStart, _gripLast, _gripFrom, _gripRaw;

    /// <summary>
    /// The handles to draw over the model (a host command): the selected node's, each an arrow or a ring. A left press on
    /// one takes it, never the camera or a pick; a drag of it is said as how far along its line, or round its ring, the
    /// pointer has taken it (<see cref="GripDragged"/>). Replacing them while one is held keeps the hold on the one of the
    /// same id; one that has gone lets go of it, said as a release that didn't move.
    /// </summary>
    public IReadOnlyList<GripMark> Grips
    {
        get => _grips;
        set
        {
            _grips = value;
            if (_gripDown is { } held && value.All(g => g.Id != held))
            {
                (_gripDown, _button) = (null, null);
                GripReleased?.Invoke(held, false, PointerKeys);
            }

            Request();
        }
    }

    /// <summary>A left press on a handle: its id. Said before anything moves, so the host can take a hold of its own.</summary>
    public event Action<string, Modifiers>? GripPressed;

    /// <summary>
    /// A handle dragged: its id, and where the pointer has taken it: millimetres along its line from its
    /// <see cref="GripMark.From"/> (an arrow), or degrees round from <see cref="GripMark.Zero"/> (a ring), counted on
    /// past a whole turn rather than jumping back. The point under the pointer on the handle's line (the ray through the
    /// pointer, at its nearest the line) or on the ring's plane, moved by where on the handle the press was, so the
    /// handle doesn't jump to the pointer when it is taken.
    /// </summary>
    public event Action<string, double, Modifiers>? GripDragged;

    /// <summary>A handle let go: its id, whether it was dragged past the click's slop, and the keys held.</summary>
    public event Action<string, bool, Modifiers>? GripReleased;

    /// <summary>The handle under the pointer, or none, as the pointer moves.</summary>
    public event Action<string?>? GripHovered;

    /// <summary>The handle under the pointer now, if any.</summary>
    public string? GripHover => _gripHover;

    /// <summary>The handle being dragged, if any.</summary>
    public string? GripHeld => _gripDown;

    /// <summary>Lets go of a handle being dragged without saying it moved (the host's Esc, or the graph changing under
    /// it): the next move and release are nobody's.</summary>
    public void LetGoOfGrip()
    {
        if (_gripDown is not null)
        {
            _gripDown = null;
            _gripMoved = false;
            _toolbarDown = ""; // the rest of the press is no one's: no orbit, no pick
            Request();
        }
    }

    /// <summary>The handle within reach of a pixel, the nearest by its shape on screen; null where none is.</summary>
    public string? GripAt(double x, double y)
    {
        var reach = GripReach * Scale;
        string? best = null;
        var nearest = double.MaxValue;
        foreach (var grip in _grips)
        {
            var d = GripDistance(grip, new Vector2((float)x, (float)y));
            if (d <= reach && d < nearest)
            {
                (best, nearest) = (grip.Id, d);
            }
        }

        return best;
    }

    /// <summary>A handle's segments on screen as drawn, for hitting: an arrow's shaft and head, a ring's circle.</summary>
    private IEnumerable<(Vector2 A, Vector2 B)> GripSegments(GripMark grip)
    {
        // The dashed lines (an arrow's shaft, a ring's spoke) only show where nought is: never what is pressed.
        foreach (var (a, b) in GripLines(grip).Where(l => l.Dash == 0).Select(l => (l.From, l.To)))
        {
            if (Camera.Project(a, Width, Height) is { } pa && Camera.Project(b, Width, Height) is { } pb)
            {
                yield return (pa, pb);
            }
        }
    }

    private double GripDistance(GripMark grip, Vector2 p)
    {
        var best = double.MaxValue;
        foreach (var (a, b) in GripSegments(grip))
        {
            var ab = b - a;
            var t = ab.LengthSquared() < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
            best = Math.Min(best, Vector2.Distance(p, a + ab * t));
        }

        return best;
    }

    /// <summary>The lines a handle is drawn with, in the scene: an arrow's shaft, its head's line and barbs; a ring's
    /// circle, its arc from nought to the value, and its knob. Sized on screen at the tip, so they read the same at any zoom.</summary>
    private IReadOnlyList<Mark> GripLines(GripMark grip, Vector3? colour = null)
    {
        var c = colour ?? Vector3.Zero;
        var per = WorldPerPixel(grip.Tip) * (float)Scale;
        var heavy = grip.Active || grip.Id == _gripHover || grip.Id == _gripDown;
        var lines = new List<Mark>();
        if (grip.Shape == GripShape.Arrow)
        {
            var tip = grip.Tip;
            var start = tip + grip.Way * (GripGap * per);
            var head = tip + grip.Way * ((GripGap + GripHead) * per);
            lines.Add(new Mark(grip.From, start, c) { Width = 2, Dash = 4 });
            lines.Add(new Mark(start, head, c) { Width = heavy ? 5 : 3 });
            // Two barbs at the head's end, square to the way and to the line of sight, so the arrow reads which way it points.
            var across = Vector3.Cross(grip.Way, Camera.Forward);
            across = across.LengthSquared() < 1e-6f ? Vector3.Cross(grip.Way, Camera.Up) : Vector3.Normalize(across);
            var back = head - grip.Way * (10 * per);
            lines.Add(new Mark(head, back + across * (6 * per), c) { Width = heavy ? 4 : 3 });
            lines.Add(new Mark(head, back - across * (6 * per), c) { Width = heavy ? 4 : 3 });
            return lines;
        }

        const int segments = 72;
        Vector3 At(float degrees) => grip.From + (grip.Zero * MathF.Cos(degrees * MathF.PI / 180) + grip.Side * MathF.Sin(degrees * MathF.PI / 180)) * grip.Radius;
        for (var n = 0; n < segments; n++)
        {
            lines.Add(new Mark(At(n * 360f / segments), At((n + 1) * 360f / segments), c) { Width = heavy ? 3 : 2 });
        }

        // The arc from nought to the value, heavier, so the angle reads; then the knob, a short bar across the ring.
        var steps = Math.Clamp((int)MathF.Ceiling(MathF.Abs(grip.Along) / 5), 1, 144);
        for (var n = 0; n < steps; n++)
        {
            lines.Add(new Mark(At(grip.Along * n / steps), At(grip.Along * (n + 1) / steps), c) { Width = 5 });
        }

        var radial = grip.Tip - grip.From;
        radial = radial.LengthSquared() < 1e-9f ? grip.Zero : Vector3.Normalize(radial);
        lines.Add(new Mark(grip.Tip - radial * (8 * per), grip.Tip + radial * (8 * per), c) { Width = heavy ? 7 : 5 });
        lines.Add(new Mark(grip.From, At(0), c) { Width = 1, Dash = 4 });
        return lines;
    }

    // The handles' lines and labels, drawn with the host's marks in the viewer's own colours: the accent, or the error's
    // where what a handle shows is refused.
    private IEnumerable<Mark> GripMarks() =>
        _grips.SelectMany(g => GripLines(g, g.Refused ? _colours.Error : _colours.Accent));

    private IEnumerable<Note> GripNotes() =>
        _grips.Where(g => g.Label is not null && (g.Active || g.Id == _gripHover || g.Id == _gripDown || _grips.Count(o => o.Label is not null) <= 3))
              .Select(g => new Note(GripLabelAt(g), g.Label!, g.Refused ? _colours.Error : _colours.Accent));

    // Beside the arrow's head, or beyond the ring's knob, so the label never hides what it measures.
    private Vector3 GripLabelAt(GripMark grip)
    {
        var per = WorldPerPixel(grip.Tip) * (float)Scale;
        return grip.Shape == GripShape.Arrow
            ? grip.Tip + grip.Way * ((GripGap + GripHead + 24) * per)
            : grip.Tip + Vector3.Normalize(grip.Tip - grip.From + grip.Zero * 1e-6f) * (40 * per);
    }

    // ----- Reading a drag

    /// <summary>Where a pixel puts a handle: millimetres along an arrow's line, at the point nearest the ray through the
    /// pixel; degrees round a ring, where the ray meets the ring's plane. Null where the line runs along the line of sight
    /// (or the ring's plane is seen edge on), when a drag can't say which way.</summary>
    public double? GripPlace(GripMark grip, double x, double y)
    {
        var ray = Camera.RayThrough(x, y, Width, Height, _scene.Bounds);
        if (grip.Shape == GripShape.Arrow)
        {
            // The nearest points of two lines, From + Way t and Origin + Direction u: t = (b e − c d) / (a c − b²).
            var w0 = grip.From - ray.Origin;
            var (a, b, c) = (Vector3.Dot(grip.Way, grip.Way), Vector3.Dot(grip.Way, ray.Direction), Vector3.Dot(ray.Direction, ray.Direction));
            var (d, e) = (Vector3.Dot(grip.Way, w0), Vector3.Dot(ray.Direction, w0));
            var denominator = (double)a * c - (double)b * b;
            return Math.Abs(denominator) < 1e-6 * a * c ? null : ((double)b * e - (double)c * d) / denominator;
        }

        var facing = Vector3.Dot(ray.Direction, grip.Way);
        if (MathF.Abs(facing) < 0.05f)
        {
            return null;
        }

        var at = ray.Origin + ray.Direction * (Vector3.Dot(grip.From - ray.Origin, grip.Way) / facing);
        var r = at - grip.From;
        return Math.Atan2(Vector3.Dot(r, grip.Side), Vector3.Dot(r, grip.Zero)) * 180 / Math.PI;
    }

    // A press on a handle: held, its place under the press kept, so a drag moves it by how far the pointer goes.
    private bool PressGrip(double x, double y, PointerButton button, Modifiers modifiers)
    {
        if (button != PointerButton.Left || GripAt(x, y) is not { } id || _grips.FirstOrDefault(g => g.Id == id) is not { } grip)
        {
            return false;
        }

        var place = GripPlace(grip, x, y) ?? grip.Along;
        (_button, _gripDown, _gripMoved, _downX, _downY) = (button, id, false, x, y);
        (_gripStart, _gripFrom, _gripRaw, _gripLast) = (grip.Along, (float)place, (float)place, grip.Along);
        GripPressed?.Invoke(id, modifiers);
        Request();
        return true;
    }

    // A move with a handle held: said once past the click's slop, as where the pointer has taken it.
    private bool MoveGrip(double x, double y, Modifiers modifiers)
    {
        if (_gripDown is not { } id)
        {
            return false;
        }

        _gripMoved |= !StillAClick(x - _downX, y - _downY, Scale);
        if (_gripMoved && _grips.FirstOrDefault(g => g.Id == id) is { } grip && GripPlace(grip, x, y) is { } place)
        {
            var raw = (float)place;
            if (grip.Shape == GripShape.Ring)
            {
                // Counted on round the ring: each step the shortest way from the last, so 179° to −179° is 181°.
                var step = raw - _gripRaw;
                step -= 360 * MathF.Round(step / 360);
                _gripLast += step;
                _gripRaw = raw;
                GripDragged?.Invoke(id, _gripLast, modifiers);
            }
            else
            {
                _gripLast = _gripStart + (raw - _gripFrom);
                GripDragged?.Invoke(id, _gripLast, modifiers);
            }
        }

        return true;
    }

    private bool ReleaseGrip(Modifiers modifiers)
    {
        if (_gripDown is not { } id)
        {
            return false;
        }

        var moved = _gripMoved;
        (_button, _gripDown, _gripMoved) = (null, null, false);
        GripReleased?.Invoke(id, moved, modifiers);
        Request();
        return true;
    }

    private void HoverGrip(double x, double y)
    {
        var on = GripAt(x, y);
        if (on != _gripHover)
        {
            _gripHover = on;
            GripHovered?.Invoke(on);
            Request();
        }
    }
}
