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
        Shape s = global::Kerf.Construction.Primitives.Box(40, 20, 10).Value.Shape.Moved(Placement.Translation(new Vector3D(-20, -10, 0)));
        s += global::Kerf.Construction.Primitives.Box(5, 5, 5).Value.Shape.Moved(Placement.Translation(new Vector3D(12.5, -1, 10)));
        s -= global::Kerf.Construction.Primitives.Box(4, 3, 4).Value.Shape.Moved(Placement.Translation(new Vector3D(-15, -10, 2)));
        return new Part(s);
    }

    // Inputs for each rigid operation but its shape, several each: a move, turns about tilted axes, mirrors in each
    // principal plane and a tilted one, scales up and down about a point.
    private static readonly Dictionary<string, Dictionary<string, Value>[]> Cases = new(StringComparer.Ordinal)
    {
        ["op.move"] = [new() { ["by"] = new VectorValue(5, -3, 2) }],
        ["op.rotate"] =
        [
            new() { ["axis"] = new AxisValue(Axis3D.ZAxis), ["angle"] = new NumberValue(90, Dimension.Angle) },
            new() { ["axis"] = new AxisValue(Axis3D.Through(new Point3D(3, 1, 2), new Vector3D(1, 2, 3))), ["angle"] = new NumberValue(37, Dimension.Angle) },
        ],
        ["op.mirror"] =
        [
            Mirror(Frame3D.XY), Mirror(Frame3D.XZ), Mirror(Frame3D.YZ),
            Mirror(Frame3D.At(new Point3D(2, 1, 0), new Vector3D(1, -1, 0), new Vector3D(1, 1, 0.5))),
        ],
        // Place against: the chiral solid by its bottom, its top and its side, on, flush and with axes in line, turned,
        // slid and flipped; its Face is a selection of the solid itself, the face it goes against another solid's.
        [BuiltIn.PlaceAgainst] =
        [
            Place("on", Bottom, TiltedTop()), Place("on", Top, TiltedTop()),
            Place("on", Side, TiltedTop(), ("turn", new NumberValue(37, Dimension.Angle)), ("slide-x", new NumberValue(3, Dimension.Length)),
                ("slide-y", new NumberValue(-2, Dimension.Length)), ("gap", new NumberValue(1.5, Dimension.Length))),
            Place("flush", Top, TiltedTop(), ("flip", new BooleanValue(true))),
            Place("axes", Round, Bore(), ("turn", new NumberValue(20, Dimension.Angle)), ("along", new NumberValue(4, Dimension.Length))),
            Place("axes", Round, Bore(), ("flip", new BooleanValue(true))),
        ],
        ["op.scale"] =
        [
            new() { ["factor"] = new NumberValue(0.5, Dimension.None), ["about"] = new VectorValue(1, 2, 3) },
            new() { ["factor"] = new NumberValue(2, Dimension.None), ["about"] = new VectorValue(0, 0, 0) },
        ],
    };

    // The chiral solid's faces by what they are: its bottom, its top, its −Y side; and a round one, for axes, on a chiral solid
    // with a boss.
    private static Face Bottom(Part p) => p.Faces().Where(f => f.TryGetPlane(out _)).MinBy(f => f.NormalAt().Z + 1e-3 * f.Center().Z)!;

    private static Face Top(Part p) => p.Faces().Where(f => f.TryGetPlane(out _) && f.NormalAt().Z > 0.5).MaxBy(f => f.Area)!;

    private static Face Side(Part p) => p.Faces().Where(f => f.TryGetPlane(out _) && f.NormalAt().Y < -0.5).MaxBy(f => f.Area)!;

    private static Face Round(Part p) => p.Faces().First(f => f.GeometryKind == GeometryKind.Cylinder);

    private static Part TiltedTop() => new(global::Kerf.Construction.Primitives.Box(60, 30, 8).Value.Shape.Moved(Placement.Translation(new Vector3D(-30, -15, 0))).Rotated(Axis3D.Through(new Point3D(0, 0, 0), new Vector3D(1, 1, 0)), Angle.FromDegrees(12)));

    private static Part Bore() => new(global::Kerf.Construction.Primitives.Box(30, 30, 10).Value.Shape.Moved(Placement.Translation(new Vector3D(50, 0, 0))) -
                                       global::Kerf.Construction.Primitives.Cylinder(4, 30).Value.Shape.Moved(Placement.Translation(new Vector3D(65, 15, -10))));

    // The chiral solid with a boss on its top, for a round face of its own.
    private static Part WithBoss() => new((Shape)Chiral().Shape + global::Kerf.Construction.Primitives.Cylinder(3, 6).Value.Shape.Moved(Placement.Translation(new Vector3D(-10, 0, 10))));

    private static Dictionary<string, Value> Place(string how, Func<Part, Face> mine, Part theirs, params (string Name, Value Value)[] more)
    {
        var solid = how == "axes" ? WithBoss() : Chiral();
        var given = new Dictionary<string, Value>(StringComparer.Ordinal)
        {
            ["face"] = new FacesValue(new ShapeList<Face>([mine(solid)]), solid),
            ["against"] = new FacesValue(new ShapeList<Face>([how == "axes" ? Round(theirs) : Top(theirs)]), theirs),
            ["how"] = new ChoiceValue(how),
        };
        if (how == "axes")
        {
            // The boss stands up; the bore points the way a pick of it would.
            given["face-points"] = new ChoiceValue("plus-z");
            given["against-points"] = new ChoiceValue(Planes.PickedWay(given["against"])!);
        }

        foreach (var (name, value) in more)
        {
            given[name] = value;
        }

        return given;
    }

    private static Dictionary<string, Value> Mirror(global::Kerf.Geometry.Frame3D plane) => new() { ["plane"] = new PlaneValue(plane), ["result"] = new ChoiceValue("new") };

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
                    values[p.Name] = given.GetValueOrDefault(p.Name) ?? (p.Name == shapeName || p.Name == "target" ? new PartValue(solid) : p.Default!);
                }

                var inputs = new Inputs(values);
                var transform = transformOf(inputs);
                Assert.NotNull(transform);
                var result = Assert.IsType<PartValue>(operation.Evaluate(inputs)).Part;
                // The solid moved: the chiral one, or a selection's own solid (a Place against's Face).
                var moved = given.GetValueOrDefault(shapeName) is SelectionValue { Of: Part own } ? own : solid;
                var expected = Corners(moved).Select(c => transform.Apply(c)).Select(Key).Order().ToList();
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
        values["plane"] = new PlaneValue(Frame3D.XZ);
        values["result"] = new ChoiceValue("join");
        Assert.Null(mirror.Rigid!.Value.Transform(new Inputs(values)));
    }

    private static IEnumerable<(double X, double Y, double Z)> Corners(ModelShape shape) => shape.Vertices().Select(v => (v.X, v.Y, v.Z));

    // A corner as a key, to 1e-9 mm (+0.0 so −0 and 0 are one).
    private static string Key((double X, double Y, double Z) p) =>
        FormattableString.Invariant($"{Math.Round(p.X, 9) + 0.0:F9} {Math.Round(p.Y, 9) + 0.0:F9} {Math.Round(p.Z, 9) + 0.0:F9}");
}
