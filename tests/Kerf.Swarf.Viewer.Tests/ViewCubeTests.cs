using System.Numerics;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>The view cube: 26 regions, each found where it is drawn.</summary>
public sealed class ViewCubeTests
{
    private const int W = 800;

    private static Camera Looking(Vector3 direction)
    {
        var (yaw, pitch) = Camera.Looking(direction);
        return new Camera { Pose = new CameraPose(Vector3.Zero, yaw, pitch) };
    }

    private static (double X, double Y) CubeCentre(double scale = 1)
    {
        var (left, top, side) = ViewCube.Rect(W, scale);
        return (left + side / 2.0, top + side / 2.0);
    }

    [Fact]
    public void Region_numbers_round_trip_and_the_mesh_has_all_26()
    {
        var regions = new HashSet<int>();
        var mesh = ViewCube.Mesh();
        Assert.Equal(6 * 9 * 6 * ViewCube.MeshStride, mesh.Length);
        for (var i = 6; i < mesh.Length; i += ViewCube.MeshStride)
        {
            var n = (int)mesh[i];
            regions.Add(n);
            Assert.Equal(n, ViewCube.Number(ViewCube.RegionOf(n)));
        }

        Assert.Equal(26, regions.Count);
        Assert.DoesNotContain(13, regions); // the centre
    }

    [Theory]
    [InlineData(0, 1, 0, 0, -1, 0)]      // looking along +Y: the front
    [InlineData(0, 0, -1, 0, 0, 1)]      // looking down: the top
    [InlineData(-1, 0, 0, 1, 0, 0)]      // looking along −X: the right
    [InlineData(-1, 1, -1, 1, -1, 1)]    // the isometric view: the corner nearest the eye
    public void The_middle_of_the_cube_is_the_region_facing_the_eye(float dx, float dy, float dz, float rx, float ry, float rz)
    {
        var (x, y) = CubeCentre();
        Assert.Equal(new Vector3(rx, ry, rz), ViewCube.Pick(Looking(new Vector3(dx, dy, dz)), x, y, W, 1));
    }

    [Fact]
    public void Towards_a_faces_side_is_its_edge_region()
    {
        // Looking along +Y at the front, the top of the cube on screen is the front-top edge.
        var (left, top, side) = ViewCube.Rect(W, 2);
        var x = left + side / 2.0;
        var y = top + side * (0.5 - 0.5 * 0.9 / ViewCube.ViewHalfWidth); // 90% of the way up the front face
        Assert.Equal(new Vector3(0, -1, 1), ViewCube.Pick(Looking(Vector3.UnitY), x, y, W, 2));
    }

    [Fact]
    public void Outside_the_cube_is_no_region()
    {
        var (left, top, side) = ViewCube.Rect(W, 1);
        Assert.Null(ViewCube.Pick(Looking(Vector3.UnitY), left - 5, top + side / 2.0, W, 1));
        Assert.Null(ViewCube.Pick(Looking(Vector3.UnitY), left + 2, top + 2, W, 1)); // in the square, beside the cube
    }

    [Fact]
    public void The_labels_read_from_outside()
    {
        foreach (var (name, normal, right, up) in ViewCube.Faces)
        {
            Assert.Equal(normal, Vector3.Cross(right, up)); // so the text isn't mirrored
            Assert.False(string.IsNullOrEmpty(name));
        }
    }
}
