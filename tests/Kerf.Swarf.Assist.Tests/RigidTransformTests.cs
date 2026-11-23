using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// Every operation that declares itself rigid (<see cref="Operation.Rigid"/>) does to its solid exactly what its transform
/// says: the transform applied to a chiral solid's corners gives the operation's own result's corners, as sets, to
/// 1e-9 mm. A new rigid operation must be given inputs here, or this fails.
/// </summary>
public sealed class RigidTransformTests
{
    // A chiral solid: a block with a bump at one corner of its top and a notch in one side, alike in no mirror.
    private static Part Chiral()
    {
        Shape s = Solid.MakeBox(40, 20, 10).Moved(new Location(new Vector3D(-20, -10, 0)));
        s += Solid.MakeBox(5, 5, 5).Moved(new Location(new Vector3D(12.5, -1, 10)));
        s -= Solid.MakeBox(4, 3, 4).Moved(new Location(new Vector3D(-15, -10, 2)));
        return new Part(s);
    }

    // Inputs for each rigid operation but its shape, several each: a move, turns about tilted axes, mirrors in each
    // principal plane and a tilted one, scales up and down about a point.
    private static readonly Dictionary<string, Dictionary<string, Value>[]> Cases = new(StringComparer.Ordinal)
    {
        ["op.move"] = [new() { ["by"] = new VectorValue(5, -3, 2) }],
        ["op.rotate"] =
        [
            new() { ["axis"] = new AxisValue(Axis.Z), ["angle"] = new NumberValue(90, Dimension.Angle) },
            new() { ["axis"] = new AxisValue(new Axis(new Point3D(3, 1, 2), new Vector3D(1, 2, 3))), ["angle"] = new NumberValue(37, Dimension.Angle) },
        ],
        ["op.mirror"] =
        [
            Mirror(Kerf.Modeling.Plane.XY), Mirror(Kerf.Modeling.Plane.XZ), Mirror(Kerf.Modeling.Plane.YZ),
            Mirror(new Kerf.Modeling.Plane(new Point3D(2, 1, 0), new Vector3D(1, -1, 0), new Vector3D(1, 1, 0.5))),
        ],
        ["op.scale"] =
        [
            new() { ["factor"] = new NumberValue(0.5, Dimension.None), ["about"] = new VectorValue(1, 2, 3) },
            new() { ["factor"] = new NumberValue(2, Dimension.None), ["about"] = new VectorValue(0, 0, 0) },
        ],
    };

    private static Dictionary<string, Value> Mirror(Kerf.Modeling.Plane plane) => new() { ["plane"] = new PlaneValue(plane), ["result"] = new ChoiceValue("new") };

    [Fact]
    public void Each_rigid_operation_moves_its_solid_as_its_transform_says()
    {
        var rigid = Registry.Default.All.Where(o => o.Rigid is not null).Select(o => o.Id).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(Cases.Keys.Order(StringComparer.Ordinal), rigid);
        var solid = Chiral();
        foreach (var operation in Registry.Default.All.Where(o => o.Rigid is not null))
        {
            var (shapeName, transformOf) = operation.Rigid!.Value;
            foreach (var given in Cases[operation.Id])
            {
                var values = new Dictionary<string, Value>(StringComparer.Ordinal);
                foreach (var p in operation.Parameters)
                {
                    values[p.Name] = p.Name == shapeName || p.Name == "target" ? new PartValue(solid) : given.GetValueOrDefault(p.Name) ?? p.Default!;
                }

                var inputs = new Inputs(values);
                var transform = transformOf(inputs);
                Assert.NotNull(transform);
                var result = Assert.IsType<PartValue>(operation.Evaluate(inputs)).Part;
                var expected = Corners(solid).Select(c => transform.Apply(c)).Select(Key).Order().ToList();
                var actual = Corners(result).Select(Key).Order().ToList();
                Assert.Equal(expected, actual);
            }
        }
    }

    // A joined mirror (its solid and its image together) isn't rigid: it declares no transform.
    [Fact]
    public void A_mirror_joined_to_its_solid_is_no_rigid_step()
    {
        var mirror = Registry.Default.Find("op.mirror")!;
        var values = mirror.Parameters.ToDictionary(p => p.Name, p => p.Default ?? new PartValue(Chiral()), StringComparer.Ordinal);
        values["plane"] = new PlaneValue(Kerf.Modeling.Plane.XZ);
        values["result"] = new ChoiceValue("join");
        Assert.Null(mirror.Rigid!.Value.Transform(new Inputs(values)));
    }

    private static IEnumerable<(double X, double Y, double Z)> Corners(ModelShape shape) => shape.Vertices().Select(v => (v.X, v.Y, v.Z));

    // A corner as a key, to 1e-9 mm (+0.0 so −0 and 0 are one).
    private static string Key((double X, double Y, double Z) p) =>
        FormattableString.Invariant($"{Math.Round(p.X, 9) + 0.0:F9} {Math.Round(p.Y, 9) + 0.0:F9} {Math.Round(p.Z, 9) + 0.0:F9}");
}
