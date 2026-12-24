using System.Numerics;

namespace Kerf.Swarf.Viewer;

// Labels that crowd each other, drawn apart: a joint's, several of which are about one point (C35).
public sealed partial class ViewerSession
{
    /// <summary>How far a label is moved at most to be clear, and the steps it is tried at, in device-independent pixels.</summary>
    private const float NoteFurthest = 240, NoteStep = 8;

    /// <summary>
    /// The labels as they are drawn now, the host's and the handles', and a thin line to its point for each that is drawn away from it. Where
    /// any of the host's gives way (<see cref="Note.GivesWay"/>), those and the handles' are moved, each as little as it can be, so that none
    /// covers another or a handle; on screen, so again for each view. With none that does, all are at their points.
    /// </summary>
    public (IReadOnlyList<Note> Notes, IReadOnlyList<Mark> Leaders) DrawnNotes()
    {
        List<Note> all = [.. _notes, .. GripNotes().Select(n => n with { GivesWay = true })];
        if (!_notes.Any(n => n.GivesWay))
        {
            return (all, []);
        }

        var handles = _grips.Where(GripLegible).SelectMany(GripSegments).ToList();
        var leaders = new List<Mark>();
        var taken = new List<PixelRect>();
        var margin = 2 * (float)Scale;
        // Those that stay first, then the handles' own, which say what is dragged, then the rest in the host's order.
        foreach (var n in Enumerable.Range(0, all.Count).OrderBy(n => !all[n].GivesWay ? 0 : n >= _notes.Count ? 1 : 2).ThenBy(n => n))
        {
            var note = all[n];
            if (Camera.Project(note.At, Width, Height) is not { } at)
            {
                continue; // behind the camera: not drawn
            }

            var here = NoteLayout.Rect(at, note.Text, Scale);
            if (note.GivesWay && Clear(at, note.Text, here, taken, handles, margin) is var by && by != Vector2.Zero)
            {
                here = NoteLayout.Rect(at + by, note.Text, Scale);
                // At its point's own depth, so it is that many pixels off in perspective too.
                var beside = note.At + (Camera.Right * by.X - Camera.Up * by.Y) * WorldPerPixel(note.At);
                all[n] = note with { At = beside };
                // To its point, where it no longer touches it: which mark it is of can't be read otherwise.
                if (!Grown(here, margin).Contains(at.X, at.Y))
                {
                    leaders.Add(new Mark(note.At, beside, note.Colour) { Width = 1 });
                }
            }

            taken.Add(here);
        }

        return (all, leaders);
    }

    // The least a label has to move, in pixels, to be clear of the labels and handles drawn: of the labels alone where there is no room clear of
    // both, and nought where there is none at all. One whose point is in the view isn't moved out of it.
    private Vector2 Clear(Vector2 at, string text, PixelRect here, List<PixelRect> taken, List<(Vector2 A, Vector2 B, float Half)> handles, float margin)
    {
        var view = new PixelRect(0, 0, Width, Height);
        bool Inside(PixelRect r) => r.X >= view.X && r.Y >= view.Y && r.X + r.Width <= view.Width && r.Y + r.Height <= view.Height;
        var inside = Inside(here);
        Vector2? ofLabels = null;
        for (var out_ = 0f; out_ <= NoteFurthest; out_ += NoteStep)
        {
            var ways = out_ == 0 ? 1 : 16;
            for (var k = 0; k < ways; k++)
            {
                // Round from straight up, either way, to straight down: of two moves as long, the one above its point.
                var turn = MathF.PI / 2 + (k % 2 == 0 ? 1 : -1) * (k + 1) / 2 * (2 * MathF.PI / ways);
                var by = new Vector2(MathF.Cos(turn), -MathF.Sin(turn)) * (out_ * (float)Scale);
                var r = Grown(NoteLayout.Rect(at + by, text, Scale), margin);
                if (inside && !Inside(r) && out_ > 0 || taken.Any(t => Meet(t, r)))
                {
                    continue;
                }

                if (!handles.Any(h => Crosses(h.A, h.B, Grown(r, h.Half))))
                {
                    return by;
                }

                ofLabels ??= by;
            }
        }

        return ofLabels ?? Vector2.Zero;
    }

    private static PixelRect Grown(PixelRect r, float by) => new(r.X - by, r.Y - by, r.Width + 2 * by, r.Height + 2 * by);

    private static bool Meet(PixelRect a, PixelRect b) => a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    // Whether a line on screen passes through a rectangle: what is left of it between each pair of sides.
    private static bool Crosses(Vector2 a, Vector2 b, PixelRect r)
    {
        var (from, to) = (0f, 1f);
        foreach (var (start, way, low, high) in new[] { (a.X, b.X - a.X, r.X, r.X + r.Width), (a.Y, b.Y - a.Y, r.Y, r.Y + r.Height) })
        {
            if (MathF.Abs(way) < 1e-6f)
            {
                if (start < low || start > high)
                {
                    return false;
                }

                continue;
            }

            var (one, two) = ((low - start) / way, (high - start) / way);
            (from, to) = (MathF.Max(from, MathF.Min(one, two)), MathF.Min(to, MathF.Max(one, two)));
        }

        return from <= to;
    }
}
