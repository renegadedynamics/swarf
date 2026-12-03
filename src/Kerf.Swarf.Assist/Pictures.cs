using Kerf.Drawing;
using Kerf.Meshing;
using Kerf.Modeling;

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

    /// <summary>A PNG of a shape, from a view (iso, top, front or right), with faces (by their number) marked.</summary>
    public static byte[] Png(ModelShape shape, string view = "iso", int width = 800, int height = 600, IReadOnlyCollection<int>? marked = null)
    {
        var camera = view.ToLowerInvariant() switch
        {
            "iso" or "isometric" => Camera.Isometric,
            "top" => Camera.Top,
            "front" => Camera.Front,
            "right" => Camera.Right,
            _ => throw new AssistException($"There is no view \"{view}\"; the views are {string.Join(", ", Views)}."),
        };

        var s = shape.AsShape();
        var options = Renderer.DefaultMeshOptions(s);
        // Kerf's size of a shape it can't bound (a damaged face's whole-space box) would mesh it at an absurd deflection,
        // a few triangles drawn as the part: it is meshed as fine as the view meshes it instead, by its edges' extent.
        var (viewed, bounded) = Kerf.Swarf.Scene.ViewTolerances.For(shape);
        if (!bounded)
        {
            options = options with { LinearDeflection = viewed.Linear };
        }

        var mesh = s.Mesh(options);
        if (!mesh.TryGetValue(out var m))
        {
            throw new AssistException($"Kerf couldn't mesh the result to draw it. Kerf: {mesh.Error!.Message}");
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
            throw new AssistException($"Kerf couldn't draw the result. Kerf: {image.Error!.Message}");
        }

        using var stream = new MemoryStream();
        var written = Kerf.Drawing.Png.Write(picture, stream);
        if (written.IsFailure)
        {
            throw new AssistException($"Kerf couldn't write the picture. Kerf: {written.Error!.Message}");
        }

        return stream.ToArray();
    }
}
