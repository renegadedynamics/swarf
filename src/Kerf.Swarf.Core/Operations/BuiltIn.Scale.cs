using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Scale (phase 3's feature depth, 21 November 2026): a solid or a sketch made larger or smaller by a factor about a
/// point, the same in every direction. Kerf 0.9.0 scales uniformly exactly, keeping every face's kind (a hole stays a
/// cylinder); it scales by a factor along each axis only by turning the geometry into splines, so a round hole would no
/// longer be round, or a cylinder, to any selector: that isn't offered.
/// </summary>
public static partial class BuiltIn
{
    /// <summary>The warning of a scale by 1, which leaves the shape as it is.</summary>
    public const string ScaleOne = "swarf.scale-one";

    /// <summary>The error of a scale by zero or less.</summary>
    public const string ScaleFactor = "swarf.scale-factor";

    private static Operation Scale() => new()
    {
        Id = "op.scale", DisplayName = "Scale", Category = "Placing", Icon = "maximize", NameStem = "scaled",
        Documentation = "Makes a solid or a sketch larger or smaller by a factor, the same in every direction, about a point: the origin unless " +
                        "you give another. 2 doubles every size; 0.5 halves it. Holes stay round, and their sizes scale too.",
        Parameters =
        [
            Shape("shape", "Shape") with { Verb = "scale", Documentation = "The solid or the sketch to scale." },
            new Parameter("factor", "Factor", ValueKind.Number)
            {
                Dimension = Dimension.None, Default = new NumberValue(2, Dimension.None),
                Documentation = "How many times larger: 2 doubles every size, 0.5 halves it. More than 0.",
            },
            new Parameter("about", "About", ValueKind.Vector)
            {
                Default = new VectorValue(0, 0, 0),
                Documentation = "The point that stays where it is: everything else moves away from it, or towards it. The origin by default.",
            },
        ],
        Output = ValueKind.Any,
        OutputFollows = "shape",
        Chain = Chain.Leads("shape", carriesOn: "shape"),
        Evaluate = EvaluateScale,
        Export = e => $"Scale({e["shape"]}, {e["factor"]}, {AsPoint(e["about"])})",
    };

    private static Value EvaluateScale(Inputs i)
    {
        var factor = i.Number("factor");
        if (factor <= 0)
        {
            return factor == 0
                ? new ErrorValue(ScaleFactor, "A factor of 0 would shrink it to nothing.")
                {
                    Try = "Give a factor more than 0: 0.5 halves every size, 2 doubles it.",
                }
                : new ErrorValue(ScaleFactor, $"A factor of {NumberValue.Format(factor)} is less than 0, which would turn it inside out through the point, mirrored.")
                {
                    Try = $"To mirror it, use Mirror; to scale it, give a factor more than 0 ({NumberValue.Format(-factor)}, say), then mirror it if you mean to.",
                };
        }

        var about = i.Vector("about").ToVector();
        var point = new Point3D(about.X, about.Y, about.Z);
        if (factor == 1)
        {
            // Given back as it was, with its record, which is of the node it came from: the evaluator marks it as making nothing.
            return i["shape"] with
            {
                Warnings = [new Notice(ScaleOne, "A factor of 1 leaves it as it is: nothing is scaled.")
                {
                    Try = "Give a factor more than 1 to enlarge it, or between 0 and 1 to shrink it.",
                }],
            };
        }

        return SameKind(i["shape"], i["shape"] is SketchValue s
                ? Kerf.Modeling.Operations.Scale(s.Sketch, factor, point)
                : Kerf.Modeling.Operations.Scale(i.Part("shape"), factor, point),
            Scaling(point, factor));
    }

    /// <summary>A point scaled about another, as Scale scales a sketch's own plane with it (D10).</summary>
    private static Func<Point3D, Point3D> Scaling(Point3D about, double factor) =>
        p => new Point3D(about.X + factor * (p.X - about.X), about.Y + factor * (p.Y - about.Y), about.Z + factor * (p.Z - about.Z));

    // A vector's C# (new Vector3D(…)) as the point Kerf's Scale takes.
    private static string AsPoint(string vector) => $"new Point3D(({vector}).X, ({vector}).Y, ({vector}).Z)";
}
