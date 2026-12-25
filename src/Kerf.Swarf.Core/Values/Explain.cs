using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Values;

/// <summary>
/// The one table (D17 of docs/format-4.md) that turns a code of Kerf's, for a given operation, into Swarf's message and
/// what to try. Kerf's own words are never the message: they stay as the detail, shown under it. A code the table doesn't
/// know reads plainly, "Kerf couldn't build this fillet", with Kerf's words as the detail, so a new code of Kerf's is never
/// worse than said plainly.
/// </summary>
/// <remarks>
/// Kerf's codes are read, never its sentences, and the numbers it carries by name (<c>Diagnostic.Values</c>, from Kerf
/// 0.10.0: request 14): a fillet's most that fits (<c>limit</c>), a shell's walls past which none can fit (<c>bound</c>).
/// A number Kerf doesn't carry stays in its words, the detail. A limit is said as what fits under it, cut down so that all
/// under the figure fits ("a radius under 4.995 mm fits"), and what to try as the hundredth at or below it less Kerf's
/// thousandth, which Kerf says builds; a bound is said only as what can't work, never as what fits, rounded up so that
/// nothing over the figure fits, as Kerf's diagnostics.md asks.
/// </remarks>
public static class Explain
{
    /// <summary>A Kerf error's message before it is said for its operation.</summary>
    public const string General = "Kerf couldn't do this.";

    /// <summary>A Kerf warning's message before it is said for its operation.</summary>
    public const string GeneralWarning = "Kerf warns about this result.";

    // What the operations make, as a maker says it: "Kerf couldn't build this fillet".
    private static readonly Dictionary<string, string> Nouns = new(StringComparer.Ordinal)
    {
        ["op.fillet"] = "fillet", ["op.chamfer"] = "chamfer", ["op.shell"] = "shell", ["op.draft"] = "draft", ["op.move-faces"] = "move",
        ["op.loft"] = "loft", ["op.surface-loft"] = "surface", ["op.patch"] = "patch", ["op.enclose"] = "solid", ["op.sweep"] = "sweep", ["op.extrude"] = "extrusion",
        ["op.revolve"] = "revolution", ["op.thicken"] = "thickening", ["op.join"] = "join",
        ["op.cut"] = "cut", ["op.intersect"] = "intersection", ["op.split"] = "split",
        ["op.hole"] = "hole", ["op.mirror"] = "mirror", ["op.pattern-line"] = "pattern", ["op.pattern-circle"] = "pattern", ["op.pattern-path"] = "pattern",
        ["op.move"] = "move", ["op.rotate"] = "rotation", ["op.scale"] = "scale", ["curve.helix"] = "helix", ["sketch.text"] = "text",
        ["sketch.regions"] = "set of regions", ["sketch.round-corners"] = "rounding", ["sketch.chamfer-corners"] = "chamfer", ["sketch.superellipse"] = "superellipse",
        ["sketch.hull"] = "hull", ["sketch.full-round"] = "full round", ["sketch.line-to-shape"] = "band", ["sketch.section"] = "section", ["sketch.project"] = "projection", ["op.offset"] = "offset",
        [Operations.Flow.Sketch] = "sketch", ["sketch.place"] = "placed sketch", ["plane.offset"] = "plane", ["plane.of-face"] = "plane",
        ["point.along"] = "point", ["point.meeting"] = "point",
        ["curve.line"] = "line", ["curve.polyline"] = "polyline", ["curve.spline"] = "spline", ["curve.of-edges"] = "curve",
        ["export"] = "export", ["measure"] = "measurement",
    };

    /// <summary>What an operation makes, as "Kerf couldn't build this …" says it.</summary>
    public static string Noun(string operation, string? display = null) =>
        Nouns.TryGetValue(operation, out var noun) ? noun
        : operation.StartsWith("part.", StringComparison.Ordinal) && display is not null ? display.ToLowerInvariant()
        : display?.ToLowerInvariant() ?? "result";

    /// <summary>The value a notice has beside Kerf's own where Kerf gave it on a sweep, and not on what the sweep's node did after.</summary>
    internal const string OfSweep = "swarf.of-sweep";

    // Kerf's diagnostics on sweeps, by the object itself, which a solid made from one carries; weak, so one goes when nothing holds it.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Kerf.Diagnostic, object> Sweeps = [];

    /// <summary>Marks what Kerf said of a sweep as the sweep's own (<see cref="OfSweep"/>).</summary>
    internal static void IsSweeps(IEnumerable<Kerf.Diagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics)
        {
            Sweeps.AddOrUpdate(diagnostic, OfSweep);
        }
    }

    /// <summary>Kerf's figures on a warning, and whether it is a sweep's own.</summary>
    internal static IReadOnlyList<(string Name, double Value)> ValuesOf(Kerf.Diagnostic diagnostic) =>
        [.. diagnostic.Values.Select(v => (v.Name, v.Value)), .. Sweeps.TryGetValue(diagnostic, out _) ? new[] { (OfSweep, 1.0) } : []];

    /// <summary>What Swarf knows about one failure: the operation, its inputs where they're known, and the error.</summary>
    private sealed record Case(string Operation, string Noun, Operations.Inputs? Inputs, IReadOnlyList<Place> Where, IReadOnlyList<string> Codes,
                               IReadOnlyList<(string Code, string Name, double Value)> Values)
    {
        public bool Has(string code) => Codes.Any(c => Matches(code, c));

        /// <summary>The number Kerf's error of this code carries by this name (<c>limit</c>, <c>bound</c>), if any.</summary>
        public double? Value(string code, string name) =>
            Values.Where(v => v.Code == code && v.Name == name).Select(v => (double?)v.Value).FirstOrDefault();

        /// <summary>Whether a Join, a Cut or an Intersect was given sketches, not solids (D12): its target says.</summary>
        public bool Sketches
        {
            get
            {
                try
                {
                    return Inputs?["target"] is SketchValue;
                }
                catch (KeyNotFoundException)
                {
                    return false;
                }
            }
        }

        /// <summary>What an input was given; null where that isn't known.</summary>
        public Value? Input(string name)
        {
            try
            {
                return Inputs?[name];
            }
            catch (KeyNotFoundException)
            {
                return null;
            }
        }

        public double? Number(string name)
        {
            try
            {
                return Inputs?[name] is NumberValue n ? n.Number : null;
            }
            catch (KeyNotFoundException)
            {
                return null;
            }
        }

        // Never "0 mm" for a size that isn't nought: one under the four places is said to four significant figures.
        public string Mm(string name) => Number(name) is { } x ? $"{(NumberValue.Format(Math.Abs(x)) is "0" && x != 0 ? Beside(Math.Abs(x), 0) : InWords.Figure(Math.Abs(x), NumberValue.Format(Math.Abs(x)), 4))} mm" : "this";

        /// <summary>The maker's own figure, as <see cref="Mm"/> says it but with places enough to differ from Kerf's figure
        /// <paramref name="kerf"/> it is said beside: a thickness of 9.9999999 against a limit of 10 is "9.9999999 mm", where
        /// to four places it read "10 mm", the limit itself.</summary>
        public string MmBeside(string name, double kerf) => Number(name) is { } x ? $"{Beside(Math.Abs(x), kerf)} mm" : "this";

        /// <summary>The maker's size that failed and Kerf's bound beside it (<see cref="Ordered"/>); with no size given,
        /// "this" and the bound alone.</summary>
        public (string Size, string? Bound) SizeAndBound(string name, double bound) =>
            Number(name) is { } x ? Ordered(Math.Abs(x), bound) : ("this", Over(bound));

        public int Count(string name)
        {
            try
            {
                return Inputs?[name] switch { EdgesValue e => e.Edges.Count, FacesValue f => f.Faces.Count, _ => 0 };
            }
            catch (KeyNotFoundException)
            {
                return 0;
            }
        }
    }

    // A code in the table matches a code given exactly, or as a family: "offset.*" matches "offset.too-large", and
    // "construction.loft-*" matches "construction.loft-sections-differ" (it matched nothing while only ".*" was read).
    private static bool Matches(string pattern, string code) =>
        pattern.EndsWith('*') ? code.StartsWith(pattern[..^1], StringComparison.Ordinal) : pattern == code;

    /// <summary>One row: for these operations (any, if empty), when Kerf gave one of these codes, Swarf's message and what to try;
    /// null where the row has nothing to say of this case after all, and a later one may.</summary>
    private sealed record Row(string[] Operations, string[] Codes, Func<Case, (string Message, string? Try)?> Say);

    private static readonly string[] Booleans = ["op.join", "op.cut", "op.intersect", "op.split", "op.hole",
                                                 "op.mirror", "op.pattern-line", "op.pattern-circle", "op.pattern-path", "op.extrude",
                                                 "op.revolve", "op.loft", "op.sweep", "op.thicken"];

    private const string SurfaceLoft = "op.surface-loft";

    private static readonly string[] Faceless = ["op.extrude", "op.revolve", "op.sweep", "op.thicken", "op.loft"];

    // The errors, first match first: the specific codes before their families, the operations' own before any.
    private static readonly Row[] Errors =
    [
        // A selection from another copy of the solid (Kerf 0.9.0).
        new(["op.fillet", "op.chamfer", "op.draft", "op.shell", "op.move-faces"], ["modeling.foreign-selection"], c =>
            ($"The {c.Noun}'s {(c.Operation is "op.fillet" or "op.chamfer" ? "edges" : "faces")} aren't this solid's own: they were selected from another copy of it.",
             "Select them again, from the solid this node works on.")),

        // A point Kerf couldn't place inside or outside (Kerf 0.10.0, its decision 9502): a Boolean, a distance, an offset
        // or a hole that classifies points fails rather than guess, so the result isn't shown as right. First, whatever else
        // the operation's errors say, as it is why the rest failed.
        new([], ["measurement.classification-unknown", "measurement.classification-unknown"], c =>
            ($"Kerf couldn't make the {c.Noun} and be sure it is right: it couldn't tell whether a point lies inside a solid, as it is too near a curved face (or the solid isn't valid).",
             InWords.Fixed("Move the parts a little (0.01 mm will do), so no face only just grazes a curved one; or check each solid is valid."))),

        // A fillet or chamfer too large for its edges: Kerf names them.
        // A chamfer of two lengths, or a length and an angle, that Kerf finds too large: Kerf's figure is of whichever
        // length it found too large, which may be the second, so it is said by its two figures and no limit is given.
        // Swarf's own search usually says which figure doesn't fit first (FeatureDepth.Chamfered); this is where it can't
        // (even slivers don't fit, or Kerf met a fault while it searched).
        // Kerf 0.13: a chamfer measured off the lengths asked is refused (its decision 3456), and one that takes more steps than Kerf
        // allows itself stops there, a count of work and no time (3697), so it stops at the same place on every machine.
        new([], ["fillet.off-distance"], c =>
            ($"Kerf couldn't keep the {c.Noun} to the size asked all along its edges, so it was refused rather than made uneven.",
             "Try a slightly different size, or fewer edges at once; a curved edge joined of several pieces is often the one.")),
        new([], ["fillet.work-limit-reached"], c =>
            ($"The {c.Noun} takes more working out than Kerf allows itself, so it stopped with nothing made.",
             "Do a few of the edges at a time, or make it smaller, so that it stays clear of the corners and faces beside it.")),
        new(["op.chamfer"], ["fillet.too-large"], c => Figures(c) is { } figures
            ? ($"A chamfer with {figures} is too large for {Of(c.Where, c.Count("edges"), "edge")}.",
               "Make the lengths smaller: each must fit on the face it is measured along. Kerf's words below say which is too large.")
            : TooLarge(c)),
        new(["op.fillet"], ["fillet.too-large"], c => TooLarge(c)),
        // An edge the fillet or chamfer would leave as it is (Kerf 0.10.0-offline.24, its decision 5802): one with a face on
        // one side only (a sheet's border, an open shell's rim), which a fillet makes nothing of. Kerf refuses it rather
        // than give the shape back with that edge still sharp; its words, the detail, give where.
        new(["op.fillet", "op.chamfer"], ["fillet.not-rounded"], c =>
            ($"The {c.Noun} can't {(c.Operation == "op.fillet" ? "round" : "bevel")} {Of(c.Where, c.Count("edges"), "edge")}{Unnamed(c.Where)}: {(c.Where.Count == 1 ? "it has" : "an edge picked has")} a face on one side only (the border of a sheet or an open shell), so there is nothing to {(c.Operation == "op.fillet" ? "round" : "bevel")} between two faces. Kerf refused it, where it once left such an edge sharp without a word.",
             $"Leave that edge out of the {c.Noun}; to {(c.Operation == "op.fillet" ? "round" : "bevel")} it, make the shape a solid first (Thicken or Extrude it).")),
        // By a ball, Kerf cuts a run of edges whose sides are flat or straight-sided, and refuses some others with no cause, at any size
        // (a plate with a spline among its sides, taken all round; each edge alone is cut).
        new(["op.chamfer"], ["modeling.chamfer-failed", "fillet.*"], c => !ByBall(c) ? null :
            ($"The chamfer couldn't be made on {Of(c.Where, c.Count("edges"), "edge")} by a ball of radius {c.Mm("radius")}{Unnamed(c.Where)}.",
             "Where the faces meet square, choose Equal lengths with the same figure for its Length: it is the same bevel, and can be cut where this can't. Otherwise " +
             "try a smaller ball, or one edge to a node: Kerf can't yet take a ball round some runs that mix curves of different kinds.")),
        new(["op.fillet", "op.chamfer"], ["modeling.fillet-failed", "modeling.chamfer-failed", "fillet.*"], c =>
            ($"The {c.Noun} couldn't be made on {Of(c.Where, c.Count("edges"), "edge")} with {(c.Operation == "op.fillet" ? $"a radius of {c.Mm("radius")}" : Figures(c) ?? $"a length of {c.Mm("length")}")}{Unnamed(c.Where)}.",
             "Try a smaller size, or fewer edges in one node. Where three fillets meet at a corner, round all three edges in one node; and shell a solid before filleting it, not after.")),
        new(["op.fillet", "op.chamfer", "sketch.round-corners", "sketch.chamfer-corners"], ["modeling.mixed-dimensions"], c =>
            ($"The {c.Noun} was given a shape that mixes faces with loose points or curves.",
             "Make the points and open curves construction, or round a sketch of the faces alone.")),

        // Every corner of a sketch at once (Round corners, Chamfer corners): one side too short for the two at its ends; or a size
        // under what Kerf tells two points apart by, whose failure has the same code.
        new(["sketch.round-corners", "sketch.chamfer-corners"], ["fillet.too-large", "fillet.unsupported-edge", "modeling.fillet-failed", "modeling.chamfer-failed"], c =>
        {
            var round = c.Operation == "sketch.round-corners";
            var (size, name) = round ? ("radius", "A rounding of radius") : ("length", "A chamfer of");
            // Whatever the size: Kerf's own words don't say so.
            if (c.Has("fillet.unsupported-edge"))
            {
                return ($"Kerf can't {(round ? "round" : "cut")} a corner of the sketch with a spline or an ellipse beside it.",
                    round ? "Draw that side with lines and arcs." : "Use Round corners instead, or draw that side with lines and arcs.");
            }

            return c.Number(size) is { } x && Math.Abs(x) < 1e-5
                ? ($"{name} {c.Mm(size)} is too small for Kerf to make.", $"Make the {size} larger.")
                : ($"{name} {c.Mm(size)} is too large for some of the sketch's corners: the sides beside them aren't long enough.",
                   $"Make the {size} smaller: on a rectangle, no more than half its shorter side.");
        }),
        new(["sketch.full-round"], ["modeling.no-solution"], _ =>
            ("This edge has no full round: no arc inside the shape touches it and the edge on each side of it.",
             "Pick the edge across the end of a shape, with a longer edge on each side. For a hollow, the shape must be deeper than the scoop.")),
        // A bend too tight for a band is refused before Kerf is asked, with the width that would do (SketchShapes.Band).
        new(["sketch.line-to-shape"], ["kerf.invalid-result", "modeling.*", "construction.*", "sweep.*", "boolean.*"], c =>
            ($"Kerf couldn't make a band {c.Mm("width")} wide of these lines.",
             "Try a slightly different width, or give some of the lines a Line to shape of their own.")),

        // A shell or thickening that can't be made. Faces that meet (Kerf 0.10.0) carry how thick a wall can be: a limit
        // where Kerf proved it, else a bound past which none can be, and less may still fail.
        new(["op.shell"], ["offset.faces-meet"], c =>
            c.Value("offset.faces-meet", DiagnosticValue.Limit) is { } most
                ? ($"The shell couldn't be made with walls {c.MmBeside("thickness", most)} thick: {Faces(c.Where, "two of its faces")} meet, so {Room(most, "wall", "walls thinner than {1} fit")}.",
                   Fits(most) is { } fits ? $"Make the walls {fits} thick or less." : "Shell a thicker solid, or leave those faces out of it.")
                : c.Value("offset.faces-meet", DiagnosticValue.Bound) is { } bound
                    // Kerf's bound is where the two faces meet, and walls a little under it fail too (on the box of the
                    // kept file, 14.98 of 15), so what to try steps clear of it; a thickness under the bound is said as
                    // coming too close, with the gap it leaves, not as past it.
                    ? (c.Number("thickness") is { } t && Math.Abs(t) < bound
                          ? $"The shell couldn't be made with walls {c.Mm("thickness")} thick: {Faces(c.Where, "two of its faces")} would come too close to make, {Shown(2 * (bound - Math.Abs(t)))} mm apart (they meet at walls of {Shown(bound)} mm)."
                          : !(bound > 0)
                              ? $"The shell couldn't be made with walls {c.Mm("thickness")} thick: {Faces(c.Where, "two of its faces")} meet."
                              : c.SizeAndBound("thickness", bound) is var (walls, over)
                                  ? $"The shell couldn't be made with walls {walls} thick: {Faces(c.Where, "two of its faces")} meet, so walls {(over is null ? "this thick" : $"of {over}")} or more can't fit."
                                  : "",
                       Clear(bound) is { } clear
                           ? $"Make the walls {clear} mm thick or less, clear of where those faces meet; if it still fails, another pair of faces comes closer first."
                           : "Make the walls thinner: they must fit inside the solid's thinnest part.")
                    : ($"The shell couldn't be made with walls {c.Mm("thickness")} thick: {Faces(c.Where, "two of its faces")} meet.",
                       "Make the walls thinner: they must fit inside the solid's thinnest part.")),
        // A taper's shell whose other side would cross itself (Kerf 0.10.0-offline.9, its decisions 3221 to 3223): Kerf
        // shells a tapered extrusion exactly, its inside the taper's own sides moved in by the thickness, and refuses one
        // whose inside would lose a side or have a hole meet its outline, as the taper itself is refused, with the most
        // thickness that keeps its shape as its limit. Kerf's words, which say which, are the detail.
        new(["op.shell"], ["modeling.taper-changes-shape", "modeling.taper-corner-gap"], c =>
            (c.Value("modeling.taper-changes-shape", DiagnosticValue.Limit) ?? c.Value("modeling.taper-corner-gap", DiagnosticValue.Limit)) is { } most
                ? ($"The shell couldn't be made with walls {c.MmBeside("thickness", most)} thick: the solid is a taper, and its inside, the taper's sides moved in by the walls, " +
                   $"would cross itself (a side shrinks away, or a hole meets the outline), so {Room(most, "wall", "walls thinner than {1} keep its shape")}.",
                   Fits(most) is { } fits ? $"Make the walls {fits} thick or less." : "Make the taper smaller, or shell it before tapering.")
                : ($"The shell couldn't be made with walls {c.Mm("thickness")} thick: the solid is a taper, and its inside, the taper's sides moved in by the walls, " +
                   "would cross itself (a side shrinks away, or a hole meets the outline).",
                   "Make the walls thinner, or the taper smaller.")),
        // An offset that left a face's own out (Kerf 0.10.0): the result came back, wrong, and is refused.
        new(["op.shell", "op.thicken"], ["offset.face-left-out"], c =>
            ($"The {c.Noun} with {(c.Operation == "op.shell" ? $"walls {c.Mm("thickness")} thick" : $"a thickness of {c.Mm("thickness")}")} came out wrong: " +
             $"the offset of {Faces(c.Where, "one of its faces")} was left out of it, so it was refused.",
             c.Operation == "op.shell"
                 ? "Make the walls thinner, so they don't reach past a hole, pocket or boss in the solid, or shell before adding that feature."
                 : "Thicken by less, or thicken the faces apart from the feature next to them.")),
        // A face that comes to a point Kerf can't offset across (Kerf 0.10.0-offline.21, its decisions 6801 and 6805): a
        // point that isn't round enough (an elliptic cone's, a crater's whose profile rises and falls), or a cone's apex
        // where even its two halves fail. Kerf refuses it rather than give a solid of the wrong size, as it once did; its
        // words, the detail, give the point. Before the general words, which blame the thickness.
        // A shell whose walls, glued together, leave a gap (Kerf 0.10.0-offline.24, its decision 6008; upstream's
        // 88cc61507b): its walls don't close into a solid along `edges` edges, near where Kerf's words say. OCCT made a
        // "solid" of it that wasn't closed. Before the general words, which blame the thickness alone.
        new(["op.shell"], ["offset.shell-open"], c =>
            ($"The shell couldn't be made with walls {c.Mm("thickness")} thick: its walls, joined together, leave a gap " +
             (c.Value("offset.shell-open", "edges") is { } open ? $"along {open:0} edge{(open == 1 ? "" : "s")}" : "") +
             ", so they don't close round a solid, and Kerf refused it. Kerf's words below say near where.",
             "Make the walls thinner, or shell it the other way; where a feature (a fillet, a taper, a small step) meets the opening, shell before adding it.")),
        // A thickening whose sharp (mitred) corner Kerf can't carry on straight exactly (Kerf 0.10.0-offline.24, its decision
        // 5303): a face curved across an edge that isn't one of its own lines (a sphere cut by a slanted plane, a free-form
        // face cut by a Boolean). Swarf's Thicken asks Kerf's mitred corners (Kerf.Modeling's own, each face thickened alone
        // and the solids fused), so Kerf's remedy, round corners, isn't Swarf's to choose, and thickening the faces one at a
        // time is what Kerf.Modeling does already. What does differ: another thickness, the thickening made before the cut
        // that made the slanted edge, or the wall made another way (a Shell, whose corners are rounded; one solid less
        // another), where the corner comes out rounded or stepped. No case of Swarf's is known to meet it: a face thickened
        // alone has no neighbour to carry on to (a sphere cut by a slanted plane, thickened either way, builds).
        new(["op.shell", "op.thicken"], ["offset.miter-not-straight"], c =>
            ((c.Operation == "op.shell" ? $"The shell couldn't be made with walls {c.Mm("thickness")} thick: " : $"The {(c.Count("faces") == 1 ? "face" : "faces")} couldn't be thickened by {c.Mm("thickness")}: ") +
             $"{Faces(c.Where, "a face")} curves across an edge where its sharp corner must carry on straight, and Kerf can't build that exactly, so it refused it rather than build it approximately.",
             c.Operation == "op.shell"
                 ? "Make the walls a different thickness, or shell the solid before the cut that made that edge."
                 // A surface that comes to a point: out from it no thickness builds, and in to it any that fits does.
                 : TryInput(c, "faces") is SurfaceValue
                 ? "Thicken it to the inside of the curve instead (Out or In for the Direction, whichever that is); or end the surface in a small curve in place of a point."
                 : "Thicken it the other way (Out or In for the Direction), or thicken before the cut that made that slanted edge; or make the wall another way, as a Shell of the solid or one solid less another (Cut a smaller copy from a larger one), where that corner comes out rounded or stepped, not sharp.")),
        new(["op.shell", "op.thicken"], ["offset.cone-apex"], c =>
            ((c.Operation == "op.shell" ? $"The shell couldn't be made with walls {c.Mm("thickness")} thick: " : $"The {(c.Count("faces") == 1 ? "face" : "faces")} couldn't be thickened by {c.Mm("thickness")}: ") +
             $"{Faces(c.Where, "a face")} comes to a point that Kerf can't offset across and be sure it is right, so it refused it rather than give a solid of the wrong size. Kerf's words below give the point.",
             "Round off or cut off the point first, or make the " + (c.Operation == "op.shell" ? "hollow part" : "thick shape") + " as one solid less another (Cut a smaller copy from a larger one).")),
        // Kerf's offset says no cause here, so none is claimed as certain: walls too thick for the solid are the usual one,
        // but Kerf's offset also fails where two faces meet nearly tangent (its decision 3214: a taper's exact sides, a plane
        // and a cone meeting at a thousandth of a radian, shelled 0.5 mm in, failed where its earlier lofted sides shelled),
        // where the walls may well fit. From Kerf 0.10.0-offline.9 a taper is shelled exactly, its sides moved (decisions
        // 3221 to 3223), and that one builds; any other solid is still shelled by Kerf's offset, which can still fail so.
        // Outside, the walls go round the solid, so its thinnest part doesn't limit them: where its surface curves inwards
        // (a hollow, a waist, an inside corner) more tightly than the thickness, the outward wall folds back on itself.
        new(["op.shell"], ["kerf.invalid-result", "modeling.offset-failed", "offset.*"], c =>
            ($"The shell couldn't be made with walls {c.Mm("thickness")} thick.",
             (TryInput(c, "side") is ChoiceValue { Choice: "outside" }
                 ? "Make the walls thinner: outside, they must turn round the solid's hollows and inside corners, where a wall thicker than the curve " +
                   "it follows folds back on itself. Or shell it inside. " +
                   // Kerf's offset can't round the corners outside a taper whose own corners are rounded (0.13.0), and can carry its walls on to meet.
                   (TryInput(c, "corners") is ChoiceValue { Choice: Operations.BuiltIn.SharpCorners } ? "" :
                    "Or choose Sharp for the Corners, which can build where rounded ones can't (round an extrusion tapered with its Corners Rounded, say). ")
                 : "Make the walls thinner: they must fit inside the solid's thinnest part. If the solid is filleted or curved, shell it before " +
                   "filleting, or before the cuts that slant across it, or try the other side. ") +
             "Kerf's offset can also fail where two faces meet nearly tangent, at a very slight corner: make such a corner tangent, or clearly a corner.")),
        // Kerf's limit is one face's (the one it names), so a number to try is given only where the node thickens that face
        // alone; given several, another face may take less, and the limit is said as the face's. Where Kerf can only bound
        // it (a free-form face's least bend, found at the points it sampled; from Kerf 0.10.0-offline.21, its decision
        // 6804, a pointed cone's side thickened towards its axis, past which its wide end crosses the axis), the bound is
        // said as what can't fit, never as what does.
        new(["op.thicken"], ["kerf.invalid-result", "modeling.thicken-failed", "modeling.offset-failed", "offset.*"], c =>
            c.Value("offset.too-large", DiagnosticValue.Limit) is null && c.Value("offset.too-large", DiagnosticValue.Bound) is { } rim && rim > 0
                && c.SizeAndBound("thickness", rim) is var (thick, past)
                ? ($"The {(c.Count("faces") == 1 ? "face" : "faces")} couldn't be thickened by {thick}: {Faces(c.Where, c.Count("faces") == 1 ? "it" : "one of them")} can't be thickened towards the centre it curves about " +
                   $"by {(past is null ? "this much" : past)} or more.",
                   BoundTry(c, rim))
            : c.Value("offset.too-large", DiagnosticValue.Limit) is { } most
                ? c.Count("faces") == 1
                    ? ($"The face couldn't be thickened by {c.MmBeside("thickness", most)}: a curved face can't be thickened past the centre it curves about, so {Room(most, "thickness", "a {0} under {1} fits")}.",
                       Fits(most) is { } fits ? $"Thicken by {fits} or less." : "Thicken it the other way, away from the centre it curves about.")
                    : most > 0 && c.SizeAndBound("thickness", most) is var (by, over)
                        ? ($"The faces couldn't be thickened by {by}: {Faces(c.Where, "one of them")} can't be thickened past the centre it curves about, so it takes no more than {over ?? "this thickness"}.",
                           $"Thicken by less: {Faces(c.Where, "that face")} takes no more than {over ?? "this thickness"}, and another face may take less; or thicken {Faces(c.Where, "that face")} in a node of its own.")
                        : ($"The faces couldn't be thickened by {c.Mm("thickness")}: {Faces(c.Where, "one of them")} can't be thickened towards the centre it curves about at all.",
                           $"Thicken {Faces(c.Where, "that face")} the other way, or leave it out.")
                : ($"The faces couldn't be thickened by {c.Mm("thickness")}.",
                   "Thicken by less, or the other way: at this thickness a face goes past the centre it curves about, or two parts of one run into each other.")),
        new(["op.offset"], ["modeling.offset-failed", "offset.*"], c =>
            ($"The sketch couldn't be offset by {c.Mm("distance")}.",
             // Outwards nothing is in the way but Kerf's own following of a curve.
             (c.Number("distance") is > 0
                 ? "Kerf couldn't follow one of its curves that far out: try a slightly different distance, or draw that curve with arcs and lines. "
                 : "Offset by less: inwards, the outline can't shrink past its narrowest part, nor a curve past its tightest bend. ") +
             "A Line to shape can be given another Width instead.")),

        // A draft.
        new(["op.draft"], ["modeling.draft-failed", "draft.*", "feature.*"], c =>
            ($"The draft can't tilt {Of(c.Where, c.Count("faces"), "face")} by {(c.Number("angle") is { } a ? $"{NumberValue.Format(a)}°" : "this angle")}{Unnamed(c.Where)}.",
             "Draft only flat faces and the sides of cylinders and cones, by a smaller angle, about a neutral plane that crosses them.")),

        // A patch across a loop, and the faces that enclose a solid. An open loop, and faces that leave a gap, are Swarf's to say
        // (Operations.Patches), as it finds where and how wide.
        new(["op.patch"], ["modeling.patch-not-closed"], _ =>
            ("The edges don't close into a loop.", "Pick every edge round the gap, so that each joins the next and they come back to where they start.")),
        new(["op.patch"], ["modeling.patch-not-one-loop"], _ =>
            ("The edges aren't one loop: three or more meet at a point, or some are left over once a loop has closed.",
             "Pick only the edges round one gap. Where two solids touch, pick the edge of one of them, not both. A gap with an island in it can't be filled by one patch.")),
        new(["op.patch"], ["modeling.patch-loop-crosses"], _ =>
            ("The loop crosses or touches itself, so no one surface fills it.", "Move the edges apart, or fill each side of the crossing with a Patch of its own.")),
        new(["op.patch"], ["modeling.patch-degenerate"], _ =>
            ("The loop encloses next to nothing: its edges lie along one line, or on one another.", "Check that the edges go round a gap, not along one and back.")),
        new(["op.patch"], ["modeling.patch-corner-overconstrained"], c => c.Value("modeling.patch-corner-overconstrained", "reason") is > 2.5
                ? ("The patch can't bend as the faces do at a corner of the loop: they, or the edge beside them that is free, bend different ways there, and a surface bends one way at a point.",
                   "Draw the free edges so that they bend as the faces do where they leave them, as a Bridge does; choose fewer of the faces; or set Beside the loop to Carry on faces, without their curvature.")
                :
            ("The patch can't carry on the faces at a corner of the loop: they, or the edge beside them that is free, lean different ways there, and a surface leans one way at a point.",
             "Carry on fewer of the faces, those that run smoothly into one another where they meet; round the corner between them; or set Beside the loop to Free.")),
        new(["op.patch"], ["modeling.patch-not-curvature-continuous"], c =>
            c.Value("modeling.patch-not-curvature-continuous", "error") is { } bends
                ? ($"The patch can't bend as the faces do along the edges it shares with them: the nearest bends {NumberValue.Format(Math.Round(100 * bends, 1))}% differently, and no more than 5% is taken.",
                   "Make the loop's other edges bend as the faces do where they leave them, as a Bridge does; fill the loop in smaller parts; or set Beside the loop to Carry on faces, without their curvature.")
                : ("No patch across this loop can bend as the faces beside it do. That takes a loop of three to eight sides, with a plain corner between each two.",
                   "Set Beside the loop to Carry on faces, without their curvature; or draw an edge across the loop, so that each part has three or four sides.")),
        new(["op.patch"], ["modeling.patch-tangent-face"], _ =>
            ("The patch can't carry on the faces chosen: one of them has none of the loop's edges, or two of them share one.",
             "Choose only faces beside the loop, one at each edge. An edge of a solid has a face each side of it: choose the one the patch is to run on from.")),
        new(["op.patch"], ["modeling.patch-not-tangent"], c =>
            (c.Value("modeling.patch-not-tangent", "angle") is > 135
                ? "The patch would have to fold back over a face it is to carry on, as the face is inside the loop, not outside it."
                : $"The patch can't carry on the faces without a crease{(c.Value("modeling.patch-not-tangent", "angle") is { } a ? $": it still meets one at {NumberValue.Format(Math.Round(a, 2))}°" : "")}. A patch can't stand square to its loop, as the top of a wall would need.",
             c.Value("modeling.patch-not-tangent", "angle") is > 135 ? "Choose the face on the other side of the edge."
                : "Set Beside the loop to Free; or give the walls a rounded or sloping top first, with a Fillet or a Chamfer, and carry on that.")),
        new(["op.patch"], ["modeling.patch-point-outside"], c =>
            ($"{PatchPoint(c, "modeling.patch-point-outside")} is outside the loop, so the patch can't pass through it.", "Move it inside the loop, or take it out.")),
        new(["op.patch"], ["modeling.patch-inexact"], c =>
            // Off a point by far more than it is held to, the point is the trouble; off its edges, the shape asked for.
            c.Value("modeling.patch-inexact", "point") is not null
                ? ($"The patch can't pass through {PatchPoint(c, "modeling.patch-inexact").ToLowerInvariant()}{Missed(c)}.",
                   "Check that it is inside the loop, and not close beside another at a different height; or take it out.")
                : ($"No patch comes near enough to the edges{Missed(c)}, so it was refused rather than shown as a fit.",
                   TryInput(c, "points") is ListValue { Items.Count: > 0 }
                       ? "Take a point out, or move them nearer the level of the edges. A loop with sharp corners takes only a slight rise: round its corners first, or fill it in parts." + Looser(c)
                       : "Fill it in parts, each with four edges or fewer; round its sharp corners; or make a Surface loft through curves across it." + Looser(c))),
        new(["op.patch"], ["modeling.patch-folds"], _ =>
            ("The patch folds over itself inside the loop, so it was refused.", "Fill the loop in parts, with an edge drawn across it between them; or hold it with a point under Through points.")),
        new(["op.patch"], ["modeling.patch-unsettled"], _ =>
            ("The loop doesn't settle one shape for the patch: a hair's difference in the edges would change it far more, so it was refused.",
             "Take points out, or move them off the edges; or fill the loop in parts.")),
        new(["op.patch"], ["modeling.patch-region-ambiguous"], _ =>
            ("The loop lies on a ball, or another round shape, and which side of the loop to fill can't be told.",
             "Move the loop off the middle of the ball, or put a point under Through points on the side to fill.")),
        new(["op.patch"], ["modeling.patch-failed", "construction.fill-*"], _ =>
            ("Kerf couldn't make a surface across this loop.", "Fill it in parts, each with four edges or fewer; and take out points that are close together.")),
        // A bridge, and curves on faces: which of several, and what is closed or seen edge on, are Swarf's to say (Operations.FaceCurves).
        new(["curve.bridge"], ["modeling.bridge-loops"], _ =>
            ("The bridge would cross itself, or stop and turn back, so it was refused.",
             "Choose the ends that face each other, move the curves further apart, or give a smaller From reach or To reach (under More options).")),
        new(["curve.bridge"], ["modeling.bridge-end-undefined"], _ =>
            ("One of the curves goes no one way where the bridge is to join it, or doesn't bend there: it comes to a stop, or has a corner.", "Choose another end, or a place a little along the curve; or set Meets them to Smoothly.")),
        new(["curve.bridge"], ["modeling.bridge-not-continuous"], _ =>
            ("The bridge doesn't carry on from its curves as closely as it must, so it was refused.", "Set From reach and To reach nearer 1, or Meets them to Smoothly.")),
        new(["curve.on-faces"], ["modeling.projection-misses"], _ =>
            ("The curve doesn't fall on the faces anywhere.", "Check the Direction, and that the faces picked are the ones above or below the curve that way.")),
        new(["curve.from-views"], ["modeling.projection-misses"], _ =>
            ("The two views don't overlap, so no curve looks like both.", "Draw both along the same stretch: seen from above and from the side, the curve must start and end at the same places.")),
        new(["curve.where-faces-meet"], ["modeling.intersection-count"], _ =>
            ("The faces don't meet.", "A face ends at its edges, and isn't carried on past them. Make one larger, or pick the face that does reach the other.")),
        new(["curve.where-faces-meet"], ["modeling.intersection-tangent"], _ =>
            ("The faces only touch, or lie on each other, so there is no one curve where they meet.", "Move one so that it passes through the other.")),
        // Kerf loses a curve whose middle falls just on an edge of one of the faces (Kerf #217: "ProjectedCurve is inexact where a line's middle falls on
        // an edge of a face"; KerfStillTests has the test that fails once it is mended, and these words of the middle can go then).
        new(["curve.on-faces"], ["modeling.curve-inexact"], _ =>
            ("Kerf couldn't trace the curve on the faces closely enough, so it was refused rather than shown as right. That can be only because the curve's middle falls just on the edge of one of the faces.",
             "Make the curve a little longer or shorter at one end, so that its middle is off the edge. If that doesn't help, use fewer faces, or a shorter curve.")),
        new(["curve.where-faces-meet", "curve.from-views"], ["modeling.curve-inexact"], _ =>
            ("Kerf couldn't trace the curve closely enough, so it was refused rather than shown as right.", "Use fewer faces, or a shorter curve; or one that doesn't run along the very edge of a face.")),
        new(["op.enclose"], ["modeling.enclose-not-manifold"], _ =>
            ("Three or more of the faces meet along one edge, so they don't close round one solid.", "Take out the face that isn't part of the outside: one across the inside, or one given twice.")),
        new(["op.enclose"], ["modeling.enclose-self-intersects"], _ =>
            ("Two of the faces pass through one another away from their edges, so the solid would pass through itself, and it was refused.",
             "Move or reshape one so that they meet only at their edges.")),
        new(["op.enclose"], ["modeling.enclose-no-volume"], _ =>
            ("The faces close, but there is next to nothing inside them.", "Check that two of them don't lie one on the other.")),
        new(["op.enclose"], ["modeling.enclose-invalid"], _ =>
            ("The faces don't close round one solid: they make more than one closed shape, side by side or one inside another, or a shape Kerf finds faulty.",
             "Enclose each closed shape on its own, with a list of its own. For a hollow solid, enclose the outside and the inside, then Cut the inside from the outside.")),

        // A loft or sweep.
        // How a loft leaves its first section and arrives at its last (Kerf 0.12's SectionCondition), and its nose at a point.
        // Asked before the rest: each says one end's trouble, where the general words blame the sections.
        // A surface's, where a solid's words would be wrong of it.
        new([SurfaceLoft], ["modeling.loft-direction-ambiguous"], c =>
            ($"Which end of {(c.Value("modeling.loft-direction-ambiguous", "section") is { } n ? $"section {Math.Round(n) + 1:0}'s curve" : "one curve")} joins which end of the one before it can't be told: it is as near one way round as the other.",
             "Set Join corners to In drawing order, each curve drawn from the end that joins; or name one end of every curve alike, and join At named points.")),
        new([SurfaceLoft], ["construction.loft-sections-differ"], c =>
            ("Some of the curves are open and some closed, and a surface goes through curves all open or all closed.",
             "Open the closed ones (take a line out), or close the open ones.")),
        new([SurfaceLoft], ["modeling.not-planar"], _ =>
            ("An end Square to its section goes straight out of the curve's plane, and that curve hasn't got one: it is a straight line, or doesn't lie flat.",
             "Make that end Along a direction, and choose the way; or Free.")),
        new([SurfaceLoft], ["modeling.loft-failed"], _ =>
            ("The curves can't be lofted through.", "Check each is in a place of its own, in order along the surface, with none lying on another.")),
        new(["op.loft"], ["modeling.loft-not-proved"], c =>
            c.Value("modeling.loft-not-proved", "work-limit") is not null
                // Kerf counts its work, and stops at the same step on every computer (its decision 3696): Try for lets it do more (Lofts.InTime).
                ? new[] { "start", "end" }.Any(e => TryInput(c, e) is ChoiceValue { Choice: "curvature" })
                    ? ("Kerf did all the work it was allowed on proving the loft sound, and hadn't finished, so it was refused rather than shown unproved. Nothing was found wrong with it.",
                       "Choose a longer Try for (under More options), which allows it more; or make the end that carries on a curvature Carry on faces, without it, which needs less proving.")
                    : ("Kerf did all the work it is allowed on proving that the loft doesn't fold through itself, and hadn't finished, so it was refused rather than shown unproved. Nothing was found wrong with it.",
                       "Give it less to prove: fewer sections, or outlines drawn with fewer points; or make it in two lofts that share a section.")
                : Lighter(c, "modeling.loft-not-proved") is { } lighter
                    ? ("The loft goes on too far before it turns, so it may fold through itself, and it was refused.", lighter)
                : c.Value("modeling.loft-not-proved", "section") is not null
                    // The proof of a curvature end given up for a reason of its own (Kerf's decisions 3210 to 3218), never for
                    // time: Kerf names the section only there, and a possible fold by its place. Nothing folds, so neither the
                    // weight nor the other sections are to blame.
                    ? ($"Kerf couldn't prove that the loft bends as the faces do {AtSection(c, "modeling.loft-not-proved")}, so it was refused rather than shown unproved. It found nothing wrong where it looked, and more time wouldn't help.",
                       "Make that end Carry on faces, without their curvature, which needs no such proof. Or draw the section exactly on the edges of the faces it carries on; if it is, and a spline in it has points crowded together, space them out.")
                : Overdone(c) is { } overdone
                    ? ($"{overdone.Why}, so it may fold through itself, and it was refused.", overdone.Try)
                    : ("Kerf couldn't show that the loft doesn't fold through itself: somewhere it bends too sharply to tell. So it was refused, as its solid may be wrong.",
                       $"Add a section between the ones that change most, turn the sections alike, {OrStraight(c)}.{NameCorners(c)}{Shaped(c)} Kerf's words below say near where.")),
        new(["op.loft"], ["construction.loft-folds"], c => Lighter(c, "construction.loft-folds") is { } lighter
            ? ("The loft goes on too far before it turns, so it folds back through itself, and it was refused.", lighter)
            : Overdone(c) is { } overdone ? ($"{overdone.Why}, so it folds back through itself, and it was refused.", overdone.Try)
            : null),
        new(["op.loft"], ["modeling.loft-face-off-section"], c =>
            ($"The loft can't carry on the faces chosen {AtSection(c, "modeling.loft-face-off-section")}: part of the section's outline isn't on any of them{(c.Value("modeling.loft-face-off-section", "distance") is { } far ? $" (it is {Operations.FeatureDepth.Millimetres(far)} away at the nearest)" : "")}.",
             "Choose every face the section's outline lies along, and draw the section exactly on their edges, on the solid as it is now. Or make that end Square to the section, which needs no faces.")),
        new(["op.loft"], ["modeling.loft-face-in-section"], c =>
            ($"Part of the section's outline {AtSection(c, "modeling.loft-face-in-section")} lies on none of the faces chosen but one in the section's own plane, and carrying that on would take the loft out sideways, along the section.",
             "Choose the faces round the outside of the section (the sides that meet it), not the face it is drawn on; and check the whole outline runs along that face's edges, as a part inside them, or off them by a hair, has no side to carry on.")),
        new(["op.loft"], ["modeling.loft-faces-disagree"], c =>
            ($"Two of the faces chosen lie along the same part of the section {AtSection(c, "modeling.loft-faces-disagree")} and go different ways from it, so which one the loft should carry on can't be told.",
             "Choose only the face to carry on there, and leave the other out.")),
        new(["op.loft"], ["modeling.loft-faces-curvature-differ"], c =>
            ($"Two of the faces chosen meet smoothly {AtSection(c, "modeling.loft-faces-curvature-differ")} but curve differently (a flat side running into a rounded corner), so nothing can carry on the curvature of both.",
             "Make that end Carry on faces, without their curvature.")),
        new(["op.loft"], ["modeling.loft-face-under-loft"], c =>
            ($"Which side of the section one of the faces chosen lies {AtSection(c, "modeling.loft-face-under-loft")} can't be told, so the loft can't carry it on.",
             "Choose only the faces on the far side of the section from the loft.")),
        // Rails first: with them it is the rails, or the point they end at, that Kerf can't make, and its ends may be Free.
        new(["op.loft"], ["modeling.loft-inexact"], c => Railed(c) ??
            ($"The loft couldn't be made to run as asked {AtSection(c, "modeling.loft-inexact")} closely enough to be right, so it was refused.",
             TryInput(c, "follow") is ChoiceValue { Choice: "centreline" or "both" } ? (new[] { "start-taper", "end-taper" }.Any(taper => c.Number(taper) is { } lean && lean != 0)
                 ? "Give that end no taper, or start the centreline with a straight stretch there; or ease the centreline."
                 : "Ease the centreline, or start and end it with a straight stretch.") :
             c.Number("start-weight") < 0.1 || c.Number("end-weight") < 0.1 ? "Give that end a larger weight, if it builds: with one so small it turns too sharply to follow. Or make that end Free." :
             "Make that end Carry on faces without their curvature, or Square to the section; or draw the section with fewer, simpler curves.")),
        new(["op.loft"], ["modeling.loft-direction-not-along"], c =>
            ($"The direction given {AtSection(c, "modeling.loft-direction-not-along")} runs along the section, not out of it, so the loft can't go that way.",
             "Choose a direction that crosses the section's plane: the plane's normal, or a line leaning off it.")),
        new(["op.loft"], ["modeling.loft-monotone-stops"], c =>
            ($"Not bulging, the loft would have to stop dead at {(c.Value("modeling.loft-monotone-stops", "section") is { } n ? $"section {Math.Round(n) + 1:0}" : "a section")}, where it turns back the way it came.",
             "Make it Smooth or Straight between sections, or add a section so it goes on past there.")),
        new(["op.loft"], ["modeling.loft-nose-off-axis"], _ =>
            ("The loft can't be rounded at its point: seen along the way it arrives there, the point isn't over the section beside it, so the nose would fold.",
             "Move the point over that section, change the direction, or make that end Free, for a sharp tip.")),
        new(["op.loft"], ["modeling.loft-options-conflict"], c => Conflict(c) ??
            ("The loft's choices can't be made together.", "Change Start, End, Follow or Between sections: Kerf's words below say which two don't go together.")),
        // What a loft follows (step 12b of docs/kerf-features.md): its rails, by their numbers in the list, and its centreline.
        new(["op.loft"], ["modeling.loft-rail-off-section"], c =>
            (c.Value("modeling.loft-rail-off-section", "distance") is { } off
                ? $"{RailOf(c, "modeling.loft-rail-off-section")} misses {SectionOf(c, "modeling.loft-rail-off-section")} by {Operations.FeatureDepth.Millimetres(off)}: a loft passes through its rails and its sections both, so they must meet."
                : $"{RailOf(c, "modeling.loft-rail-off-section")} doesn't cross the outline of {SectionOf(c, "modeling.loft-rail-off-section")} where the loft can take it.",
             "Take the rail through the outline itself, exactly: end it on a corner, or on a Point along a curve of the section's edge, rather than at typed figures that are rounded. It must cross every section's " +
             "outline, not a hole's, in the list's order.")),
        new(["op.loft"], ["modeling.loft-rail-crosses-twice"], c =>
            ($"{RailOf(c, "modeling.loft-rail-crosses-twice")} crosses {(c.Value("modeling.loft-rail-crosses-twice", "section") is null ? "a plane square to the centreline" : SectionOf(c, "modeling.loft-rail-crosses-twice"))} more than once, so which crossing the loft should take can't be told.",
             "Shorten the rail, or draw it so that it goes one way along the loft and passes each section once.")),
        new(["op.loft"], ["modeling.loft-rail-unsettled"], c =>
            ($"{RailOf(c, "modeling.loft-rail-unsettled")} only grazes the plane of {SectionOf(c, "modeling.loft-rail-unsettled")}, so where it crosses can't be told.",
             "Take the rail clean through the section, or end it there.")),
        new(["op.loft"], ["modeling.loft-rail-not-smooth"], c =>
            ($"{RailOf(c, "modeling.loft-rail-not-smooth")} turns a corner{(c.Value("modeling.loft-rail-not-smooth", "angle") is { } a ? $" of {NumberValue.Format(Math.Round(a * 180 / Math.PI, 1))}°" : "")} between its first section and its last, which the loft's side can't follow.",
             "Join its curves smoothly, or use a Curve through points. A corner can stand only at a section, where the loft is Straight or Don't bulge between sections.")),
        new(["op.loft"], ["modeling.loft-rail-against-end"], c =>
            ($"{RailOf(c, "modeling.loft-rail-against-end")} runs {(c.Value("modeling.loft-rail-against-end", "angle") is { } a ? $"{NumberValue.Format(Math.Round(a * 180 / Math.PI, 1))}° " : "")}off the way the loft is asked to go {AtSection(c, "modeling.loft-rail-against-end")}, and the loft can't do both.",
             "Make that end Free, so the rail shapes it; or start the rail the way that end goes (a Curve through points can start and end along a direction).")),
        new(["op.loft"], ["modeling.loft-rail-at-center"], c =>
            ($"{RailOf(c, "modeling.loft-rail-at-center")} passes through the middle of {SectionOf(c, "modeling.loft-rail-at-center")}, so it can't say how the section turns or grows.",
             "Take the rail along the outside of the loft. A curve down the middle is a centreline: choose that under Follow.")),
        new(["op.loft"], ["modeling.loft-rails-cross"], c =>
            ($"{RailOf(c, "modeling.loft-rails-cross")} and {(c.Value("modeling.loft-rails-cross", "other") is { } o ? $"rail {Math.Round(o) + 1:0}" : "another")} meet or cross, or come in another order round one section than round the next, so the loft would fold between them.",
             "Keep the rails apart, in the same order round every section. Kerf's words below say near where.")),
        new(["op.loft"], ["modeling.loft-centerline-misses"], c =>
            ($"The centreline doesn't pass through the plane of {SectionOf(c, "modeling.loft-centerline-misses")}, so where along it that section stands can't be told.",
             "Make the centreline long enough to reach every section, from the first to the last.")),
        new(["op.loft"], ["modeling.loft-centerline-ambiguous"], c =>
            ($"Where {SectionOf(c, "modeling.loft-centerline-ambiguous")} stands along the centreline can't be told: it passes through that section's plane in more than one place as near, or meets the sections in another order than the list's.",
             "Put the sections in the list in the order the centreline meets them, or shorten it so that it passes each one once.")),
        new(["op.loft"], ["modeling.loft-centerline-corner"], c =>
            ($"The centreline turns a corner{(c.Value("modeling.loft-centerline-corner", "angle") is { } a ? $" of {NumberValue.Format(Math.Round(a * 180 / Math.PI, 1))}°" : "")} between the sections, and a loft can't be kept square to it there.",
             "Round the corner: join its curves smoothly, or use a Curve through points. For a mitred corner, sweep instead.")),
        new(["op.loft"], ["modeling.loft-centerline-too-tight"], c =>
            ($"The centreline bends too tightly for the loft there{(c.Value("modeling.loft-centerline-too-tight", "radius") is { } r ? $", to a radius of {Operations.FeatureDepth.Millimetres(r)}" : "")}: the inside of the bend would fold back through itself, or can't be shown not to.",
             "Ease the bend, make the sections smaller there, or keep them nearer the centreline.")),
        new(["op.loft"], ["modeling.loft-section-not-square"], c =>
            ($"{Capital(SectionOf(c, "modeling.loft-section-not-square"))} is turned so far from square to the centreline{(c.Value("modeling.loft-section-not-square", "tilt") is { } t ? $", by {NumberValue.Format(Math.Round(t * 180 / Math.PI, 1))}°" : "")}, that the loft beside it would run back on itself.",
             "Turn the section nearer to square to the centreline, or move its neighbour further along.")),
        // A name is on every section, so it always comes back to itself: it is what lies between the names that doesn't, where
        // sections have different numbers of corners there, or a hole that has no name.
        new(["op.loft"], ["modeling.loft-ring-twisted"], c => TryInput(c, "joins") is ChoiceValue { Choice: "named" }
            ? ("Followed round the ring, the corners between the named points, or a hole with none, don't come back to where they started on the first section, so the ring can't close.",
               "Name more corners, alike on every section: as many as the section with the fewest has, and on each hole too. Or turn the sections so that the last lies nearly as the first does.")
            : ($"The sections can't all be joined {(TryInput(c, "joins") is ChoiceValue { Choice: "drawn" } ? "in drawing order" : "by shape")}: followed round the ring, their corners or holes don't come back to where they started.",
               "Turn the sections so that the last lies nearly as the first does, as every other pair does. Or set Join corners to At named points, and name corners alike on every section: as many as the section with the fewest has.")),
        new(["op.loft"], ["modeling.loft-holes-ambiguous"], c =>
            ($"Which hole of one section runs to which of the next can't be told{(c.Value("modeling.loft-holes-ambiguous", "section") is { } n ? $", from section {Math.Round(n) + 1:0} to section {After(c, n):0}" : "")}.",
             "Move the holes so each is nearest the one it should join, or add a section between; or name a corner of each hole, alike on every section, and join At named points; or loft the outside alone and cut the holes as lofts of their own.")),
        // Joined at named points (step 12c of docs/kerf-features.md): the names themselves are Lofts' to refuse.
        new(["op.loft"], ["modeling.loft-connectors-cross"], c =>
            ($"The named points don't come in the same order round {Between(c, "modeling.loft-connectors-cross")}, so the joins between them would cross and the loft fold through itself." +
             (TryInput(c, "follow") is ChoiceValue { Choice: "rails" or "both" } ? " A rail joins the places it crosses too, so a name can cross a rail." : ""),
             "Name the points in the same order round both sections; or take a name off, and let the corners between the others follow in order.")),
        new(["op.loft"], ["modeling.loft-tag-loops-differ"], c =>
            ($"A point of one name is on the outline of one section and on a hole of the next, or on two different holes, at {Between(c, "modeling.loft-tag-loops-differ")}: an outline can't run into a hole, nor one hole into another.",
             "Give that name to a point of the same outline, or the same hole, on every section.")),
        new(["op.loft"], ["modeling.loft-tags-collapse"], _ =>
            ("Named points share a corner on both of two neighbouring sections, so there is nothing between them to loft.",
             "Move one of the names to a corner of its own on one of the sections, or take it off.")),
        new(["op.loft"], ["construction.loft-sections-differ"], c => c.Value("construction.loft-sections-differ", "holes") is not null
            ? ("The sections have different numbers of holes (a point has none), and a loft carries each hole through every section.",
               "Give every section the same number of holes; or loft the outside alone, and cut the holes afterwards.")
            : null),
        // One whose surface folds back on itself or crosses itself, or whose solid comes out holding less than nothing
        // (Kerf 0.10.0-offline.6, its decisions 10203 and 10207): it passes the validity check, but its volume is wrong, so
        // Kerf refuses it rather than give it. Asked before the general words, which blame the sections' edges and holes.
        new([SurfaceLoft], ["construction.loft-folds"], c =>
            ("The surface folds back through itself, or pinches to nothing, between its curves, so it was refused.",
             "The curves may be too few or too far apart, or joined the wrong way round so that it twists: check Join corners, add curves between them, " + OrStraight(c) + ".")),
        new(["op.loft"], ["construction.loft-folds"], c =>
            ("The loft folds back through itself between its sections, so its solid would be wrong, and it was refused.",
             "The sections may be too few or too far apart for a smooth loft, or turned so that it has to twist through itself: add sections between them, turn them alike, " + OrStraight(c) + "." + NameCorners(c) + Shaped(c))),
        // Kerf 0.12 finds sections on one plane sooner: one lies edge on to the loft's way there, so which way round it runs
        // can't be told. Its value `section` counts from 0, as Kerf's words count from 1 (settled in Kerf 0.12.0, its decision
        // 3378, Swarf's request 74; the preview named the section before); Swarf's loft takes only sections with edges, so
        // the value plus one is the section's place in the list.
        new(["op.loft"], ["modeling.loft-section-edge-on"], c =>
            ($"{(c.Value("modeling.loft-section-edge-on", "section") is { } n ? $"Section {NumberValue.Format(Math.Round(n) + 1)}" : "A section")} lies edge on to the way the loft goes there, so the loft can't pass through it: it shares a plane with its neighbour, or is turned along the loft.",
             "Check the sections are each on a plane of their own, apart along the loft (each Place's plane), and turned across it.")),
        new(["op.loft"], ["construction.no-volume"], _ =>
            ("The loft encloses no volume, so there is no solid to give.", "Check the sections are each on a plane of their own, apart along the loft, and each encloses a face.")),
        // A section at either end that isn't flat can't close the loft's end with a face (Kerf 0.10.0-offline.6, its
        // decision 10204; a section between may be warped).
        new(["op.loft"], ["modeling.not-planar"], _ =>
            ("The loft's first or last section doesn't lie in one plane, so it can't close that end of the solid with a flat face.",
             "Draw the first and last sections each in one sketch, on one plane.")),
        // Through several sections it folds for another cause too: one turned far from the next is drawn through itself on the way.
        // A straight path has no bend to blame.
        new(["op.sweep"], ["construction.sweep-folds", "construction.no-volume", "construction.pipe-*", "construction.not-solid", "kerf.invalid-result"], c => TryInput(c, "sections") is not ListValue ? null :
            ("The sweep can't pass through these sections without folding through itself, so it was refused: they change too much from one to the next, or one with corners is " +
             "turned too far from the one before (30° can be too much for a slim one)" +
             (StraightPath(c) ? "." : ", or a section is too large for the path's bend, or for how near the path comes back to itself."),
             "Add a section between them, turned and sized part-way; or change or turn less from one to the next." + (StraightPath(c) ? "" : " And keep each smaller than the path's bend there."))),
        new(["op.sweep"], ["construction.sweep-folds"], c => StraightPath(c)
            ? ("The sweep folds back through itself, so its solid would be wrong, and it was refused. The path is straight, so no bend is the cause" +
               (TryInput(c, "rail") is null ? "." : ": the Rail turns the profile too fast."),
               TryInput(c, "rail") is null ? "Extrude the profile instead, which goes straight." : "Make the Rail go round the path more slowly, or the profile smaller.")
            : ("The sweep folds back through itself, so its solid would be wrong, and it was refused: the profile may be too large for the path's bends, or the path may cross itself.",
               "Make the profile smaller than the path's tightest bend, or the bend gentler; and check the path doesn't cross itself. " +
               // Kerf refuses some long springs that are clear of themselves, as it can't show that they are (its 0.13.1 changelog).
               "Where it is plainly clear of itself, as a long spring can be, sweep a shorter length, and join copies of it end to end.")),
        // A curve given a Start a little way from a corner leaves a piece of its edge between the two too short for the corner's
        // turn (Kerf says which piece, how long, and how much the turn takes). Only where that edge whole has room for the turns at
        // both its ends, or starting at the corner wouldn't help either.
        new(["op.sweep"], ["modeling.sweep-corner-too-tight"], c =>
            c.Input("path") is CurveValue { Segments: [Operations.SpaceCurves.StartsHere { PartWay: true } first, .., var last] } path &&
            c.Value("modeling.sweep-corner-too-tight", "edge") is { } edge && (edge == 0 || edge == path.Segments.Sum(s => s.Edges().Count) - 1) &&
            c.Value("modeling.sweep-corner-too-tight", "length") is { } length && c.Value("modeling.sweep-corner-too-tight", "trimmed") is { } needs &&
            2 * needs < first.Length + last.Length
                ? ($"The path starts {InWords.Figure(length, NumberValue.Format(length), 4)} mm from one of its corners, too near for the profile to turn the corner: the solid would fold through itself, so it was refused.",
                   $"Change the Start of the path's Curve from edges: start at the corner itself, or at least {InWords.Figure(Math.Floor(needs * 100 + 1) / 100, NumberValue.Format(Math.Floor(needs * 100 + 1) / 100), up: true)} mm from it. Or make the profile smaller.")
                : null),
        // Kerf 0.12's sweep refusals, each where 0.11 gave a wrong volume silently (its changes, 3.4), and the axis a
        // profile keeps facing ("Keep facing", Kerf's Up frame) running along the path.
        new(["op.sweep"], ["modeling.sweep-too-tight", "modeling.sweep-corner-too-tight"], _ =>
            ("The profile is too large for a bend or corner of the path: swept round it, the solid would fold through itself, so it was refused.",
             "Make the profile smaller than the path's tightest bend, or the bend gentler; at a corner, round it in the path's sketch.")),
        // Swarf matches a sweep's holes itself (Sweeping), so these are for any other way in.
        new([], ["modeling.sweep-holes-differ"], c =>
            ($"The sections of the {c.Noun} haven't the same number of holes, or one with holes runs to a point, so the holes can't be carried from one to the next.",
             "Give every section the same holes; or sweep the outsides alone and cut each hole after.")),
        new([], ["modeling.sweep-holes-ambiguous"], c =>
            ($"Which hole of one section of the {c.Noun} carries on which of the next can't be told.",
             "Draw each hole near where it is in the section before, or add a section between them.")),
        // Kerf turns every corner but one that comes straight back (Swarf always asks it to turn them).
        new(["op.sweep"], ["modeling.sweep-corner"], c =>
            ($"The path turns straight back on itself where {(c.Value("modeling.sweep-corner", "join") is { } j ? $"its pieces {NumberValue.Format(j + 1)} and {NumberValue.Format(j + 2)} join" : "two of its pieces join")}, so the solid would run back through itself.",
             "Move the point there, or take out the one after it, so that the path goes on and doesn't double back.")),
        new(["op.sweep"], ["construction.sweep-closed-corners-turned"], _ =>
            ("The path closes on itself with sharp corners, which Kerf can't turn the profile round and still close the sweep.",
             "Round the path's corners in its sketch (a fillet at each), so the profile turns smoothly all the way round.")),
        new(["op.sweep"], ["modeling.sweep-up-along-path"], _ =>
            ("The axis the profile keeps facing runs along the path somewhere, so there is no way for the profile to face it there.",
             "Choose an axis that crosses the path everywhere (for a thread on a helix, the helix's own axis, Z), or leave Keep facing not given.")),
        new(["op.loft"], ["modeling.loft-failed", "construction.loft-*"], _ =>
            ("The sections can't be lofted.", "Give every section the same number of edges and holes, each on a plane of its own, in order along the loft.")),
        new(["op.sweep"], ["construction.sweep-failed", "construction.pipe-*", "construction.not-solid", "construction.impossible-contact", "construction.plane-not-intersecting-guide"], c =>
            ("The profile can't be swept along this path.",
             $"{(StraightPath(c) ? "Start" : "Make the profile smaller than the path's tightest bend, and start")} the path at the profile, square to it.")),

        // Nothing with faces given (Kerf 0.9.0).
        new(Faceless, ["modeling.no-faces"], c =>
            ($"There's nothing to make the {c.Noun} from: what it was given has no faces.",
             "Close the sketch's outline so it encloses a face: a sketch of points or open curves has none.")),

        // The Booleans, and the features and patterns that join, cut or intersect.
        // A result Kerf made and couldn't show right (from 0.10.0-offline.5 a cut by several tools is checked point by point,
        // its decisions 9602 and 9603: a thread of three starts is one), refused rather than given wrong, after every other
        // way Kerf tries.
        new([.. Booleans.Except(Faceless)], ["kerf.invalid-result"], c =>
            ($"Kerf couldn't {Verb(c.Operation)} these {(c.Sketches ? "sketches" : "solids")} and be sure the result is right: what it made failed its own check, so it was refused rather than given wrong.",
             InWords.Fixed("Move the tool a little (0.01 mm will do), so faces that only just touch or lie on each other clearly cross or part; or make the tool of fewer overlapping pieces."))),
        // Join, Cut and Intersect take two solids or two sketches (D12): which, by the target.
        new(Booleans, ["boolean.*"], c => c.Sketches
            ? ($"Kerf couldn't {Verb(c.Operation)} these sketches.",
               "Move the tool sketch a little, so its edges clearly cross the target's or clearly part from them.")
            : ($"Kerf couldn't {Verb(c.Operation)} these solids.",
               InWords.Fixed("Booleans fail most where faces only just touch or lie exactly on each other: move the tool a little (0.01 mm will do) so the faces clearly cross or clearly part."))),

        // A split whose plane passes through a solid without dividing it (Kerf 0.10.0): it touches it along a face or an
        // edge, so there is nothing to cut off.
        new(["op.split"], ["modeling.not-split"], c => TryInput(c, "plane") is SurfaceValue
            ? ("The surface doesn't cut right through the solid: it stops short of its far side, misses it, or only touches it, so there is no side to keep.",
               "Make the surface larger than the solid all round, or move it so that it passes right through. A part of several solids must have every one of them cut.")
            : TryInput(c, "plane") is FacesValue
            ? ("The faces don't cut right through the solid: they stop short of its far side, miss it, or only touch it, so there is no side to keep.",
               Operations.FaceRules.ReachAcross + " A part of several solids must have every one of them cut.")
            : ("The plane doesn't divide the solid: it only meets it, along a face or an edge, so there is nothing to cut off.",
             InWords.Fixed("Move the plane through the part: XY + 5 mm goes through the middle of a part 10 mm tall standing on the bed. Or pick a plane node or a face to cut along."))),

        // Kerf 0.12 never guesses which side of a face or shell a piece is on (its changes, 3.2): a piece touching the
        // splitter from both sides is on neither, and a side that can't be read is said. Also met by Up to a face, which
        // splits a prism by the face.
        new([], ["modeling.split-no-side"], c =>
            ($"A piece of the {c.Noun} touches the face it was split by from both sides, so which side it is on can't be said, and Kerf won't guess.",
             "Split by a face that doesn't fold back on itself across the part, or by a plane.")),
        new([], ["modeling.split-side-unknown"], c =>
            ($"Kerf couldn't tell which side of the splitting face a piece of the {c.Noun} is on, and won't guess.",
             InWords.Fixed("Move the face or the part a little (0.01 mm will do), so the face clearly crosses the part."))),

        // A shell of a part that holds more than solids (Kerf 0.10.0 refuses it where it dropped the rest).
        new(["op.shell"], ["modeling.mixed-dimensions"], _ =>
            ("A shell hollows solids, and this part holds loose faces or curves beside its solid, which can't be hollowed.",
             "Shell the solid alone: make it without the faces or curves, or join them to it first.")),

        // A path or outline whose edges don't join end to end, or don't lie in one plane (Kerf 0.10.0's codes, where it
        // threw).
        new(["op.sweep"], ["modeling.path-not-joined"], _ =>
            ("The sweep's path isn't joined: its edges don't meet end to end.", "Join the path's curves where they end, so each starts where the last finished.")),
        new([], ["modeling.path-not-joined"], c =>
            ($"The {c.Noun}'s curves don't join end to end, so they make no single path.", "Join the curves where they end, so each starts where the last finished.")),
        new([], ["modeling.loop-not-closed"], c =>
            ($"An outline of the {c.Noun} isn't closed, so it bounds no face.", "Close the outline: each line or arc must end where the next begins.")),
        new([], ["modeling.not-planar"], c =>
            ($"An outline of the {c.Noun} doesn't lie in one plane, so it bounds no flat face.", "Draw the outline in one sketch, on one plane.")),
        // A piece of a circle, ellipse or closed spline spanning less of it than Kerf resolves (Kerf 0.10.0-offline.13, its
        // decision 12001): Kerf refuses it, where it made such a piece the whole curve, unsaid. No way in is known to reach
        // it: a drawing's arcs that short are read as their chords (DrawingSketch.Resolvable), a sketch's own arc that short
        // is refused first as shrunk to nothing (sketching.degenerate), and a STEP file's edge is kept with a warning. Should
        // one come, a sketch's or an import's is said as a curve drawn too short, and any other operation's as an edge it made.
        new([Operations.Flow.Sketch, Operations.BuiltIn.ImportDrawingId, Operations.BuiltIn.ImportStepId], ["construction.piece-too-short"], c =>
            ($"A curve of the {c.Noun} is a piece of a circle or other closed curve too short for Kerf to tell from the whole curve, so Kerf refused it rather than make the whole curve.",
             "Find the tiny arc and draw a line in its place (an arc that short is its chord), or make it a little longer.")),
        new([], ["construction.piece-too-short"], c =>
            ($"Making the {c.Noun}, Kerf came to a piece of a circle or other closed curve too short to tell from the whole curve, so it refused it rather than make the whole curve.",
             InWords.Fixed($"Change a size of the {c.Noun} a little (0.01 mm will do), so that no edge it makes is that short a piece of a curve."))),
        new([], ["modeling.face-failed"], c =>
            ($"Kerf couldn't make a face of the {c.Noun}'s outline: it bounds no single face, or doesn't lie on the surface it is made on.",
             "Check the outline closes, doesn't cross itself and lies flat.")),

        // A taper Kerf can't build right (Kerf 0.10.0, its decisions 3201 to 3205): refused rather than a wrong solid.
        new(["op.extrude"], ["modeling.taper-changes-shape"], c =>
            ($"The taper changes the profile's shape before the extrusion's end{(c.Value("modeling.taper-changes-shape", DiagnosticValue.Bound) is { } bound && Over(bound) is { } over ? $": past {over} its sides would meet or turn over" : "")}.",
             "Make the Distance shorter or the Taper smaller.")),
        // A sharp corner the taper opens out whose sides, carried on along their circles of curvature, part (Kerf
        // 0.10.0-offline.8, its decision 3216): its bound is how far along. Kerf's words name the corner's point, which no
        // value carries, so they are the detail. Swarf's own taper (FeatureDepth) says it first; this is for any other way in.
        new(["op.extrude"], ["modeling.taper-corner-gap"], c =>
            ("The taper opens out a sharp corner of the profile where a curve meets another side, and the two sides, carried on past their ends along their own curves, " +
             $"curve away from each other{(c.Value("modeling.taper-corner-gap", DiagnosticValue.Bound) is { } parts ? $" {Operations.Checks.AtLeast(parts)} mm along" : "")}, " +
             "so past there the taper has no sharp corner. " +
             (c.Value("modeling.taper-corner-gap", DiagnosticValue.Bound) is <= Operations.FeatureDepth.Soon ? "Beside a side curved as tightly as this, a sharp corner parts almost at once. " : "") +
             "Kerf's words below give the corner's place.",
             "Make the Distance shorter or the Taper smaller; or choose Rounded for the Corners, or round that corner in the sketch, so no sharp corner meets the curve.")),
        new(["op.extrude"], ["modeling.taper-not-offset", "modeling.taper-inexact"], _ =>
            ("Kerf can't taper this profile and be sure it is right.", "Extrude it straight, with a Taper of 0°, or taper a profile of lines and arcs.")),

        // The sketch's solve.
        new([Operations.Flow.Sketch], ["sketching.conflicting"], c =>
            ($"The sketch's constraints can't all hold{(c.Where.Count > 0 ? $": {Join(c.Where.Select(p => p.Description))} conflict" : "")}.",
             "Remove or change one of the constraints named, or make one of the dimensions driven.")),
        new([Operations.Flow.Sketch], ["sketching.not-converged", "kerf.not-converged"], _ =>
            ("The sketch couldn't be solved from where it's drawn.", "Draw the geometry nearer to what the dimensions say, then try again.")),
        new([Operations.Flow.Sketch], ["sketching.unsatisfied"], c =>
            ($"Some of the sketch's constraints aren't met{(c.Where.Count > 0 ? $": {Join(c.Where.Select(p => p.Description))}" : "")}.",
             "Check the dimensions can all be true at once.")),
        new([Operations.Flow.Sketch], ["sketching.degenerate"], c =>
            ($"Part of the sketch has shrunk to nothing{(c.Where.Count > 0 ? $": {Join(c.Where.Select(p => p.Description))}" : "")}.",
             "Give each line a length and each arc a radius more than 0.")),
        new([Operations.Flow.Sketch, "sketch.regions"], ["modeling.no-regions", "modeling.curves-enclose-nothing"], c =>
            ($"The {c.Noun}'s curves enclose nothing.", "Close the outline: each line or arc must end where the next begins.")),

        // Text.
        new(["sketch.text"], ["font.missing-glyph"], _ => ("The font has no shape for some of the characters.", "Choose a font that has them, or leave them out.")),
        new(["sketch.text"], ["font.text-empty"], _ => ("The text has nothing to draw.", "Give it some letters.")),
        new(["sketch.text"], ["font.*"], _ => ("The font can't be read.", "Choose another font: a .ttf, .otf or .ttc file whose letters are outlines.")),

        // A box Kerf couldn't measure to a usable size (Kerf 0.10.0-offline.24, its decision 5503, the owner's 1% rule):
        // only an enclosure, larger than the part by an amount nobody knows, which Kerf refuses to give as a box. Swarf reads
        // boxes through its seam (C32), which says such a box unknown under swarf.box-unknown; this is for where Kerf's own
        // operation asks it.
        new([], ["modeling.box-not-known", "modeling.box-not-finite"], c =>
            ($"Kerf couldn't work out the size of a part the {c.Noun} reads: it can bound it only by a box larger than it by an amount it doesn't know, so its size and where it lies aren't known.",
             "Repair the part in the program it came from and bring it in again, or rebuild the step that damaged it.")),
        // A length along a curve past its end (Kerf 0.10.0-offline.24, its decision 5411): Kerf refuses to say where a
        // point that far along would be, rather than give the end, shorter than asked. Kerf's words give both lengths.
        new([], ["measurement.length-past-end"], c =>
            ($"The {c.Noun} asked for a point further along a curve than the curve reaches, so Kerf refused it rather than stop short at its end. Kerf's words below give both lengths.",
             "Ask a shorter length: no more than the curve's own.")),

        // A spline through points that Kerf made and, measuring it, found off them or off a direction it was given: refused by
        // Kerf, never given as near enough.
        new([], ["modeling.spline-failed", "modeling.spline-tangents-conflict", "modeling.spline-tangent-undefined"], _ =>
            ("Kerf couldn't make a smooth curve through these points as asked.",
             "Points very close together beside others far apart, or a direction sharply against the way to the next point, can do it: move or take out a point, or leave the ends free.")),

        // Where a curve meets a face (Kerf 0.12): refused whole rather than answered in part, where Kerf couldn't settle every
        // place, couldn't tell whether a place near the face's surface is on the face, or can't answer for its kind of curve
        // or surface.
        new([], ["measurement.intersection-unsettled"], _ =>
            ("Kerf couldn't settle every place where the curve meets the face, so it gives none rather than some of them.",
             InWords.Fixed("The two may run very close together for a long way, or lie very far from the origin: move or turn one a little (0.01 mm will do), or give a shorter curve."))),
        new([], ["measurement.intersection-undecided"], _ =>
            ("Kerf couldn't tell whether the curve meets the face or passes just outside its edge.",
             InWords.Fixed("Move the curve or the face a little (0.01 mm will do), so that the curve plainly crosses the face or plainly misses it."))),
        new([], ["measurement.intersection-unsupported"], _ =>
            ("Kerf can't yet work out where a curve and a face of these kinds meet: its words below name the kind.",
             "Use a simpler curve (a line, an arc, a spline) or a simpler face (flat, round), or give the point's own figures.")),

        // An approximation Kerf would have kept further from the true shape than its tolerance, where nothing could warn of
        // it (Kerf 0.10.0-offline.21, its decision 5002): refused as an error, where it was an unexpected exception. Its
        // values are as the warning's below: `largest` a proved bound on how far, in Kerf's own measure, and `tolerance`.
        new([], ["geometry.conversion-inexact"], c =>
            ((c.Value("geometry.conversion-inexact", "largest") is { } off
                 ? $"Kerf couldn't make the {c.Noun} within {Within(c)}: an approximation it needed was off by up to {Plain(off)} " +
                   "(by its own measure, which may not be in millimetres), with no exact form to fall back on"
                 : $"Kerf couldn't make the {c.Noun} within {Within(c)}: it couldn't prove how far an approximation it needed strays from the true shape") +
             ", so it refused it rather than keep it.",
             InWords.Fixed("Change a size a little (0.01 mm will do), or make the shape from simpler curves (lines, arcs and circles), so that no approximation is needed."))),

        // Kerf 0.13's refusals of what it made and measured wrong.
        new([], ["modeling.sew-inconsistent"], c =>
            ($"Joining the edges of the {c.Noun}, Kerf had to stretch one{Near(c, "modeling.sew-inconsistent")} further from its own faces than the gap it may close, so it was refused.",
             "Bring the edges nearer together there, or make one face from the other's edge.")),
        new([], ["boolean.section-curve-off"], c =>
            ($"Two faces the {c.Noun} brings together only just meet, and Kerf found the line where they cross to be wrong there, so it was refused.",
             InWords.Fixed("Move one of the parts a little (0.01 mm will do), so the faces clearly cross or clearly part."))),
        new([], ["modeling.no-faces"], c =>
            ($"The {c.Noun} was given something with no face: points or open curves, which have no area to work from.",
             "Close the outline, so it has an area, or choose another sketch.")),
        // A value Kerf refused, in any operation.
        new([], ["kerf.invalid-argument", "kerf.invalid-input"], c =>
            ($"Kerf refused one of the {c.Noun}'s values.", "Check each size is more than 0, and that the inputs are the right nodes.")),
    ];

    // The warnings, as the errors.
    private static readonly Row[] Warnings =
    [
        // Outlines that touch as they are drawn (a bound of nought: the taper's very start). Swarf refuses those the taper
        // draws together (FeatureDepth.Touching), so in a solid built they are ones it parts.
        new(["op.extrude"], ["modeling.taper-changes-shape"], c =>
            c.Value("modeling.taper-changes-shape", DiagnosticValue.Bound) is >= 0 and < 1e-9
                ? ("Two outlines of the profile touch, so there is nothing between them where the taper starts. It draws them apart from there.",
                   "Draw them apart in the profile, if there should be a wall between them all the way.")
                : ($"Kerf warns about this {c.Noun}.", null)),
        // Kerf 0.12's loft strays past its sections (a vase's bulge, unevenly spaced sections): lofts that built silently
        // in 0.11 warn of it. The shape is as before; straight lofts stray least.
        // Its `largest` isn't said: it is a share of a size Kerf doesn't give, about half the section's width, so said as a share of
        // anything it would be false. Nor is whether the sides go out, in or back past a section, which Kerf doesn't say.
        new(["op.loft"], ["modeling.loft-overshoot"], c =>
            ($"The loft strays past its sections{(c.Value("modeling.loft-overshoot", "span") is { } span ? $" between {Span(c, span)}" : " between them")}" +
             $"{(c.Value("modeling.loft-overshoot", "x") is { } x && c.Value("modeling.loft-overshoot", "y") is { } y && c.Value("modeling.loft-overshoot", "z") is { } z ? $", the most near {Point(new Point3D(x, y, z))}" : "")}.",
             NotStraying(c))),
        // An end whose weight is too small to see (Lofts.Held says how small, and why it is warned of and not refused).
        new(["op.loft"], [Operations.Lofts.EndAbrupt], c =>
            ($"With a weight of {Weight(c.Value(Operations.Lofts.EndAbrupt, "weight") ?? 0)}, the loft runs as asked {AtSection(c, Operations.Lofts.EndAbrupt)} for so short a way that " +
             (c.Value(Operations.Lofts.EndAbrupt, "point") is 1 ? "its nose is as good as sharp." : "any turn it makes there looks like a crease."),
             // No figure: the most that builds isn't known without building it, and may be less than would be seen.
             c.Value(Operations.Lofts.EndAbrupt, "point") is 1 ? "Give that end a larger weight, if it builds, for a rounder nose; or make it Free, for a sharp tip." :
             "Give that end a larger weight, if it builds. If it is refused, the turn is too hard for the room there is: bring the sections nearer together, or lean that end less, or make it Free.")),
        // What a loft follows, made as asked, and what of it a maker may not have meant.
        new(["op.loft"], [Operations.Lofts.SectionTilted], c =>
            ($"{Capital(SectionOf(c, Operations.Lofts.SectionTilted))} isn't square to the centreline, by {NumberValue.Format(Math.Round(c.Value(Operations.Lofts.SectionTilted, "degrees") ?? 0, 2))}°" +
             $"{(c.Value(Operations.Lofts.SectionTilted, "sections") is > 1 and var many ? $", the most of the {NumberValue.Format(many)} sections that aren't" : "")}. The loft leans with it there, and is kept square only between sections that are square themselves.",
             "If that isn't meant, turn the section square to the centreline, or turn the centreline: a Curve through points can start and end along a direction.")),
        new(["op.loft"], ["modeling.loft-rail-strained"], c =>
            ($"{RailOf(c, "modeling.loft-rail-strained")} pulls the loft into a ridge beside it{(c.Value("modeling.loft-rail-strained", "strain") is { } s ? $", {NumberValue.Format(Math.Round(s, 1))} times as sharply bent as anything it is made from there" : "")}. The loft follows the rail exactly.",
             "If a ridge isn't meant, ease the rail, move it to a corner of the sections, or add rails either side to share the bend.")),
        new(["op.loft"], ["modeling.loft-rail-parameters-differ"], _ =>
            ("The rails' points are spaced differently along the loft, so between the rails its sides may not be alike, even where the rails are. It follows each rail exactly.",
             "If the sides should match, put the rails' points at the same heights as each other's.")),
        new(["op.loft"], ["modeling.loft-rail-curvature-break"], c =>
            ($"The loft crosses {SectionOf(c, "modeling.loft-rail-curvature-break")} beside {Lower(RailOf(c, "modeling.loft-rail-curvature-break"))} with no crease, but its curvature jumps there, which a shiny surface shows.",
             "If that matters, give the rail a point at each section, spaced as the sections are.")),
        new(["op.loft"], ["modeling.loft-rail-fitted"], c =>
            (InWords.Fixed($"{RailOf(c, "modeling.loft-rail-fitted")} was followed within 0.00000005 mm, not exactly, as it crosses the sections at uneven spacing."),
             "Nothing needs doing: no printer or mill could show it.")),
        new(["op.loft"], [Operations.Lofts.NamesUnused], _ =>
            ("Every section has a point of the same name, and the loft doesn't join them.",
             "To join them, set Join corners to At named points. If the names are for another loft that shares a sketch, leave them: this loft goes by its own Join corners.")),
        new(["op.loft"], ["modeling.loft-end-shortened"], c =>
            ($"Bending as the faces do at the usual pace would carry the loft far past its sections {AtSection(c, "modeling.loft-end-shortened")}, so it turns sooner there{(c.Value("modeling.loft-end-shortened", "weight") is { } w ? $", with a weight of {Weight(w)}" : "")}. It still bends as they do at the section.",
             "If the shape is right, nothing needs doing: giving that end that weight says it is meant. A larger weight carries it on further, if it builds.")),
        new(["op.loft"], ["modeling.loft-face-under-loft"], c =>
            ($"The loft runs back over the faces it carries on {AtSection(c, "modeling.loft-face-under-loft")}: they lie on the loft's own side of the section, not beyond it.",
             "Check it goes the way you mean. To grow away from a solid, draw the section on the far end of its sides, or put the next section on the other side.")),
        new(["op.loft"], ["modeling.loft-face-sliver"], c =>
            ($"One of the faces chosen {AtSection(c, "modeling.loft-face-sliver")} is a sliver too thin to say which way the loft should go, so it was taken as part of the section.",
             "Look over the loft beside that section; and leave the sliver out of the faces chosen, or remove it from the solid.")),
        new(["op.loft"], ["modeling.loft-pairing-approximate"], c =>
            (c.Value("modeling.loft-pairing-approximate", "fell-back") is 1
                ? "The loft couldn't be made with the sections' corners and joins matched as it would match them, so it was made with them spaced evenly round instead."
                : "The sections' curves don't run evenly together, so the loft's sides lean a little round it between them. It passes through every section exactly.",
             "Look it over; if it twists, turn the sections alike or add one between.")),
        new(["op.loft"], [Operations.Lofts.EndUnproved], c =>
            ($"The loft bends as the faces do {AtSection(c, Operations.Lofts.EndUnproved)} everywhere it was measured, but on a face of this kind Kerf can't prove it everywhere.",
             "Look over the edge in the view if a perfect reflection matters; Carry on faces, without their curvature, needs no such proof.")),
        // Kerf 0.12's sweep, keeping its profile's attitude to an axis on a path whose slope changes.
        new(["op.sweep"], ["modeling.sweep-tilted"], c => TryInput(c, "up") is not AxisValue
            // From Kerf 0.13 said too of a rail (Swarf's own words, Sweeping) and of a profile that starts out leaning.
            ? ($"The profile leans off square to the path{(c.Value("modeling.sweep-tilted", "degrees") is { } lean ? $", by as much as {NumberValue.Format(Math.Round(lean, 1))}°{Near(c, "modeling.sweep-tilted")}" : "")}, so the solid is thinner across the path than the profile drawn.",
               "Draw the profile on a plane square to the path where it starts, if a full thickness is meant.")
            : ($"The profile keeps facing its axis, so where the path's slope changes it is tilted to the path{(c.Value("modeling.sweep-tilted", "degrees") is { } d ? $", by as much as {NumberValue.Format(Math.Round(d, 1))}°" : "")}, and the solid is thinner across the path there than the profile drawn.",
             "Leave Keep facing not given, so the profile stays square to the path; Keep facing suits a path of constant slope, such as a helix about that axis.")),
        // A sweep through several sections. Those Swarf measures itself, on the solid it keeps, it says itself (Sweeping).
        new([], ["modeling.sweep-runs-on"], c =>
            ($"The path is longer than its sections reach, so the {c.Noun} runs on past them to its ends, growing or shrinking as it was going.",
             "Put a section at each end of the path, or shorten the path to the first and last sections.")),
        new([], ["modeling.sweep-overshoot"], c =>
            ($"The {c.Noun} swells or narrows past the sections either side of it{Near(c, "modeling.sweep-overshoot")}{(c.Value("modeling.sweep-overshoot", "largest") is { } share ? $", by {NumberValue.Format(Math.Round(share * 100, 1))}%" : "")}.",
             "Add a section where it strays, space the sections more evenly, or change less from one to the next.")),
        new([], ["modeling.sweep-creases"], c =>
            ($"Where the loop closes{Near(c, "modeling.sweep-creases")}, the sides of the {c.Noun} meet at a crease{(c.Value("modeling.sweep-creases", "degrees") is { } bent ? $" of {NumberValue.Format(Math.Round(bent, 1))}°" : "")}: Kerf doesn't smooth the join, and the shape depends on where the loop starts.",
             "Start the loop where the shape changes least: put two like sections either side of the first, near it. Or start it where a crease won't show.")),
        new([], ["modeling.sweep-turns-over"], c =>
            ($"The Rail passes so near the path{Near(c, "modeling.sweep-turns-over")} that the profile turns over there{(c.Value("modeling.sweep-turns-over", "degrees") is { } over ? $", by {NumberValue.Format(Math.Round(over))}°" : "")}, in less than its own size.",
             "Move the Rail further from the path there.")),
        // What an operation made and what of it a maker may not have meant (Kerf 0.13).
        new([], ["construction.tolerance-grown"], c =>
            ($"The {c.Noun} is so far from the origin that Kerf holds its edges less closely there{(c.Value("construction.tolerance-grown", "tolerance") is { } grown ? $", to {Operations.FeatureDepth.Millimetres(grown)}" : "")}.",
             "Model near the origin, and move the finished part after.")),
        new([], ["modeling.tolerance-large"], c =>
            ($"The {c.Noun} is so large that Kerf worked it to {(c.Value("modeling.tolerance-large", "tolerance") is { } wide ? Operations.FeatureDepth.Millimetres(wide) : "a coarser measure than usual")}, which goes with its size: detail finer than that may be lost.",
             "Look over its smallest detail. If the part was meant to be smaller, check its units: an inch read as a millimetre, or the other way.")),
        new([], ["modeling.thicken-corner-not-joined"], c =>
            ($"Two of the faces thickened meet at a corner that isn't joined{Near(c, "modeling.thicken-corner-not-joined")}: " +
             (c.Value("modeling.thicken-corner-not-joined", "gap") is { } open ? $"there is a gap up to {Operations.FeatureDepth.Millimetres(open)} wide outside it."
                 : c.Value("modeling.thicken-corner-not-joined", "through") is { } past ? $"one sticks out through the other by up to {Operations.FeatureDepth.Millimetres(past)}."
                 : "each was thickened by itself."),
             "Thicken towards the inside of the corner, or thicken both sides; or fill the corner and join it on.")),
        new([], ["modeling.thicken-side-unclear"], c =>
            ($"Which side of a face the {c.Noun} should go can't be told all over it, so the middle of the face decided.",
             "Look it over; if it went the wrong way, choose the other side.")),
        new([], ["modeling.offset-faces-overlap"], c =>
            ($"Offset outwards, parts of the {c.Noun} have grown into each other, or closed round a gap. They are still separate faces lying over one another, so the area counts what they share twice.",
             "Offset it by less; or Join the parts into one after, so they are one outline.")),
        new([], ["modeling.polyline-crosses-itself"], c =>
            ($"The {c.Noun} crosses, touches or doubles back along itself{Near(c, "modeling.polyline-crosses-itself")}.",
             "Check the order of its points, and that none is given twice.")),
        new([], ["modeling.chamfer-smooth-joint"], c =>
            ($"The {c.Noun} cut a flat where two curves run smoothly on into each other, which is no corner.",
             "Leave that place out of the corners chosen, if the flat isn't meant.")),
        new([], ["modeling.edges-branch"], c =>
            ($"More than two of the edges the {c.Noun} follows end at one point, so which two carry on there hangs on the order they were given in.",
             "Take out the edge that isn't part of the run.")),
        new([], ["modeling.edges-repeated"], c =>
            ($"One of the edges the {c.Noun} follows lies along another, so it may run there and back.",
             "Take out the edge given twice.")),
        new([], ["modeling.loft-ring-twists-back"], c =>
            ($"The ring's sections turn as they go round, so between its last section and its first the loft twists back{(c.Value("modeling.loft-ring-twists-back", "twist") is { } back ? $" by {NumberValue.Format(Math.Round(Math.Abs(back)))}°" : "")} to meet where it began, and is thinner there.",
             "Turn the sections so that each lines up with the next all the way round, or spread the turn over more of them.")),
        new([], ["modeling.sew-tolerance-raised"], c =>
            ($"Joining its edges, the {c.Noun} closed a gap{(c.Value("modeling.sew-tolerance-raised", "gap") is { } closed ? $" of up to {Operations.FeatureDepth.Millimetres(closed)}" : "")} between edges that don't quite meet{Near(c, "modeling.sew-tolerance-raised")}.",
             "If it matters, draw one of the faces from the other's own edge, so they meet exactly.")),
        new([], ["modeling.trace-not-flat"], c =>
            ($"A line of the {c.Noun} leaves the plane the others are in, so the faces made round them don't lie in one plane.",
             "Draw the lines in one sketch, on one plane.")),
        new([], ["modeling.enclose-opening"], c => ($"The {c.Noun}'s faces leave an opening here.", null)),
        new([], ["modeling.spline-end-stops"], c =>
            ($"The {c.Noun} has a direction at one end alone and only two points, so it slows to a stop at the other end. Its shape is as asked; what follows it may bunch up there.",
             "Give the other end a direction too, or add a point between.")),
        new([], ["modeling.loft-surface-closed"], _ => ("The loft runs from a point to a point, so it closes on itself: it is the whole outside of a shape.", "Choose Solid for it to be filled.")),
        new([], ["exchange.content-skipped"], _ =>
            ("The file has something that changes its shapes and isn't read: copies placed, a pose, or an extension of its format.", "Look the import over; if something is missing or out of place, export it again with that applied to the mesh.")),
        new([], ["exchange.surface-not-closed"], _ =>
            ("Some of what is written is a surface with nothing inside it, which a printer can't fill.", "Thicken it, or close it into a solid, before printing.")),
        new([], ["fillet.creased"], _ => ("The fillet's surface has a crease, where its radius changes at a corner.", "Use one radius along the edges that meet there.")),
        new([], ["offset.join-changed"], _ => ("Round corners couldn't be made at a point, so the corners there are mitred.", null)),
        // An offset Kerf closed by loosening its tolerance: outside a bowl's rim, by not carrying the wall on to the opening at all.
        new([], ["offset.tolerance-grown"], c =>
            c.Value("offset.tolerance-grown", "largest") is { } loose && loose < 0.01
                ? ($"Kerf had to loosen how closely the {c.Noun}'s faces meet, to {Operations.FeatureDepth.Millimetres(loose)}: its volume and anything cut from it are no surer than that.", null)
                : ($"The {c.Noun}'s faces meet only to within {(c.Value("offset.tolerance-grown", "largest") is { } far ? Operations.FeatureDepth.Millimetres(far) : "a tolerance far past the one asked")} in places: " +
                   "its volume, and anything cut from it there, may be out by a little.",
                   "Look it over where it matters. A thinner wall may close more nearly; or make it as one solid less another: Cut a smaller copy from a larger one.")),
        // A moved face within a hair of another, mostly: Kerf 0.13.1 can't tell whether they meet.
        new(["op.move-faces"], ["offset.unverified"], c =>
            ("Kerf couldn't tell whether the moved faces run into something: they may lie against another face of the solid, or as good as.",
             "Look it over where they went. If they are meant to stop at another face, move them clearly short of it or past it.")),
        // Kerf 0.10.0 checks an offset's result for a face left out, and says where it couldn't.
        new([], ["offset.unverified"], c =>
            ($"The {c.Noun} couldn't be checked for a face left out: the thickness is too small beside how closely the faces are made.",
             "Look over the result in the view; a thicker wall can be checked.")),
        new([], ["modeling.not-cleaned"], c =>
            ($"The {c.Noun} is kept as it was made, not tidied: faces on one surface weren't merged, as merging them failed or would have changed it.",
             "A selection of its faces or edges may find more pieces than you expect.")),
        new([], ["construction.non-manifold-wire"], _ =>
            ("Some edges branch: more than two meet at a point, so they don't make one outline.",
             "Draw each outline so that two edges meet at each corner.")),

        // A Boolean Kerf made again to close tiny gaps where its faces met (Kerf 0.11, its decisions 3022 and 3088). From Kerf
        // 0.12.0 an info, said as a note, where `exact` is 1 (no gap left) or every gap left is within a tenth of its
        // corner's tolerance and the result checked valid (`gaps-left-within-tolerance` equal to `gaps-left`, its decisions
        // 3365 and 3373); else a warning: gaps may remain.
        new([], ["boolean.made-again-closed"], c => c.Value("boolean.made-again-closed", "exact") == 1
            ? ($"Kerf made this {c.Noun} a second way, to close tiny gaps where faces met, and checked it: it is exact.", null)
            : c.Value("boolean.made-again-closed", "gaps-left") is { } gapsLeft && gapsLeft > 0 && c.Value("boolean.made-again-closed", "gaps-left-within-tolerance") == gapsLeft
            ? ($"Kerf made this {c.Noun} a second way, to close tiny gaps where faces met, and checked it: it is sound, the {NumberValue.Format(gapsLeft)} it left each well within the tolerance its corners are held to.", null)
            : ($"This {c.Noun} may have tiny gaps where its faces meet{(c.Value("boolean.made-again-closed", "gaps-left") is { } left && left > 0 ? $" ({NumberValue.Format(left)} that Kerf couldn't close)" : "")}, so it may not be sound.",
               // A node that makes a sketch has no tool to move.
               c.Operation.StartsWith("sketch.", StringComparison.Ordinal) || c.Operation == "op.offset"
                   ? InWords.Fixed("Make one of its sizes slightly different (0.01 mm will do), so what only grazes clearly crosses or clearly parts.")
                   : InWords.Fixed("Move the tool a little (0.01 mm will do), so faces that only graze each other clearly cross or clearly part."))),
        // A fillet or chamfer wider than a face beside its edge (Kerf 0.12, its decision 3183), which Kerf refused before or
        // built wrong: built as if the face went on, cut where the part is, the face gone where it ran past; `limit` is the
        // largest size that keeps the face.
        new([], ["fillet.past-face-end"], c =>
            ($"The {c.Noun} is wider than a face beside its edge, so it runs past that face's end: the face is gone where it ran past, and the {c.Noun} meets the faces beyond at an edge, not smoothly.",
             c.Value("fillet.past-face-end", "limit") is { } limit
                 ? $"If you meant to keep the face, make it at most {Operations.FeatureDepth.Millimetres(limit)}."
                 : "If you meant to keep the face, make it smaller.")),
        // A fillet or chamfer wider than a wall beside its edge (Kerf 0.12, its decision 3179): it cuts through the wall.
        new([], ["fillet.through-wall"], c =>
            ($"The {c.Noun} is wider than a wall of the part beside its edge, so it cuts through the wall into the space behind.",
             "Make it smaller to keep the wall closed.")),
        // A shape given is held together loosely beside its size (Kerf 0.13.0, its decision 3147): `tolerance` the inputs' largest. Which of them it
        // is, and what made it so, Kerf doesn't say, so a Patch's Tolerance is named as what may have, never as what did.
        new([], ["boolean.loose-input"], c =>
            ($"A shape this {c.Noun} was given is loosely held together for its size{(c.Value("boolean.loose-input", "tolerance") is { } loose ? $", its edges only to {Small(loose)} mm" : "")}, so the {c.Noun} may be " +
             $"wrong{(c.Value("boolean.loose-input", "tolerance") is { } t ? $" within {Small(10 * t)} mm of the shapes' surfaces" : " near the shapes' surfaces")}, and Kerf's check of it can't see that near.",
             "If one of them is made from a Patch with a Tolerance (under More options), give a smaller one, or none. If one was imported, look at it in the program that made it.")),
        new([], ["boolean.empty-result"], c => ($"The {c.Noun} is empty.", "Check the solids overlap where you meant.")),
        // A Boolean Kerf proved wrong at its first try and made again (its decision 2366; from 0.10.0-offline.5, its
        // decisions 9602 and 9603, a cut by several tools is checked too, as a thread's is): the result is right by Kerf's
        // check, but was made another way, which is said, as a near touch is what causes it.
        new([], ["boolean.retried-with-fuzzy-tolerance"], c =>
            ($"Kerf's first try at the {c.Noun} came out wrong, so it was made again, allowing faces a little apart to count as touching; Kerf's check finds this one right.",
             InWords.Fixed("Look over the result where faces only just touch or lie on each other; moving the tool a little (0.01 mm will do), so they clearly cross or part, needs no second try."))),
        new([], ["boolean.retried-with-inputs-swapped"], c =>
            ($"Kerf's first try at the {c.Noun} came out wrong, so it was made again with the solids taken the other way round; Kerf's check finds this one right.",
             InWords.Fixed("Look over the result where faces only just touch or lie on each other; moving the tool a little (0.01 mm will do), so they clearly cross or part, needs no second try."))),
        new([], ["boolean.retried-with-separate-crossing-vertices"], c =>
            ($"Kerf's first try at the {c.Noun} came out wrong, so it was made again, giving each place where edges cross near a corner a corner of its own; Kerf's check finds this one right.",
             InWords.Fixed("Look over the result where faces only just touch or lie on each other; moving the tool a little (0.01 mm will do), so they clearly cross or part, needs no second try."))),
        // What a Boolean's builders couldn't use (OCCT's face and solid builders, Kerf's BuilderFace and BuilderSolid):
        // pieces of the line where faces cross that bound no face, and faces that close no solid, each left out of the
        // result. Kerf traces both to faces that only just meet, a section passing within a few tolerances of a corner
        // (its occt-issues.md and decision 9602), as at a thread's start. Kerf.Modeling passes them on only from a Boolean
        // made again and checked (its Shape.Booleans), which is what a Boolean or a thread is here, so there the result is
        // Kerf's checked one; elsewhere no check is claimed.
        new([.. Booleans, "op.thread"], ["boolean.face-builder-unused-edges"], c =>
            ($"Kerf left some short pieces of edge out of the {c.Noun}: where its faces cross, they bounded no face. Kerf's check finds the result right without them, " +
             "but it happens where faces only just meet, so a face there may not be split where you expect.",
             UnusedTry(c))),
        new([], ["boolean.face-builder-unused-edges"], c =>
            ($"Kerf left some short pieces of edge out of the {c.Noun}: where faces cross, they bounded no face, so a face there may not be split where you expect.", UnusedTry(c))),
        new([.. Booleans, "op.thread"], ["boolean.solid-builder-unused-faces"], c =>
            ($"Kerf left some faces out of the {c.Noun}: they closed no solid, so they bounded nothing. Kerf's check finds the result right without them, " +
             "but it happens where faces only just meet, so a fine detail there may be missing.",
             UnusedTry(c))),
        new([], ["boolean.solid-builder-unused-faces"], c =>
            ($"Kerf left some faces out of the {c.Noun}: they closed no solid, so a fine detail there may be missing.", UnusedTry(c))),
        // A drawn sketch's open curves beside its faces (Kerf names them; ConstrainedSketches keeps them as open curves): a
        // helper line, or a gap in an outline.
        new([Operations.Flow.Sketch], ["modeling.curves-enclose-nothing"], _ =>
            ("Some of the sketch's curves enclose nothing, so they make no face.",
             "If one is a helper line, make it Construction (select it and choose Construction). If it's meant to be part of an outline, close the outline: join its ends to the curves next to it.")),
        new([], ["modeling.curves-left-out"], c =>
            ($"Some curves enclose nothing and were left out of the {c.Noun}.", "Close the gap in the outline they belong to, or make them construction.")),
        new([], ["modeling.loop-touches-itself"], _ => ("An outline touches itself, so it bounds no single face.", "Draw it as two outlines, or use a Regions node.")),
        new([], ["font.substituted"], _ => ("The font asked for isn't installed, or not in that style, so another was used.", "Choose a font and a style that are installed, or give the font's file.")),
        new([], ["modeling.no-history"], _ =>
            ("Swarf can't tell which operation made this shape, so what it made new selects nothing.", "Select by position or kind instead.")),
        new([], ["sketching.redundant"], c =>
            ($"A constraint repeats what others already fix{(c.Where.Count > 0 ? $": {Join(c.Where.Select(p => p.Description))}" : "")}.",
             "Remove it, or make the dimension driven.")),
        new([], ["sketching.flipped"], c =>
            ($"The solve flipped part of the sketch to the other side{(c.Where.Count > 0 ? $": {Join(c.Where.Select(p => p.Description))}" : "")}.",
             "Check the sketch is the way round you meant; a constraint on the side holds it.")),
        // Kerf 0.10.0's new findings: the fewest constraints Kerf suspects can't hold together, beside a failed solve's
        // error, which Kerf says isn't certain (they may have a solution it didn't reach), so neither do Swarf's words; a
        // side the solve chose where the drawing was on neither; a line it shortened far from how it was drawn.
        new([], ["sketching.suspected-conflict"], c =>
            ($"These constraints may be what can't all hold together, though it isn't certain: the solve may not have reached an answer they have{(c.Where.Count > 0 ? $" ({Join(c.Where.Select(p => p.Description))})" : "")}.",
             "Draw the geometry nearer to what the dimensions say and try again; if it still fails, remove or change one of these, or make one of the dimensions driven.")),
        new([], ["sketching.side-chosen"], c =>
            ($"The sketch was drawn on neither side, so the solve chose one{(c.Where.Count > 0 ? $" for {Join(c.Where.Select(p => p.Description))}" : "")}.",
             "Check the sketch is the way round you meant; draw it on the side you mean, or add a constraint that says which.")),
        new([], ["sketching.line-shrunk"], c =>
            ($"The solve made a line much shorter than it was drawn{(c.Where.Count > 0 ? $": {Join(c.Where.Select(p => p.Description))}" : "")}.",
             "Check the line is the length you meant; give it a dimension if it matters.")),
        // A solid of a part a split's plane doesn't reach, kept whole on its side (Kerf 0.10.0).
        new(["op.split"], ["modeling.not-split"], c =>
            ($"A solid of the part lies wholly on one side of the {TryInput(c, "plane") switch { FacesValue => "faces", SurfaceValue => "surface", _ => "plane" }}, so it was kept whole, not split.",
             TryInput(c, "plane") is SurfaceValue ? "Make the surface reach through that solid too, if it was meant to be split."
                 : TryInput(c, "plane") is FacesValue ? "Pick faces that reach through that solid too, if it was meant to be split."
                 : "Move the plane through that solid too, if it was meant to be split.")),
        new([], ["sketching.ambiguous"], c =>
            ($"The sketch could solve more than one way{(c.Where.Count > 0 ? $" at {Join(c.Where.Select(p => p.Description))}" : "")}.",
             "Add a constraint that says which.")),
        // A taper Kerf lofted and built, its sides measured and found further from the taper's than Kerf.Modeling's
        // tolerance, within the limit Swarf passes (Kerf 0.10.0's decision 3206): built, with how far it strays, so the maker
        // judges whether that is near enough for the part. Kerf's `largest` is the furthest of the heights and points it
        // sampled (3206), not a bound, so it is said rounded up as where it was sampled, never "up to"; the mean, no bound,
        // to the nearest. From 0.10.0-offline.6 Kerf drafts or rules the sides where it can
        // (its decisions 3208 to 3211), well within its tolerance, and lofts only where it can't, so a warning is a loft's.
        new([], ["modeling.taper-approximate"], c =>
            ($"The taper is approximate: Kerf couldn't build the profile's sides exactly, so it lofted them, and {Loft(c, c.Value("modeling.taper-approximate", "wire"))} strays from the taper's sides as far as " +
             $"{Operations.FeatureDepth.MillimetresAtMost(c.Value("modeling.taper-approximate", "largest") ?? 0)}" +
             (c.Value("modeling.taper-approximate", "mean") is { } mean ? $" ({Operations.FeatureDepth.Millimetres(mean)} on average)" : "") +
             " where Kerf sampled it (it may stray further between the samples)" +
             $", within the {Operations.FeatureDepth.Millimetres(c.Value("modeling.taper-approximate", DiagnosticValue.Limit) ?? Operations.FeatureDepth.TaperLimit)} Swarf accepts" +
             (c.Value("modeling.taper-approximate", "volume-error") is { } error ? $"; it holds {Operations.FeatureDepth.Percent(error)} its taper's volume." : "."),
             "If that is too far for this part, draw the profile with lines and arcs, whose sides Kerf drafts exactly, or extrude it straight, with a Taper of 0°.")),
        // A planar offset Kerf made near its distance, not exactly (Kerf 0.10.0-offline.6, its decision 10202): where a
        // curve that isn't a line or an arc bends more tightly than the distance on the side offset to, a polyline stood in
        // for it, and `largest` is the furthest of the quarter points of its edges Kerf sampled (10202), not a bound: said
        // rounded up as where it was sampled, never "up to". A taper says so where its checks were made
        // against such an offset of its outline (the solid is Kerf's, judged by its own measure, apart).
        new(["op.extrude"], ["offset.approximated"], c =>
            ($"Kerf checked the taper against an offset of the profile's outline that isn't exact: where a curve bends more tightly than the taper moves it, Kerf offset short straight lines in its place" +
             (c.Value("offset.approximated", "largest") is { } off ? $", which stray from the true offset as far as {Operations.FeatureDepth.MillimetresAtMost(off)} where Kerf sampled them (they may stray further between the samples)." : "."),
             "Look over the tapered sides where the profile's curves are tightest; a smaller Taper or a shorter Distance moves them less.")),
        new([], ["offset.approximated"], c =>
            ($"The {c.Noun} is approximate: where a curve bends more tightly than the distance, Kerf offset short straight lines in its place" +
             (c.Value("offset.approximated", "largest") is { } off ? $", which stray from the true offset as far as {Operations.FeatureDepth.MillimetresAtMost(off)} where Kerf sampled them (they may stray further between the samples)." : "."),
             "If that is too far for this part, offset by less, or draw the tightest curves with a larger radius.")),
        // A box Kerf held only by a coarser enclosure than asked (Kerf 0.10.0-offline.19, its decision 12701): the whole
        // space, or for a tight box a face's loose one, counted by `faces`. Swarf reads boxes through its seam, which takes
        // such a box as unknown and says so under swarf.box-unknown with these words as Kerf's (C32); this is for where
        // Kerf raises it on a result Swarf goes on with.
        new([], ["measurement.box-fallback"], c =>
            ($"Kerf couldn't bound " +
             (c.Value("measurement.box-fallback", "faces") is { } faces && faces > 1 ? $"{faces:0} faces" : "a face") +
             $" of the {c.Noun} closely: it holds them in a larger box than asked (perhaps the whole space), so the {c.Noun}'s size and where it lies aren't known from it.",
             "Repair the part in the program it came from and bring it in again, or rebuild the step that damaged it.")),
        // A box Kerf measured from a fine mesh where the box asked fell back (Kerf 0.10.0-offline.24, its decision 5501, the
        // owner's ruling of 6 December 2026): a size to within `tolerance` on each side, holding the part, which the box
        // seam takes as a size and carries this note from wherever a step or a check reads it as one (C32): placing,
        // setting down on the bed, spacing a pattern, Check fit. `proven` 0 where the mesh's distance from a face is bounded
        // by points sampled rather than proven (an offset's).
        new([], ["measurement.box-measured"], c =>
            ("Kerf couldn't work out a part's box exactly, so it measured it from a fine mesh: its size and where it lies are sure " +
             (c.Value("measurement.box-measured", "tolerance") is { } within ? $"to within {Export.BodyMeshes.Figure(within, up: true)} on each side" : "only to within Kerf's tolerance, given below") +
             (c.Value("measurement.box-measured", "proven") is 0.0 ? ", by points sampled on its faces rather than proven" : "") +
             $", and that measured box is what the {c.Noun} went by.",
             "Where that much matters, give the sizes and places yourself rather than taking them from the part's box.")),
        // A Boolean whose result's tolerance grew far past its inputs' (Kerf 0.10.0-offline.24, its decision 5605): solids
        // that nearly coincide, whose faces meet, and whose volume and area are sure, only to within it. Kerf carries no
        // figure by name (its words, the detail, give both tolerances).
        new([], ["boolean.tolerance-grown"], c =>
            ($"The {c.Noun}'s solids nearly coincide, so Kerf had to loosen the tolerance its faces meet to, far past theirs: its faces meet, and its volume and area are sure, only to within that. Kerf's words below give the figures.",
             InWords.Fixed("Move the solids apart, or together, by more than a hair (0.01 mm will do), so no faces nearly coincide."))),
        // A touch that may be two crossings a hair apart (Kerf 0.12): one place is given for the two.
        new([], ["measurement.intersection-may-be-two"], _ =>
            ("Where the curve touches the face it may cross it twice, too close together for Kerf to tell apart: they are counted as one place.",
             InWords.Fixed("Move the curve or the face a little (0.01 mm will do), so that it plainly crosses or plainly misses."))),
        // A distance Kerf measured but couldn't prove the least (Kerf 0.10.0-offline.7, its decisions 10602 and 10709): the
        // figure is how far apart two real points are, and the least may be as low as `lower`. Swarf's own checks that turn
        // on a distance ask Kerf's proof (Checks.Within, Checks.Near); what is left chooses by Kerf's figure (a selector's
        // nearest step, or Kerf's own shorthands, a sketch's tangent arcs among them), so what it chose may not be nearest.
        new([], ["measurement.distance-unproven"], c =>
            ($"Kerf couldn't prove a distance it measured making the {c.Noun} is the least: it found " +
             (c.Value("measurement.distance-unproven", "found") is { } found ? $"{Operations.Checks.Fine(found)} mm" : "a figure") +
             // A lower of nought (from Kerf 0.10.0-offline.8, its decision 11302, also where it couldn't place a point
             // near a solid's boundary inside or outside) leaves nothing proved: the shapes may even meet.
             (c.Value("measurement.distance-unproven", "lower") is { } lower
                  ? lower <= 1e-6 ? ", and they may even touch or overlap" : $", and the least may be as little as {Operations.Checks.AtLeast(lower)} mm"
                  : ", and the least may be less") +
             ", so what was chosen by that distance (a selector's nearest step, say) may not be what is nearest.",
             InWords.Fixed("Look over the result where curved faces come close; moving a part a little (0.01 mm will do) may let Kerf prove it."))),
        // A figure the app was to show that work off its thread failed to measure (Volumes.Failure, under the one fault
        // rule): a bug in Kerf, Kerf's refusal, a fault in Swarf's own code, each said as what it is; or, where this build
        // can't tell which of the three, said so, with what was thrown as the detail.
        new(["measure"], [KerfFaults.Fault], c =>
            ($"Kerf couldn't measure this {c.Noun}: it met a fault of its own, a bug in Kerf, not a problem with your model.", Report)),
        new(["measure"], [Operations.Volumes.KerfFailed], c => ($"Kerf couldn't measure this {c.Noun}; its words below say why.", null)),
        new(["measure"], [Operations.Volumes.SwarfFault], c =>
            ($"Swarf couldn't measure this {c.Noun}: a fault in Swarf's own code, not in Kerf or your model.",
             "This is a fault in Swarf: please report it, with the file.")),
        new(["measure"], [Operations.Volumes.UnknownFault], c =>
            ($"Swarf couldn't measure this {c.Noun}. Swarf can't tell whether this is a fault in Swarf or Kerf, or Kerf refusing it: the words below say what happened.",
             "Please report it, with the file, unless the words below say what Kerf refused.")),
        // A figure Kerf couldn't confirm to the precision asked, shown unconfirmed (Volumes.Confirmable): Kerf's error made a
        // warning, carrying what was asked, what Kerf did confirm the figure to (0: nothing, its fixed rule's figure) and
        // whether it is a volume or an area. Without those it is Kerf's own warning, said plainly.
        new([], ["measurement.accuracy-unconfirmed"], c => c.Value("measurement.accuracy-unconfirmed", "asked") is not { } asked
            ? ($"Kerf couldn't confirm a measure of this {c.Noun}.", null)
            : ($"Kerf couldn't confirm this {(c.Value("measurement.accuracy-unconfirmed", "dimension") == 2 ? "area" : "volume")} to {Precision(asked)}, so it is shown unconfirmed: " +
               (c.Value("measurement.accuracy-unconfirmed", "confirmed") is > 0 and var confirmed
                   ? $"Kerf confirms it only to {Precision(confirmed)}."
                   : "Kerf confirms it to no precision, and the figure is its fixed rule's, which can be several per cent out on a curved face."),
               "Where Kerf's words name a face, it is the one Kerf couldn't measure: if the part came from a file, look at that face in the program that made it.")),
        // A figure by Kerf's fixed rule on faces it can be some per cent out on (its decision 3092): Swarf asks for one only
        // where Kerf confirms no better, to tell which way an imported solid faces (ExactSolids).
        new([], ["measurement.accuracy-unchecked"], c =>
            ($"Kerf measured this {c.Noun} by its quicker rule, which it doesn't check and which can be several per cent out on a curved face.", null)),
        // An approximation Kerf kept further from what it stands for than its tolerance, with no exact form to fall back on
        // (Kerf 0.10.0-offline.8, its decisions 11303 and 11306): `largest` a bound on how far it may be off, proved, and
        // `tolerance` what was asked; with no `largest`, Kerf couldn't prove any bound. A fillet's or chamfer's is the filling
        // of a corner where several edges meet (OCCT's constrained filling, measured against the edges it meets).
        new(["op.fillet", "op.chamfer"], ["geometry.conversion-inexact"], c =>
            (c.Value("geometry.conversion-inexact", "largest") is { } off
                ? $"Part of the {c.Noun}'s surface, such as its filling of a corner where several edges meet, was kept past its tolerance of {Plain(c, "tolerance")}: " +
                  $"Kerf's approximation was off by up to {Plain(off)} (by its own measure, which may not be in millimetres), and there is no exact form."
                : $"Part of the {c.Noun}'s surface, such as its filling of a corner where several edges meet, couldn't be confirmed within its tolerance of {Plain(c, "tolerance")}: " +
                  "Kerf couldn't prove how far it strays, and kept it.",
             "Look over the corners where three or more rounded edges meet before printing; one radius along all of them, in one node, fills the corner most simply.")),
        // A sweep kept past the tolerance Swarf asks for is one whose surface has left its profile, and Kerf goes on to call it valid:
        // measured, its side was out by a fifth of a millimetre where its volume was out by a two-thousandth, its mesh by a fourteenth and
        // what was cut from it by half. So it is said as wrong, not as an approximation to look over.
        // Only of the sweep's own: a Join's or a Cut's in the same node is an approximation of theirs, said as such below.
        new(["op.sweep"], ["geometry.conversion-inexact"], c => c.Value("geometry.conversion-inexact", OfSweep) is null ? null :
            ("This sweep is likely wrong: " + (c.Value("geometry.conversion-inexact", "largest") is { } off
                 ? $"Kerf couldn't keep to the path, and was off by up to {Plain(off)} (by its own measure, which may not be in millimetres) where it was asked for {Plain(c, "tolerance")}. "
                 : "Kerf couldn't keep to the path, or prove how far off it is. ") +
             "Its sides may be out of place, and its volume, its exported mesh, and anything cut from it or joined to it may be out by far more.",
             "Make the path in two or more pieces, with a Sweep along each, and join them: Kerf keeps to an open curve better than to a loop. Or give it far fewer points. Don't print or measure this one as it is.")),
        // Kerf's `largest` is its approximation's worst deviation by its own measure, which may be in a surface's
        // parameters, not millimetres (Kerf request 57), so it is said as a figure with no unit.
        new([], ["geometry.conversion-inexact"], c =>
            (c.Value("geometry.conversion-inexact", "largest") is { } off
                ? $"Kerf kept an approximation in the {c.Noun} further from the true shape than its tolerance of {Plain(c, "tolerance")}: Kerf's approximation was off by up to " +
                  $"{Plain(off)} (by its own measure, which may not be in millimetres), and there is no exact form for it."
                : $"Kerf kept an approximation in the {c.Noun} that couldn't be confirmed within its tolerance of {Plain(c, "tolerance")}: Kerf couldn't prove how far it strays from the true shape.",
             "Look over the result where curves or surfaces were converted (offset curves, swept surfaces, imported shapes); a slightly different size may need no approximation.")),
        // A sweep through two or more sections that passes further from one of them than its tolerance, or that couldn't
        // be measured against them (Kerf 0.10.0-offline.12, its decision 11801): Kerf keeps the sweep, so it is said with
        // how far and which section. (Kerf.Modeling's sweep-frame-changed, under which it was given until 0.12, is gone:
        // 0.12 tries only the frame asked for.) Kerf doesn't measure a sweep of one profile, so Swarf's Sweep says it only
        // with Further sections, whose hole or outside it may be.
        new([], ["construction.sweep-misses-section"], c => MissesSection(c) ?? ($"Kerf warns about this {c.Noun}.", null)),
        // Kerf's mesh warning, said as BodyMeshes says an export's: "is" off only where Kerf proves a point is (`proven`,
        // Kerf 0.10.0-offline.8, its decision 11301), otherwise "may be", with the figures Kerf carries.
        new([], ["mesh.deflection-exceeded"], c =>
            (Export.BodyMeshes.OffTolerance(name => c.Value("mesh.deflection-exceeded", name), $"the {c.Noun}", Tolerance(c, "mesh.deflection-exceeded")),
             "Check the result in a slicer before printing; a slightly different tolerance may mesh it within.")),
        new([], ["mesh.*"], _ => ("Some faces are coarser than asked, or couldn't be meshed.", "Check the exported file in a slicer before printing.")),
        // A part of an assembly that Kerf's writer can't write (from Kerf 0.10.0-offline.22, its decisions 5201 to 5203): a
        // sketch, a curve or a point, which a mesh file has no place for, or a part none of whose faces meshes; Kerf leaves
        // it out of the file and names it in its words, the detail.
        new([], ["exchange.part-not-written"], c =>
            ($"Part of the {c.Noun} wasn't written to the file: a mesh file holds only solids' and faces' triangles, so a sketch, a curve or a point, or a part none of whose faces could be meshed, is left out. Kerf's words below name it.",
             "Export the sketches and curves as a drawing (SVG or DXF), or as STEP, which keeps them; check the file holds every solid you meant before printing.")),
        new([], ["exchange.*"], _ => ("Part of the file couldn't be written or read.", null)),
    ];

    /// <summary>
    /// An error said for the operation it came from: Swarf's message and what to try, if it is still Kerf's general one;
    /// and its places numbered against the operation's inputs, so "edge 7" is the input's own edge 7.
    /// </summary>
    public static ErrorValue Error(string operation, string? display, Operations.Inputs? inputs, ErrorValue error)
    {
        var where = Numbered(error.Where, inputs);
        if (!error.Unexplained)
        {
            return ReferenceEquals(where, error.Where) ? error : error with { Where = where };
        }

        // Kerf's words number a fillet's or chamfer's edges among those it was given; Swarf's, in the solid.
        var countsGiven = where.Count > 0 && operation is "op.fillet" or "op.chamfer" && error.Detail is not null;

        // Where Kerf names nothing, a fillet's, chamfer's or draft's places are the edges or faces it was given, marked
        // as given: Swarf knows those, but not that they're the ones at fault, and says so (the view mustn't draw them as
        // the failure).
        if (where.Count == 0 && Selected(operation, inputs) is { Count: > 0 } given)
        {
            where = [.. Numbered(Place.Of(given), inputs).Select(p => p with { Source = PlaceSource.Given })];
        }

        var codes = error.KerfCodes.Count > 0 ? error.KerfCodes : [error.Code];
        var noun = Noun(operation, display);
        var said = Faulted(new Case(operation, noun, inputs, where, codes, error.KerfValues));
        return error with { Message = said.Message, Try = said.Try, Where = where, DetailCountsGiven = countsGiven, Unexplained = false };
    }

    // A fillet or chamfer Kerf finds too large, by Kerf's figure where it carries one.
    private static (string Message, string? Try) TooLarge(Case c)
    {
        // By a ball, the figure Kerf carries, where it carries one, is of how far the bevel reaches along the faces, which is the radius only where they
        // meet square; the most radius that fits is in its words alone. No face's width is it either.
        if (ByBall(c))
        {
            return ($"A chamfer by a ball of radius {c.Mm("radius")} is too large for {Of(c.Where, c.Count("edges"), "edge")}.",
                "Make the radius smaller. Where Kerf can tell the most that fits, its words below say it.");
        }

        var size = c.Operation == "op.fillet" ? "radius" : "length";
        var asked = c.Operation == "op.fillet" ? "A fillet of radius " : "A chamfer of ";
        return c.Value("fillet.too-large", DiagnosticValue.Limit) is { } most
        ? ($"{asked}{c.MmBeside(size, most)} is too large for {Of(c.Where, c.Count("edges"), "edge")}: " +
           $"{Room(most, size, "a {0} under {1} fits")}.",
           Fits(most) is { } fits
               ? $"Make the {size} {fits} or less."
               : $"Round other edges, or change the faces beside these so they have room: no {size} Swarf can name fits.")
        : ($"{asked}{c.Mm(size)} is too large for {Of(c.Where, c.Count("edges"), "edge")}.",
           $"Make the {size} smaller: no more than the width of the narrowest face beside the edges.");
    }

    // Whether a chamfer is by a ball's radius.
    private static bool ByBall(Case c) => c.Operation == "op.chamfer" && TryInput(c, "kind") is ChoiceValue { Choice: Operations.BuiltIn.ByBall };

    // A chamfer's figures as asked, "lengths of 2 and 25 mm" or "a length of 2 mm at 30°"; null for a chamfer of equal
    // lengths (or a fillet), which one figure says.
    private static string? Figures(Case c) => c.Operation != "op.chamfer" ? null : TryInput(c, "kind") switch
    {
        ChoiceValue { Choice: "two-lengths" } => $"lengths of {c.Mm("length")} and {c.Mm("second")}",
        ChoiceValue { Choice: "angle" } => $"a length of {c.Mm("length")} at {(c.Number("angle") is { } a ? $"{NumberValue.Format(a)}°" : "this angle")}",
        _ => null,
    };

    // An error said by the table, unless Kerf met a bug of its own (KerfFaults, C10), which is never put down to the
    // maker's size or shape. Where the bug came in a step after the size asked (a notice, Kerf's or Swarf's, says so), the
    // size asked's own failure stands, said by the table from the codes before the notice, and the bug is said after it;
    // with no failure of its own before the notice (a check of Swarf's met it), the work is said to be unfinished. Where
    // there is no notice, the size asked met the bug itself, so the failure is the bug: no row's advice applies, as nothing
    // shows the size was at fault (a fillet's row would say "try a smaller size"). Kerf's own words for a 3D fillet or chamfer
    // that met a fault still say "try a smaller radius" (Kerf sorts only its 2D ones: request 63); they are kept beneath, as
    // Kerf's words always are, and the message says plainly that no size they suggest is known to help.
    private static (string Message, string? Try) Faulted(Case c)
    {
        if (!c.Codes.Any(KerfFaults.IsBug))
        {
            return Say(Errors, c) ?? ($"Kerf couldn't build this {c.Noun}.", null);
        }

        if (!c.Codes.Any(KerfFaults.IsNotice))
        {
            // Kerf's 3D fillet and chamfer still advise a smaller size under a fault (request 63): answered where they can be.
            // Kerf's 2D wire fillet (Round corners) says the fault plainly and advises no size, so nothing is answered there.
            var advised = c.Operation is "op.fillet" or "op.chamfer" ||
                          (c.Operation != "sketch.round-corners" && c.Codes.Any(code => code is "modeling.fillet-failed" or "modeling.chamfer-failed"));
            return ($"Kerf couldn't build this {c.Noun}: it met a fault of its own, a bug in Kerf, not a problem with your model.{(advised ? $" {Unhelped}" : "")}",
                    $"{Report} Meanwhile a slightly different size or input may avoid it, though nothing says yours is wrong.");
        }

        var codes = c.Codes.Where(code => !KerfFaults.IsBug(code)).ToList();
        if (codes.Count == 0)
        {
            return ($"Swarf couldn't finish the {c.Noun}: Kerf met a fault of its own, a bug in Kerf, in a step of Swarf's work on it; its words below say what was being tried.",
                    $"{Report} Meanwhile a slightly different size or input may avoid it, though nothing says yours is wrong.");
        }

        var own = Say(Errors, c with { Codes = codes }) ?? ($"Kerf couldn't build this {c.Noun}.", null);
        return ($"{own.Message} {Interrupted}", own.Try is { } t ? $"{t} {ReportAfter}" : Report);
    }

    /// <summary>Said after a failure whose search or judgement went on to meet a fault in Kerf.</summary>
    internal const string Interrupted = "While this was looked into further, Kerf met a fault of its own, a bug in Kerf; its words below say what was being tried.";

    /// <summary>Said after a refusal of Swarf's resting on a Kerf result that met a fault itself.</summary>
    internal const string Beneath = "But Kerf met a fault of its own, a bug in Kerf, in what this rests on, so this may not be the cause; its words are below.";

    /// <summary>Said where Kerf's own words under a fault may still advise a size: a fillet's or chamfer's (its 3D ones'
    /// advise a smaller one).</summary>
    internal const string Unhelped = "No size Kerf's words below suggest is known to help.";

    /// <summary>What to try about a fault in Kerf.</summary>
    internal const string Report = "Please report it, with the file: Kerf's words below are for the report.";

    /// <summary>What to try about a fault in Kerf, after what to try about the failure.</summary>
    internal const string ReportAfter = "And report Kerf's fault, with the file.";

    // The edges or faces an operation that works on a selection was given.
    private static List<Shape>? Selected(string operation, Operations.Inputs? inputs)
    {
        try
        {
            return (operation, inputs) switch
            {
                ("op.fillet" or "op.chamfer", { } i) when i["edges"] is EdgesValue e => [.. e.Edges.Select(x => x.AsShape())],
                ("op.draft" or "op.move-faces", { } i) when i["faces"] is FacesValue f => [.. f.Faces.Select(x => x.AsShape())],
                _ => null,
            };
        }
        catch (KeyNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Warnings said for the operation they came from, as <see cref="Error"/> says an error.</summary>
    public static IReadOnlyList<Notice> Notices(string operation, string? display, Operations.Inputs? inputs, IReadOnlyList<Notice> notices, string? noun = null)
    {
        if (notices.Count == 0)
        {
            return notices;
        }

        // A noun given is used as it is (a body's mesh: "mesh of the M5 bolt"), never lower-cased as a display name is.
        noun ??= Noun(operation, display);
        return Once(
        [
            .. notices.Select(n =>
            {
                var where = Numbered(n.Where, inputs);
                if (!n.Unexplained)
                {
                    return ReferenceEquals(where, n.Where) ? n : n with { Where = where };
                }

                var said = Say(Warnings, new Case(operation, noun, inputs, where, [n.Code], [.. n.KerfValues.Select(v => (n.Code, v.Name, v.Value))])) ??
                           ($"Kerf warns about this {noun}.", null);
                return n with { Message = said.Message, Try = said.Try, Where = where, Unexplained = false };
            }),
        ]);
    }

    // Kerf warns of each face a loft carries on apart, in words of its own (a loft running back over a box's four sides), where
    // the maker has one thing to look at: said once, with every face's place. Only these codes, whose words here say all there is.
    private static readonly string[] ByFace = ["modeling.loft-face-under-loft", "modeling.loft-face-sliver"];

    private static IReadOnlyList<Notice> Once(IReadOnlyList<Notice> said) =>
        said.Count(n => ByFace.Contains(n.Code)) < 2 ? said
        : [.. said.Select((n, at) => (Notice: n, At: ByFace.Contains(n.Code) ? -1 : at)).GroupBy(n => (n.Notice.Code, n.Notice.Message, n.At), n => n.Notice)
                  .Select(g => g.Skip(1).Any() ? g.First() with { Where = [.. g.SelectMany(n => n.Where)] } : g.First())];

    /// <summary>A value whose error or warnings are said for the operation that made it.</summary>
    public static Value Value(string operation, string? display, Operations.Inputs? inputs, Value value)
    {
        var said = value is ErrorValue e ? Error(operation, display, inputs, e) : value;
        var notices = Notices(operation, display, inputs, said.Warnings);
        return ReferenceEquals(notices, said.Warnings) ? said : said with { Warnings = notices };
    }

    // A relative precision as a maker reads it: 1e-6 is "1 part in 1,000,000".
    private static string Precision(double relative) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"1 part in {Math.Round(1 / relative):N0}");

    // A figure of Kerf's whose unit isn't known (an approximation's own measure), rounded up to four significant figures.
    private static string Plain(double x) => InWords.NoLength(Export.BodyMeshes.Figure(x, up: true)[..^3]);

    // The tolerance an approximation Kerf refused was held to: "its tolerance of 0.0001", or, without one, in words.
    private static string Within(Case c) =>
        c.Value("geometry.conversion-inexact", "tolerance") is { } t && double.IsFinite(t) ? $"its tolerance of {Plain(t)}" : "the tolerance asked";

    // The value of conversion-inexact by that name, as Plain says it; or, without one, in words.
    private static string Plain(Case c, string name) =>
        c.Value("geometry.conversion-inexact", name) is { } t && double.IsFinite(t) ? Plain(t) : "the tolerance asked";

    // The tolerance a warning of Kerf's was judged against (its value `tolerance`), as a length; or, without one, in words.
    private static string Tolerance(Case c, string code) =>
        c.Value(code, "tolerance") is { } t && double.IsFinite(t) ? Operations.FeatureDepth.Millimetres(t) : "the tolerance asked";

    // A sweep's miss of a section (decision 11801): its `largest` is the furthest Kerf found where it sampled the section,
    // and no bound on the miss, as the sweep may stray further between the samples, which the words say; it is cut up, as
    // saying it smaller gains nothing. No `largest` is a sweep Kerf couldn't measure. Null without a tolerance.
    private static (string Message, string? Try)? MissesSection(Case c)
    {
        const string code = "construction.sweep-misses-section";
        if (c.Value(code, "tolerance") is null)
        {
            return null;
        }

        var tolerance = Tolerance(c, code);
        if (c.Value(code, "largest") is not { } largest)
        {
            return ($"Kerf couldn't measure the {c.Noun} against its sections, so whether it passes within {tolerance} of each isn't known; Kerf kept it as made.",
                    "Look over the result beside each section before printing.");
        }

        var section = c.Value(code, "section") is { } n ? $"its section {NumberValue.Format(Math.Round(n))}" : "one of its sections";
        return ($"The {c.Noun} passes as far as {Export.BodyMeshes.Figure(largest, up: true)} from {section} where Kerf sampled it (it may stray further between the samples), " +
                $"further than its tolerance of {tolerance}, so it doesn't pass through that section as drawn; Kerf kept it as made.",
                "Look over the result beside that section before printing; if it is too far for this part, make the sections more alike.");
    }

    // The two neighbouring sections Kerf's failure lies between, by its value `section` (the first, from 0).
    private static string Between(Case c, string code) =>
        c.Value(code, "section") is { } n ? $"sections {Math.Round(n) + 1:0} and {After(c, n):0}" : "two neighbouring sections";

    // The number of the section after one of a loft's (from 0): in a ring the first follows the last.
    private static double After(Case c, double section) =>
        TryInput(c, "ends") is ChoiceValue { Choice: "ring" } && TryInput(c, "sections") is ListValue { Items.Count: var count } && Math.Round(section) + 1 >= count ? 1 : Math.Round(section) + 2;

    // A loft's rail or section by its number, as the lists count them, from Kerf's values `rail` and `section` (from 0).
    private static string RailOf(Case c, string code) => c.Value(code, "rail") is { } n ? $"Rail {Math.Round(n) + 1:0}" : "A rail";

    private static string SectionOf(Case c, string code) => c.Value(code, "section") is { } n ? $"section {Math.Round(n) + 1:0}" : "a section";

    private static string Capital(string said) => char.ToUpperInvariant(said[0]) + said[1..];

    private static string Lower(string said) => char.ToLowerInvariant(said[0]) + said[1..];

    // What else may fold a loft, where it is more than its sections: a ring's order, a rail that goes round it.
    private static string Shaped(Case c) =>
        TryInput(c, "ends") is ChoiceValue { Choice: "ring" } ? " In a ring the last section runs on to the first, so check that the list goes round it in order."
        : TryInput(c, "follow") is ChoiceValue { Choice: "rails" or "both" } ? " A rail turns and grows the sections to reach it, so check that none runs far round the loft or close to its middle."
        : "";

    // A loft along rails that Kerf can't make closely enough. Where it closes to a point, that is what it most often
    // can't: towers of two to four sections were made with the point over the sections' middle, and none with it to one side.
    private static (string Message, string? Try)? Railed(Case c)
    {
        if (TryInput(c, "follow") is not ChoiceValue { Choice: "rails" or "both" })
        {
            return null;
        }

        const string small = "End on a small section instead of the point, with the rails across its outline.";
        return TryInput(c, "sections") is ListValue { Items: { Count: > 1 } items } && (IsPoint(items[0]) || IsPoint(items[^1]))
            ? Aside(items[0], items[1]) || Aside(items[^1], items[^2])
                ? ("The loft can't be made to follow its rails to a point that isn't over the middle of the section beside it, as at a boat's bow, closely enough to be right, so it was refused.",
                   $"{small} Or move the point over the middle of the section; or set Follow to The sections alone.")
                : ("The loft can't be made to follow its rails to the point closely enough to be right, so it was refused.",
                   $"{small} Or ease the rails, or set Follow to The sections alone.")
            : ("The loft can't be made to follow its rails closely enough to be right, so it was refused.",
               "Ease the rails, or draw each as one Curve through points with a point at every section; or use fewer rails, or simpler sections.");

        // Whether a point stands to one side of the section beside it, looking square to that.
        static bool Aside(Value point, Value beside)
        {
            if (!IsPoint(point) || beside is not SketchValue { Sketch: var sketch } || sketch.Faces() is not [var face, ..])
            {
                return false;
            }

            var tip = point is VectorValue v ? new Point3D(v.X, v.Y, v.Z) : ((SketchValue)point).Sketch.Vertices()[0].Center();
            return (tip - ((Kerf.Topology.Shape)face).Center()).Cross(face.NormalAt()).Magnitude > 1e-3;
        }
    }

    private static bool IsPoint(Value at) => at is VectorValue || at is SketchValue { Sketch: var tip } && tip.Faces().Count == 0;

    // Which two of a loft's choices Kerf can't make together, by the choices themselves: Kerf's words name its own options.
    private static (string Message, string? Try)? Conflict(Case c)
    {
        string? Chosen(string name) => (TryInput(c, name) as ChoiceValue)?.Choice;
        if (Chosen("ends") == "ring")
        {
            return Chosen("between") == "no-bulge" ? ("A ring can't be Don't bulge between its sections, as Kerf holds that along a line from the first section to the last.",
                "Make it Smooth or Straight between sections; or set Ends to Open.") : null;
        }

        var follow = Chosen("follow");
        var (rails, centred) = (follow is "rails" or "both", follow is "centreline" or "both");
        var curved = Ends.Where(e => Chosen(e.Key) == "curvature").Select(e => e.Name).ToList();
        if ((rails || centred) && curved.Count > 0)
        {
            return ($"A loft that follows {(rails && centred ? "rails and a centreline" : rails ? "rails" : "a centreline")} can't carry on the curvature of the faces beside it too.",
                    $"Make {string.Join(" and ", curved)} Carry on faces, without their curvature; or set Follow to The sections alone.");
        }

        if (centred && TryInput(c, "sections") is ListValue { Items: { Count: > 0 } items } &&
            Ends.Any(e => Chosen(e.Key) is not (null or "free") && items[e.Key == "start" ? 0 : ^1] is var at && IsPoint(at)))
        {
            return ("A loft along a centreline can close to a point only as a sharp tip.", "Make that end Free; or set Follow to The sections alone, or Rails, for a rounded nose.");
        }

        return rails && centred ? ("With rails and a centreline together, every section must be square to the centreline, and one isn't.",
            "Turn the sections square to the centreline; or follow only the rails, or only the centreline.") : null;
    }

    // The two sections a stretch of a loft is between, by Kerf's `span` (the first of them, from 0): a ring's last runs on to its first.
    private static string Span(Case c, double span)
    {
        var first = (int)Math.Round(span) + 1;
        var ring = TryInput(c, "ends") is ChoiceValue { Choice: "ring" } && TryInput(c, "sections") is ListValue { Items.Count: var count } && first >= count;
        return $"sections {first} and {(ring ? 1 : first + 1)}";
    }

    // Where Kerf says something is, by its values x, y and z: ", near (1, 2, 3) mm"; or nothing.
    private static string Near(Case c, string code) =>
        c.Value(code, "x") is { } x && c.Value(code, "y") is { } y && c.Value(code, "z") is { } z ? $" near {Point(new Point3D(x, y, z))}" : "";

    // Which end of a loft Kerf's failure is of, by its value `section` (from 0), as Start and End are said.
    private static string AtSection(Case c, string code) =>
        c.Value(code, "section") is { } n ? n == 0 ? "at the first section" : "at the last section" : "at that section";

    // The most an end's weight may be, where Kerf gives it with a loft that goes too far: cut down, so what is said builds.
    private static string? Lighter(Case c, string code)
    {
        var (start, end) = (c.Value(code, "largest-start-weight"), c.Value(code, "largest-end-weight"));
        return (start, end) switch
        {
            (null, null) => null,
            ({ } s, null) => $"Make the Start weight {Weight(s)} or less.",
            (null, { } e) => $"Make the End weight {Weight(e)} or less.",
            ({ } s, { } e) => $"Make the Start weight {Weight(s)} or less{(c.Value(code, "scaled-alike") is not null ? " and" : ", or")} the End weight {Weight(e)} or less.",
        };
    }

    // What carries a loft too far where Kerf offers no weight that builds (it stops looking when the search costs too much):
    // a weight far past the usual, or a direction all but in the section's plane. Else null, and the sections are to blame.
    private static (string Why, string Try)? Overdone(Case c)
    {
        foreach (var (end, name) in Ends)
        {
            if (c.Number($"{end}-weight") is { } w && w > 10)
            {
                return ($"The {name} weight of {NumberValue.Format(w)} carries the loft a long way before it turns", $"Make the {name} weight much less.");
            }

            if (TryInput(c, $"{end}-direction") is AxisValue { Axis.Direction: var d } && TryInput(c, "sections") is ListValue { Items: { Count: > 0 } items } &&
                items[end == "start" ? 0 : ^1] is SketchValue { Sketch: var sketch } && sketch.Faces() is [var face] && face.NormalAt() is var n &&
                Math.Asin(Math.Min(1, Math.Abs(d.X * n.X + d.Y * n.Y + d.Z * n.Z))) * 180 / Math.PI is var off && off < 1)
            {
                return ($"The {name} direction is only {off.ToString("0.##", CultureInfo.InvariantCulture)}° off the section's own plane, so the loft sets off almost sideways",
                        "Choose a direction that crosses the section's plane more squarely: its normal, or a line leaning off that.");
            }
        }

        return null;
    }

    // Which of a patch's points Kerf means, counted from 1 as it counts them.
    // By its place in the list as the maker sees it: Kerf counts only those that are on.
    private static string PatchPoint(Case c, string code)
    {
        if (c.Value(code, "point") is not { } n)
        {
            return "A point";
        }

        var off = TryInput(c, "points") is ListValue list ? list.LeftOut.ToList() : [];
        return $"Point {Enumerable.Range(1, (int)Math.Round(n) + off.Count).Except(off).ElementAt((int)Math.Round(n) - 1)}";
    }

    // How far off a patch was, and how near it has to be, where Kerf says.
    private static string Missed(Case c) => c.Value("modeling.patch-inexact", "deviation") is { } off && c.Value("modeling.patch-inexact", "tolerance") is { } most
        ? $": the nearest is {Small(off)} mm off, and it must be within {Small(most)} mm{(TryInput(c, "tolerance") is null ? ", a hundred-thousandth of the loop's size" : ", the Tolerance given")}" : "";

    // The way through that Kerf's own words don't mention: a looser tolerance, where the nearest came near enough to be worth it. Never less than
    // 0.005 mm, which is finer than any printer shows: one looser only by a hair takes Kerf minutes to enclose.
    private static string Looser(Case c) => c.Value("modeling.patch-inexact", "deviation") is > 0 and <= 0.1 and var off
        ? $" Or, if {Small(Math.Max(0.005, Math.Ceiling(off * 1.5 * 1000) / 1000))} mm off is near enough, give that as its Tolerance (under More options)." : "";

    // A figure to three places that count, however small.
    private static string Small(double x) => InWords.Figure(x, x >= 1 ? NumberValue.Format(Math.Round(x, 2)) : x.ToString(x < 1e-5 ? "0.#######" : "0.#####", CultureInfo.InvariantCulture));

    // Joining corners at names, where that could be what untwists a loft: two neighbouring sections with corners to name. Where
    // it joins at names already, what they are on is the thing to check.
    private static string NameCorners(Case c)
    {
        static bool Cornered(Value v) => v is SketchValue { Sketch: var sketch } && sketch.Faces() is [var face] && face.OuterWire().TryGetValue(out var outer) && outer.Edges().Count > 1;
        return TryInput(c, "sections") is not ListValue { Items: var items } || !Enumerable.Range(0, Math.Max(0, items.Count - 1)).Any(n => Cornered(items[n]) && Cornered(items[n + 1])) ? ""
            : TryInput(c, "joins") is ChoiceValue { Choice: "named" } ? " Check that each name is on the corner you mean, on every section."
            : " If it twists because corners join to the wrong ones, give the corners that belong together the same name on each section, and set Join corners to At named points.";
    }

    // The last thing to try with a loft that folds: Straight, unless it is that already, when one brought back round to its
    // first section is what Kerf can't make in one, but as a ring where it is of solids.
    private static string OrStraight(Case c) => TryInput(c, "between") is ChoiceValue { Choice: "straight" }
        ? TryInput(c, "ends") is ChoiceValue { Choice: "open" } ? "or, if it comes back round to its first section, set Ends to Joined in a ring"
            : TryInput(c, "ends") is ChoiceValue ? "or make it as two lofts that meet" : "or, if it comes back round to its first section, make it as two lofts that meet"
        : "or make it Straight between sections";

    private static readonly (string Key, string Name)[] Ends = [("start", "Start"), ("end", "End")];

    // What keeps a loft between its sections: never the choice it already has, nor a weight that wouldn't change it.
    private static string NotStraying(Case c)
    {
        if ((Eased(c, "start") ?? Eased(c, "end")) is { } eased)
        {
            // Kerf's figure is where the weight begins to make it stray, not a promise: the sections alone may stray too.
            return $"Give {eased}: with more, that end alone makes it stray. If it still strays, make neighbouring sections more alike, or choose Straight between sections.";
        }

        var ends = Ends.Where(e => TryInput(c, e.Key) is ChoiceValue { Choice: not "free" }).Select(e => e.Name).ToList();
        var ease = ends.Count == 0 ? "" : $"; or, if {string.Join(" or ", ends)} is what makes it stray, give that end a smaller weight or lean, or make it Free";
        return (TryInput(c, "between") as ChoiceValue)?.Choice switch
        {
            "no-bulge" => $"Don't bulge can't always hold it where the sections turn, move sideways or change shape. If that isn't meant, make neighbouring sections more alike, add one where it strays, or choose Straight between sections{ease}.",
            "straight" => "If that isn't meant, make neighbouring sections more alike, or add one where it strays.",
            _ when TryInput(c, "ends") is ChoiceValue { Choice: "ring" } => "If that isn't meant, space the sections more evenly round the ring or add one where it strays; or choose Straight between sections.",
            _ => $"If that isn't meant, space the sections more evenly or add one where it strays; choose Don't bulge between sections, or Straight{ease}.",
        };
    }

    // The weight that keeps a loft that doesn't bulge between its sections, where Kerf gives one for this end, the straying is
    // beside that end (Kerf gives a figure for each end, wherever the loft strays most) and its weight is more than that now.
    private static string? Eased(Case c, string end) =>
        (c.Value("modeling.loft-overshoot", $"{end}-weight-proved-without-overshoot") ?? c.Value("modeling.loft-overshoot", $"largest-{end}-weight-without-overshoot")) is { } w && w >= 0.1 &&
        w < (c.Number($"{end}-weight") ?? 1) && TryInput(c, "sections") is ListValue { Items.Count: var count } &&
        c.Value("modeling.loft-overshoot", "span") is { } span && Math.Round(span) == (end == "start" ? 0 : count - 2)
            ? $"{(end == "start" ? "Start" : "End")} a weight of {Weight(w)} or less" : null;

    // A weight cut down, so that what is said builds, to hundredths, or to two figures where it is less than a tenth: never said as nought.
    private static string Weight(double w)
    {
        var fine = w >= 0.1 || !(w > 0) ? 100 : Math.Pow(10, Math.Ceiling(-Math.Log10(w)) + 1);
        return (Math.Floor(w * fine + 1e-6) / fine).ToString("0.################", CultureInfo.InvariantCulture);
    }

    private static (string Message, string? Try)? Say(Row[] rows, Case c)
    {
        foreach (var row in rows)
        {
            // A surface's loft is refused as a solid's is, but where a row of its own, before the loft's, says otherwise.
            if ((row.Operations.Length == 0 || row.Operations.Contains(c.Operation, StringComparer.Ordinal) ||
                 c.Operation == SurfaceLoft && row.Operations.Contains("op.loft", StringComparer.Ordinal)) &&
                row.Codes.Any(pattern => c.Codes.Any(code => Matches(pattern, code))))
            {
                if (row.Say(c) is { } said)
                {
                    return said;
                }
            }
        }

        return null;
    }

    // Which of a tapered profile's lofts a figure is of (Kerf's wire: 0 the outer outline, then the holes), counting the
    // holes of the profile it was given, where it is a sketch: Kerf numbers a face's holes, and a profile of several faces
    // (a word) has more than one of each, so a number is said only where the profile has one face.
    private static string Loft(Case c, double? wire)
    {
        var faces = TryInput(c, "profile") is SketchValue s ? s.Sketch.Faces() : null;
        var holes = faces?.Sum(f => f.InnerWires().Count);
        return wire is not { } w || w < 0.5
            ? holes is 0 ? "its loft" : faces is { Count: 1 } ? "its outer outline's loft" : "the loft of an outer outline"
            : holes == 1 ? "its hole's loft"
            : faces is { Count: 1 } ? $"the loft of its hole {NumberValue.Format(Math.Round(w))}" : "the loft of one of its holes";
    }

    // Whether a Sweep's path is one straight run, so that nothing said of it speaks of a bend.
    private static bool StraightPath(Case c)
    {
        IReadOnlyList<Edge> edges = TryInput(c, "path") switch
        {
            CurveValue v => [.. v.Segments.SelectMany(s => s.Edges())],
            EdgesValue v => v.Edges,
            SketchValue v => [.. Operations.Paths.LooseOf(v.Sketch)],
            _ => [],
        };
        if (edges.Count == 0 || edges.Any(e => e.GeometryKind != GeometryKind.Line))
        {
            return false;
        }

        var way = edges[0].EndPoint() - edges[0].StartPoint();
        return edges.All(e => way.Cross(e.EndPoint() - e.StartPoint()).Magnitude <= 1e-6 * way.Magnitude * e.Length);
    }

    private static Value? TryInput(Case c, string name)
    {
        try
        {
            return c.Inputs?[name];
        }
        catch (KeyNotFoundException)
        {
            return null;
        }
    }

    // What to try where Kerf's Boolean left out pieces it couldn't use: faces that only just meet cause it, so what moves
    // them a little apart or through, said for what the maker can move.
    private static string UnusedTry(Case c) => c.Operation switch
    {
        "op.hole" => InWords.Fixed("Look over the hole before printing, where it meets the part's faces. A depth 0.01 mm different, or the hole moved 0.01 mm, so its faces clearly cross the part's or part from them, avoids it."),
        "op.thread" => InWords.Fixed("Look over the thread before printing, at its ends. A length 0.01 mm different, so the thread's ends clearly cross the part's faces or part from them, avoids it."),
        _ when Booleans.Contains(c.Operation, StringComparer.Ordinal) =>
            InWords.Fixed("Look over the result where faces only just touch or lie on each other; moving the tool a little (0.01 mm will do), so they clearly cross or part, avoids it."),
        _ => InWords.Fixed("Look over the result before printing; a size 0.01 mm different may avoid it."),
    };

    private static string Verb(string operation) => operation switch
    {
        "op.cut" or "op.hole" => "cut",
        "op.intersect" => "intersect",
        "op.split" => "split",
        _ => "join",
    };

    // "edges 0, 4 and 7", "12 of its 14 edges", "its 3 edges"; and where Kerf named none, "the 4 edges it was given
    // (edges 1, 5, 9 and 11)", never as if those were the ones at fault.
    private static string Of(IReadOnlyList<Place> where, int total, string kind)
    {
        var numbered = where.Where(p => p.Number is not null).Select(p => p.Number!.Value).Order().ToList();
        if (where.Count == 0)
        {
            return total switch { 0 => $"its {kind}s", 1 => $"its {kind}", _ => $"its {total} {kind}s" };
        }

        if (where.All(p => p.Source == PlaceSource.Given))
        {
            var given = where.Count == 1 ? $"the {kind} it was given" : $"the {where.Count} {kind}s it was given";
            return numbered.Count == 0 ? given : $"{given} ({(numbered.Count == 1 ? kind : kind + "s")} {Numbers(numbered)})";
        }

        var count = where.Count == 1 ? $"1 {kind}" : $"{where.Count} {kind}s";
        var of = total > 0 ? where.Count == total ? (total == 1 ? $"its {kind}" : $"all {total} of its {kind}s") : $"{where.Count} of its {total} {kind}s" : count;
        if (numbered.Count == 0)
        {
            return of;
        }

        return $"{of} ({(numbered.Count == 1 ? kind : kind + "s")} {Numbers(numbered)})";
    }

    // Where the places are only what the node was given, the message says Kerf didn't say which failed.
    private static string Unnamed(IReadOnlyList<Place> where) =>
        where.Count > 0 && where.All(p => p.Source == PlaceSource.Given) ? "; Kerf didn't say which failed" : "";

    private static string Numbers(List<int> numbered) => numbered.Count <= 6
        ? Join(numbered.Select(n => n.ToString(CultureInfo.InvariantCulture)))
        : $"{string.Join(", ", numbered.Take(5).Select(n => n.ToString(CultureInfo.InvariantCulture)))} and {numbered.Count - 5} more";

    private static string Join(IEnumerable<string> items)
    {
        var list = items.ToList();
        return list.Count <= 1 ? string.Concat(list) : $"{string.Join(", ", list.Take(list.Count - 1))} and {list[^1]}";
    }


    // ----- Places

    /// <summary>
    /// The places numbered against the inputs' solids and sketches: a shape Kerf names is found among the first input's
    /// edges (or faces, or corners) that has it, and takes its number there. Where the operation has more than one shape
    /// input, the place says which: "the tool's edge 7".
    /// </summary>
    private static IReadOnlyList<Place> Numbered(IReadOnlyList<Place> places, Operations.Inputs? inputs)
    {
        if (inputs is null || places.All(p => p.Number is not null || p.Shape is null))
        {
            return places;
        }

        var shapes = inputs.All.Select(v => (v.Key, Shape: v.Value switch { PartValue p => (ModelShape?)p.Part, SketchValue k => k.Sketch, _ => null }))
                           .Where(x => x.Shape is not null).ToList();

        // A selection is numbered in the shape it is of (D4): a fillet's edges, among its solid's. Where that shape is
        // an input in its own right too (an extrusion's faces and its target), it is one shape, counted once.
        foreach (var (name, value) in inputs.All)
        {
            if (value is SelectionValue selection && !shapes.Any(s => ReferenceEquals(s.Shape, selection.Of)))
            {
                shapes.Add((name, selection.Of));
            }
        }

        var named = shapes.Count > 1;

        // Each input's edges, faces or corners, listed once however many places look in them.
        var lists = new Dictionary<(string Input, string Kind), List<Shape>>();
        List<Shape> All(string input, ModelShape shape, string kind)
        {
            if (!lists.TryGetValue((input, kind), out var all))
            {
                lists[(input, kind)] = all = kind switch
                {
                    "edge" => [.. shape.Edges().Select(e => e.AsShape())],
                    "face" => [.. shape.Faces().Select(f => f.AsShape())],
                    "vertex" => [.. shape.Vertices().Select(v => v.AsShape())],
                    _ => [],
                };
            }

            return all;
        }

        Place Number(Place place)
        {
            if (place.Number is not null || place.Shape is not { } shape)
            {
                return place;
            }

            foreach (var (input, of) in shapes)
            {
                var at = All(input, of!, place.Kind).FindIndex(s => s.IsSame(shape));
                if (at >= 0)
                {
                    return Describe(shape, at, named ? input : null) with { Source = place.Source };
                }
            }

            return place;
        }

        return [.. places.Select(Number)];
    }

    /// <summary>
    /// A shape of Kerf's as a place: "edge 7, a 12 mm line at (0, 5, 10)", "face 2, a flat face of 1200 mm² at (0, 0,
    /// 20)", or without its number where it isn't one of an input's.
    /// </summary>
    public static Place Describe(Shape shape, int? number, string? input = null)
    {
        var whose = input is null ? "" : $"the {input}'s ";
        try
        {
            if (shape.TryAs<Edge>(out var edge))
            {
                var at = edge.Center();
                var what = edge.GeometryKind switch
                {
                    GeometryKind.Line => $"a {Mm(edge.Length)} line",
                    GeometryKind.Circle when edge.Radius is { } r => $"an arc of radius {Mm(r)}, {Mm(edge.Length)} long",
                    var t => $"a {Mm(edge.Length)} {Words(t)} edge",
                };
                return new Place($"{(number is { } n ? $"{whose}edge {n}, " : "")}{what} at {Point(at)}") { Shape = shape, Kind = "edge", Number = number, At = at, Input = input };
            }

            if (shape.TryAs<Face>(out var face))
            {
                var at = face.Center();
                var what = face.GeometryKind switch
                {
                    GeometryKind.Plane => $"a flat face of {Two(face.Area)} mm²",
                    GeometryKind.Cylinder when face.Radius is { } r => $"a cylindrical face of radius {Mm(r)}",
                    var t => $"a {Words(t)} face of {Two(face.Area)} mm²",
                };
                return new Place($"{(number is { } n ? $"{whose}face {n}, " : "")}{what} at {Point(at)}") { Shape = shape, Kind = "face", Number = number, At = at, Input = input };
            }

            if (shape.TryAs<Vertex>(out var vertex))
            {
                var at = vertex.Center();
                return new Place($"{(number is { } n ? $"{whose}corner {n} " : "a corner ")}at {Point(at)}") { Shape = shape, Kind = "vertex", Number = number, At = at, Input = input };
            }

            var centre = shape.Center();
            return new Place($"a shape at {Point(centre)}") { Shape = shape, At = centre };
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException, out var threw))
        {
            // A shape Kerf can't measure is still a place: the view can draw it, though the words can't say more. Where Kerf
            // met a bug measuring it, the place says so, as Kerf's (C10): it is only a place in an error already being said,
            // so the error is kept, never replaced by the fault.
            var named = number is { } n ? $"{whose}shape {n}" : "a shape Kerf named";
            return new Place(threw == KerfThrew.Bug ? $"{named} (Kerf met a fault of its own measuring it, a bug in Kerf)" : named)
            {
                Shape = shape, Number = number, Input = input,
            };
        }
    }

    /// <summary>A sketch's entity or constraint, by the name the sketch gives it.</summary>
    public static Place Sketch(string name) => new(name switch
    {
        // The sketch's own axes (draft 37), in words: no line of the drawing's, so never named by their ids.
        Sketching.SketchNodes.XAxis => "the sketch's X axis",
        Sketching.SketchNodes.YAxis => "the sketch's Y axis",
        // What Swarf adds to hold a pattern's or an offset's copies (C20, request 36), never the maker's: said by what it holds.
        _ when Sketching.SketchDerived.IsOwn(name) => Own(name),
        _ => name,
    }) { Kind = "sketch" };

    // A step line, a copy's hold or an offset's join, in words: by the pattern or offset it belongs to.
    private static string Own(string id)
    {
        var at = id.IndexOf(Sketching.SketchDerived.Own, StringComparison.Ordinal);
        var (whole, what) = (id[..at], id[(at + 2)..].TrimEnd(']'));
        var rule = whole.Split('/')[0].Split('[')[0];
        return what switch
        {
            "step" or "step]-length" or "step]-end" or "step]-on" => $"{rule}'s spacing",
            "way" => $"{rule}'s way",
            "step]-angle" => $"{rule}'s angle",
            "step]-at" => $"{rule}'s step",
            "held" => $"{whole} held where {rule} puts it",
            _ => $"how {rule} joins {whole}",
        };
    }

    private static string Words(GeometryKind type) => type switch
    {
        GeometryKind.BSpline => "spline",
        GeometryKind.Bezier => "Bézier",
        var t => t.ToString().ToLowerInvariant(),
    };

    private static string Mm(double x) => $"{Two(x)} mm";

    // A length, or an area, to the hundredth.
    private static string Two(double x) => InWords.Figure(x, NumberValue.Format(Math.Round(x, 2)), 2);

    // A limit of Kerf's is the most that fits, but within a tolerance band of it Kerf takes a size as the limit and may
    // refuse it (FilletLimits.Fit's AtLimit, an offset "past the limit by the tolerance"): a cylinder of radius 10
    // thickened in by 9.999999 builds, by 9.9999999 is refused. The band isn't among the numbers Kerf's error carries, so
    // figures are cut from the limit less a margin well clear of it: a millionth of the limit, or a hundred-thousandth of a
    // millimetre (a hundred times Kerf's confusion, ten times the band on that cylinder), whichever is more. A shape of
    // looser tolerance than that has a wider band, and the figure may still be refused there.
    private static double Margin(double limit) => Math.Max(Math.Abs(limit) * 1e-6, 1e-5);

    // What fits under a limit, in words: the pattern ({0} the noun, {1} the figure) with a figure cut down from the limit
    // less its margin, so every size under the figure fits; where nothing does (a limit of nought or less, which Kerf
    // gives where a face can't move that way at all) or the figure would be nought (a limit within the margin: then no
    // size over the margin fits), said so, never "under 0 mm".
    private static string Room(double limit, string noun, string pattern) =>
        Under(limit) is { } under ? string.Format(CultureInfo.InvariantCulture, pattern, noun, under)
        : limit > 0 ? $"no {noun} over {InWords.Figure(Margin(limit), Cut(Margin(limit), 3, 4, up: true), up: true)} mm fits"
        : $"no {noun} fits";

    // A limit of Kerf's said as what fits under it: cut down from the limit less its margin, never rounded up past it, to
    // three places or four significant figures, so every size under the figure said is under the limit, clear of its
    // band. Null where that leaves nought or less. To its nearest (or cut down through a rounding to six places first, as
    // it was), a limit of 2.3459999997 read 2.346, over it; and the words say what is under the figure fits, never that
    // the largest is just under it, which a figure cut down makes false (4.9955 over "4.995").
    private static string? Under(double limit) =>
        limit - Margin(limit) is var room && room > 0 && Cut(room, 3, 4, up: false) is var said && double.Parse(said, CultureInfo.InvariantCulture) > 0
            ? $"{InWords.Figure(room, said, Places(room, 3, 4), up: false)} mm" : null;

    // A bound past which nothing fits (or Kerf's limit, where nothing over it fits), said rounded up, never cut down under
    // it, so "past it" and "no more than it" are true of the figure said: three places or four significant figures. Null
    // for a bound of nought or less.
    private static string? Over(double bound) =>
        bound > 0 ? $"{InWords.Figure(bound, Written(Operations.Checks.Rounded(bound, Places(bound, 3, 4), up: true), Places(bound, 3, 4)), Places(bound, 3, 4), up: true)} mm" : null;

    // The maker's size that failed and Kerf's bound beside it, each with " mm", so that they read in their order: the
    // bound rounded up (so true), the size to its nearest, each from its usual places and a place more of both at a time,
    // up to fifteen significant figures of either, the first at which the bound said is at or under the size said. Walls of 2.3455
    // against a bound of 2.3451 read "2.3451 mm or more can't fit", where at three places the bound read 2.346, over the
    // walls that failed. Where no such precision exists (a size a hair over the bound, or the bound itself, which rounded
    // up reads over it), the bound's figure is null and the caller says the size itself ("walls this thick or more"),
    // true as the size is at or over the bound. A size under the bound (Kerf refused under its own figure) keeps both.
    internal static (string Size, string? Bound) Ordered(double size, double bound)
    {
        if (!(bound > 0) || size < bound || !double.IsFinite(size))
        {
            return ($"{Beside(size, bound)} mm", Over(bound));
        }

        // Each from its own usual places, a place more of each at a time, to fifteen significant figures of either.
        var (fromSize, fromBound) = (SizePlaces(size), Places(bound, 3, 4));
        for (var more = 0; fromSize + more <= 15 - 1 - Magnitude(size) && fromBound + more <= 15 - 1 - Magnitude(bound); more++)
        {
            var (said, over) = (Nearest(size, fromSize + more), Operations.Checks.Rounded(bound, fromBound + more, up: true));
            if (over <= said)
            {
                // In another unit both rounded up, to the same places, so the bound said stays at or under the size said there too.
                var places = Math.Max(fromSize, fromBound) + more;
                return ($"{InWords.Figure(size, Written(said, fromSize + more), places, up: true)} mm", $"{InWords.Figure(bound, Written(over, fromBound + more), places, up: true)} mm");
            }
        }

        return ($"{Beside(size, bound)} mm", null);
    }

    // What to try under a limit of Kerf's: a thousandth under it, or half of it where that is more (one rule, with no
    // jump: a limit of 0.0020001 gave 0.0000001 where 0.002 gave 0.001), cut down to two places or three significant
    // figures and kept strictly under the figure Under says. Null where that is under the margin, which Kerf may not
    // tell from nought.
    private static string? Fits(double limit)
    {
        if (Under(limit) is not { } under)
        {
            return null;
        }

        // Strictly under the figure: at most one unit of its last place under it.
        var ceiling = double.Parse(InWords.Plain(under)[..^3], CultureInfo.InvariantCulture);
        var trial = Math.Min(Math.Max(limit - 1e-3, limit / 2), ceiling - Math.Pow(10, -Places(limit - Margin(limit), 3, 4)));
        for (var n = 0; n < 60; n++, trial /= 2)
        {
            var said = Cut(trial, 2, 3, up: false);
            var value = double.Parse(said, CultureInfo.InvariantCulture);
            if (value < ceiling)
            {
                return value >= Margin(limit) ? $"{InWords.Figure(value, said, up: false)} mm" : null;
            }
        }

        return null;
    }

    // A figure with no side to be safe on (how far apart two faces would come, where they meet): to its nearest, so twice
    // 15 less 14.99, 0.0199999999999996 in doubles, is "0.02".
    private static string Shown(double x) => InWords.Figure(x, Cut(x, 3, 4, up: null));

    // A thickness clear of where two faces meet (Kerf's bound): walls a little under it fail too, so half a percent
    // under it or 0.05 mm, whichever is more (half a bound of a tenth or less), cut down to a place or two significant
    // figures; null where that is nothing.
    // What to try past a bound Kerf gives for a thickening (offset.too-large without a limit): less, clear of the bound; or the
    // other way, which exists only where the faces are thickened one way (with Each side both ways are taken). Kerf's bound
    // is exact for a cone's rim but, for a free-form face, the sharpest bend among the points it sampled (its decision 2580),
    // so a sharper bend between them may still refuse less: hedged, as the shell's offset.faces-meet is.
    private static string BoundTry(Case c, double bound)
    {
        var each = TryInput(c, "direction") is ChoiceValue { Choice: Operations.BuiltIn.EachSide };
        var other = each ? " on each side, or thicken it one way only, away from the centre it curves about" : ", or the other way";
        return (Clear(bound) is { } clear ? $"Thicken by {clear} mm or less{other}." : $"Thicken by less{other}.") +
               " If a free-form face still fails, thicken by less again: Kerf finds its bound from points it samples, and it may bend more sharply between them.";
    }

    private static string? Clear(double bound) =>
        bound > 0 && Cut(bound > 0.1 ? bound - Math.Max(0.05, bound * 0.005) : bound / 2, 1, 2, up: false) is var said &&
        double.Parse(said, CultureInfo.InvariantCulture) is > 0 and var clear ? InWords.Figure(clear, said, up: false) : null;

    // x at least the given places, or the given significant figures where that is finer (to fifteen at most), rounded up
    // or cut down by the one strict rule (Checks.Rounded), or with no way given to its nearest. Strictly, a figure goes to
    // the next place however near it is, so it is never on the wrong side of x but for the last few units of the double,
    // which nothing can tell apart. Written to those places, not through NumberValue.Format, whose four places would
    // round a figure of five to its nearest (0.01049 read 0.0105). Nought or less is "0": callers that mean a size check.
    private static string Cut(double x, int places, int figures, bool? up)
    {
        if (!(x > 0))
        {
            return "0";
        }

        var decimals = Places(x, places, figures);
        var said = up is { } way ? Operations.Checks.Rounded(x, decimals, way) : Math.Round(x, decimals);
        return Written(said, decimals);
    }

    private static int Places(double x, int places, int figures) =>
        Math.Clamp(Math.Max(places, figures - 1 - (int)Math.Floor(Math.Log10(x))), 0, 15);

    private static string Written(double x, int places) => x.ToString("0." + new string('#', Math.Max(1, places)), CultureInfo.InvariantCulture);

    // A maker's figure beside Kerf's: to four places as NumberValue.Format says it, or four significant figures where
    // that is finer (never "0" for a size that isn't nought: 3.229e-7 is "0.0000003229"), or more, up to fifteen
    // significant figures, until the two differ there, so the maker's 9.9999999 isn't said as the limit's 10.
    private static string Beside(double x, double kerf)
    {
        if (!(x > 0) || !double.IsFinite(x))
        {
            return InWords.Figure(x, NumberValue.Format(x));
        }

        var first = SizePlaces(x);
        for (var places = first; places <= 15 - 1 - Magnitude(x); places++)
        {
            if (Nearest(x, places) != Nearest(kerf, places))
            {
                return InWords.Figure(x, Written(Nearest(x, places), places), places);
            }
        }

        return InWords.Figure(x, Written(Nearest(x, first), first), first);
    }

    // A size's places: four, or four significant figures where that is finer.
    private static int SizePlaces(double x) => Math.Max(4, 4 - 1 - Magnitude(x));

    private static int Magnitude(double x) => (int)Math.Floor(Math.Log10(x));

    // x to its nearest at any number of places (Math.Round takes only nought to fifteen).
    private static double Nearest(double x, int places) =>
        places <= 15 && places >= 0 ? Math.Round(x, places) : Math.Round(x * Math.Pow(10, places)) / Math.Pow(10, places);

    // The faces a failure names, in words: "face 7", "faces 2 and 5", or what to say where Kerf named none Swarf can number.
    private static string Faces(IReadOnlyList<Place> where, string none)
    {
        var numbered = where.Where(p => p.Kind == "face" && p.Number is not null).Select(p => p.Number!.Value).Distinct().Order().ToList();
        return numbered.Count switch
        {
            0 => none,
            1 => $"face {numbered[0]}",
            _ => $"faces {Numbers(numbered)}",
        };
    }

    private static string Point(Point3D p) =>
        $"({Two(p.X)}, {Two(p.Y)}, {Two(p.Z)}) mm";
}
