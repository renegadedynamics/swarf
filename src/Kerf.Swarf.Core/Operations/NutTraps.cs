using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Nut traps (proposed, 23 November 2026): a hexagonal pocket that holds a hex nut captive in a printed part, with the
/// bolt's clearance hole through it. One piece of code that the Hole node runs and the C# export writes into the class it
/// exports (C9), so the graph and the code can't disagree: what the node refuses, the code throws, with the same code and
/// words (<see cref="Refused"/>). Between the markers only Kerf, System and LINQ are used, and every type is written as the
/// exported file's usings find it.
/// <para>
/// <b>The pocket</b> is the nut's width across flats and the allowance (the same idea, and the same 0.2 mm to start, as a
/// thread's: so much larger than the standard's figure that the nut goes in), as deep as the nut is thick and the
/// allowance, unless a depth is given. It goes in from the face the hole starts on, from the far side (where the hole first
/// leaves the part along its axis), or from a side, by a slot as wide as the pocket, so the nut slides in sideways. The
/// bolt's clearance hole goes on beyond it, through or to the hole's depth.
/// </para>
/// <para>
/// <b>Its turn.</b> With Turn 0 two of its flats lie along the model's X made square to the hole's axis (its Y, for a hole
/// along X), as a thread's phase is anchored (<see cref="Threads.Phase"/>); Turn turns it from there, anticlockwise looking
/// into the hole. From the side, the slot's direction is measured the same way, and the flats lie along it, so the nut
/// slides in.
/// </para>
/// <para>
/// <b>Bridging.</b> Printed with its axis upright, a pocket's closed end is a flat ceiling over the hex with the round hole
/// going on through it, so the lines a slicer lays across it beside the hole end at its edge, held at one end only. Two
/// common ways round that, a choice, none to start: a <b>sacrificial layer</b> closing the pocket (one layer, a bridge
/// across the hex, drilled or pushed through after printing); or <b>stepped layers</b>, a layer with a slot as wide as the
/// hole across the hex, then a layer with a square as wide as the hole, then the round hole, so every line is a short
/// bridge held at both ends and nothing is left to drill. The slot and the square are a hair wider than the hole each side
/// (<see cref="Hair"/>), so the round hole never touches their sides at a point. They are laid at the pocket's end towards
/// the face the hole starts on, unless the pocket opens on that face, when at its other end: so a pocket entered from the
/// face prints with that face on the bed, and one entered from the far side or a side with the hole's face uppermost.
/// </para>
/// <para>
/// A nut trap holds no thread (the nut carries it), so it records none.
/// </para>
/// </summary>
public static class NutTraps
{
    /// <summary>The source between the markers, for the export, as Threads' is.</summary>
    public static string ExportedCode() =>
        Export.ExportedSource.Nested("Kerf.Swarf.Core.Operations.NutTraps.cs", "NutTraps", "Swarf's nut traps (C9): the pocket, its slot and bridging, and its checks.");

    // <exported>
    /// <summary>The least part round a nut's pocket, under it and over it, in millimetres, before it is warned of: as a
    /// counterbore's shoulder and a thread's wall (C22), a millimetre is four or five layers of a print.</summary>
    public const double LeastWall = 1;

    /// <summary>How much wider than the hole a stepped layer's slot and square are, each side, in millimetres: so the round
    /// hole never touches their sides at a point, which would leave faces meeting at a point.</summary>
    public const double Hair = 0.05;

    /// <summary>How far a pocket's tool reaches past the flat face it opens on, so the cut never has two faces lying one
    /// on the other there.</summary>
    public const double Past = 0.5;

    /// <summary>How far from where the result's faces should be a point measured on them may be, in millimetres.</summary>
    public const double SurfaceTolerance = 0.005;

    /// <summary>Where the nut goes in: by the face the hole starts on.</summary>
    public const string FromFace = "face";

    /// <summary>Where the nut goes in: by the far side, where the hole first leaves the part along its axis.</summary>
    public const string FromFar = "far";

    /// <summary>Where the nut goes in: from a side, by a slot.</summary>
    public const string FromSide = "side";

    /// <summary>No bridging: the pocket's closed end is a flat ceiling with the round hole through it.</summary>
    public const string NoBridging = "none";

    /// <summary>A sacrificial layer closes the pocket's end, to be drilled or pushed through after printing.</summary>
    public const string Sacrificial = "sacrificial";

    /// <summary>Two stepped layers, a slot then a square, then the round hole.</summary>
    public const string Stepped = "stepped";

    /// <summary>What a nut trap warns of: its code, its words and what to try, as the node says them.</summary>
    public sealed record Finding(string Code, string Said, string Try)
    {
        /// <summary>Whether it is as serious as an error: a check that met a bug in Kerf (<see cref="Unchecked"/>).</summary>
        public bool Grave { get; init; }

        /// <summary>Kerf's words beneath it, where it has any.</summary>
        public string? Detail { get; init; }

        /// <summary>A check of the traps that met a bug in Kerf: the traps are cut, and what isn't known is said, as seriously
        /// as an error (the owner's ruling of 1 December 2026).</summary>
        public static Finding Unchecked(KerfFaulted fault, string unknown) =>
            new(KerfFaults.Interrupted, fault.Unknown("nut trap", unknown), KerfFaulted.UnknownTry) { Grave = true, Detail = string.Join(" ", System.Linq.Enumerable.Select(fault.Composed([]), d => d.Message)) };
    }

    // A figure as a maker reads it: up to two places, no trailing zeros, never "-0".
    private static string F(double x)
    {
        var r = System.Math.Round(x, 2);
        return /*<*/Values.InWords.Figure(x, /*>*/(r == 0 ? 0 : r).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)/*<*/)/*>*/;
    }

    // A least figure, rounded up to the hundredth, so that typed it is enough.
    private static string Least(double x)
    {
        var r = System.Math.Ceiling(System.Math.Round(x * 100, 6)) / 100;
        return /*<*/Values.InWords.Figure(x, /*>*/r.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)/*<*/, up: true)/*>*/;
    }

    // "hole 2", "holes 1, 2 and 4", as the maker counts them.
    private static string Holes(System.Collections.Generic.IReadOnlyList<int> numbers) =>
        numbers.Count == 1 ? $"hole {numbers[0]}" : $"holes {string.Join(", ", numbers.Take(numbers.Count - 1))} and {numbers[numbers.Count - 1]}";

    // A point in a hole's frame: a radius and an angle about its axis (radians), and a height along it (Z out of the part).
    private static Point3D At(Frame3D frame, double r, double angle, double z) =>
        frame.Origin + frame.XDirection * (r * System.Math.Cos(angle)) + frame.YDirection * (r * System.Math.Sin(angle)) + frame.ZDirection * z;

    /// <summary>
    /// The angle, in the hole's own frame (radians, about its Z), at which Turn 0 lays the flats: the model's X made square
    /// to the hole's axis, or its Y for a hole along X.
    /// </summary>
    public static double Reference(Placement place)
    {
        var frame = place.Frame;
        var z = frame.ZDirection.ToVector();
        var across = new Vector3D(1, 0, 0) - z * z.X;
        if (across.Magnitude < 1e-6)
        {
            across = new Vector3D(0, 1, 0) - z * z.Y;
        }

        across = across.Normalized();
        var x = frame.XDirection.ToVector();
        return System.Math.Atan2(z.Dot(x.Cross(across)), x.Dot(across));
    }

    /// <summary>
    /// Where the part is along a line from a point in a hole's frame: the stretches of it, nearest first, as distances from
    /// the point along the direction (the radius and angle given, or down the axis).
    /// </summary>
    public static System.Collections.Generic.List<(double From, double To)> Stretches(Part target, Point3D from, Vector3D direction, double length)
    {
        var line = (Shape)Warned.Kept(global::Kerf.Construction.ShapeFactory.Line(from, from + direction * length)).Value;
        var found = new System.Collections.Generic.List<(double From, double To)>();
        foreach (var piece in new[] { Warned.Value(global::Kerf.Booleans.BooleanOperations.Intersect([(Shape)target.Shape], [line])).Shape })
        {
            foreach (var edge in piece.Edges())
            {
                var (a, b) = (edge.StartPoint(), edge.EndPoint());
                var (da, db) = ((a - from).Dot(direction), (b - from).Dot(direction));
                found.Add((System.Math.Min(da, db), System.Math.Max(da, db)));
            }
        }

        found.Sort((p, q) => p.From.CompareTo(q.From));
        // Pieces end to end are one stretch.
        var joined = new System.Collections.Generic.List<(double From, double To)>();
        foreach (var s in found)
        {
            if (joined.Count > 0 && s.From <= joined[joined.Count - 1].To + 1e-6)
            {
                joined[joined.Count - 1] = (joined[joined.Count - 1].From, System.Math.Max(joined[joined.Count - 1].To, s.To));
            }
            else
            {
                joined.Add(s);
            }
        }

        return joined;
    }

    /// <summary>How thick the part is under a hole's start, along its axis, to where it first leaves the part (0 where the
    /// axis doesn't go into it).</summary>
    public static double Thickness(Part target, Placement start)
    {
        var frame = start.Frame;
        var most = Boxes.Enclosure(target).Holding.Diagonal + 1;
        var stretches = Stretches(target, At(frame, 0, 0, Past), -frame.ZDirection.ToVector(), most + Past);
        return stretches.Count > 0 && stretches[0].From <= Past + 1e-4 ? stretches[0].To - Past : 0;
    }

    // A prism of a polygon in a hole's frame (points as X and Y), from one height to another.
    private static Shape Prism(System.Collections.Generic.IReadOnlyList<(double X, double Y)> outline, double low, double high)
    {
        var wire = Warned.Kept(global::Kerf.Construction.ShapeFactory.Polygon([.. outline.Select(p => new Point3D(p.X, p.Y, low))], closed: true)).Value;
        return (Solid)Warned.Kept(global::Kerf.Construction.Sweeps.Extrude(Warned.Kept(global::Kerf.Construction.ShapeFactory.FromWire(wire, planarOnly: true, fix: true)).Value, new Vector3D(0, 0, high - low))).Value.Shape;
    }

    // A cylinder on a hole's axis, from one height to another.
    private static Shape Bore(double radius, double low, double high) =>
        new Cylinder(radius, high - low, align: new Alignment(Align.Center, Align.Center, Align.Minimum)).Moved(Placement.Translation(new Vector3D(0, 0, low))).Shape;

    /// <summary>A regular hexagon with flats <paramref name="across"/> apart, two of them along the angle given (radians),
    /// its corners from that angle round.</summary>
    public static (double X, double Y)[] Hexagon(double across, double angle)
    {
        var corner = across / System.Math.Sqrt(3);
        return [.. Enumerable.Range(0, 6).Select(k => (corner * System.Math.Cos(angle + k * System.Math.PI / 3), corner * System.Math.Sin(angle + k * System.Math.PI / 3)))];
    }

    // A rectangle along an angle: from `from` to `to` along it, `half` either side of it.
    private static (double X, double Y)[] Strip(double angle, double from, double to, double half)
    {
        var (c, s) = (System.Math.Cos(angle), System.Math.Sin(angle));
        (double X, double Y) P(double a, double b) => (a * c - b * s, a * s + b * c);
        return [P(from, -half), P(to, -half), P(to, half), P(from, half)];
    }

    // A convex polygon clipped by another, anticlockwise both (Sutherland and Hodgman).
    private static (double X, double Y)[] Clipped((double X, double Y)[] shape, (double X, double Y)[] by)
    {
        var output = new System.Collections.Generic.List<(double X, double Y)>(shape);
        for (var i = 0; i < by.Length && output.Count > 0; i++)
        {
            var (a, b) = (by[i], by[(i + 1) % by.Length]);
            double Side((double X, double Y) p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
            var input = output;
            output = [];
            for (var j = 0; j < input.Count; j++)
            {
                var (p, q) = (input[j], input[(j + 1) % input.Count]);
                var (sp, sq) = (Side(p), Side(q));
                if (sp >= 0)
                {
                    output.Add(p);
                }

                if (sp * sq < 0)
                {
                    var t = sp / (sp - sq);
                    output.Add((p.X + t * (q.X - p.X), p.Y + t * (q.Y - p.Y)));
                }
            }
        }

        // Corners that came out on one another are one.
        var kept = new System.Collections.Generic.List<(double X, double Y)>();
        foreach (var p in output)
        {
            if (kept.Count == 0 || System.Math.Abs(p.X - kept[kept.Count - 1].X) + System.Math.Abs(p.Y - kept[kept.Count - 1].Y) > 1e-9)
            {
                kept.Add(p);
            }
        }

        if (kept.Count > 1 && System.Math.Abs(kept[0].X - kept[kept.Count - 1].X) + System.Math.Abs(kept[0].Y - kept[kept.Count - 1].Y) <= 1e-9)
        {
            kept.RemoveAt(kept.Count - 1);
        }

        return [.. kept];
    }

    /// <summary>Nut traps, as the other Trapped cuts them, what it warns of kept as the exported code keeps warnings
    /// (<c>Warned</c>).</summary>
    public static Part Trapped(Part target, System.Collections.Generic.IReadOnlyList<Placement> at, string nut, double flats, double thickness, double clearance,
                               double allowance, string entry, bool through, double depth, double? pocketDepth, double turn, double slotDirection,
                               double slotLength, double nutDepth, string bridging, double layer)
    {
        var said = new System.Collections.Generic.List<Finding>();
        var cut = Trapped(target, at, nut, flats, thickness, clearance, allowance, entry, through, depth, pocketDepth, turn, slotDirection, slotLength, nutDepth,
                          bridging, layer, said);
        foreach (var finding in said)
        {
            Warned.Add(finding.Code, finding.Said);
        }

        return cut;
    }

    /// <summary>
    /// Nut traps cut into a part at each place, as the Hole node cuts them: the words and figures refused where they can't
    /// be one, each pocket placed and checked against the part and the others, the pockets, slots, bridging and holes cut
    /// in one, and the result measured; what is warned of added to <paramref name="said"/>. <paramref name="nut"/> names the
    /// nut in words ("M3 nut"); the figures are its width across flats, its thickness and the bolt's clearance hole, in
    /// millimetres; the turn and the slot's direction in degrees. <paramref name="where"/>, where given, has each pocket's
    /// place added: its frame, the angle its corners lie at, its two ends and its bridging layers' (heights along the axis).
    /// </summary>
    public static Part Trapped(Part target, System.Collections.Generic.IReadOnlyList<Placement> at, string nut, double flats, double thickness, double clearance,
                               double allowance, string entry, bool through, double depth, double? pocketDepth, double turn, double slotDirection,
                               double slotLength, double nutDepth, string bridging, double layer, System.Collections.Generic.List<Finding> said,
                               System.Collections.Generic.List<(Placement Frame, double Angle, double Top, double Bottom, double LayersFrom, double LayersTo)>? where = null)
    {
        // The words and the layer as the node's own parameters take them, in its words, so the exported code refuses what the
        // inspector would never have let through.
        if (entry != FromFace && entry != FromFar && entry != FromSide)
        {
            throw new Refused("swarf.wrong-argument", $"Nut goes in must be From the face, From the far side or From the side; it is \"{entry}\".",
                "Give \"face\", \"far\" or \"side\", in lower case, as the node writes them.");
        }

        if (bridging != NoBridging && bridging != Sacrificial && bridging != Stepped)
        {
            throw new Refused("swarf.wrong-argument", $"Bridging must be None, Sacrificial layer or Stepped layers; it is \"{bridging}\".",
                "Give \"none\", \"sacrificial\" or \"stepped\", in lower case, as the node writes them.");
        }

        if (bridging != NoBridging && !(layer > 0))
        {
            throw new Refused("swarf.wrong-argument", $"Layer height must be more than 0; it is {F(layer)} mm.",
                /*<*/Values.InWords.Fixed(/*>*/"Give a Layer height more than 0: the printer's layer height, 0.2 mm for most."/*<*/)/*>*/);
        }

        var across = flats + allowance;
        var corner = across / System.Math.Sqrt(3);
        var radius = clearance / 2;
        var deep = pocketDepth ?? thickness + allowance;
        var layers = bridging == Stepped ? 2 : bridging == Sacrificial ? 1 : 0;
        if (allowance < 0)
        {
            throw new Refused("swarf.nut-size", $"The Allowance is {F(allowance)} mm: a pocket smaller than the nut can't take it.",
                /*<*/Values.InWords.Fixed(/*>*/"Make the Allowance 0 or more: 0.2 mm suits most printers."/*<*/)/*>*/);
        }

        if (across <= clearance + 2 * Hair)
        {
            throw new Refused("swarf.nut-size",
                $"The {nut}'s pocket, {F(across)} mm across its flats with the allowance, is no wider than its bolt's clearance hole, {F(clearance)} mm, " +
                "so it would leave nothing for the nut to sit on.",
                $"Check the {nut}'s figures in the document's nut table: its width across flats is more than its clearance hole.");
        }

        if (entry == FromFar && !through)
        {
            throw new Refused("swarf.nut-depth", "A nut that goes in from the far side needs the hole to come out there.",
                "Choose Through for Extent, or From the face for Nut goes in.");
        }

        var most = Boxes.Enclosure(target).Holding.Diagonal + 1;
        var thick = at.Select(l => Thickness(target, l)).ToList();
        var ways = new WayIn(target);
        var bridgingDepth = layers * layer;
        for (var n = 0; n < at.Count; n++)
        {
            var hole = at.Count == 1 ? "" : $" at hole {n + 1}";
            if (thick[n] <= 1e-6)
            {
                throw new Refused("swarf.nut-deep", $"The part isn't there under {(at.Count == 1 ? "the hole" : $"hole {n + 1}")}'s start, so there is nothing to hold a nut.",
                    "Put the hole on a face of the part, going into it.");
            }

            // From the far side, the hole must come out where a nut can be put in: not into a hollow inside the part whose way
            // out no nut can pass.
            if (entry == FromFar)
            {
                var frame = at[n].Frame;
                var (way, widest) = ways.Past(At(frame, 0, 0, -thick[n]), -frame.ZDirection.ToVector(), 2 * corner, deep);
                var which = at.Count == 1 ? "the hole" : $"hole {n + 1}";
                if (way == WayIn.Closed)
                {
                    throw new Refused("swarf.nut-no-way-in",
                        $"From the far side, {which} comes out {F(thick[n])} mm down into {WayIn.Hollow(widest)}: the {nut}, {F(2 * corner)} mm across its corners and " +
                        $"{F(deep)} mm thick, can't be put in there.",
                        "Choose From the face or From the side for Nut goes in, or open the hollow to the outside wider than the nut.");
                }

                if (way == WayIn.Unsure)
                {
                    said.Add(new Finding("swarf.nut-way-in",
                        $"From the far side, {which} comes out {F(thick[n])} mm down into a hollow inside the part whose way out Swarf can't measure simply: check that the " +
                        $"{nut}, {F(2 * corner)} mm across its corners and {F(deep)} mm thick, can be put in through it.",
                        "Look at the hollow's openings to the outside in the view; if none takes the nut, choose From the face or From the side for Nut goes in."));
                }
            }

            // Where the pocket is along the axis, from the start face (0) down: its top and its bottom.
            var (top, bottom) = entry == FromFace ? (0.0, deep) : entry == FromFar ? (thick[n] - deep, thick[n]) : (nutDepth, nutDepth + deep);
            // The pocket and its bridging inside the part, with something left of it on the side that holds the nut. From the
            // face, the bridging is beyond the pocket; from the far side or a side, between it and the start face.
            if (entry == FromSide ? bottom >= thick[n] - 1e-9 : deep >= thick[n] - bridgingDepth - 1e-9)
            {
                var what = entry == FromSide
                    ? $"{F(nutDepth)} mm below the face and {F(deep)} mm deep, reaches the far side of the part"
                    : $"{F(deep)} mm deep{(layers > 0 ? $" with {F(bridgingDepth)} mm of bridging" : "")}, goes right through the part";
                throw new Refused("swarf.nut-deep",
                    $"The {nut}'s pocket, {what}, which is {F(thick[n])} mm thick along the hole{hole}: nothing would hold the nut.",
                    $"Make the part at least {Least((entry == FromSide ? bottom : deep + bridgingDepth) + LeastWall)} mm thick there, or choose Thin for Nut kind, or a " +
                    "smaller Nut" + (entry == FromSide ? ", or a smaller Depth to nut." : "."));
            }

            if (entry == FromSide && nutDepth <= bridgingDepth + 1e-9)
            {
                throw new Refused("swarf.nut-deep",
                    $"The Depth to nut is {F(nutDepth)} mm: a nut slid in from the side needs part over it{(layers > 0 ? $", over its {F(bridgingDepth)} mm of bridging" : "")}.",
                    $"Make the Depth to nut at least {Least(bridgingDepth + LeastWall)} mm; or choose From the face for Nut goes in.");
            }

            // The bolt's hole must go on past the pocket (and, from the face, its bridging): a hole to a depth ending before
            // it or in it is no trap.
            var past = entry == FromFace ? bottom + bridgingDepth : bottom;
            if (!through && depth <= past + 1e-9)
            {
                throw new Refused("swarf.nut-depth",
                    depth <= top + 1e-9
                        ? $"The hole is {F(depth)} mm deep, and ends before the {nut}'s pocket, which begins {F(top)} mm deep: the bolt never reaches the nut."
                        : $"The hole is {F(depth)} mm deep, and ends in the {nut}'s pocket{(layers > 0 && entry == FromFace ? " or its bridging" : "")}, {F(past)} mm deep: " +
                          "the bolt has no hole beyond the nut.",
                    $"Make the Depth more than {F(past)} mm, or choose Through for Extent.");
            }
        }

        // Each place's tools, in its own frame, and the angle its corners lie at; and the pocket and slot alone, placed, to
        // judge one trap against another.
        var tools = new System.Collections.Generic.List<Shape>();
        var angles = new System.Collections.Generic.List<double>();
        var ends = new System.Collections.Generic.List<(double Top, double Bottom)>();
        var reaches = new System.Collections.Generic.List<double>();
        var pockets = new System.Collections.Generic.List<(Shape Pocket, Shape? Slot)>();
        for (var n = 0; n < at.Count; n++)
        {
            var reference = Reference(at[n]);
            var angle = reference + (entry == FromSide ? slotDirection : turn) * System.Math.PI / 180;
            angles.Add(angle);
            // The pocket's top and bottom as heights in the hole's frame (Z out of the part): from the face down.
            var (top, bottom) = entry == FromFace ? (0.0, -deep) : entry == FromFar ? (-(thick[n] - deep), -thick[n]) : (-nutDepth, -nutDepth - deep);
            ends.Add((top, bottom));
            var above = Above(target, at[n], corner);
            var outward = entry == FromFace ? above : 0;
            var inward = entry == FromFar ? (Flat(target, at[n], thick[n]) ? Past : corner + 1) : 0;
            var hex = Hexagon(across, angle);
            var pocket = Prism(hex, bottom - inward, top + outward);
            var placed = new System.Collections.Generic.List<Shape> { pocket };
            Shape? slot = null;
            if (entry == FromSide)
            {
                var strip = Prism(Strip(angle, 0, slotLength, across / 2), bottom, top);
                placed.Add(strip);
                slot = (Shape)(at[n] * new Part(strip)).Shape;
            }

            pockets.Add(((Shape)(at[n] * new Part(Prism(hex, bottom, top))).Shape, slot));

            // The bridging, at the pocket's end towards the start face, or its far end where it opens on the start face.
            var (layerTop, step) = entry == FromFace ? (bottom, -layer) : (top, layer);
            var wide = radius + Hair;
            if (layers == 2)
            {
                var steps = Clipped(Strip(angle + System.Math.PI / 2, -across, across, wide), hex);
                placed.Add(Prism(steps, System.Math.Min(layerTop, layerTop + step), System.Math.Max(layerTop, layerTop + step)));
                var square = Strip(angle, -wide, wide, wide);
                placed.Add(Prism(square, System.Math.Min(layerTop + step, layerTop + 2 * step), System.Math.Max(layerTop + step, layerTop + 2 * step)));
            }

            // The bolt's hole, from above the start face to its end: through the whole part, or to the depth; with a
            // sacrificial layer, on either side of the layer, which closes it.
            var end = through ? -most : -depth;
            var start = above;
            if (layers == 1)
            {
                var (low, high) = (System.Math.Min(layerTop, layerTop + step), System.Math.Max(layerTop, layerTop + step));
                placed.Add(Bore(radius, high, start));
                if (end < low)
                {
                    placed.Add(Bore(radius, end, low));
                }
            }
            else
            {
                placed.Add(Bore(radius, end, start));
            }

            tools.AddRange(placed.Select(t => (Shape)(at[n] * new Part(t)).Shape));
            reaches.Add(end);
            where?.Add((at[n], angle, top, bottom, layers == 0 ? 0 : layerTop, layerTop + step * layers));
        }

        // Checks of the traps: one that meets a bug in Kerf cuts the traps all the same, the safe side being to say it, never
        // to take them as clear (Finding.Unchecked).
        try
        {
            Overlapping(at, nut, corner, entry, pockets, said);
        }
        catch (KerfFaulted fault)
        {
            said.Add(Finding.Unchecked(fault, "whether the traps' pockets and slots run into one another"));
        }

        try
        {
            WarnAbout(target, ways, at, nut, across, corner, entry, slotLength, thick, ends, angles, said);
        }
        catch (KerfFaulted fault)
        {
            said.Add(Finding.Unchecked(fault, "whether each nut has a way in"));
        }
        var made = Warned.Kept(target.Subtract(tools));
        // <not-exported>
        made = Values.KerfSeam.Planted("nut-cut", made);
        // </not-exported>
        var other = entry == FromSide ? "Slot direction" : "Turn";
        if (!made.TryGetValue(out var cut))
        {
            // A fault in Kerf is no Allowance or Turn to change (KerfFaults).
            KerfFaults.Check(made.Diagnostics, $"the cut of the {nut}'s pocket into the target", asked: !Warned.InTrial);
            throw new Refused("swarf.nut-wrong", $"Kerf couldn't cut the {nut}'s pocket into the target.",
                $"Try another Allowance or {other}; if it persists, make the pocket with a Sketch, an Extrude and a Cut.")
            {
                Detail = string.Join(" ", made.Diagnostics.Where(d => d.IsError).Select(d => d.Message)),
            };
        }

        cut = cut.Clean();
        for (var n = 0; n < at.Count; n++)
        {
            Measure(target, cut, at[n], nut, across, angles[n], ends[n], radius, layers, layer, entry, reaches[n], other, n + 1);
        }

        return cut;
    }

    /// <summary>The faces of the part's closed hollows: of each solid's shells, all but the one reaching furthest, its
    /// outside.</summary>
    public static System.Collections.Generic.List<Face> HollowFaces(Part target)
    {
        var faces = new System.Collections.Generic.List<Face>();
        foreach (var solid in target.Solids())
        {
            var shells = ((Shape)solid).Shells();
            if (shells.Count < 2)
            {
                continue;
            }

            var outside = shells.OrderByDescending(s => Boxes.Of((Shape)s).Box.Diagonal).First();
            foreach (var shell in shells.Where(s => !((Shape)s).IsSame(outside)))
            {
                faces.AddRange(((Shape)shell).Faces());
            }
        }

        return faces;
    }

    /// <summary>
    /// What a nut meets where its way in leaves the part (the nut traps' second review, 23 November 2026: a hollow vented by
    /// a Ø1 hole was open, so taken as the outside). Past that point, either the outside, beyond the part's own box; or a
    /// hollow inside the box: the air there (the box less the part, worked out once) and its openings, the faces it has on
    /// the box's sides. The nut passes an opening at least as long as the nut is across its corners and as wide as it is
    /// thick, measured on the opening's own box; a closed hollow (an inner shell, or air with no opening) has none. Where the
    /// only openings that might take it aren't plain rectangles or circles, their box overstates them, and that is said.
    /// </summary>
    /// <remarks><paramref name="measure"/> is how a point's distance to a face is measured: Kerf's, by
    /// <see cref="Checks.Measured(Kerf.Topology.Shape, Point3D)"/>, but for a test of what is said where Kerf can't prove it,
    /// which no real part has been found to reach.</remarks>
    internal sealed class WayIn(Part target, System.Func<Kerf.Topology.Shape, Point3D, Checks.Apart>? measure = null)
    {
        public const int Open = 0, Closed = 1, Unsure = 2;

        private System.Collections.Generic.List<Face>? _hollow;
        private System.Collections.Generic.List<Part>? _air;
        private bool _failed;

        // "a closed hollow inside the part", or one open only by openings at most this wide.
        public static string Hollow(double widest) =>
            widest <= 0 ? "a closed hollow inside the part" : $"a hollow inside the part, open to the outside only by openings at most {F(widest)} mm across,";

        public (int Way, double Widest) Past(Point3D exit, Vector3D direction, double corners, double thick)
        {
            _hollow ??= HollowFaces(target);
            // A way out Kerf proves on a hollow's face is closed; one it can't prove either way goes on to the air's own
            // analysis below (the box less the part, classified), which says Open, Closed or Unsure.
            if (_hollow.Any(f => (measure ?? Checks.Measured)(f, exit).Within(1e-4, () => false)))
            {
                return (Closed, 0);
            }

            var box = Boxes.Of(target).Box;
            var past = exit + direction * 0.05;
            if (past.X <= box.Minimum.X + 1e-6 || past.X >= box.Maximum.X - 1e-6 || past.Y <= box.Minimum.Y + 1e-6 || past.Y >= box.Maximum.Y - 1e-6 ||
                past.Z <= box.Minimum.Z + 1e-6 || past.Z >= box.Maximum.Z - 1e-6)
            {
                return (Open, 0);
            }

            if (_air is null && !_failed)
            {
                var size = box.Maximum - box.Minimum;
                var whole = Placement.Translation(box.Center - Point3D.Origin) *
                            new Part(new Box(size.X, size.Y, size.Z).Shape);
                // A Boolean that only answers a question (Checks.Ask): where Kerf leaves the air in doubt, it is as if it
                // had failed, and the way out is Unsure, said.
                var made = Checks.Ask(whole.Subtract(new[] { target.Shape }), whole.Shape, target.Shape);
                _air = made.Sure is { } air ? [.. air.Solids().Select(x => new Part((Shape)x))] : null;
                _failed = _air is null;
            }

            if (_air is null)
            {
                return (Unsure, 0);
            }

            var here = _air.FirstOrDefault(a => Checks.Decided(q => a.IsInside(q), past));
            if (here is null)
            {
                return (Open, 0);
            }

            // Its openings: its flat faces on the box's own sides.
            var widest = 0.0;
            var unsure = false;
            foreach (var face in here.Faces())
            {
                if (face.GeometryKind != GeometryKind.Plane)
                {
                    continue;
                }

                var b = Boxes.Of((Shape)face).Box;
                var (lo, hi) = (b.Minimum, b.Maximum);
                double[] spans;
                if (System.Math.Abs(hi.X - lo.X) < 1e-6 && (System.Math.Abs(lo.X - box.Minimum.X) < 1e-6 || System.Math.Abs(lo.X - box.Maximum.X) < 1e-6))
                {
                    spans = [hi.Y - lo.Y, hi.Z - lo.Z];
                }
                else if (System.Math.Abs(hi.Y - lo.Y) < 1e-6 && (System.Math.Abs(lo.Y - box.Minimum.Y) < 1e-6 || System.Math.Abs(lo.Y - box.Maximum.Y) < 1e-6))
                {
                    spans = [hi.X - lo.X, hi.Z - lo.Z];
                }
                else if (System.Math.Abs(hi.Z - lo.Z) < 1e-6 && (System.Math.Abs(lo.Z - box.Minimum.Z) < 1e-6 || System.Math.Abs(lo.Z - box.Maximum.Z) < 1e-6))
                {
                    spans = [hi.X - lo.X, hi.Y - lo.Y];
                }
                else
                {
                    continue;
                }

                var (small, large) = (System.Math.Min(spans[0], spans[1]), System.Math.Max(spans[0], spans[1]));
                widest = System.Math.Max(widest, large);
                if (large >= corners - 1e-6 && small >= thick - 1e-6)
                {
                    // A plain rectangle or circle is its box; anything else may be narrower than its box.
                    var edges = face.Edges();
                    var plain = edges.Count == 4 && edges.All(e => e.GeometryKind == GeometryKind.Line) || edges.All(e => e.GeometryKind == GeometryKind.Circle);
                    if (plain)
                    {
                        return (Open, large);
                    }

                    unsure = true;
                }
            }

            return (unsure ? Unsure : Closed, widest);
        }
    }

    /// <summary>
    /// Whether any trap's pocket or slot runs into another's, measured, never guessed from where they start: two nuts can't
    /// share a place, and a slot through another's pocket leaves neither nut held. Refused, naming which runs into which.
    /// Where Kerf's Boolean leaves whether they meet in doubt (<see cref="Checks.Ask"/>), it is said that they may, as a
    /// finding: the trap is cut, never quietly taken as clear.
    /// </summary>
    private static void Overlapping(System.Collections.Generic.IReadOnlyList<Placement> at, string nut, double corner, string entry,
                                    System.Collections.Generic.IReadOnlyList<(Shape Pocket, Shape? Slot)> pockets,
                                    System.Collections.Generic.List<Finding> said)
    {
        // Whether they meet: null where Kerf's answer is in doubt.
        static bool? Meet(Shape a, Shape b)
        {
            var (p, q) = (Boxes.Of(a).Box, Boxes.Of(b).Box);
            if (p.Minimum.X > q.Maximum.X || q.Minimum.X > p.Maximum.X || p.Minimum.Y > q.Maximum.Y || q.Minimum.Y > p.Maximum.Y || p.Minimum.Z > q.Maximum.Z || q.Minimum.Z > p.Maximum.Z)
            {
                return false;
            }

            var both = Checks.Ask(new Part(a).Intersect(b), a, b);
            return both.Doubtful ? null : both.Result.TryGetValue(out var shared) && shared.Volume > 1e-6;
        }

        var unsure = new System.Collections.Generic.List<string>();

        for (var i = 0; i < at.Count; i++)
        {
            for (var j = i + 1; j < at.Count; j++)
            {
                var (pi, si) = pockets[i];
                var (pj, sj) = pockets[j];
                // Each way two traps may meet, in turn: the first that surely does refuses; those Kerf left in doubt are said.
                var ways = new System.Collections.Generic.List<(Shape A, Shape B, string Said, string Unsure)>
                {
                    (pi, pj, $"The pockets of holes {i + 1} and {j + 1} run into one another", $"the pockets of holes {i + 1} and {j + 1}"),
                };
                if (si is { } a)
                {
                    ways.Add((a, pj, $"The slot of hole {i + 1} runs into the pocket of hole {j + 1}", $"the slot of hole {i + 1} and the pocket of hole {j + 1}"));
                }

                if (sj is { } b)
                {
                    ways.Add((b, pi, $"The slot of hole {j + 1} runs into the pocket of hole {i + 1}", $"the slot of hole {j + 1} and the pocket of hole {i + 1}"));
                }

                if (si is { } c && sj is { } d)
                {
                    ways.Add((c, d, $"The slots of holes {i + 1} and {j + 1} run into one another", $"the slots of holes {i + 1} and {j + 1}"));
                }

                foreach (var way in ways)
                {
                    var meet = Meet(way.A, way.B);
                    if (meet == true)
                    {
                        throw new Refused("swarf.nut-overlap", $"{way.Said}: two {nut}s can't both go in and be held.", StandApart(entry, corner));
                    }

                    if (meet is null)
                    {
                        unsure.Add(way.Unsure);
                    }
                }
            }
        }

        if (unsure.Count > 0)
        {
            said.Add(new Finding(OverlapUnsure,
                $"Swarf couldn't tell whether {string.Join(", ", unsure.Take(unsure.Count - 1))}{(unsure.Count > 1 ? " and " : "")}{unsure[unsure.Count - 1]} run into one another: " +
                $"Kerf's Boolean that finds it failed or gave a warning that leaves it in doubt. If they do, two {nut}s can't both go in and be held.",
                "Look at the traps in the view; " + char.ToLowerInvariant(StandApart(entry, corner)[0]) + StandApart(entry, corner).Substring(1)));
        }
    }

    /// <summary>The warning of nut traps whose pockets or slots may run into one another, where Kerf's answer is in doubt.</summary>
    public const string OverlapUnsure = "swarf.nut-overlap-unsure";

    // How to stand two traps apart.
    private static string StandApart(string entry, double corner) =>
        entry == FromSide
            ? "Move the holes apart, or turn the slots by Slot direction so none runs through another's pocket or slot; or choose a smaller Nut."
            : $"Move them at least {Least(2 * corner + LeastWall)} mm apart, so there is {F(LeastWall)} mm of part between, or choose a smaller Nut.";

    // Whether the part's face where the axis crosses at a depth (0, the start) is flat and square to the hole: where it
    // isn't, the pocket's tool reaches past it by the pocket's corner, and the nut won't sit square.
    /// <summary>How far a nut trap's tools reach above the face its hole starts on: <see cref="Past"/> where that face is flat
    /// and square to the hole; else past the pocket's corner, so a face curving up inside it is cut clean (and its face
    /// is warned of, where the nut goes in by it).</summary>
    public static double Above(Part target, Placement start, double corner) => Flat(target, start, 0) ? Past : corner + 1;

    private static bool Flat(Part target, Placement start, double depth)
    {
        var frame = start.Frame;
        var z = frame.ZDirection.ToVector();
        var point = At(frame, 0, 0, -depth);
        foreach (var face in target.Faces())
        {
            if (face.GeometryKind != GeometryKind.Plane || !Checks.Within(face, point, 1e-4, "which face is the nut trap's floor"))
            {
                continue;
            }

            var n = face.NormalAt();
            if (System.Math.Abs(System.Math.Abs(n.Dot(z)) - 1) < 1e-9)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// What a nut trap warns of, judged on the part before the cut: a face the nut goes in by that isn't flat and square to
    /// the hole; less than <see cref="LeastWall"/> of part round a pocket (probed at its corners and the middles of its
    /// flats, from its closed end to its open end, where a face that isn't flat curving away above the mouth is the mouth,
    /// not a side), or none at all (it breaks out of the side), or two pockets that near; less than that over or under it
    /// along the axis; a slot that ends in the part, or in a closed hollow inside it (refused); and a slot that runs on into
    /// the part again past a gap.
    /// </summary>
    private static void WarnAbout(Part target, WayIn ways, System.Collections.Generic.IReadOnlyList<Placement> at, string nut,
                                  double across, double corner, string entry, double slotLength, System.Collections.Generic.IReadOnlyList<double> thick,
                                  System.Collections.Generic.IReadOnlyList<(double Top, double Bottom)> ends, System.Collections.Generic.IReadOnlyList<double> angles,
                                  System.Collections.Generic.List<Finding> said)
    {
        var thin = new System.Collections.Generic.List<int>();
        var broken = new System.Collections.Generic.List<int>();
        var notFlat = new System.Collections.Generic.List<int>();
        var shallow = new System.Collections.Generic.List<int>();
        var beyond = new System.Collections.Generic.List<int>();
        var ending = new System.Collections.Generic.List<(int Hole, double Needed, double? Hollow, double Widest)>();
        var unsure = new System.Collections.Generic.List<int>();
        for (var n = 0; n < at.Count; n++)
        {
            var frame = at[n].Frame;
            var (top, bottom) = ends[n];
            var flatStart = Flat(target, at[n], 0);
            var flatFar = Flat(target, at[n], thick[n]);
            if ((entry == FromFace && !flatStart) || (entry == FromFar && !flatFar))
            {
                notFlat.Add(n + 1);
            }

            // Part over and under the pocket, along the axis: what holds the nut, beyond its closed end; from the side, both.
            var (over, under) = (-top, thick[n] + bottom);
            if (entry == FromFace ? under < LeastWall - 1e-9 : entry == FromFar ? over < LeastWall - 1e-9 : System.Math.Min(over, under) < LeastWall - 1e-9)
            {
                shallow.Add(n + 1);
            }

            // Round the pocket: at each corner and the middle of each flat, from its closed end towards its open end. Where the
            // face the pocket opens on isn't flat, the part found deeper and not nearer the mouth is that face curving away
            // above the mouth, not a side: what lies past it isn't judged.
            var (isThin, isBroken) = (false, false);
            var heights = entry == FromFace ? new[] { bottom + 0.05, (top + bottom) / 2, top - 0.05 }
                : entry == FromFar ? new[] { top - 0.05, (top + bottom) / 2, bottom + 0.05 }
                : new[] { top - 0.05, (top + bottom) / 2, bottom + 0.05 };
            var curved = (entry == FromFace && !flatStart) || (entry == FromFar && !flatFar);
            for (var k = 0; k < 12; k++)
            {
                var a = angles[n] + k * System.Math.PI / 6;
                var edge = k % 2 == 0 ? corner : across / 2;
                // From the side, the slot's half is open on purpose: its sides are judged below.
                if (entry == FromSide && System.Math.Cos(a - angles[n]) > 1e-9)
                {
                    continue;
                }

                foreach (var reach in new[] { 0.02, LeastWall })
                {
                    var seen = false;
                    foreach (var z in heights)
                    {
                        var inside = Checks.Decided(q => target.IsInside(q), At(frame, edge + reach, a, z));
                        if (!inside && curved && seen)
                        {
                            break; // the face curving away above the mouth
                        }

                        seen |= inside;
                        if (!inside)
                        {
                            isBroken |= reach < LeastWall;
                            isThin |= reach >= LeastWall;
                        }
                    }
                }
            }

            if (entry == FromSide)
            {
                var (c, s) = (System.Math.Cos(angles[n]), System.Math.Sin(angles[n]));
                var middle = (top + bottom) / 2;
                var direction = frame.XDirection.ToVector() * c + frame.YDirection.ToVector() * s;
                var square = frame.XDirection.ToVector() * -s + frame.YDirection.ToVector() * c;
                var exits = new System.Collections.Generic.List<double>();
                var firstOut = double.MaxValue;
                double? hollowAt = null;
                var widest = 0.0;
                foreach (var off in new[] { -(across / 2 - 0.02), 0, across / 2 - 0.02 })
                {
                    foreach (var z in new[] { top - 0.02, middle, bottom + 0.02 })
                    {
                        var from = At(frame, 0, 0, z) + square * off;
                        var stretches = Stretches(target, from, direction, System.Math.Max(slotLength, Boxes.Enclosure(target).Holding.Diagonal) + 1);
                        if (stretches.Count == 0 || stretches[0].From > 1e-4)
                        {
                            exits.Add(0);
                            continue;
                        }

                        // Where the slot comes out of the part: past any hollow it goes into whose way out no nut can pass, which is
                        // still inside.
                        firstOut = System.Math.Min(firstOut, stretches[0].To);
                        var k = 0;
                        while (k + 1 < stretches.Count)
                        {
                            var (way, open) = ways.Past(from + direction * stretches[k].To, direction, 2 * corner, top - bottom);
                            if (way == WayIn.Unsure && !unsure.Contains(n + 1))
                            {
                                unsure.Add(n + 1);
                            }

                            if (way != WayIn.Closed)
                            {
                                break;
                            }

                            hollowAt = System.Math.Min(hollowAt ?? double.MaxValue, stretches[k].To);
                            widest = System.Math.Max(widest, open);
                            k++;
                        }

                        exits.Add(stretches[k].To);
                        // Part again before the slot ends: it runs past a gap into the part.
                        if (stretches.Skip(k + 1).Any(p => p.From < slotLength - 1e-6) && !beyond.Contains(n + 1))
                        {
                            beyond.Add(n + 1);
                        }
                    }
                }

                var needed = exits.Max();
                if (needed > slotLength - 1e-6)
                {
                    ending.Add((n + 1, needed, hollowAt is { } h && h < slotLength ? h : null, widest));
                }

                // The slot's sides, from the pocket out to where it first comes out of the part (into a hollow or the
                // outside): its own walls stop there.
                for (var d = corner / 2; d < System.Math.Min(needed, firstOut) - (across / 2 + LeastWall); d += 1)
                {
                    foreach (var sign in new[] { -1.0, 1.0 })
                    {
                        var p = At(frame, 0, 0, middle) + direction * d + square * (sign * across / 2);
                        isBroken |= !Checks.Decided(q => target.IsInside(q), p + square * (sign * 0.02));
                        isThin |= !Checks.Decided(q => target.IsInside(q), p + square * (sign * LeastWall));
                    }
                }
            }

            if (isBroken)
            {
                broken.Add(n + 1);
            }
            else if (isThin)
            {
                thin.Add(n + 1);
            }
        }

        // Pockets within a wall of each other share a wall thinner than the least (those that meet are refused).
        for (var i = 0; i < at.Count; i++)
        {
            for (var j = i + 1; j < at.Count; j++)
            {
                if ((at[i].Origin - at[j].Origin).Magnitude < 2 * corner + LeastWall)
                {
                    foreach (var k in new[] { i + 1, j + 1 })
                    {
                        if (!thin.Contains(k) && !broken.Contains(k))
                        {
                            thin.Add(k);
                        }
                    }
                }
            }
        }

        thin.Sort();
        if (ending.Count > 0)
        {
            var needed = ending.Max(x => x.Needed);
            var into = ending.Where(x => x.Hollow is not null).ToList();
            var holes = Holes(ending.Select(x => x.Hole).ToList());
            var longer = $"Make the Slot length at least {Least(needed + 0.5)} mm, so it comes out of the part's side, or turn it by Slot direction towards a nearer side.";
            throw into.Count > 0
                ? new Refused("swarf.nut-no-way-in",
                    $"The slot of {holes} runs into {WayIn.Hollow(into.Max(x => x.Widest))} {F(into.Min(x => x.Hollow!.Value))} mm from the hole, and ends {F(slotLength)} mm " +
                    $"from it, still inside the part: the {nut} can't get in.", longer)
                : new Refused("swarf.nut-slot", $"The slot of {holes} ends inside the part, {F(slotLength)} mm from the hole: the {nut} can't be slid in.", longer);
        }

        if (unsure.Count > 0)
        {
            said.Add(new Finding("swarf.nut-way-in",
                $"The slot of {Holes(unsure)} runs into a hollow inside the part whose way out Swarf can't measure simply: check that the {nut}, {F(2 * corner)} mm " +
                "across its corners, can be put in through it.",
                "Look at the hollow's openings to the outside in the view; if none takes the nut, make the Slot length reach the part's side."));
        }

        if (notFlat.Count > 0)
        {
            said.Add(new Finding("swarf.nut-face",
                $"The face the {nut} goes in by at {Holes(notFlat)} isn't flat and square to the hole, so the nut won't sit square in its pocket.",
                "Put the hole on a flat face, or choose another way for Nut goes in."));
        }

        if (broken.Count > 0)
        {
            said.Add(new Finding("swarf.nut-wall",
                $"The {nut}'s pocket at {Holes(broken)} breaks out of the part's side: the part ends within its corners, {F(corner)} mm from the hole's centre, so " +
                "the nut would show there and could push out.",
                $"Move the hole so the part reaches {Least(corner + LeastWall)} mm from its centre all round, or choose a smaller Nut" +
                (entry == FromSide ? "." : ", or From the side for Nut goes in, which slides the nut in from a side on purpose.")));
        }

        if (thin.Count > 0)
        {
            said.Add(new Finding("swarf.nut-wall",
                $"The {nut}'s pocket at {Holes(thin)} has less than {F(LeastWall)} mm of part round it{(at.Count > 1 ? ", or another pocket that near" : "")}: a wall " +
                "that thin may split as the nut is pressed in or the bolt tightened.",
                $"Move the hole so the part reaches {Least(corner + LeastWall)} mm from its centre all round (the nut's corners are {F(corner)} mm from it), " +
                "or choose a smaller Nut."));
        }

        if (shallow.Count > 0)
        {
            said.Add(new Finding("swarf.nut-floor",
                $"The {nut}'s pocket at {Holes(shallow)} leaves less than {F(LeastWall)} mm of part {(entry == FromSide ? "over or under it" : "beside it along the hole")}: " +
                "it may break when the bolt is tightened.",
                entry == FromSide ? /*<*/Values.InWords.Fixed(/*>*/"Make the part thicker there, or change the Depth to nut so there is at least 1 mm over and under the pocket."/*<*/)/*>*/
                    : "Make the part thicker there, or choose Thin for Nut kind."));
        }

        if (beyond.Count > 0)
        {
            said.Add(new Finding("swarf.nut-slot-beyond",
                $"The slot of {Holes(beyond)} comes out of the part and then runs into it again before it ends, {F(slotLength)} mm from the hole: it cuts what is beyond.",
                "Make the Slot length just enough to come out of the part's side, or turn it by Slot direction."));
        }
    }

    // On the result, at each hole: half way down the pocket, the middle of each flat and each corner on the result's surface
    // (so its width across flats and its turn); at each closed end, a point between the hole and the flats on the surface (so
    // its depth); a sacrificial layer's middle in the part; and the bolt's hole open a little past the pocket and its
    // bridging, on the axis, wherever the hole goes there. Points the part didn't have before the cut aren't judged.
    private static void Measure(Part before, Part after, Placement at, string nut, double across, double angle, (double Top, double Bottom) ends, double radius,
                                int layers, double layer, string entry, double reach, string other, int hole)
    {
        var frame = at.Frame;
        var surface = (Shape)after.Shape;
        var corner = across / System.Math.Sqrt(3);
        var middle = (ends.Top + ends.Bottom) / 2;
        var side = entry == FromSide;
        var wrong = new System.Collections.Generic.List<string>();
        void Wrong(string what)
        {
            if (!wrong.Contains(what))
            {
                wrong.Add(what);
            }
        }

        for (var k = 0; k < 12; k++)
        {
            var a = angle + k * System.Math.PI / 6;
            var r = k % 2 == 0 ? corner : across / 2;
            // From the side, the pocket's half towards the slot is open into it.
            if ((side && System.Math.Cos(a - angle) > 1e-9) || !Checks.Decided(q => before.IsInside(q), At(frame, r + 0.05, a, middle)))
            {
                continue;
            }

            if (!Checks.Within(surface, At(frame, r, a, middle), SurfaceTolerance, "whether the nut trap's flats are where its form puts them"))
            {
                Wrong("its flats");
            }
        }

        // Its closed ends: away from the slot and clear of the stepped layers' slot, between the hole and the flats.
        var between = (radius + across / 2) / 2;
        var away = side ? angle + System.Math.PI : angle;
        foreach (var (end, outwards) in entry == FromFace ? new[] { (ends.Bottom, -1.0) } : entry == FromFar ? new[] { (ends.Top, 1.0) }
                     : new[] { (ends.Bottom, -1.0), (ends.Top, 1.0) })
        {
            if (Checks.Decided(q => before.IsInside(q), At(frame, between, away, end + outwards * 0.05)) && !Checks.Within(surface, At(frame, between, away, end), SurfaceTolerance, "whether the nut trap's depth is where its form puts it"))
            {
                Wrong("its depth");
            }
        }

        // A sacrificial layer is there, across the hole, at the pocket's bridged end.
        var bridging = layers * layer;
        var (layerFrom, step) = entry == FromFace ? (ends.Bottom, -1.0) : (ends.Top, 1.0);
        if (layers == 1 && Checks.Decided(q => before.IsInside(q), At(frame, 0, 0, layerFrom + step * layer / 2)) && !Checks.Decided(q => after.IsInside(q), At(frame, 0, 0, layerFrom + step * layer / 2)))
        {
            Wrong("its sacrificial layer");
        }

        // The hole goes on half a millimetre past the pocket and its bridging, either way it goes from the pocket.
        var below = ends.Bottom - (entry == FromFace ? bridging : 0) - 0.5;
        var above = ends.Top + (entry == FromFace ? 0 : bridging) + 0.5;
        foreach (var past in new[] { below, above })
        {
            // Only where the hole goes, inside the part before.
            if (past > 0 || past < reach + 1e-6 || !Checks.Decided(q => before.IsInside(q), At(frame, 0, 0, past)))
            {
                continue;
            }

            if (Checks.Decided(q => after.IsInside(q), At(frame, 0, 0, past)))
            {
                Wrong("the hole past it");
            }
        }

        if (wrong.Count > 0)
        {
            throw new Refused("swarf.nut-wrong",
                $"The {nut}'s pocket at hole {hole} came out the wrong shape: measured on the result, {string.Join(" and ", wrong)} aren't where the pocket puts them, " +
                $"to within {/*<*/Values.InWords.Figure(SurfaceTolerance, /*>*/SurfaceTolerance.ToString(System.Globalization.CultureInfo.InvariantCulture)/*<*/)/*>*/} mm.",
                $"Try another Allowance or {other}; if it persists, the pocket can't be made here.");
        }
    }
    // </exported>
}
