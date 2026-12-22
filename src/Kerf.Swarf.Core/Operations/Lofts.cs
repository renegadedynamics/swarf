using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The rules of Loft as one piece of code, which the node runs and the C# export writes into the class it exports (C9: it
/// runs without Swarf), so the graph and the code can't disagree: what the node refuses, the code refuses, with the same
/// code. Between the markers only Kerf, System and LINQ are used, and every type is written as the exported file's usings
/// find it.
/// <para>
/// The loft itself is Kerf's. What is Swarf's: which of the list's items are sections and which a point; that a line gives a
/// direction and never a way along it, as only one way can leave a section (<see cref="Lofted"/>); and that an end asked for is
/// read back from Kerf's report, so a loft that didn't make it is refused rather than shown as if it had (<see cref="Held"/>).
/// </para>
/// </summary>
public static class Lofts
{
    /// <summary>What a loft is refused by where its list isn't one it can pass through.</summary>
    public const string Sections = "swarf.loft";

    /// <summary>An end that asks of a point what only a section with edges has: faces beside it, or sides to lean.</summary>
    public const string PointEnd = "swarf.loft-point-end";

    /// <summary>An end Kerf's own report says isn't as asked.</summary>
    public const string EndMissed = "swarf.loft-end-missed";

    /// <summary>The warning of a curvature end that was searched for a miss, not proved to have none.</summary>
    public const string EndUnproved = "swarf.loft-end-unproved";

    /// <summary>The warning of an end whose weight is so small that it turns away at once, and looks like a crease.</summary>
    public const string EndAbrupt = "swarf.loft-end-abrupt";

    // <exported>
    // Kerf holds a tangent, leaning or curvature end within 1e-7 rad of what is asked, and a curvature within 1e-6 of its
    // size: a report past these is an end not made, whatever Kerf says of the rest.
    private const double AngleHeld = 1e-6, CurvatureHeld = 2e-6;

    // The least weight whose turn reads as a curve. Kerf holds an end at the section itself, however small its weight, but the
    // turn away from it tightens as the weight's square, at any size of loft: measured on lofts turning by 9, 22 and 45
    // degrees, at 1 a tenth of the turn or less is made within a hundredth of the loft's height, at 0.1 about half to three quarters, at
    // 0.01 all but a few hundredths, which nobody can tell from a crease. It is a warning and not a refusal, as a long loft
    // leaning hard builds only with a small weight.
    private const double LeastWeight = 0.1;

    /// <summary>The loft through a list's items, as the exported code makes it before any target: the node's own three steps,
    /// Kerf's warnings and Swarf's kept as every step's are (<see cref="Warned"/>).</summary>
    public static Part Made(System.Collections.Generic.IEnumerable<object> items, ModelLoftOptions options)
    {
        var sections = SectionsOf([.. items]);
        var lofted = Warned.Value(Lofted(sections, options));
        Warned.Keep(Held(lofted, sections));
        return lofted.Part;
    }

    /// <summary>Kerf's loft through the sections, its result as Kerf gives it. An edge or an axis gives a line, and which way
    /// along it is nobody's choice: only one way leaves the first section for the next, or goes on into the last. So where
    /// Kerf finds a direction pointing back, it is turned round, and any other failure is Kerf's to say. Kerf checks both
    /// before it builds anything.</summary>
    public static global::Kerf.Result<LoftedPart> Lofted(System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options, int turned = 0)
    {
        PointEnds(sections, options);
        var result = global::Kerf.Modeling.Operations.Loft(sections, options);
        return turned < 2 && Backwards(result) is { } at
            ? Lofted(sections, at == 0 ? options with { Start = Turned(options.Start) } : options with { End = Turned(options.End) }, turned + 1)
            : result;
    }

    /// <summary>Both ends held to what was asked of them, refused where one isn't so; and what there is to warn of.</summary>
    public static System.Collections.Generic.List<global::Kerf.Diagnostic> Held(LoftedPart lofted, System.Collections.Generic.IReadOnlyList<Shape> sections) =>
        [.. new[] { (End: lofted.Report.Start, First: true), (End: lofted.Report.End, First: false) }
            .SelectMany(e => e.End is null ? [] : Held(e.End, e.First, sections[e.First ? 0 : ^1].Type == ShapeKind.Vertex))];

    /// <summary>What Kerf is given for a list's items: sketches of one face each, and a point (a vector, or a sketch of one
    /// point alone) first or last, where the loft closes to a tip; refused by its place in the list where it is neither.</summary>
    public static System.Collections.Generic.List<Shape> SectionsOf(System.Collections.Generic.IReadOnlyList<object> items)
    {
        if (items.Count < 2)
        {
            throw new Refused("swarf.loft", $"A loft needs at least two sections; the list has {items.Count}.",
                "Put the sketches to loft through in the list's block, in order, each on a plane of its own.");
        }

        var sections = items.Select((item, n) => item switch
        {
            Vector3D v => At(new Point3D(v.X, v.Y, v.Z)),
            Point3D p => At(p),
            Sketch s when s.Faces().Count == 0 && s.Edges().Count == 0 && s.Vertices() is [var only] => At(only.Center()),
            Sketch s when s.Faces().Count > 1 => throw new Refused("swarf.loft", $"Section {n + 1} has {s.Faces().Count} separate faces, and a loft carries one from section to section.",
                "Draw each in a sketch of its own and make a loft of each, joining them after; or join them into one shape."),
            Sketch s => (Shape)s.Shape,
            _ => throw new Refused("swarf.wrong-argument", $"Sections must all be sketches, or a point first or last; item {n} is neither."),
        }).ToList();
        for (var n = 1; n < sections.Count - 1; n++)
        {
            if (sections[n].Type == ShapeKind.Vertex)
            {
                throw new Refused("swarf.loft", $"Section {n + 1} is a point, and a loft can close to a point only at its first or last section.",
                    "Move the point to the start or the end of the list, or make two lofts that meet at it.");
            }
        }

        if (sections.All(s => s.Type == ShapeKind.Vertex))
        {
            throw new Refused("swarf.loft", "Both sections are points, so there is nothing to loft: at least one must be a sketch.",
                "Add a sketch between the two points, for a shape that closes at both ends.");
        }

        return sections;
    }

    private static Shape At(Point3D p) => global::Kerf.Construction.ShapeFactory.VertexAt(p);

    // What an end asks that a point hasn't got, said as that before Kerf refuses it as options that conflict.
    private static void PointEnds(System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options)
    {
        foreach (var (section, end, name) in new[] { (sections[0], options.Start, "first"), (sections[^1], options.End, "last") })
        {
            var lacks = section.Type != ShapeKind.Vertex ? null : end switch
            {
                SectionCondition.Tangent or SectionCondition.Curvature => "there are no faces beside it to carry on",
                SectionCondition.Perpendicular { Taper: var taper } when taper != default => "it has no sides to lean: a taper there means nothing",
                _ => null,
            };
            if (lacks is not null)
            {
                throw new Refused("swarf.loft-point-end", $"The loft's {name} section is a point, so {lacks}.",
                    "Make that end Square to the section with no taper, or Along a direction, for a rounded nose; or Free, for a sharp tip.");
            }
        }
    }

    // Which end's direction points back against the loft (0 the first), where that is all Kerf refused.
    private static int? Backwards(global::Kerf.Result<LoftedPart> result) =>
        result.Diagnostics.FirstOrDefault(d => d.IsError) is { } refused && refused.Code.Value == "modeling.loft-direction-not-along" &&
        refused.TryGetValue("cosine", out var cosine) && cosine < -1e-3 && refused.TryGetValue("section", out var section) ? (int)section : null;

    private static SectionCondition Turned(SectionCondition end) =>
        end is SectionCondition.Along along ? new SectionCondition.Along(along.Direction * -1, along.Weight) : end;

    // An end held to what was asked of it, by Kerf's report of the surface it made: refused where it isn't; warned of where
    // its curvature was only searched, or its weight (the one it was made with, Kerf's own where none was given) is too small
    // for anybody to see it.
    private static System.Collections.Generic.IEnumerable<global::Kerf.Diagnostic> Held(LoftReport.EndReport end, bool first, bool point)
    {
        if (end.Requested is SectionCondition.Free)
        {
            yield break;
        }

        var which = first ? "leaves its first section" : "arrives at its last section";
        if (end.AngleFromRequested is not { } off || !(off.Radians <= AngleHeld) ||
            end.Requested is SectionCondition.Curvature && !(end.CurvatureFromRequested <= CurvatureHeld))
        {
            throw new Refused("swarf.loft-end-missed", $"The loft {which} otherwise than asked, by Kerf's own measure, so it was refused.",
                "Make that end Free, or change its weight; and please report it, with the file.");
        }

        if (end.Requested is SectionCondition.Curvature && end.Proved != true)
        {
            yield return global::Kerf.Diagnostic.Warning(new global::Kerf.DiagnosticCode("swarf.loft-end-unproved"),
                $"The loft {which} bending as the faces do wherever it was measured, but Kerf can't prove it everywhere on a face of this kind.")
                .WithValue("section", first ? 0 : 1);
        }

        if (end.Weight is { } weight && weight < LeastWeight)
        {
            yield return global::Kerf.Diagnostic.Warning(new global::Kerf.DiagnosticCode("swarf.loft-end-abrupt"),
                $"The loft {which} as asked for so short a way, with a weight under {LeastWeight}, that {(point ? "its nose is as good as sharp" : "any turn there looks like a crease")}.")
                .WithValue("section", first ? 0 : 1).WithValue("weight", weight).WithValue("point", point ? 1 : 0);
        }
    }
    // </exported>
}
