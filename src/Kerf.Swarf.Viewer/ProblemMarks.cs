using System.Numerics;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.Viewer;

/// <summary>
/// A place a problem concerns, drawn over the model (a host command, like <see cref="Mark"/>): an edge as a heavier
/// line, a face tinted, a point marked, each in the host's colour, with its label ("edge 9") beside it when the host
/// gives one. A place Kerf named as at fault is drawn solid; one that was only <see cref="Given"/> to the node (Kerf named
/// none) is drawn quieter, its line dashed and its face striped, so the picture never says more than the data does.
/// Never picked, never fitted to by Fit all, never exported: like the grid, it isn't the model.
/// </summary>
/// <param name="At">Where it is: a point, or where to put the label if <see cref="Element"/> isn't in the scene.</param>
/// <param name="Colour">Its colour: the error's or the warning's, from the host's tokens.</param>
/// <param name="Given">Whether it's only what the node was given, not named by Kerf as what failed.</param>
public sealed record ProblemMark(Vector3 At, Vector3 Colour, bool Given)
{
    /// <summary>The scene's edge, face or vertex it is, where the host found it there; else it's drawn as a point at
    /// <see cref="At"/>.</summary>
    public ElementRef? Element { get; init; }

    /// <summary>Its label in the view, as the message says it ("edge 9"); none to leave it unlabelled.</summary>
    public string? Label { get; init; }
}

/// <summary>One line of the view's legend for what's drawn: its words, and a swatch in the colour, dashed if given.</summary>
public sealed record LegendLine(string Text, Vector3 Colour, bool Given)
{
    /// <summary>Whether the line has a swatch: not one that says nothing is drawn.</summary>
    public bool Swatch { get; init; } = true;
}

/// <summary>Where problem marks' labels and the legend go on screen: shared by the drawing and by hovering.</summary>
public static class ProblemLayout
{
    /// <summary>A label's height, and its width for so many characters, in device-independent pixels.</summary>
    public const float Height = 18;

    /// <summary>The label's text size: the app's small text, as notes have (NoteLayout).</summary>
    public const double TextSize = 11;

    public static float Width(string text) => 14 + 6.6f * text.Length;

    /// <summary>
    /// Each label's pill, in device pixels: centred a little above its point, so it doesn't hide the edge it names, and
    /// moved down out of the way of one already placed, so two places close together can both be read. Null for a mark
    /// with no label or one behind the camera.
    /// </summary>
    public static PixelRect?[] Labels(IReadOnlyList<ProblemMark> marks, IReadOnlyList<Vector3> anchors, Func<Vector3, Vector2?> project, double scale)
    {
        var rects = new PixelRect?[marks.Count];
        var placed = new List<PixelRect>();
        var s = (float)scale;
        for (var i = 0; i < marks.Count; i++)
        {
            if (marks[i].Label is not { } text || project(anchors[i]) is not { } at)
            {
                continue;
            }

            var (w, h) = (MathF.Round(Width(text) * s), MathF.Round(Height * s));
            var rect = new PixelRect(MathF.Round(at.X - w / 2), MathF.Round(at.Y - h - 6 * s), w, h);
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

    /// <summary>
    /// Where a mark's label points: the middle of an edge (the middle of its middle segment, so an arc's label sits on
    /// the arc, not at its centre), the middle of a face's largest triangle (on the face, even a curved one), a vertex;
    /// or the host's point where the element isn't in the scene. Where it's drawn, an exploded view's offset included.
    /// </summary>
    public static Vector3 Anchor(SceneModel scene, ProblemMark mark)
    {
        if (mark.Element is not { } e || scene.Find(e.Item) is not { } item || e.Index < 0 || e.Index >= item.Count(e.Kind))
        {
            return mark.At;
        }

        var offset = scene.OffsetOf(item.Id);
        switch (e.Kind)
        {
            case ElementKind.Edge:
            {
                var first = item.EdgeSegments[e.Index];
                var count = item.EdgeSegments[e.Index + 1] - first;
                if (count == 0)
                {
                    return mark.At;
                }

                var middle = first + count / 2;
                return (item.EdgePoint(2 * middle) + item.EdgePoint(2 * middle + 1)) / 2 + offset;
            }

            case ElementKind.Face:
            {
                var (best, area) = (Vector3.Zero, -1f);
                for (var t = item.FaceTriangles[e.Index]; t < item.FaceTriangles[e.Index + 1]; t++)
                {
                    var (a, b, c) = (Corner(item, t, 0), Corner(item, t, 1), Corner(item, t, 2));
                    var size = Vector3.Cross(b - a, c - a).Length();
                    if (size > area)
                    {
                        (best, area) = ((a + b + c) / 3, size);
                    }
                }

                return area < 0 ? mark.At : best + offset;
            }

            default:
                return item.Points[e.Index] + offset;
        }
    }

    private static Vector3 Corner(SceneItem item, int triangle, int corner)
    {
        var v = (int)item.Indices[triangle * 3 + corner] * SceneItem.VertexStride;
        return new Vector3(item.Vertices[v], item.Vertices[v + 1], item.Vertices[v + 2]);
    }
}
