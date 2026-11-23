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

    /// <summary>A small square in the plane through <see cref="GripMark.From"/> square to <see cref="GripMark.Way"/>,
    /// <see cref="GripMark.Along"/> along <see cref="GripMark.Zero"/> and <see cref="GripMark.Across"/> along
    /// <see cref="GripMark.Side"/> from it, set a fixed size on screen out between those two ways: the triad's plane
    /// squares, dragged anywhere in the plane, two values at once.</summary>
    Square,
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

    /// <summary>A square's second value: how far along <see cref="Side"/> it is.</summary>
    public float Across { get; init; }

    /// <summary>
    /// A ring's least radius on screen, in device-independent pixels, for it to be drawn and taken, beside the legibility
    /// every ring has: the triad's rings stand clear of its arrows' heads and squares inside them, and a ring that would
    /// cross them is put away (zoom in, or type it) rather than drawn over them. Nought for any other.
    /// </summary>
    public float LeastRadius { get; init; }

    /// <summary>
    /// Whether the maker asked for it (the triad, a Hole's Depth): taken within <see cref="ViewerSession.GripReach"/> of
    /// its shape everywhere. One shown without being asked for (a node's own handles, shown as it is selected) is taken
    /// with that reach only over empty space; over the model it takes a press only on its own drawn pixels, so a pixel
    /// that shows the model is the model's and one that shows the handle is the handle's (C17).
    /// </summary>
    public bool Asked { get; init; }

    /// <summary>What is shown beside it: the value as the maker reads it, and while held what it would do.</summary>
    public string? Label { get; init; }

    /// <summary>Whether what it shows is refused (the node's error at this value): drawn in the error colour.</summary>
    public bool Refused { get; init; }

    /// <summary>Whether it is the handle the keys act on (or the one being dragged): drawn heavier.</summary>
    public bool Active { get; init; }

    /// <summary>A ring's: the direction a quarter turn on from <see cref="Zero"/>.</summary>
    public Vector3 Side => Vector3.Cross(Way, Zero);

    /// <summary>The tip of an arrow, a ring's knob, or where a square's two values put its plane's nought.</summary>
    public Vector3 Tip => Shape switch
    {
        GripShape.Arrow => From + Way * Along,
        GripShape.Square => From + Zero * Along + Side * Across,
        _ => From + (Zero * MathF.Cos(Along * MathF.PI / 180) + Side * MathF.Sin(Along * MathF.PI / 180)) * Radius,
    };
}

public sealed partial class ViewerSession
{
    /// <summary>How far from a handle's shape a press still takes it, in device-independent pixels: generous, as a
    /// handle is thin, and bounded, so a press beside it is still the model's.</summary>
    public const float GripReach = 8;

    /// <summary>How long an arrow's head is on screen, in device-independent pixels.</summary>
    public const float GripHead = 36;

    /// <summary>How far beyond its tip an arrow's head begins, measured on screen in device-independent pixels along the
    /// arrow as it is seen: so the head never covers the face or edge it measures. No press within this of an arrow's tip
    /// (or of a ring's knob or centre) takes a handle, so a click there is always the model's.</summary>
    public const float GripGap = 16;

    /// <summary>The least angle, in degrees, between an arrow and the line of sight (or between a ring's plane and the line
    /// of sight) for the handle to be legible: drawn, hit and dragged. Seen more nearly end on (a ring, edge on), it isn't
    /// drawn and takes no press. At 20° a pixel moves the value at most 1 / sin 20° (2.9) times what a pixel square on
    /// does, and a snap step is at least 6 pixels square on, so a pixel never moves the value by more than half a step:
    /// no drag writes a value the pointer didn't visibly reach.</summary>
    public const float GripLegibleDegrees = 20;

    /// <summary>The least size of a ring on screen, its narrower half-width in device-independent pixels, for it to be legible.</summary>
    public const float GripLeastPixels = 24;

    /// <summary>Where a square begins and ends, out from its plane's nought along each of its two ways, in device-independent
    /// pixels: clear of the point it measures from (<see cref="GripGap"/>) and of the arrows' lines beside it (more than
    /// <see cref="GripReach"/> from each), and inside their heads' reach.</summary>
    public const float GripSquareFrom = 22, GripSquareTo = 40;

    /// <summary>How far out from the middle the arrows' heads reach on screen: a triad's ring is drawn only beyond it and
    /// the reach of a press.</summary>
    public const float GripArrowsReach = GripGap + GripHead + GripReach;

    private IReadOnlyList<GripMark> _grips = [];
    private string? _gripDown, _gripHover;
    private bool _gripMoved;
    private float _gripStart, _gripLast, _gripFrom, _gripRaw;
    private float _gripStart2, _gripLast2, _gripFrom2;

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

    /// <summary>A square dragged: its id, and where the pointer has taken it in its plane: millimetres along
    /// <see cref="GripMark.Zero"/> and along <see cref="GripMark.Side"/> from <see cref="GripMark.From"/>, the point where
    /// the ray through the pointer meets the plane, moved by where on the square the press was.</summary>
    public event Action<string, double, double, Modifiers>? GripDraggedInPlane;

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

    // The line of sight at a point: the camera's forward, or from the eye in perspective.
    private Vector3 SightAt(Vector3 at) => Camera.Orthographic || (at - Camera.Eye).LengthSquared() < 1e-12f ? Camera.Forward : Vector3.Normalize(at - Camera.Eye);

    // How far from end on an arrow is seen (the sine of its angle to the line of sight), or a ring or a square from edge on
    // (the cosine of its axis's, its plane's normal), for legibility and to size what is measured along it on screen.
    private float Facing(GripMark grip) => grip.Shape switch
    {
        GripShape.Arrow => Vector3.Cross(grip.Way, SightAt(grip.Tip)).Length(),
        GripShape.Square => MathF.Abs(Vector3.Dot(grip.Way, SightAt(grip.Tip))),
        _ => MathF.Abs(Vector3.Dot(grip.Way, SightAt(grip.From))),
    };

    /// <summary>
    /// Whether a handle is legible as it is seen now (<see cref="GripLegibleDegrees"/>, <see cref="GripLeastPixels"/>): an
    /// arrow not seen end on; a ring not seen edge on, large enough on screen, and clear of what it was set round
    /// (<see cref="GripMark.LeastRadius"/>); a square not seen edge on, by the same 20° as a ring. Only a legible handle is
    /// drawn, hit or dragged; otherwise a press there is the model's, and the value is still the keys', the palette's and
    /// its box's.
    /// </summary>
    public bool GripLegible(GripMark grip)
    {
        var least = MathF.Sin(GripLegibleDegrees * MathF.PI / 180);
        var facing = Facing(grip);
        if (facing < least || Camera.Project(grip.Shape == GripShape.Ring ? grip.From : grip.Tip, Width, Height) is null)
        {
            return false;
        }

        if (grip.Shape != GripShape.Ring)
        {
            return true;
        }

        var radius = grip.Radius / (WorldPerPixel(grip.From) * (float)Scale);
        return radius * facing >= GripLeastPixels && radius >= grip.LeastRadius;
    }

    /// <summary>
    /// The handle a press at a pixel takes (C17's one rule): the nearest by its shape on screen within
    /// <see cref="GripReach"/>, an arrow before any other (a square or a ring beside an arrow's head never takes a press
    /// meant for it). A handle not asked for (<see cref="GripMark.Asked"/>) over the model takes only its own drawn pixels
    /// (<see cref="GripDrawnAt"/>), as there a pixel that shows the model is the model's; the handle held keeps hold.
    /// None where it isn't legible, or within <see cref="GripGap"/> of an arrow's tip or a ring's knob or centre.
    /// </summary>
    public string? GripAt(double x, double y)
    {
        var reach = GripReach * Scale;
        var p = new Vector2((float)x, (float)y);
        bool? model = null;
        (string? Id, double Distance) arrow = (null, double.MaxValue), other = (null, double.MaxValue), shortened = (null, double.MaxValue);
        foreach (var grip in _grips.Where(GripLegible))
        {
            var d = GripDistance(grip, p);
            if (d > reach)
            {
                continue;
            }

            // What a click here would pick, asked once and only where a handle not asked for is near: over the model,
            // such a handle has only the pixels it is drawn on.
            if (!grip.Asked && grip.Id != _gripDown && (model ??= PickAt(x, y, Filter).Top is not null) && !OnDrawn(grip, p))
            {
                continue;
            }

            // An arrow drawn shorter where its head lay on another's takes its own head before the longer one, which keeps
            // the rest of its head beyond: so both can be taken.
            if (grip.Shape == GripShape.Arrow && Shortened(grip) && d < shortened.Distance)
            {
                shortened = (grip.Id, d);
            }

            if (grip.Shape == GripShape.Arrow ? d < arrow.Distance : d < other.Distance)
            {
                if (grip.Shape == GripShape.Arrow)
                {
                    arrow = (grip.Id, d);
                }
                else
                {
                    other = (grip.Id, d);
                }
            }
        }

        return shortened.Id ?? arrow.Id ?? other.Id;
    }

    /// <summary>How long an arrow's head is drawn, of <see cref="GripHead"/>, where it would lie on another arrow's head on
    /// screen: half, so the longer's far half is its own.</summary>
    public const float ShortHead = 0.5f;

    // The arrows drawn shorter: of two legible arrows from the same point on screen whose heads would lie on each other (seen
    // within 8° of one way), the one nearer the line of sight (a Move's Y arrow behind its Z, looked down on at 45° from
    // the front). Kept while the view and the handles are the same.
    private (object Key, HashSet<string> Ids) _short = (new object(), []);

    private bool Shortened(GripMark grip)
    {
        var key = (Camera.Pose, Width, Height, Scale, _grips);
        if (!Equals(_short.Key, key))
        {
            _short = (key, ShortenedNow());
        }

        return _short.Ids.Contains(grip.Id);
    }

    private HashSet<string> ShortenedNow()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var arrows = _grips.Where(g => g.Shape == GripShape.Arrow && GripLegible(g)).ToList();
        foreach (var a in arrows)
        {
            foreach (var b in arrows)
            {
                if (ReferenceEquals(a, b) || Camera.Project(a.Tip, Width, Height) is not { } ta || Camera.Project(b.Tip, Width, Height) is not { } tb ||
                    Vector2.Distance(ta, tb) > GripReach * Scale || Camera.Project(a.Tip + a.Way, Width, Height) is not { } wa ||
                    Camera.Project(b.Tip + b.Way, Width, Height) is not { } wb)
                {
                    continue;
                }

                var (da, db) = (wa - ta, wb - tb);
                if (da.LengthSquared() < 1e-9f || db.LengthSquared() < 1e-9f || Vector2.Dot(Vector2.Normalize(da), Vector2.Normalize(db)) < MathF.Cos(8 * MathF.PI / 180))
                {
                    continue;
                }

                // The nearer the line of sight is drawn shorter; where both are seen alike, the first in the list.
                var (fa, fb) = (Facing(a), Facing(b));
                var shorter = fa < fb - 1e-4f || MathF.Abs(fa - fb) <= 1e-4f && _grips.ToList().IndexOf(a) < _grips.ToList().IndexOf(b) ? a : b;
                ids.Add(shorter.Id);
            }
        }

        return ids;
    }

    /// <summary>A handle's lines on screen as drawn when it isn't hovered or held, each with half its width in pixels, for
    /// taking: an arrow's head and barbs, a ring's circle, arc and knob, a square's lines. The dashed lines (an arrow's
    /// shaft, a ring's spoke) only show where nought is: never what is pressed.</summary>
    private IEnumerable<(Vector2 A, Vector2 B, float Half)> GripSegments(GripMark grip)
    {
        foreach (var line in GripLines(grip, plain: true).Where(l => l.Dash == 0))
        {
            if (Camera.Project(line.From, Width, Height) is { } pa && Camera.Project(line.To, Width, Height) is { } pb)
            {
                yield return (pa, pb, line.Width / 2 * (float)Scale);
            }
        }
    }

    /// <summary>
    /// Whether a pixel is one a handle is drawn on (its lines at the width they are drawn when not hovered, which is never
    /// wider than drawn): what a handle not asked for takes over the model, by the code that draws it. False where it
    /// isn't legible, and so isn't drawn.
    /// </summary>
    public bool GripDrawnAt(GripMark grip, double x, double y) => GripLegible(grip) && OnDrawn(grip, new Vector2((float)x, (float)y));

    private bool OnDrawn(GripMark grip, Vector2 p)
    {
        foreach (var (a, b, half) in GripSegments(grip))
        {
            var ab = b - a;
            var t = ab.LengthSquared() < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
            if (Vector2.Distance(p, a + ab * t) <= half)
            {
                return true;
            }
        }

        return false;
    }

    private double GripDistance(GripMark grip, Vector2 p)
    {
        // Never at the point it measures from or to: a click on the face's middle is the face's.
        var clear = GripGap * Scale;
        foreach (var point in grip.Shape == GripShape.Ring ? new[] { grip.Tip, grip.From } : [grip.Tip])
        {
            if (Camera.Project(point, Width, Height) is { } at && Vector2.Distance(p, at) < clear)
            {
                return double.MaxValue;
            }
        }

        // A square is taken anywhere inside it as drawn, as well as near its edges.
        if (grip.Shape == GripShape.Square && SquareCorners(grip).Select(c => Camera.Project(c, Width, Height)).ToList() is var corners &&
            corners.All(c => c is not null) && Inside(p, [.. corners.Select(c => c!.Value)]))
        {
            return 0;
        }

        var best = double.MaxValue;
        foreach (var (a, b, _) in GripSegments(grip))
        {
            var ab = b - a;
            var t = ab.LengthSquared() < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
            best = Math.Min(best, Vector2.Distance(p, a + ab * t));
        }

        return best;
    }

    // Whether a point is inside a convex polygon on screen (a square as drawn): on the same side of each edge.
    private static bool Inside(Vector2 p, IReadOnlyList<Vector2> polygon)
    {
        var sign = 0;
        for (var n = 0; n < polygon.Count; n++)
        {
            var (a, b) = (polygon[n], polygon[(n + 1) % polygon.Count]);
            var cross = (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
            var side = Math.Sign(cross);
            if (side != 0 && sign != 0 && side != sign)
            {
                return false;
            }

            sign = sign == 0 ? side : sign;
        }

        return true;
    }

    // A square's four corners in the scene: out from its plane's nought between its two ways, its edges GripSquareFrom to
    // GripSquareTo pixels from the two arrows' lines **as seen**: a square seen at a slant is foreshortened, so it is set
    // out further in the plane, and an arrow's line and the reach of a press round it never touch it.
    private Vector3[] SquareCorners(GripMark grip)
    {
        var per = WorldPerPixel(grip.Tip) * (float)Scale;
        var (u, v) = (grip.Zero * per, grip.Side * per);
        var o = grip.Tip;
        var (hu, hv) = (1f, 1f);
        if (Camera.Project(o, Width, Height) is { } po && Camera.Project(o + u, Width, Height) is { } pu && Camera.Project(o + v, Width, Height) is { } pv)
        {
            // How far from the line along one way a step of a pixel's length along the other is seen: the screen's cross.
            static float Off(Vector2 line, Vector2 step) => line.LengthSquared() < 1e-9f ? 0 : MathF.Abs(line.X * step.Y - line.Y * step.X) / line.Length();
            (hu, hv) = (Off(pv - po, pu - po), Off(pu - po, pv - po));
        }

        // Never more than the 20° of legibility allows (1 / sin 20°), so a square seen nearly edge on stays near the middle.
        var (su, sv) = (1 / Math.Clamp(hu, 0.34f, 1), 1 / Math.Clamp(hv, 0.34f, 1));
        return
        [
            o + u * (GripSquareFrom * su) + v * (GripSquareFrom * sv), o + u * (GripSquareTo * su) + v * (GripSquareFrom * sv),
            o + u * (GripSquareTo * su) + v * (GripSquareTo * sv), o + u * (GripSquareFrom * su) + v * (GripSquareTo * sv),
        ];
    }

    /// <summary>The lines a handle is drawn with, in the scene: an arrow's shaft, its head's line and barbs; a ring's
    /// circle, its arc from nought to the value, and its knob; a square's sides and three lines across it. Sized on screen
    /// at the tip, so they read the same at any zoom; heavier hovered, held or with the keys, unless asked for
    /// <paramref name="plain"/> (what a press is measured against, so taking never depends on the pointer).</summary>
    /// <remarks>An arrow's head is 8 pixels wide (its barbs 4), a ring's line 4 and its arc 6: wide enough to be taken by
    /// its drawn pixels alone over the model, where a handle not asked for has no reach.</remarks>
    private IReadOnlyList<Mark> GripLines(GripMark grip, Vector3? colour = null, bool plain = false)
    {
        var lines = AllGripLines(grip, !plain && (grip.Active || grip.Id == _gripHover || grip.Id == _gripDown));
        return colour is { } c ? [.. lines.Select(l => l with { Colour = c })] : lines;
    }

    private List<Mark> AllGripLines(GripMark grip, bool heavy)
    {
        var c = Vector3.Zero;
        var per = WorldPerPixel(grip.Tip) * (float)Scale;
        var lines = new List<Mark>();
        if (grip.Shape == GripShape.Square)
        {
            var corners = SquareCorners(grip);
            for (var n = 0; n < 4; n++)
            {
                lines.Add(new Mark(corners[n], corners[(n + 1) % 4], c) { Width = heavy ? 4 : 2 });
            }

            // Filled in lines, so it reads as a thing to take rather than a frame round the model.
            for (var k = 1; k <= 3; k++)
            {
                var t = k / 4f;
                lines.Add(new Mark(Vector3.Lerp(corners[0], corners[3], t), Vector3.Lerp(corners[1], corners[2], t), c) { Width = heavy ? 3 : 2 });
            }

            return lines;
        }

        if (grip.Shape == GripShape.Arrow)
        {
            // The head's place measured on screen along the arrow as seen: a pixel along it is more of the arrow the more
            // nearly end on it is seen.
            var tip = grip.Tip;
            var along = per / MathF.Max(Facing(grip), 1e-3f);
            var start = tip + grip.Way * (GripGap * along);
            var head = tip + grip.Way * ((GripGap + GripHead * (Shortened(grip) ? ShortHead : 1)) * along);
            lines.Add(new Mark(grip.From, start, c) { Width = 2, Dash = 4 });
            lines.Add(new Mark(start, head, c) { Width = heavy ? 10 : 8 });
            // Two barbs at the head's end, square to the way and to the line of sight, so the arrow reads which way it points.
            var across = Vector3.Cross(grip.Way, Camera.Forward);
            across = across.LengthSquared() < 1e-6f ? Vector3.Cross(grip.Way, Camera.Up) : Vector3.Normalize(across);
            var back = head - grip.Way * (10 * per);
            lines.Add(new Mark(head, back + across * (8 * per), c) { Width = heavy ? 5 : 4 });
            lines.Add(new Mark(head, back - across * (8 * per), c) { Width = heavy ? 5 : 4 });
            return lines;
        }

        const int segments = 72;
        Vector3 At(float degrees) => grip.From + (grip.Zero * MathF.Cos(degrees * MathF.PI / 180) + grip.Side * MathF.Sin(degrees * MathF.PI / 180)) * grip.Radius;
        for (var n = 0; n < segments; n++)
        {
            lines.Add(new Mark(At(n * 360f / segments), At((n + 1) * 360f / segments), c) { Width = heavy ? 5 : 4 });
        }

        // The arc from nought to the value, heavier, so the angle reads; then the knob, a short bar across the ring.
        var steps = Math.Clamp((int)MathF.Ceiling(MathF.Abs(grip.Along) / 5), 1, 144);
        for (var n = 0; n < steps; n++)
        {
            lines.Add(new Mark(At(grip.Along * n / steps), At(grip.Along * (n + 1) / steps), c) { Width = 6 });
        }

        var radial = grip.Tip - grip.From;
        radial = radial.LengthSquared() < 1e-9f ? grip.Zero : Vector3.Normalize(radial);
        lines.Add(new Mark(grip.Tip - radial * (8 * per), grip.Tip + radial * (8 * per), c) { Width = heavy ? 7 : 5 });
        lines.Add(new Mark(grip.From, At(0), c) { Width = 1, Dash = 4 });
        return lines;
    }

    // The handles' lines and labels, drawn with the host's marks in the viewer's own colours: the accent, or the error's
    // where what a handle shows is refused.
    // Arrows last, so where a square or a ring lies across one on screen (the triad's ZX square seen from above the front
    // spans the Y arrow), the arrow, which wins the press there, is the one seen on top.
    private IEnumerable<Mark> GripMarks() =>
        _grips.Where(GripLegible).OrderBy(g => g.Shape == GripShape.Arrow ? 1 : 0).SelectMany(g => GripLines(g, g.Refused ? _colours.Error : _colours.Accent));

    private IEnumerable<Note> GripNotes() =>
        _grips.Where(GripLegible).Where(g => g.Label is not null && (g.Active || g.Id == _gripHover || g.Id == _gripDown || _grips.Count(o => o.Label is not null) <= 3))
              .Select(g => new Note(GripLabelAt(g), g.Label!, g.Refused ? _colours.Error : _colours.Accent));

    // Beside the arrow's head, beyond the ring's knob, or past the square's far corner, so the label never hides what it
    // measures.
    private Vector3 GripLabelAt(GripMark grip)
    {
        var per = WorldPerPixel(grip.Tip) * (float)Scale;
        return grip.Shape switch
        {
            GripShape.Arrow => grip.Tip + grip.Way * ((GripGap + GripHead + 24) * per / MathF.Max(Facing(grip), 1e-3f)),
            GripShape.Square => grip.Tip + (grip.Zero + grip.Side) * ((GripSquareTo + 16) * per),
            _ => grip.Tip + Vector3.Normalize(grip.Tip - grip.From + grip.Zero * 1e-6f) * (40 * per),
        };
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

    /// <summary>Where a pixel puts a square: millimetres along its <see cref="GripMark.Zero"/> and its
    /// <see cref="GripMark.Side"/> from <see cref="GripMark.From"/>, where the ray through the pixel meets its plane. Null
    /// where the plane is seen edge on.</summary>
    public (double Along, double Across)? GripPlaceInPlane(GripMark grip, double x, double y)
    {
        var ray = Camera.RayThrough(x, y, Width, Height, _scene.Bounds);
        var facing = Vector3.Dot(ray.Direction, grip.Way);
        if (MathF.Abs(facing) < 0.05f)
        {
            return null;
        }

        var r = ray.Origin + ray.Direction * (Vector3.Dot(grip.From - ray.Origin, grip.Way) / facing) - grip.From;
        return (Vector3.Dot(r, grip.Zero), Vector3.Dot(r, grip.Side));
    }

    // Whether the pointer is far enough from a ring's centre for its angle to be read steadily: a quarter of its radius.
    private bool RingReach(GripMark grip, double x, double y)
    {
        var ray = Camera.RayThrough(x, y, Width, Height, _scene.Bounds);
        var facing = Vector3.Dot(ray.Direction, grip.Way);
        return MathF.Abs(facing) >= 1e-3f &&
               (ray.Origin + ray.Direction * (Vector3.Dot(grip.From - ray.Origin, grip.Way) / facing) - grip.From).Length() >= grip.Radius / 4;
    }

    // A press on a handle: held, its place under the press kept, so a drag moves it by how far the pointer goes.
    private bool PressGrip(double x, double y, PointerButton button, Modifiers modifiers)
    {
        if (button != PointerButton.Left || GripAt(x, y) is not { } id || _grips.FirstOrDefault(g => g.Id == id) is not { } grip)
        {
            return false;
        }

        var place = grip.Shape == GripShape.Square ? GripPlaceInPlane(grip, x, y)?.Along ?? grip.Along : GripPlace(grip, x, y) ?? grip.Along;
        (_button, _gripDown, _gripMoved, _downX, _downY) = (button, id, false, x, y);
        (_gripStart, _gripFrom, _gripRaw, _gripLast) = (grip.Along, (float)place, (float)place, grip.Along);
        (_gripStart2, _gripFrom2, _gripLast2) = (grip.Across, (float)(GripPlaceInPlane(grip, x, y)?.Across ?? grip.Across), grip.Across);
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
        // A square: where the pointer meets its plane, both values at once, while it stays legible.
        if (_gripMoved && _grips.FirstOrDefault(g => g.Id == id) is { Shape: GripShape.Square } square)
        {
            if (GripLegible(square) && GripPlaceInPlane(square, x, y) is var (along, across))
            {
                _gripLast = _gripStart + ((float)along - _gripFrom);
                _gripLast2 = _gripStart2 + ((float)across - _gripFrom2);
                GripDraggedInPlane?.Invoke(id, _gripLast, _gripLast2, modifiers);
            }

            return true;
        }

        // Seen end on (the wheel zoomed or turned it while held), or a ring with the pointer near its centre, a move says
        // nothing: the value stays where the pointer last visibly took it.
        if (_gripMoved && _grips.FirstOrDefault(g => g.Id == id) is { } grip && GripLegible(grip) && GripPlace(grip, x, y) is { } place &&
            (grip.Shape == GripShape.Arrow || RingReach(grip, x, y)))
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
