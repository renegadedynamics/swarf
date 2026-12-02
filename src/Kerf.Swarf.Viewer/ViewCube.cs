using System.Numerics;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.Viewer;

/// <summary>
/// The view cube (vision.md), drawn by the viewer itself (C17) in a corner. It turns with the camera; clicking one of
/// its 26 regions (6 faces, 12 edges, 8 corners) turns the camera to look from that side. A region is named by its
/// direction from the cube's centre, each component −1, 0 or 1: (0, 0, 1) is the top face, (1, −1, 1) a corner.
/// Each face carries its name. The front faces −Y, so the front view looks along +Y with Z up.
/// </summary>
public static class ViewCube
{
    /// <summary>The cube's size and its margin from the corner, in device-independent pixels.</summary>
    public const float Size = 110, Margin = 12;

    /// <summary>How far in from each face's border the edge and corner regions reach, of the half-width 1.</summary>
    public const float Band = 0.3f;

    /// <summary>Half the width of the orthographic view the cube is drawn in (it must hold the cube's diagonal).</summary>
    public const float ViewHalfWidth = 1.85f;

    /// <summary>Where the cube is drawn, in device pixels with the origin top left: its square's left, top and side.</summary>
    public static (int X, int Y, int Side) Rect(int width, double scale)
    {
        var side = (int)(Size * scale);
        var margin = (int)(Margin * scale);
        return (width - side - margin, margin, side);
    }

    /// <summary>The level button's height, in device-independent pixels, and its gap below the cube.</summary>
    public const float LevelHeight = 24, LevelGap = 6;

    /// <summary>Where the level button is drawn while the view is rolled (the roll ruling in C15): under the cube, as wide
    /// as it, in device pixels.</summary>
    public static PixelRect LevelRect(int width, double scale)
    {
        var (left, top, side) = Rect(width, scale);
        return new PixelRect(left, top + side + (float)(LevelGap * scale), side, (float)(LevelHeight * scale));
    }

    /// <summary>The level button's words.</summary>
    public const string LevelLabel = "Level the view";

    /// <summary>A region's number for the shader (0 to 26; 13, the centre, is never a region).</summary>
    public static int Number(Vector3 region) => (int)((region.X + 1) * 9 + (region.Y + 1) * 3 + (region.Z + 1));

    public static Vector3 RegionOf(int number) => new(number / 9 - 1, number / 3 % 3 - 1, number % 3 - 1);

    /// <summary>The camera looking at the cube: the main camera's direction, orthographic, from outside the cube.</summary>
    public static Matrix4x4 ViewProjection(Camera camera)
    {
        var view = Matrix4x4.CreateLookAt(-camera.Forward * 5, Vector3.Zero, camera.Up);
        return view * Matrix4x4.CreateOrthographic(2 * ViewHalfWidth, 2 * ViewHalfWidth, 0.1f, 10);
    }

    /// <summary>The region under a pixel, or null if the pixel isn't on the cube.</summary>
    public static Vector3? Pick(Camera camera, double x, double y, int width, double scale)
    {
        var (left, top, side) = Rect(width, scale);
        var u = (float)((x - left) / side * 2 - 1);
        var v = (float)(1 - (y - top) / side * 2);
        if (u is < -1 or > 1 || v is < -1 or > 1)
        {
            return null;
        }

        var origin = -camera.Forward * 5 + (camera.Right * u + camera.Up * v) * ViewHalfWidth;
        var ray = new Ray(origin, camera.Forward);
        if (new Bounds(-Vector3.One, Vector3.One).Enter(ray) is not { } t)
        {
            return null;
        }

        var p = ray.At(t);
        static float Classify(float c) => c >= 1 - Band - 1e-4f ? 1 : c <= -(1 - Band) + 1e-4f ? -1 : 0;
        return new Vector3(Classify(p.X), Classify(p.Y), Classify(p.Z));
    }

    /// <summary>The faces' names, in the order of the label texture's cells, with each face's outward direction and the
    /// directions the text runs (right) and stands (up), reading it from outside.</summary>
    public static IReadOnlyList<(string Name, Vector3 Normal, Vector3 Right, Vector3 Up)> Faces { get; } =
    [
        ("FRONT", -Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ),
        ("BACK", Vector3.UnitY, -Vector3.UnitX, Vector3.UnitZ),
        ("RIGHT", Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ),
        ("LEFT", -Vector3.UnitX, -Vector3.UnitY, Vector3.UnitZ),
        ("TOP", Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY),
        ("BOTTOM", -Vector3.UnitZ, Vector3.UnitX, -Vector3.UnitY),
    ];

    /// <summary>Floats a vertex in <see cref="Mesh"/>: position, normal, region number, label texture coordinates.</summary>
    public const int MeshStride = 9;

    /// <summary>
    /// The cube's triangles (see <see cref="MeshStride"/>). Each face is a 3 × 3 grid of patches, so every patch is wholly
    /// one region; the texture coordinates place the face's cell of the label texture (one cell a face, side by side).
    /// </summary>
    public static float[] Mesh()
    {
        var data = new List<float>();
        float[] cuts = [-1, -1 + Band, 1 - Band, 1];
        for (var cell = 0; cell < Faces.Count; cell++)
        {
            var (_, n, right, up) = Faces[cell];
            for (var i = 0; i < 3; i++)
            {
                for (var j = 0; j < 3; j++)
                {
                    var region = n + right * (i - 1) + up * (j - 1);
                    Vector3 Corner(int di, int dj) => n + right * cuts[i + di] + up * cuts[j + dj];
                    // Right × up is the outward normal, so these wind counter-clockwise seen from outside.
                    foreach (var p in new[] { Corner(0, 0), Corner(1, 0), Corner(1, 1), Corner(0, 0), Corner(1, 1), Corner(0, 1) })
                    {
                        var s = (Vector3.Dot(p, right) + 1) / 2;
                        var t = (Vector3.Dot(p, up) + 1) / 2;
                        // The texture's first row is the image's top.
                        data.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, Number(region), (cell + s) / Faces.Count, 1 - t]);
                    }
                }
            }
        }

        return [.. data];
    }

    /// <summary>The cube's outline and the patch borders, as line segments (x, y, z each end), just outside the faces.</summary>
    public static float[] Outline()
    {
        var data = new List<float>();
        float[] cuts = [-1, -1 + Band, 1 - Band, 1];
        for (var axis = 0; axis < 3; axis++)
        {
            foreach (var sign in new[] { -1f, 1f })
            {
                var n = Axis(axis) * sign * 1.002f;
                var (ua, va) = ((axis + 1) % 3, (axis + 2) % 3);
                foreach (var c in cuts)
                {
                    foreach (var (a, b) in new[] { (Axis(ua) * c + Axis(va) * -1, Axis(ua) * c + Axis(va)), (Axis(va) * c + Axis(ua) * -1, Axis(va) * c + Axis(ua)) })
                    {
                        var (p, q) = (n + a, n + b);
                        data.AddRange([p.X, p.Y, p.Z, q.X, q.Y, q.Z]);
                    }
                }
            }
        }

        return [.. data];
    }

    private static Vector3 Axis(int i) => i switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ };
}
