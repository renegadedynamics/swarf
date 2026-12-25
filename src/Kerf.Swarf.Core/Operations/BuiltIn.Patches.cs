using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

// Kerf has a Figure of its own from 0.13.0, a number and how sure it is; this is Swarf's, a line said to a maker.
using Figure = Kerf.Swarf.Core.Values.Figure;

/// <summary>Patch, a surface across a loop of edges, and Enclose, a solid of the faces round it (docs/kerf-features.md, step 14).</summary>
public static partial class BuiltIn
{
    public const string PatchId = "op.patch";

    public const string EncloseId = "op.enclose";

    // A patch's join to what is beside it, in the words a loft's ends have.
    private static ChoiceOption[] PatchBesides => [new(FreeEnd, "Free"), new(TangentEnd, "Carry on faces"), new(CurvatureEnd, "Carry on faces, curvature too")];

    private static ValueKind[] AcrossEdges => [ValueKind.Sketch, ValueKind.Curve, ValueKind.Surface, ValueKind.List];

    /// <summary>
    /// A surface filling a loop of edges: Kerf's Patch. The edges alone are enough. How close it must come is Kerf's own, by the loop's
    /// size, unless a Tolerance is given: of all the operations that take one, the only one where a looser one makes what is otherwise
    /// refused (docs/conventions.md, "a patch fills a loop").
    /// </summary>
    private static Operation Patch() => new()
    {
        Id = PatchId, DisplayName = "Patch", Category = "Features", Icon = "layers", NameStem = "patch",
        Documentation = "A surface, with no thickness, across a closed loop of edges: a cover over an opening, or the missing face between others. It can carry on the " +
                        "faces beside it with no crease, and pass through points. It lies on its edges to within a hundred-thousandth of the loop's size, and the " +
                        "node says how close it came. Of a ball, it is the smaller of the two parts the loop leaves. Enclose it with other faces to make a solid, Thicken it, or Split a solid along it.",
        Parameters =
        [
            new Parameter("edges", "Edges", ValueKind.Edges)
            {
                AlsoAccepts = AcrossEdges, Verb = "fill", Picking = "all round the gap to fill",
                Documentation = "The edges round it, joining end to end and coming back to where they start, picked in any order; or a sketch, a closed curve, or a " +
                                "surface, for its open edge. For a loop across several solids, a List with the edges of each.",
                WhenMissing = "Choose A selector for the Patch's Edges, then click every edge round the gap.",
            },
            ChoiceOf("beside", "Beside the loop", PatchBesides, FreeEnd) with
            {
                Documentation = "How it meets what is beside it. Free: as the edges alone shape it. Carry on faces: running on from the faces beside the loop, with no " +
                                "crease along the edges they share with it; or bending as they bend there too, so a reflection runs on across the edge. That suits a loop of three to eight " +
                                "sides whose other edges leave the faces bending as they do. It can't stand square to its own loop, so it can't carry on a box's or a cylinder's walls.",
            },
            new Parameter("faces", "Faces", ValueKind.Faces)
            {
                AlsoAccepts = [ValueKind.Surface, ValueKind.List], OnlyWhen = new UsedWhen("beside", [TangentEnd, CurvatureEnd]), Picking = "the patch carries on",
                Documentation = "The faces it carries on, outside the loop, each with an edge of it: picked on a solid, or a surface; or a List of these. Along edges " +
                                "that are on none of them it is free, and the node says along how many it carries on.",
                WhenMissing = "Choose A selector for the Patch's Faces, then click the faces beside the loop, outside it, which the patch is to carry on.",
            },
            new Parameter("points", "Through points", ValueKind.List)
            {
                Item = new Parameter("point", "Point", ValueKind.Vector), Optional = true, Tucked = true, NotGiven = "not given: none",
                // Kerf holds a surface through points to no curvature (a plate), so with it there are none to give.
                OnlyWhen = new UsedWhen("beside", [FreeEnd, TangentEnd]),
                Documentation = "Points inside the loop that it passes through, to raise it or hold it in: each three lengths, or a node that gives a point; or a list of " +
                                "points a loop makes. A loop with sharp corners can often take only a slight rise: round its corners first.",
            },
            new Parameter("tolerance", "Tolerance", ValueKind.Number)
            {
                Dimension = Dimension.Length, Minimum = 0, MinimumExclusive = true, Optional = true, Tucked = true,
                NotGiven = "not given: a hundred-thousandth of the loop's size",
                Documentation = "How far off its edges and points it may be, for a loop that is refused as no patch comes near enough: try 0.005 mm, then more. Looser costs: " +
                                "the patch only nearly meets what is beside it, by as much as the node says; a solid enclosed with it is as far off there, and a later Cut or " +
                                "Join may lose detail as small as that along its edges. Leave it out unless a patch is refused.",
            },
            TryForInput(null, "it may take, for Kerf to make the surface and Swarf to look it over for folds and crossings", "a patch", TryForLonger),
        ],
        Output = ValueKind.Surface,
        Chain = Chain.Leads("edges", carriesOn: null),
        Evaluate = i =>
        {
            try
            {
                var made = Patches.Filled(Plain(i["edges"]), i.Given("faces") ? Plain(i["faces"]) : null, i.Given("points") ? PointsKept(i["points"]) : null,
                    TryForSeconds(i, TryForLonger), i.Given("tolerance") ? i.Number("tolerance") : null, i.Choice("beside") == CurvatureEnd);
                var said = made.Said.Select(s => new Notice(s.Code, s.Said) { Try = s.Try });
                var surface = SurfaceValue.From(made.Shell);
                return surface with { Figures = PatchFigures(made), Warnings = [.. surface.Warnings, .. said] };
            }
            catch (Refused refused)
            {
                return refused.Code == "swarf.patch-no-faces" ? RefusedAt(refused, "faces") : refused.Code == "swarf.patch-point-twice" ? RefusedAt(refused, "points")
                    : refused.Code == "swarf.patch-tolerance-loose" ? RefusedAt(refused, "tolerance") : Refusal(refused);
            }
        },
        Export = e =>
        {
            var more = new List<string>();
            foreach (var (name, given) in new[] { ("faces", e.Given("faces")), ("points", e.Given("points")) }.Where(x => x.Item2))
            {
                more.Add($"{name}: {e[name]}");
            }

            if (TryForSeconds(e, TryForLonger) is { } seconds)
            {
                more.Add($"seconds: {seconds}");
            }

            if (Chosen(e.Literal("beside")) == CurvatureEnd)
            {
                more.Add("curvature: true");
            }

            if (e.Given("tolerance"))
            {
                more.Add($"tolerance: {e["tolerance"]}");
            }

            return $"Patches.Patching({e["edges"]}{string.Concat(more.Select(m => $", {m}"))})";
        },
    };

    // What a patch did, in what a maker can act on: how near it is to its edges, what it carries on, the points, and how far it rises.
    private static List<Figure> PatchFigures(Patches.Patched made)
    {
        static NumberValue Length(double mm) => new(mm < 1e-7 ? 0 : mm, Dimension.Length);
        var report = made.Report;
        var figures = new List<Figure>
        {
            report.Construction == PatchConstruction.Plane ? new Figure("Shape", "flat")
                : made.Rise is not { } up ? new Figure("Shape", "curved")
                : up == 0 ? new Figure("Shape", made.Wraps ? "curved, going more than half way round" : "curved, not rising past its edges")
                : new Figure("Shape", "curved, rising about {0} past its edges", Length(Math.Round(up, 2) is > 0 and var rise ? rise : up)),
            (report.Deviation.Value < 1e-7 ? new Figure("Off its edges", "nothing: it lies on them") : report.Deviation.Value < 1e-4 ? new Figure("Off its edges", "less than {0}", new NumberValue(1e-4, Dimension.Length))
                : new Figure("Off its edges", "as much as {0}", Length(Math.Ceiling(report.Deviation.Value * 1e4) / 1e4))) with { Basis = report.Deviation.Basis },
        };
        if (report.TangentAngle is { } angle)
        {
            var (along, all) = (report.Edges.Count(e => e.TangentTo is not null), report.Edges.Length);
            var how = along == all ? (all == 1 ? "all round" : $"along all {all} edges") : $"along {along} of its {all} edges";
            // Looked for all along each edge, and so the most that was found: Kerf gives an angle bare, with no basis.
            figures.Add(angle.Degrees < 0.001 ? new Figure("Carries on", $"the faces beside it, {how}") : new Figure("Carries on", $"the faces beside it, {how}, to within {{0}}", new NumberValue(Math.Ceiling(angle.Degrees * 1e3) / 1e3, Dimension.Angle)) { Basis = Kerf.FigureBasis.Measured });
        }

        if (report.CurvatureError is { } bends)
        {
            figures.Add((bends.Value < 1e-3 ? new Figure("Bends as they do", "to within 0.1%") : new Figure("Bends as they do", $"to within {NumberValue.Format(Math.Ceiling(bends.Value * 1000) / 10)}%")) with { Basis = bends.Basis });
        }

        if (report.PointDeviations.Length > 0)
        {
            var off = report.PointDeviations.Max();
            figures.Add(off < 1e-4 ? new Figure("Off its points", "less than {0}", new NumberValue(1e-4, Dimension.Length)) : new Figure("Off its points", "as much as {0}", Length(Math.Ceiling(off * 1e4) / 1e4)));
        }

        return figures;
    }

    // A value as the shared rules take one: Kerf's shapes, and a list of them, which knows which of its items are off as the exported code's does.
    private static object Plain(Value value) => value switch
    {
        EdgesValue e => e.Edges,
        FacesValue f => f.Faces,
        SketchValue s => s.Sketch,
        CurveValue c => c.Segments,
        SurfaceValue s => s.Shown,
        PartValue p => p.Part,
        ListValue l => Lists.Without([.. l.Items.Select(Plain)], [.. l.LeftOut]),
        _ => value,
    };

    /// <summary>
    /// The solid that faces close round: Kerf's Enclose, which sews faces of any surface, each edge on two of them. What
    /// keeps them from closing is an error saying where and how wide, never a solid with a hole in it.
    /// </summary>
    private static Operation Enclose() => new()
    {
        Id = EncloseId, DisplayName = "Enclose", Category = "Features", Icon = "package", NameStem = "enclosed",
        Documentation = "A solid from the faces that close round it: patches and other surfaces, sketches of closed shapes, and faces picked on solids. They must meet edge " +
                        "to edge all round; a gap is an error saying where it is and how wide. Which way each faces doesn't matter. A new solid, or joined to the target, cut " +
                        "from it or intersected with it.",
        Parameters =
        [
            new Parameter("faces", "Faces", ValueKind.List)
            {
                AlsoAccepts = [ValueKind.Surface, ValueKind.Faces],
                Documentation = "The faces that close round the solid, in any order: a List of surfaces, sketches of closed shapes, and faces picked on a solid. For a solid's own " +
                                "faces, pick them; a solid itself is refused.",
                WhenMissing = "Add a List (under Structure) above the Enclose and put the faces that close round the solid in its block: Patches, sketches, faces picked on a " +
                              "solid. Then choose the List as the Enclose's Faces in the inspector.",
            },
            .. Combining("solid"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("faces", carriesOn: null).OrCarriesOn("target"),
        Evaluate = i =>
        {
            try
            {
                var faces = Plain(i["faces"]);
                var made = Combined(i, "solid", Patches.Enclosed(faces));
                return made is ErrorValue ? made : made with { Warnings = [.. made.Warnings, .. Patches.EnclosedWithout(faces).Select(s => new Notice(s.Code, s.Said) { Try = s.Try })] };
            }
            catch (Refused refused)
            {
                return Refusal(refused);
            }
        },
        Export = e => Combined(e, "solid", $"Patches.Enclosing({e["faces"]})"),
    };
}
