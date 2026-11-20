using System.Numerics;

namespace Kerf.Swarf.Viewer;

/// <summary>One stroke of a measurement: a dimension line, a piece of an angle's arc, or (dashed) an arm it's measured
/// from.</summary>
public readonly record struct MeasureLine(Vector3 From, Vector3 To, bool Dashed = false);

/// <summary>
/// A measurement drawn in the view (a host command, as <see cref="ProblemMark"/> is): its lines, the points it was
/// measured between, and its value in a pill at <see cref="LabelAt"/>. Drawn over the model, so a distance through a
/// solid can be seen; never picked, never part of the scene's bounds (so fitting ignores it), never exported: like the
/// grid, it isn't the model.
/// </summary>
/// <param name="Label">The value, with its unit: "25 mm", "60°".</param>
/// <param name="LabelAt">Where its pill is centred.</param>
/// <param name="Colour">Its lines' and its pill's edge's colour, from the host's tokens.</param>
public sealed record MeasureMark(string Label, Vector3 LabelAt, Vector3 Colour)
{
    public IReadOnlyList<MeasureLine> Lines { get; init; } = [];

    /// <summary>The points measured between, drawn as dots.</summary>
    public IReadOnlyList<Vector3> Points { get; init; } = [];

    /// <summary>The same mark moved, as an exploded view moves the body it's on.</summary>
    public MeasureMark Moved(Vector3 by) => by == Vector3.Zero
        ? this
        : this with
        {
            LabelAt = LabelAt + by, Lines = [.. Lines.Select(l => l with { From = l.From + by, To = l.To + by })], Points = [.. Points.Select(p => p + by)],
        };
}

/// <summary>Where measurements' labels go on screen: shared by the drawing and by tests.</summary>
public static class MeasureLayout
{
    /// <summary>A label's height, in device-independent pixels.</summary>
    public const float Height = 20;

    /// <summary>The label's text size: the app's small text, as notes and problem labels have.</summary>
    public const double TextSize = 11.5;

    /// <summary>A label's width for its text, in device-independent pixels: about 6.6 a character at the small size,
    /// generous so the text is never shrunk to fit.</summary>
    public static float Width(string text) => 16 + 6.8f * text.Length;

    /// <summary>
    /// Each label's pill, in device pixels, on whole pixels: centred on its point, moved down out of the way of one already
    /// placed so two measurements close together can both be read, and of anything else the view draws there that would
    /// cover it (<paramref name="avoid"/>: the toolbar beside the picks). Null for one behind the camera.
    /// </summary>
    public static PixelRect?[] Labels(IReadOnlyList<MeasureMark> marks, Func<Vector3, Vector2?> project, double scale, IReadOnlyList<PixelRect>? avoid = null)
    {
        var rects = new PixelRect?[marks.Count];
        var placed = new List<PixelRect>(avoid ?? []);
        var s = (float)scale;
        for (var i = 0; i < marks.Count; i++)
        {
            if (project(marks[i].LabelAt) is not { } at)
            {
                continue;
            }

            var (w, h) = (MathF.Round(Width(marks[i].Label) * s), MathF.Round(Height * s));
            var rect = new PixelRect(MathF.Round(at.X - w / 2), MathF.Round(at.Y - h / 2), w, h);
            for (var tries = 0; tries < 8 && placed.Any(p => Overlap(p, rect)); tries++)
            {
                rect = rect with { Y = rect.Y + h + 2 * s };
            }

            placed.Add(rect);
            rects[i] = rect;
        }

        return rects;
    }

    private static bool Overlap(PixelRect a, PixelRect b) =>
        a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;
}
