using Kerf.Drawing;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Assist;

/// <summary>
/// Pictures of a result for an assistant to look at (C21): Kerf's own renderer, no window or GPU needed, in Swarf's
/// colours, from a named view, with chosen faces marked in the accent orange.
/// </summary>
public static class Pictures
{
    public static IReadOnlyList<string> Views { get; } = ["iso", "top", "front", "right"];

    private static readonly Kerf.Color Face = new(0.80, 0.82, 0.85);
    private static readonly Kerf.Color Accent = new(0xE8 / 255.0, 0x69 / 255.0, 0x0F / 255.0);

    /// <summary>What a picture says beside itself where Kerf can't bound the shape drawn (C32).</summary>
    public const string Unbounded = Boxes.Words + "; it is drawn by its edges' extent.";

    /// <summary>
    /// A PNG of a shape, from a view (iso, top, front or right), with faces (by their number) marked, and what the assistant
    /// should know of it: where Kerf can't bound the shape (C32), that it was drawn by its edges' extent and why. A shape
    /// that can't be drawn at all is an <see cref="AssistException"/> with the reason.
    /// </summary>
    public static Drawing Draw(ModelShape shape, string view = "iso", int width = 800, int height = 600, IReadOnlyCollection<int>? marked = null, NumberUnit? length = null)
    {
        var unit = length ?? NumberUnit.Millimetre;
        var camera = view.ToLowerInvariant() switch
        {
            "iso" or "isometric" => Camera.Isometric,
            "top" => Camera.Top,
            "front" => Camera.Front,
            "right" => Camera.Right,
            _ => throw new AssistException($"There is no view \"{view}\"; the views are {string.Join(", ", Views)}."),
        };

        var s = shape.Shape;
        // Through the box seam (C32): Kerf's renderer's own fineness where Kerf can bound the shape; where it can't (a
        // damaged face's whole-space box, which meshed it at 3.5e97 mm, a few triangles), as fine as the view meshes it.
        MeshOptions options;
        bool known;
        try
        {
            (options, known) = Boxes.PictureOptions(shape);
        }
        catch (Exception e) when (Core.KerfFaults.Catches(e, asWas: e is InvalidOperationException, out var threw))
        {
            // Kerf's refusal of the box (an approximation it wouldn't keep, say) in its words; a bug in Kerf said as Kerf's
            // (C10), with a report asked for.
            throw new AssistException(threw == Core.KerfThrew.Bug
                ? $"Swarf can't draw the result: Kerf met a fault of its own, a bug in Kerf, not a problem with the model. Please report it. ({Core.KerfFaults.Fault}: {InWords.Kerfs(e.Message, unit)})"
                : $"Swarf can't draw the result: {InWords.Kerfs(e.Message, unit)}");
        }

        var mesh = s.Mesh(options);
        if (!mesh.TryGetValue(out var m))
        {
            throw new AssistException($"Kerf couldn't mesh the result to draw it. Kerf: {InWords.Kerfs(mesh.Error!.Message, unit)}");
        }

        var item = new SceneItem(m, Face);
        var faces = shape.Faces();
        foreach (var n in marked ?? [])
        {
            if (n < 0 || n >= faces.Count)
            {
                throw new AssistException($"There is no face {n}: the shape has {faces.Count}, numbered from 0.");
            }

            item = item.WithFaceColor(faces[n], Accent);
        }

        var image = Renderer.Render(new Kerf.Drawing.Scene(item), camera, new RenderOptions { Width = width, Height = height });
        if (!image.TryGetValue(out var picture))
        {
            throw new AssistException($"Kerf couldn't draw the result. Kerf: {InWords.Kerfs(image.Error!.Message, unit)}");
        }

        using var stream = new MemoryStream();
        var written = Kerf.Drawing.Png.Write(picture, stream);
        if (written.IsFailure)
        {
            throw new AssistException($"Kerf couldn't write the picture. Kerf: {InWords.Kerfs(written.Error!.Message, unit)}");
        }

        return new Drawing(stream.ToArray(), (known ? null : Unbounded, Sided(shape, unit)) switch
        {
            (null, var side) => side,
            (var box, null) => box,
            var (box, side) => box + " " + side,
        });
    }

    // Which side of a surface is Out, which Kerf's renderer draws no differently from In (the view stripes the In side): said
    // beside the picture, at the middle of its first face.
    private static string? Sided(ModelShape shape, NumberUnit unit)
    {
        if (SurfaceValue.Of(shape) is not { } surface)
        {
            return null;
        }

        var face = surface.Shell.Faces()[0];
        var (at, way) = (face.PositionAt(0.5, 0.5), face.NormalAt(0.5, 0.5));
        static string F(double x) => NumberValue.Format(Math.Round(x, 3) + 0.0);
        static string L(double x) => InWords.Figure(x, F(x), 3);
        return InWords.In($"A surface's two sides look alike here. Its Out side faces ({F(way.X)}, {F(way.Y)}, {F(way.Z)}) at ({L(at.X)}, {L(at.Y)}, {L(at.Z)}) mm: " +
                          "Thicken's Out goes that way, and its In the other.", unit);
    }
}

/// <summary>A picture for an assistant: the PNG, and what it should know of it beside (null where nothing).</summary>
public sealed record Drawing(byte[] Png, string? Note);
