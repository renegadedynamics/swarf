using System.Numerics;
using Kerf.Meshing;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Scene;
using Kerf.Topology;
using Kerf.Geometry;

namespace Kerf.Swarf.State;

/// <summary>A printer's figures for the print checks (the maker's, a preference: they belong to the printer and the
/// filament, not to the part). Every one is a figure a maker can give; nothing here is the part's.</summary>
/// <param name="Nozzle">The nozzle's diameter, in millimetres: 0.4 mm, the common one.</param>
/// <param name="Wall">The thinnest wall that prints, in millimetres; null for two lines of the nozzle's width (0.8 mm for
/// 0.4 mm), the common rule: a slicer lays a wall as whole lines, and one line alone is weak or left out.</param>
/// <param name="Overhang">The steepest overhang that prints without supports, in degrees from vertical: 45°, the common
/// rule (each layer then rests at least half on the one below).</param>
/// <param name="Bridge">The longest flat ceiling, held at both sides, that prints across without supports, in
/// millimetres: 10 mm, a cautious figure for most printers and filaments.</param>
/// <param name="FirstLayer">How high the first layer is printed, in millimetres: 0.2 mm, the common one. A slicer cuts each
/// layer at its middle, so a face facing down and wholly lower than half of it above the bed is printed in the first layer,
/// neither a ceiling nor an overhang (round 5 of the threads review, 23 November 2026: a through thread's mouth, P/16 above
/// the bed, read as a 10 mm bridge likely to sag); one between half and the whole is printed by the second layer over air,
/// and is judged as any face (round 6: the whole layer hid a ceiling on a 0.15 mm foot).</param>
/// <param name="Layer">How high each layer is printed, in millimetres: 0.2 mm, the common one. A flat skin is printed as
/// layers, so one at least this thick prints and one thinner may be left out (the nut traps' first review, 23 November 2026:
/// skins were judged by the first layer's height, so a 0.3 mm first layer made a 0.2 mm skin too thin).</param>
public sealed record PrintLimits(double Nozzle = 0.4, double? Wall = null, double Overhang = 45, double Bridge = 10, double FirstLayer = 0.2, double Layer = 0.2)
{
    public static PrintLimits Default { get; } = new();

    /// <summary>The thinnest wall that prints: the maker's figure, or two of the nozzle's lines.</summary>
    public double WallLimit => Wall ?? 2 * Nozzle;

    /// <summary>How far past the overhang limit, in degrees, a slope must be to be said: a chamfer or a fillet drawn at
    /// exactly the limit is at it, not over it, and the mesh's normals agree with the surface's to far better than this.</summary>
    public const double AngleTolerance = 0.5;

    /// <summary>How far under the wall limit, in millimetres, a wall must be to be said: twice the check's mesh tolerance
    /// (<see cref="PrintGeometry.MeshTolerance"/>), the most its two sides together can stand off the true surface.</summary>
    public const double WallTolerance = 2 * PrintGeometry.MeshTolerance;

    /// <summary>The widest round hole, in millimetres, whose axis lies flat and which is left out of the overhangs: a hole
    /// up to Ø6 mm across prints lying down, its top a slight droop a screw or a pin doesn't notice (the common rule; a
    /// teardrop is the cure above it).</summary>
    public const double SmallHole = 6;

    /// <summary>Why a figure can't be one, or null: a nozzle from 0.1 to 2 mm, a wall from 0.1 to 10 mm, an overhang from
    /// 10° to 80°, a bridge from 0 to 100 mm. Anything else is no printer's.</summary>
    public static string? Problem(string what, double value) => (what, value) switch
    {
        (_, var v) when !double.IsFinite(v) => $"the {what} must be a number",
        ("nozzle", var v) => v is >= 0.1 and <= 2 ? null : $"the nozzle must be from {InWords.Figure(0.1, "0.1", up: true)} mm to {InWords.Figure(2, "2", up: false)} mm across; it is {InWords.Figure(v, NumberValue.Format(v), 4)} mm",
        ("wall", var v) => v is >= 0.1 and <= 10 ? null : $"the thinnest wall must be from {InWords.Figure(0.1, "0.1", up: true)} mm to {InWords.Figure(10, "10", up: false)} mm; it is {InWords.Figure(v, NumberValue.Format(v), 4)} mm",
        ("overhang", var v) => v is >= 10 and <= 80 ? null : $"the overhang limit must be from 10° to 80° from vertical; it is {NumberValue.Format(v)}°",
        ("bridge", var v) => v is >= 0 and <= 100 ? null : $"the longest bridge must be from {InWords.Figure(0, "0", up: true)} mm to {InWords.Figure(100, "100", up: false)} mm; it is {InWords.Figure(v, NumberValue.Format(v), 4)} mm",
        ("first layer", var v) => v is >= 0.05 and <= 1 ? null : $"the first layer must be from {InWords.Figure(0.05, "0.05", up: true)} mm to {InWords.Figure(1, "1", up: false)} mm high; it is {InWords.Figure(v, NumberValue.Format(v), 4)} mm",
        ("layer height", var v) => v is >= 0.05 and <= 1 ? null : $"the layer height must be from {InWords.Figure(0.05, "0.05", up: true)} mm to {InWords.Figure(1, "1", up: false)} mm; it is {InWords.Figure(v, NumberValue.Format(v), 4)} mm",
        _ => $"there is no print figure \"{what}\"",
    };
}

/// <summary>What the print geometry found in one place on the model: the faces of one shape, numbered as the shape numbers
/// them (and as the view's item does, C17), the area, the figure (an angle in degrees from vertical, a span or a thickness
/// in millimetres) and where it is.</summary>
public sealed record PrintRegion(PrintRegionKind Kind, int Body, IReadOnlyList<int> Faces, double Area, double Figure, Vector3 Centre, Bounds Box)
{
    /// <summary>For a thin wall, the points measured thin, on each face (by its number), so the view can tint just them;
    /// for an overhang on a curved face, none: the view splits the face by the same rule.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<Vector3>> Points { get; init; } = new Dictionary<int, IReadOnlyList<Vector3>>();

    /// <summary>Whether the region is a whole face, or faces, rather than the part of a curved face past the limit.</summary>
    public bool WholeFaces { get; init; }

    /// <summary>Which of the items checked it is on (<see cref="PrintItem"/>).</summary>
    public int Item { get; init; }

    /// <summary>For a bridge with a hole through it, the longest piece the hole cuts its lines into, held at one end only,
    /// where that is at least a wall's width; else null.</summary>
    public double? Pierced { get; init; }

    /// <summary>For a thin place, whether it is a flat skin: measured up and down, within 15° of the way up, so it prints as
    /// layers, never as nozzle lines across.</summary>
    public bool Flat { get; init; }
}

public enum PrintRegionKind
{
    /// <summary>Downward faces steeper than the overhang limit, or a flat ceiling held on one side or none.</summary>
    Overhang,

    /// <summary>A flat ceiling held at both sides and no wider than the bridge limit: printed across, said quietly.</summary>
    Bridge,

    /// <summary>A flat ceiling held at both sides but wider than the bridge limit.</summary>
    LongBridge,

    /// <summary>Where the part is thinner than the wall limit.</summary>
    ThinWall,

    /// <summary>An edge sharper than a nozzle line lays (a knife edge, a cone's rim, a tip), away from the bed: it prints
    /// blunt. Said once, quietly, never as a wall of no thickness.</summary>
    SharpEdge,
}

/// <summary>One shape to check, and which of its bodies (by number in its <see cref="BodyMap"/>): those shown.</summary>
public sealed record PrintItem(ModelShape Shape, IReadOnlyCollection<int> Bodies);

/// <summary>What the print geometry found of the shapes checked, and what it couldn't do, each counted.</summary>
public sealed record PrintFound(IReadOnlyList<PrintRegion> Regions)
{
    /// <summary>The faces resting on the bed, by item and face: flat, facing down, at the lowest point.</summary>
    public IReadOnlyList<(int Item, int Face)> OnBed { get; init; } = [];

    /// <summary>How many round holes lying flat, up to <see cref="PrintLimits.SmallHole"/>, were left out of the overhangs.</summary>
    public int SmallHoles { get; init; }

    /// <summary>How many faces facing down past the limit were left out as printed in the first layer, wholly lower than
    /// half of <see cref="PrintLimits.FirstLayer"/> above the bed.</summary>
    public int FirstLayer { get; init; }

    /// <summary>Where the bed is: the middle of the part's footprint on it, in the model's coordinates.</summary>
    public Vector3 BedCentre { get; init; }

    /// <summary>The part's size turned for printing: across the bed's X, Y and up.</summary>
    public Vector3 Size { get; init; }

    /// <summary>Whether a flat face rests on the bed; where none does, the part stands on an edge or a point.</summary>
    public bool FlatBase => OnBed.Count > 0;

    /// <summary>The bodies whose mesh isn't closed, so their walls couldn't be measured, by item and body.</summary>
    public IReadOnlyList<(int Item, int Body)> NotClosed { get; init; } = [];

    /// <summary>Each item's check mesh's warnings from Kerf, every one (a face further off the true surface than the
    /// tolerance, points it couldn't share, faces it couldn't mesh, any other), to be said beside the checks, which
    /// measure that mesh.</summary>
    public IReadOnlyList<(int Item, SolidMesh.Meshed Mesh)> MeshWarnings { get; init; } = [];

    /// <summary>How many points were measured for thin walls, and how many of them couldn't be read (a ray leaving along a
    /// face, or never leaving).</summary>
    public (int Measured, int Unread) Samples { get; init; }

    /// <summary>The spacing the walls were measured at, in millimetres: half the wall limit, or coarser where the part was
    /// too large for <see cref="PrintGeometry.MaxSamples"/>.</summary>
    public double Spacing { get; init; }

    /// <summary>Whether the spacing had to be coarser than half the wall limit, so a thin feature narrower than it may be
    /// missed.</summary>
    public bool Coarse { get; init; }

    /// <summary>What was found on each thread's flanks (<see cref="PrintThread"/>), said as the thread's, never as a generic
    /// overhang or wall; a thread whose flanks gave nothing isn't here.</summary>
    public IReadOnlyList<PrintThread> Threads { get; init; } = [];
}

/// <summary>
/// What the checks found on one thread's flanks (the faces, not flat, lying wholly in its band: between its minor and major
/// radii, along its span): how far past the overhang limit they face down, and the thinnest a ray from one flank to another
/// of the same thread reads (its teeth). <paramref name="Thread"/> is its number among the item's threads given.
/// </summary>
public sealed record PrintThread(int Item, int Thread, IReadOnlyList<int> Faces)
{
    /// <summary>The flanks facing down past the limit, as one region (null where none does): the steepest is its figure.</summary>
    public PrintRegion? Overhang { get; init; }

    /// <summary>The thinnest its teeth read, in millimetres, where under the wall limit; else null.</summary>
    public double? Teeth { get; init; }
}

/// <summary>
/// The geometry of the print checks: overhangs against the bed and thin walls, of one shape's bodies as they will be
/// printed. Everything is measured on a mesh Kerf makes for the purpose, at <see cref="MeshTolerance"/> from the true
/// surface (Kerf 0.9.0 has no call for a wall's thickness or for the part of a face past a slope; this is built from its
/// mesher, which gives each node's exact position and the surface's own normal there).
/// </summary>
/// <remarks>
/// <para><b>Overhangs.</b> A point of the surface faces down past the limit where its outward normal n has n·d &gt;
/// sin(limit), d being the way down; its angle from vertical is asin(n·d). A face is said only where it goes past the limit
/// by more than <see cref="PrintLimits.AngleTolerance"/> somewhere, so a chamfer, a cone or a countersink at exactly the
/// limit is not. A flat face is wholly past it or not. A curved face is split where the slope crosses the limit: the slope is taken at each
/// node from the surface's own normal there, and each triangle is cut where the slope, linear between its corners, crosses
/// the limit, so a sphere's underside is the cap below the limit curve, not the whole sphere (a ball of r = 10 mm: 2πr²(1 −
/// cos 45°) = 184.03 mm², found within half a percent). Left out: the faces resting on the bed; the inside of a round hole
/// lying flat up to <see cref="PrintLimits.SmallHole"/> across. A flat face facing straight down (within the tolerance)
/// that rests on nothing is a ceiling: a <b>bridge</b> where it is held at both sides (the faces across its two furthest
/// apart sides go down from it, to material below) and no wider across its narrowest than the bridge limit, else an
/// overhang (held on one side, a ledge) or a long bridge.</para>
/// <para><b>Thin walls.</b> The thickness at a point of the surface is how far a ray goes from it, inwards along the
/// surface's normal there, before it leaves the solid: a ray method, not the largest ball that fits (truer, and far
/// dearer). It reads true across two parallel sides, as most walls are. Where the sides lean towards each other it reads
/// along the normal, a little more than the ball would (a 10° wedge 0.8% more, 30° 8%, 60° 50%), so a sharp wedge's tip
/// is found thin a little later than it truly is; near an outside edge sharper than 90° it reads the tip's true thinness,
/// which is thin. A ray that leaves along a face (within 15° of it) may only have grazed it, so it reads no more than the
/// wall: at the limit or over it, that is enough to know the wall isn't thin; under it, it isn't read, and is counted, as is
/// a ray that never leaves (cast again a thousandth of a millimetre aside first, as one through an edge between two
/// triangles can slip between them in single precision). Points are
/// measured on every triangle of the mesh, at least one each (its centroid) and otherwise on a grid of spacing h, half
/// the wall limit: a thin place is either bounded by faces of its own, whose every triangle is measured, or a slope
/// between two faces, which a grid of spacing h finds to within h. So nothing thinner than the limit falls between the
/// points. A wall is said where it reads under the limit by more than <see cref="PrintLimits.WallTolerance"/>.</para>
/// </remarks>
public static class PrintGeometry
{
    /// <summary>How far the check's mesh may stand off the true surface, in millimetres: the export's own fine figure.</summary>
    public const double MeshTolerance = 0.01;

    /// <summary>The most points measured for thin walls on one shape: past it the spacing is made coarser, and said.</summary>
    public const int MaxSamples = 4_000_000;

    /// <summary>The most triangles the check's mesh may have: past it the shape is too large to check, said.</summary>
    public const long MaxTriangles = 4_000_000;

    // A ray starts this far inside the surface, so it never meets the triangle it starts on.
    private const float Inset = 1e-3f;

    /// <summary>How near the bed, in millimetres, a flat face facing down must be to rest on it.</summary>
    public const float OnBed = 0.05f;

    /// <summary>
    /// Overhangs and thin walls of <paramref name="items"/>' bodies (each body by its number in its shape's
    /// <see cref="BodyMap"/>), printed together as placed, with <paramref name="down"/> the unit direction that goes onto
    /// the bed, in the shapes' coordinates. Throws <see cref="PrintCheckException"/> where a shape can't be meshed, and
    /// stops at <paramref name="cancellationToken"/> between Kerf's meshes and each triangle's rays.
    /// </summary>
    /// <param name="threads">Each item's threads (<see cref="Core.Values.PartValue.Threads"/>'s places), whose flanks are
    /// judged as the thread's (<see cref="PrintFound.Threads"/>), not as generic overhangs and walls; none where null.</param>
    public static PrintFound Check(IReadOnlyList<PrintItem> items, Vector3 down, PrintLimits limits, bool walls = true,
                                   IProgress<double>? progress = null, CancellationToken cancellationToken = default,
                                   IReadOnlyList<IReadOnlyList<Core.Values.ThreadPlace>>? threads = null)
    {
        var d = Vector3.Normalize(down);
        var meshes = new List<(CheckMesh Mesh, BodyMap Map, HashSet<int> Kept)>();
        var flanks = new List<Dictionary<int, int>>();
        var bands = new List<IReadOnlyList<Band>>();
        for (var i = 0; i < items.Count; i++)
        {
            var mesh = CheckMesh.Of(items[i].Shape, cancellationToken);
            meshes.Add((mesh, BodyMap.Of(items[i].Shape), items[i].Bodies.ToHashSet()));
            bands.Add([.. (threads is not null && i < threads.Count ? threads[i] : []).Select(Band.Of)]);
            flanks.Add(Flanks(mesh, items[i].Shape, bands[i]));
            cancellationToken.ThrowIfCancellationRequested();
        }

        // The bed is under the lowest point of every body checked (the most of p·d): they are printed together, as placed.
        var bed = float.MinValue;
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        var (right, back) = BedAxes(d);
        foreach (var (mesh, map, kept) in meshes)
        {
            for (var t = 0; t < mesh.TriangleCount; t++)
            {
                if (!kept.Contains(map.Of(ElementKind.Face, mesh.FaceOf[t])))
                {
                    continue;
                }

                for (var k = 0; k < 3; k++)
                {
                    var p = mesh.Point(mesh.Triangles[3 * t + k]);
                    bed = MathF.Max(bed, Vector3.Dot(p, d));
                    var turned = new Vector3(Vector3.Dot(p, right), Vector3.Dot(p, back), -Vector3.Dot(p, d));
                    min = Vector3.Min(min, turned);
                    max = Vector3.Max(max, turned);
                }
            }
        }

        if (bed == float.MinValue)
        {
            return new PrintFound([]);
        }

        var regions = new List<PrintRegion>();
        var threadsFound = new List<PrintThread>();
        var onBed = new List<(int, int)>();
        var smallHoles = 0;
        var firstLayer = 0;
        // A face is said where it goes past the limit by more than the tolerance; a curved one is then cut at the limit
        // itself, so its area is the area past the limit (a cone or a chamfer at exactly the limit is never said).
        var limit = Math.Sin((limits.Overhang + PrintLimits.AngleTolerance) * Math.PI / 180);
        var exactly = (float)Math.Sin(limits.Overhang * Math.PI / 180);
        var flat = Math.Cos(PrintLimits.AngleTolerance * Math.PI / 180);
        for (var item = 0; item < meshes.Count; item++)
        {
            var (mesh, map, kept) = meshes[item];
            var faces = items[item].Shape.Faces();
            var overhanging = new List<(int Face, double Area, double Worst, Vector3 Centre, Bounds Box, bool Whole)>();
            var flanked = new List<(int Thread, int Face, double Area, double Worst, Vector3 Centre, Bounds Box)>();
            foreach (var (face, range) in mesh.Faces)
            {
                if (!kept.Contains(map.Of(ElementKind.Face, face)) || range.Count == 0)
                {
                    continue;
                }

                var f = faces[face];
                if (flanks[item].TryGetValue(face, out var thread))
                {
                    // A thread's flank: its slope is the thread's (60 degrees from vertical upright, nearly flat lying on its
                    // side), said once for the thread in its own words (PrintChecks), never as a generic overhang.
                    var (onFlank, steepest, at, spans) = mesh.Past(range, d, exactly);
                    if (onFlank > 0 && steepest >= limit && bed - mesh.Highest(range, d) >= limits.FirstLayer / 2)
                    {
                        flanked.Add((thread, face, onFlank, Math.Asin(Math.Min(1, steepest)) * 180 / Math.PI, at, spans));
                    }

                    continue;
                }

                if (f.TryGetPlane(out _))
                {
                    var n = mesh.CornerNormal(range.First, 0);
                    var s = Vector3.Dot(n, d);
                    if (s < limit)
                    {
                        continue;
                    }

                    var (area, centre, box) = mesh.FaceArea(range);
                    if (s >= flat && bed - mesh.Deepest(range, d) <= OnBed)
                    {
                        // Facing straight down, on the bed.
                        onBed.Add((item, face));
                        continue;
                    }

                    if (bed - mesh.Highest(range, d) < limits.FirstLayer / 2)
                    {
                        // Wholly lower than half the first layer (a slicer cuts each layer at its middle): printed in the first
                        // layer, so no ceiling or overhang. Higher, the second layer prints it over air.
                        firstLayer++;
                        continue;
                    }

                    if (s >= flat)
                    {
                        // Facing straight down: a ceiling, a bridge where it is held at both sides.

                        var (held, span, pierced) = mesh.Held(range, d, limits.Nozzle, limits.WallLimit);
                        if (held)
                        {
                            regions.Add(new PrintRegion(span <= limits.Bridge ? PrintRegionKind.Bridge : PrintRegionKind.LongBridge, map.Of(ElementKind.Face, face),
                                                        [face], area, span, centre, box)
                            {
                                Item = item, WholeFaces = true,
                                // A hole through it is said only where it cuts the lines laid across into pieces held at one end
                                // at least a wall's width (two nozzle lines) long: shorter, they are the hole's own perimeter
                                // lines, laid round it, not bridge lines across it (a stepped bridging layer's top).
                                Pierced = pierced is { } piece && piece >= limits.WallLimit - PrintLimits.WallTolerance ? piece : null,
                            });
                            continue;
                        }
                    }

                    overhanging.Add((face, area, Math.Asin(Math.Min(1, s)) * 180 / Math.PI, centre, box, true));
                    continue;
                }

                // A small round hole, at any tilt: a whole bore (a cylinder face all the way round its axis, leaving no gap over 45°, and
                // hollow), up to the stated diameter. Its overhang is only its own roof, which prints as a slight droop. A
                // cove or a groove (part of a round) is no hole, and is judged as any face is.
                if (f.GeometryKind == GeometryKind.Cylinder && f.IsCircularConcave && f.Radius is { } r && 2 * r <= PrintLimits.SmallHole + 1e-9 &&
                    f.AxisOfRotation is { } bore && mesh.WholeRound(range, bore, r))
                {
                    if (mesh.MaxSlope(range, d) >= limit)
                    {
                        smallHoles++;
                    }

                    continue;
                }

                var (past, worst, middle, within) = mesh.Past(range, d, exactly);
                if (past > 0 && worst >= limit && bed - mesh.Highest(range, d) < limits.FirstLayer / 2)
                {
                    firstLayer++;
                }
                else if (past > 0 && worst >= limit)
                {
                    overhanging.Add((face, past, Math.Asin(Math.Min(1, worst)) * 180 / Math.PI, middle, within, false));
                }
            }

            // Faces past the limit that touch are one overhang: a fillet under a ledge and the ledge's underside, say.
            foreach (var group in mesh.Touching([.. overhanging.Select(o => o.Face)]))
            {
                var parts = overhanging.Where(o => group.Contains(o.Face)).ToList();
                var area = parts.Sum(p => p.Area);
                var centre = parts.Aggregate(Vector3.Zero, (c, p) => c + p.Centre * (float)p.Area) / (float)Math.Max(area, 1e-12);
                var box = parts.Aggregate(Bounds.Empty, (b, p) => b.Union(p.Box));
                regions.Add(new PrintRegion(PrintRegionKind.Overhang, map.Of(ElementKind.Face, parts[0].Face), [.. parts.Select(p => p.Face).Order()], area,
                                            parts.Max(p => p.Worst), centre, box) { Item = item, WholeFaces = parts.All(p => p.Whole) });
            }

            // Each thread's flanks: one region of the thread, whichever of them touch.
            foreach (var thread in Enumerable.Range(0, bands[item].Count))
            {
                var parts = flanked.Where(p => p.Thread == thread).ToList();
                var all = flanks[item].Where(e => e.Value == thread).Select(e => e.Key).Order().ToList();
                var area = parts.Sum(p => p.Area);
                var overhang = parts.Count == 0 ? null
                    : new PrintRegion(PrintRegionKind.Overhang, map.Of(ElementKind.Face, parts[0].Face), [.. parts.Select(p => p.Face).Order()], area, parts.Max(p => p.Worst),
                                      parts.Aggregate(Vector3.Zero, (c, p) => c + p.Centre * (float)p.Area) / (float)Math.Max(area, 1e-12),
                                      parts.Aggregate(Bounds.Empty, (b, p) => b.Union(p.Box))) { Item = item };
                threadsFound.Add(new PrintThread(item, thread, all) { Overhang = overhang });
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        // The middle of the part's footprint on the bed, back in the model's coordinates (right, back and up are square).
        var footprint = (min + max) / 2;
        var bedCentre = right * footprint.X + back * footprint.Y - d * min.Z;
        var found = new PrintFound(regions)
        {
            OnBed = onBed, SmallHoles = smallHoles, FirstLayer = firstLayer, Size = max - min, BedCentre = bedCentre, Threads = threadsFound,
            MeshWarnings = [.. meshes.Select((m, i) => (Item: i, m.Mesh.Taken)).Where(m => m.Taken.Warnings.Count > 0)],
        };
        return walls ? Walls(meshes, [.. items.Select(i => i.Shape)], limits, found, bed, d, progress, cancellationToken, bands) : found;
    }

    /// <summary>How far, in millimetres, a thread's flank may lie outside its band and still be its: a hair past the mesh's
    /// tolerance, for the plain bore's hair under the minor radius (C22's notes).</summary>
    private const float ThreadBand = 0.05f;

    // Where a thread is: the shell between its minor and major radii (a hair either way), along its whole form and two
    // pitches past either end, for its run-out, its mouth, a bolt's chamfered start and the turns that end there.
    private readonly record struct Band(Vector3 Origin, Vector3 Axis, float Low, float High, float From, float To, float Pitch)
    {
        public static Band Of(Core.Values.ThreadPlace p) => new(
            new Vector3((float)p.Origin.X, (float)p.Origin.Y, (float)p.Origin.Z),
            Vector3.Normalize(new Vector3((float)p.Axis.X, (float)p.Axis.Y, (float)p.Axis.Z)),
            (float)p.Minor - ThreadBand, (float)p.Major + ThreadBand,
            (float)(Math.Min(p.From, p.To) - 2 * p.Pitch), (float)(Math.Max(p.From, p.To) + 2 * p.Pitch), (float)p.Pitch);

        public bool Holds(Vector3 point) => Within(point, 0);

        // Where a ray from a tooth may leave and still have read the tooth: in the band, or up to half a pitch past either
        // radius, through what cuts a turn off at the thread's end (a hole's mouth a hair wider than its thread or its lead-in
        // chamfer, a bolt's chamfered start). A wall between a thread and the part's side that thin is said by the thread's
        // own node (swarf.thread-wall, under 1 mm), not here.
        public bool Ends(Vector3 point) => Within(point, Pitch / 2);

        private bool Within(Vector3 point, float past)
        {
            var q = point - Origin;
            var along = Vector3.Dot(q, Axis);
            var off = (q - Axis * along).Length();
            return off >= Low - past && off <= High + past && along >= From && along <= To;
        }
    }

    // The faces of a shape that are a thread's flanks, by face number, each with the number of its thread: not flat, and
    // every point of its mesh in the thread's band. A flat face there (a mouth's floor) stays any face's, judged as a
    // ceiling or a bridge.
    private static Dictionary<int, int> Flanks(CheckMesh mesh, ModelShape shape, IReadOnlyList<Band> bands)
    {
        var found = new Dictionary<int, int>();
        if (bands.Count == 0)
        {
            return found;
        }

        var faces = shape.Faces();
        foreach (var (face, range) in mesh.Faces)
        {
            if (range.Count == 0 || faces[face].TryGetPlane(out _))
            {
                continue;
            }

            for (var k = 0; k < bands.Count; k++)
            {
                var inside = true;
                for (var v = 3 * range.First; v < 3 * (range.First + range.Count) && inside; v++)
                {
                    inside = bands[k].Holds(mesh.Point(mesh.Triangles[v]));
                }

                if (inside)
                {
                    found[face] = k;
                    break;
                }
            }
        }

        return found;
    }

    /// <summary>The bed's own X and Y for a way down (<see cref="PrintTurn.BedAxes"/>).</summary>
    public static (Vector3 Right, Vector3 Back) BedAxes(Vector3 down) => PrintTurn.BedAxes(down);

    /// <summary>The turn that puts a part the way up it prints (<see cref="PrintTurn.Turning"/>).</summary>
    public static Quaternion Turning(Vector3 down) => PrintTurn.Turning(down);

    /// <summary>The same turn for Kerf (<see cref="PrintTurn.TurningExactly"/>).</summary>
    public static (Kerf.Geometry.Vector3D Axis, double Degrees)? TurningExactly((double X, double Y, double Z) down) => PrintTurn.TurningExactly(down);

    // Thin walls: rays inwards from points on every triangle of each closed body, grouped into regions.
    private static PrintFound Walls(List<(CheckMesh Mesh, BodyMap Map, HashSet<int> Kept)> meshes, List<ModelShape> shapes, PrintLimits limits,
                                    PrintFound found, float bed, Vector3 d, IProgress<double>? progress, CancellationToken cancellationToken,
                                    List<IReadOnlyList<Band>> bands)
    {
        // A thread's teeth: a ray from a point in a thread's band that leaves within it reads a tooth (a turn's, or one cut
        // off at the thread's end by a mouth or a chamfer), said as the thread's (PrintChecks), never as a thin wall; the
        // thinnest, by item and thread. What lies in the band between a thread's radii is its teeth; a wall between a thread
        // and the part's side leaves the band, so stays a wall.
        var teeth = new Dictionary<(int Item, int Thread), float>();
        var wall = limits.WallLimit;
        var (area, triangleCount) = (0.0, 0);
        foreach (var (mesh, map, kept) in meshes)
        {
            for (var t = 0; t < mesh.TriangleCount; t++)
            {
                if (kept.Contains(map.Of(ElementKind.Face, mesh.FaceOf[t])))
                {
                    area += mesh.TriangleArea(t);
                    triangleCount++;
                }
            }
        }

        // Half the limit apart, or as fine as the ceiling allows: the grid alone, before each triangle's own point.
        var spacing = wall / 2;
        var coarse = false;
        if (area / (spacing * spacing) + triangleCount > MaxSamples)
        {
            spacing = Math.Sqrt(area / Math.Max(1, MaxSamples - triangleCount));
            coarse = true;
        }

        var h = (float)spacing;
        var thin = new List<(Vector3 At, Vector3 Exit, float Thickness, int Item, int Face, float Area, int Body)>();
        // Sharp edges by the part's own topology, each one finding: an edge between two faces meeting at less than 60°
        // in the material, or a point where its faces close in at less than 87° (a cone's tip), away from the bed.
        var sharp = new Dictionary<(int Item, int Key, int Other), (List<Vector3> Points, int Face, int Body)>();
        var edgesOf = new List<EdgeIndex>();
        for (var item = 0; item < meshes.Count; item++)
        {
            var (mesh, map, kept) = meshes[item];
            var index = mesh.Edges(shapes[item]);
            edgesOf.Add(index);
            foreach (var (face, other, a, b) in index.Sharp)
            {
                if (!kept.Contains(map.Of(ElementKind.Face, face)) || bed - Vector3.Dot(a, d) <= wall && bed - Vector3.Dot(b, d) <= wall)
                {
                    continue;
                }

                var key = (item, Math.Min(face, other), Math.Max(face, other));
                if (!sharp.TryGetValue(key, out var found2))
                {
                    sharp[key] = found2 = ([], face, map.Of(ElementKind.Face, face));
                }

                found2.Points.Add((a + b) / 2);
            }

            foreach (var (face, at) in index.Tips)
            {
                if (kept.Contains(map.Of(ElementKind.Face, face)) && bed - Vector3.Dot(at, d) > wall)
                {
                    sharp.TryAdd((item, face, -1 - sharp.Count), ([at], face, map.Of(ElementKind.Face, face)));
                }
            }
        }

        var (measured, unread, reported) = (0, 0, 0);
        var notClosed = new List<(int, int)>();
        var total = Math.Max(1, (int)(area / (spacing * spacing)) + triangleCount);
        for (var item = 0; item < meshes.Count; item++)
        {
            var (mesh, map, kept) = meshes[item];
            foreach (var body in kept.Order())
            {
                var triangles = Enumerable.Range(0, mesh.TriangleCount).Where(t => map.Of(ElementKind.Face, mesh.FaceOf[t]) == body).ToArray();
                if (triangles.Length == 0)
                {
                    continue;
                }

                if (mesh.OpenEdges(triangles) > 0)
                {
                    notClosed.Add((item, body));
                    continue;
                }

                var indices = new uint[triangles.Length * 3];
                for (var i = 0; i < triangles.Length; i++)
                {
                    for (var k = 0; k < 3; k++)
                    {
                        indices[3 * i + k] = (uint)mesh.Triangles[3 * triangles[i] + k];
                    }
                }

                var tree = new TriangleTree(mesh.Positions, 3, indices);
                foreach (var t in triangles)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var points = mesh.Samples(t, h);
                    var share = (float)(mesh.TriangleArea(t) / Math.Max(1, points.Count));
                    foreach (var (at, normal) in points)
                    {
                        measured++;
                        var direction = -normal;
                        if (!Cast(tree, at - normal * Inset, direction, out var hit, out var distance))
                        {
                            unread++;
                            continue;
                        }

                        var (a, b, c) = tree.Corners(hit);
                        var exit = Vector3.Cross(b - a, c - a);
                        var length = exit.Length();
                        var thickness = distance + Inset;
                        // Leaving along a face (within 15° of it), or through one facing the wrong way: a ray that only
                        // grazes may have gone on, so its reading is at most the wall's. At the limit or over it, the wall
                        // is no thinner than that, which is all the check asks; under it, it is not a reading.
                        // Where the ray leaves by a face that meets its own at an edge (or by its own face, round a tip),
                        // and the point is within the limit of that edge or tip, the thin material is an edge's, not a
                        // wall's: said by the edge, once (above), whatever the angle; anything else under the limit is a
                        // wall, whatever the angle between its sides (a rib with a flat top: its sides share no edge).
                        var from = mesh.FaceOf[t];
                        var exitFace = mesh.FaceOf[triangles[hit]];
                        var atEdge = edgesOf[item].Near(from, exitFace, at, (float)wall);
                        if (length <= 0 || Vector3.Dot(exit / length, direction) < 0.2588f)
                        {
                            if (!atEdge && (length <= 0 || Vector3.Dot(exit / length, direction) <= 0 || thickness < wall))
                            {
                                unread++;
                            }

                            continue;
                        }

                        var leaves = at + direction * distance;
                        if (thickness < wall - PrintLimits.WallTolerance && Enumerable.Range(0, bands[item].Count).FirstOrDefault(k => bands[item][k].Holds(at) &&
                                bands[item][k].Ends(leaves), -1) is var thread and >= 0)
                        {
                            teeth[(item, thread)] = teeth.TryGetValue((item, thread), out var was) ? MathF.Min(was, thickness) : thickness;
                        }
                        else if (thickness < wall - PrintLimits.WallTolerance && !atEdge)
                        {
                            thin.Add((at, at + direction * distance, thickness, item, from, share, body));
                        }
                    }

                    if (measured >= reported + 4096)
                    {
                        reported = measured;
                        progress?.Report(Math.Min(1, measured / (double)total));
                    }
                }
            }
        }

        // One thin place is one finding: points measured thin within two spacings of each other, and each
        // point with where its ray left, so the wall's two sides (and a web between two holes) are one region. Its area is
        // one side's: half the surface measured thin, which counts both.
        var regions = new List<PrintRegion>(found.Regions);
        var linked = new List<Vector3>(thin.Count * 2);
        var linkedItems = new List<int>(thin.Count * 2);
        foreach (var p in thin)
        {
            linked.Add(p.At);
            linkedItems.Add(p.Item);
        }

        foreach (var p in thin)
        {
            linked.Add(p.Exit);
            linkedItems.Add(p.Item);
        }

        foreach (var group in Clusters(linked, linkedItems, 2f * h, pairs: thin.Count))
        {
            var members = group.Where(i => i < thin.Count).Select(i => thin[i]).ToList();
            if (members.Count == 0)
            {
                continue;
            }

            var regionArea = members.Sum(m => (double)m.Area) / 2;
            var box = members.Aggregate(Bounds.Empty, (bx, m) => bx.Including(m.At));
            var centre = members.Aggregate(Vector3.Zero, (c, m) => c + m.At) / members.Count;
            var points = members.GroupBy(m => m.Face).ToDictionary(g => g.Key, g => (IReadOnlyList<Vector3>)[.. g.Select(m => m.At)]);
            // Measured up and down everywhere, it is a flat skin: printed as layers, its thinness no wall's.
            var flat = members.All(m => Math.Abs(Vector3.Dot(Vector3.Normalize(m.Exit - m.At), d)) >= 0.9659f);
            regions.Add(new PrintRegion(PrintRegionKind.ThinWall, members[0].Body, [.. points.Keys.Order()], regionArea, members.Min(m => m.Thickness), centre, box)
            {
                Item = members[0].Item, Points = points, Flat = flat,
            });
        }

        // Sharp edges, each a region of its own kind, said once together and quietly.
        foreach (var ((item, _, _), (points, face, body)) in sharp)
        {
            var box = points.Aggregate(Bounds.Empty, (bx, q) => bx.Including(q));
            regions.Add(new PrintRegion(PrintRegionKind.SharpEdge, body, [face], 0, 0, points.Aggregate(Vector3.Zero, (c, q) => c + q) / points.Count, box)
            {
                Item = item, Points = new Dictionary<int, IReadOnlyList<Vector3>> { [face] = points },
            });
        }

        progress?.Report(1);
        var threads = found.Threads.Select(t => teeth.TryGetValue((t.Item, t.Thread), out var tooth) ? t with { Teeth = tooth } : t).ToList();
        return found with { Regions = regions, NotClosed = notClosed, Samples = (measured, unread), Spacing = spacing, Coarse = coarse, Threads = threads };
    }

    // A ray's nearest hit; where it passes exactly through an edge or a corner between two triangles, single precision can
    // miss both, so it is cast again from a hair aside (a thousandth of a millimetre, far under anything measured).
    private static bool Cast(TriangleTree tree, Vector3 origin, Vector3 direction, out int hit, out float distance)
    {
        if (tree.Nearest(new Ray(origin, direction), out hit, out distance))
        {
            return true;
        }

        var aside = Vector3.Normalize(MathF.Abs(direction.X) < 0.9f ? Vector3.Cross(direction, Vector3.UnitX) : Vector3.Cross(direction, Vector3.UnitY));
        var other = Vector3.Cross(direction, aside);
        foreach (var shift in new[] { aside, other, -aside - other })
        {
            if (tree.Nearest(new Ray(origin + shift * 1e-3f, direction), out hit, out distance))
            {
                return true;
            }
        }

        return false;
    }

    // Groups of points, each point within reach of another in its group: a grid of cells the reach across, and a union of
    // each point with those in its own and the neighbouring cells.
    // With pairs: the first pairs points each joined to the one pairs after it (a point and where its ray left).
    private static List<List<int>> Clusters(List<Vector3> points, List<int> items, float reach, int pairs = 0)
    {
        var parent = Enumerable.Range(0, points.Count).ToArray();
        int Root(int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }

            return i;
        }

        var cells = new Dictionary<(int, int, int), List<int>>();
        (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X / reach), (int)MathF.Floor(p.Y / reach), (int)MathF.Floor(p.Z / reach));
        for (var i = 0; i < points.Count; i++)
        {
            var c = Cell(points[i]);
            (cells.TryGetValue(c, out var list) ? list : cells[c] = []).Add(i);
        }

        var reach2 = reach * reach;
        for (var i = 0; i < pairs; i++)
        {
            parent[Root(i + pairs)] = Root(i);
        }

        for (var i = 0; i < points.Count; i++)
        {
            var (cx, cy, cz) = Cell(points[i]);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dz = -1; dz <= 1; dz++)
                    {
                        if (!cells.TryGetValue((cx + dx, cy + dy, cz + dz), out var near))
                        {
                            continue;
                        }

                        foreach (var j in near)
                        {
                            if (j > i && items[i] == items[j] && Vector3.DistanceSquared(points[i], points[j]) <= reach2)
                            {
                                parent[Root(j)] = Root(i);
                            }
                        }
                    }
                }
            }
        }

        // In the order of each group's first point, which is the mesh's order: the same every time.
        return [.. Enumerable.Range(0, points.Count).GroupBy(Root).Select(g => g.ToList())];
    }
}

/// <summary>A mesh's edges between faces (each face's, with the face across), its sharp edges and its tips.</summary>
internal sealed record EdgeIndex(
    Dictionary<int, List<(Vector3 A, Vector3 B, int Other)>> Segments,
    List<(int Face, int Other, Vector3 A, Vector3 B)> Sharp,
    List<(int Face, Vector3 At)> Tips,
    Dictionary<int, List<Vector3>> Corners)
{
    /// <summary>
    /// Whether a point on <paramref name="face"/>, whose ray left by <paramref name="exit"/>, lies within
    /// <paramref name="reach"/> of an edge the two faces share, or (leaving by its own face) of one of its edges or corners:
    /// then the thin material is an edge's or a tip's, not a wall's.
    /// </summary>
    public bool Near(int face, int exit, Vector3 at, float reach)
    {
        if (Segments.TryGetValue(face, out var segments) &&
            segments.Any(s => (exit == face || s.Other == exit) && Distance(at, s.A, s.B) <= reach))
        {
            return true;
        }

        if (!Corners.TryGetValue(face, out var corners))
        {
            return false;
        }

        // Leaving by its own face round a tip, or by a face it meets only at a corner (three or more faces closing in
        // there, as a chamfer cuts a thread's tooth off where it meets the end).
        var across = exit == face ? corners : Corners.TryGetValue(exit, out var theirs) ? [.. corners.Where(c => theirs.Any(o => Vector3.Distance(o, c) <= 1e-5f))] : [];
        return across.Any(c => Vector3.Distance(c, at) <= reach);
    }

    private static float Distance(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var t = ab.LengthSquared() > 0 ? Math.Clamp(Vector3.Dot(p - a, ab) / ab.LengthSquared(), 0, 1) : 0;
        return Vector3.Distance(p, a + ab * t);
    }
}

/// <summary>Why the print checks couldn't be run on a shape, in Swarf's words, with a code.</summary>
public sealed class PrintCheckException(string message, string code) : Exception(message)
{
    /// <summary>Swarf's own words for why, never Kerf's.</summary>
    public string Said => Message;

    public string Code { get; } = code;
}

/// <summary>
/// A shape's mesh for the print checks: Kerf's mesher at <see cref="PrintGeometry.MeshTolerance"/> and 15°, made as every
/// welded mesh of a solid is (<see cref="SolidMesh"/>), its points made one where faces share them (so faces that touch can be found, and a body's mesh checked closed), with the
/// surface's own normal at every corner of every triangle, and each triangle's face.
/// </summary>
internal sealed class CheckMesh
{
    public float[] Positions { get; private init; } = [];
    public int[] Triangles { get; private init; } = [];
    public int[] FaceOf { get; private init; } = [];
    private float[] _normals = []; // three a corner, nine a triangle

    /// <summary>Each face's run of triangles, by the face's number.</summary>
    public IReadOnlyList<(int Face, (int First, int Count) Range)> Faces { get; private init; } = [];

    public int TriangleCount => Triangles.Length / 3;

    /// <summary>Kerf's warning that some of the faces may be meshed further off the true surface than
    /// <see cref="PrintGeometry.MeshTolerance"/>, if it gave one.</summary>
    public SolidMesh.Meshed Taken { get; private init; } = null!;

    public static CheckMesh Of(ModelShape shape, CancellationToken cancellationToken)
    {
        var options = new MeshOptions
        {
            LinearDeflection = PrintGeometry.MeshTolerance, AngularDeflection = Angle.FromRadians(15 * Math.PI / 180), IsRelative = false, Parallel = true,
            MaxTriangles = PrintGeometry.MaxTriangles,
        };
        // As drawn, and moved by its placement, as the export's mesh is (SolidMesh): a part turned and moved is closed
        // wherever it is as drawn.
        var taken = SolidMesh.Of(shape.Shape, options, normals: true, cancellationToken: cancellationToken);
        var meshed = taken.Result;
        if (!meshed.TryGetValue(out var mesh))
        {
            throw meshed.Diagnostics.Any(d => d.IsError && d.Code == MeshDiagnostics.TooLarge)
                ? new PrintCheckException($"The part is too large to check: its mesh for the checks would pass {PrintGeometry.MaxTriangles:N0} triangles.", "swarf.print-too-large")
                : new PrintCheckException("Kerf couldn't mesh the part, so it couldn't be checked.", "swarf.print-not-meshed");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var faceOf = new int[mesh.TriangleCount];
        var runs = new List<(int, (int, int))>(mesh.Faces.Count);
        for (var f = 0; f < mesh.Faces.Count; f++)
        {
            var (first, count) = mesh.Faces[f];
            Array.Fill(faceOf, f, first, count);
            runs.Add((f, (first, count)));
        }

        // Kerf's warnings of the mesh, every one, kept with it: the checks measure this mesh, so they are said beside them.
        return new CheckMesh { Positions = mesh.Positions, Triangles = mesh.Triangles, FaceOf = faceOf, _normals = mesh.Normals, Faces = runs, Taken = taken };
    }

    public Vector3 Point(int vertex) => new(Positions[3 * vertex], Positions[3 * vertex + 1], Positions[3 * vertex + 2]);

    public Vector3 CornerNormal(int triangle, int corner) =>
        new(_normals[9 * triangle + 3 * corner], _normals[9 * triangle + 3 * corner + 1], _normals[9 * triangle + 3 * corner + 2]);

    public (Vector3 A, Vector3 B, Vector3 C) Corners(int t) => (Point(Triangles[3 * t]), Point(Triangles[3 * t + 1]), Point(Triangles[3 * t + 2]));

    public double TriangleArea(int t)
    {
        var (a, b, c) = Corners(t);
        return Vector3.Cross(b - a, c - a).Length() / 2;
    }

    /// <summary>A face's area, its centre (by area) and its bounds.</summary>
    // The centre is summed in double precision, as the area is: a face of many thousand triangles summed in single precision
    // loses the small ones' share. (The centres once read X as garbage after Check had run a while; that was .NET 10's
    // on-stack replacement on arm64, not this sum, and every program now compiles methods with loops optimised from the
    // start: C4, 23 November 2026.)
    public (double Area, Vector3 Centre, Bounds Box) FaceArea((int First, int Count) range)
    {
        double area = 0, x = 0, y = 0, z = 0;
        var box = Bounds.Empty;
        for (var t = range.First; t < range.First + range.Count; t++)
        {
            var (a, b, c) = Corners(t);
            var ta = TriangleArea(t);
            var middle = (a + b + c) / 3;
            area += ta;
            (x, y, z) = (x + middle.X * ta, y + middle.Y * ta, z + middle.Z * ta);
            box = box.Including(a).Including(b).Including(c);
        }

        return (area, area > 0 ? new Vector3((float)(x / area), (float)(y / area), (float)(z / area)) : Vector3.Zero, box);
    }

    /// <summary>How far down a face reaches: the most of p·d over its points, the way down being <paramref name="d"/>. The
    /// bed is at the most of p·d over the whole part.</summary>
    public float Deepest((int First, int Count) range, Vector3 d)
    {
        var most = float.MinValue;
        for (var t = range.First; t < range.First + range.Count; t++)
        {
            var (a, b, c) = Corners(t);
            most = MathF.Max(most, MathF.Max(Vector3.Dot(a, d), MathF.Max(Vector3.Dot(b, d), Vector3.Dot(c, d))));
        }

        return most;
    }

    /// <summary>The highest of a face's points, as the least along <paramref name="d"/>, the way down.</summary>
    public float Highest((int First, int Count) range, Vector3 d)
    {
        var least = float.MaxValue;
        for (var t = range.First; t < range.First + range.Count; t++)
        {
            var (a, b, c) = Corners(t);
            least = MathF.Min(least, MathF.Min(Vector3.Dot(a, d), MathF.Min(Vector3.Dot(b, d), Vector3.Dot(c, d))));
        }

        return least;
    }

    /// <summary>Whether a cylindrical face goes all the way round its axis: its points, seen along the axis, leave no gap
    /// of more than 45° (a mesh at 15° leaves none over 15° on a whole bore); a cove, a groove or a half round leaves one.</summary>
    public bool WholeRound((int First, int Count) range, Axis3D axis, double radius)
    {
        var o = new Vector3((float)axis.Origin.X, (float)axis.Origin.Y, (float)axis.Origin.Z);
        var a = Vector3.Normalize(new Vector3((float)axis.Direction.X, (float)axis.Direction.Y, (float)axis.Direction.Z));
        var u = Vector3.Normalize(MathF.Abs(a.X) < 0.9f ? Vector3.Cross(a, Vector3.UnitX) : Vector3.Cross(a, Vector3.UnitY));
        var v = Vector3.Cross(a, u);
        var angles = new List<double>();
        for (var t = range.First; t < range.First + range.Count; t++)
        {
            for (var k = 0; k < 3; k++)
            {
                var p = Point(Triangles[3 * t + k]) - o;
                angles.Add(Math.Atan2(Vector3.Dot(p, v), Vector3.Dot(p, u)));
            }
        }

        if (LargestGap(angles) >= Math.PI / 4)
        {
            return false;
        }

        // Whole all along, not only somewhere: across the face at stations along its axis (one a millimetre, at most 64),
        // the triangles crossing each must go round it, leaving no gap over 45°. A bore through two posts, open as a
        // half round between them, is no small hole: judged as any face is, all of it (its roof in the posts with it).
        var heights = new List<(double Low, double High, int T)>();
        for (var t = range.First; t < range.First + range.Count; t++)
        {
            var (pa, pb, pc) = Corners(t);
            var (ha, hb, hc) = (Vector3.Dot(pa - o, a), Vector3.Dot(pb - o, a), Vector3.Dot(pc - o, a));
            heights.Add((Math.Min(ha, Math.Min(hb, hc)), Math.Max(ha, Math.Max(hb, hc)), t));
        }

        var (low, high) = (heights.Min(h => h.Low), heights.Max(h => h.High));
        // A diameter in from each end: a bore leaving a face at a tilt has its ends cut slant, part round there.
        var (first, last) = (low + 2 * radius, high - 2 * radius);
        var stations = last > first ? Math.Clamp((int)Math.Ceiling(last - first), 1, 64) : 0;
        for (var k = 0; k < stations; k++)
        {
            var at = first + (k + 0.5) * (last - first) / stations;
            var covered = new List<(double From, double To)>();
            foreach (var (lo, hi, t) in heights)
            {
                if (lo > at || hi < at)
                {
                    continue;
                }

                var (pa, pb, pc) = Corners(t);
                var own = new List<double> { Angle(pa), Angle(pb), Angle(pc) };
                own.Sort();
                // The triangle spans the arc that leaves out the largest gap between its corners.
                var gaps = new[] { (own[1] - own[0], 1), (own[2] - own[1], 2), (2 * Math.PI - (own[2] - own[0]), 0) };
                var (_, after) = gaps.MaxBy(g => g.Item1);
                var from = own[after];
                var span = 2 * Math.PI - gaps.Max(g => g.Item1);
                covered.Add((from, from + span));
            }

            if (covered.Count == 0 || Uncovered(covered) >= Math.PI / 4)
            {
                return false;
            }
        }

        return true;

        double Angle(Vector3 q) => Math.Atan2(Vector3.Dot(q - o, v), Vector3.Dot(q - o, u));
    }

    private static double LargestGap(List<double> angles)
    {
        angles.Sort();
        var gap = 2 * Math.PI - (angles[^1] - angles[0]);
        for (var i = 1; i < angles.Count; i++)
        {
            gap = Math.Max(gap, angles[i] - angles[i - 1]);
        }

        return gap;
    }

    // The largest stretch of the circle no arc covers.
    private static double Uncovered(List<(double From, double To)> arcs)
    {
        var points = new List<double>();
        foreach (var (from, to) in arcs)
        {
            for (var x = from; x <= to + 1e-12; x += Math.PI / 90)
            {
                points.Add(Math.IEEERemainder(Math.Min(x, to), 2 * Math.PI));
            }

            points.Add(Math.IEEERemainder(to, 2 * Math.PI));
        }

        return LargestGap(points);
    }

    /// <summary>The steepest a face's surface faces down anywhere, as n·d at its nodes.</summary>
    public float MaxSlope((int First, int Count) range, Vector3 d)
    {
        var most = float.MinValue;
        for (var t = range.First; t < range.First + range.Count; t++)
        {
            for (var k = 0; k < 3; k++)
            {
                most = MathF.Max(most, Vector3.Dot(CornerNormal(t, k), d));
            }
        }

        return most;
    }

    /// <summary>
    /// The part of a curved face past the limit: each triangle cut where n·d, linear between its corners' surface normals,
    /// crosses <paramref name="limit"/>; the area kept, the steepest n·d at a node within it, its centre and bounds.
    /// </summary>
    public (double Area, float Worst, Vector3 Centre, Bounds Box) Past((int First, int Count) range, Vector3 d, float limit)
    {
        var (area, worst, centre, box) = (0.0, float.MinValue, Vector3.Zero, Bounds.Empty);
        Span<Vector3> kept = stackalloc Vector3[4];
        for (var t = range.First; t < range.First + range.Count; t++)
        {
            var (a, b, c) = Corners(t);
            var s = (Vector3.Dot(CornerNormal(t, 0), d) - limit, Vector3.Dot(CornerNormal(t, 1), d) - limit, Vector3.Dot(CornerNormal(t, 2), d) - limit);
            var count = Clip(a, b, c, s.Item1, s.Item2, s.Item3, kept);
            if (count < 3)
            {
                continue;
            }

            for (var i = 1; i + 1 < count; i++)
            {
                var piece = Vector3.Cross(kept[i] - kept[0], kept[i + 1] - kept[0]).Length() / 2;
                area += piece;
                centre += (kept[0] + kept[i] + kept[i + 1]) / 3 * piece;
            }

            for (var i = 0; i < count; i++)
            {
                box = box.Including(kept[i]);
            }

            worst = MathF.Max(worst, MathF.Max(s.Item1, MathF.Max(s.Item2, s.Item3)) + limit);
        }

        return (area, worst, area > 0 ? centre / (float)area : centre, box);
    }

    /// <summary>The part of triangle abc where the linear function with values sa, sb, sc at its corners is above 0: up to
    /// four corners, in order. Shared with the view, which cuts its own triangles by the same rule.</summary>
    public static int Clip(Vector3 a, Vector3 b, Vector3 c, float sa, float sb, float sc, Span<Vector3> kept)
    {
        Span<Vector3> p = [a, b, c];
        Span<float> s = [sa, sb, sc];
        var n = 0;
        for (var i = 0; i < 3; i++)
        {
            var j = (i + 1) % 3;
            if (s[i] > 0)
            {
                kept[n++] = p[i];
            }

            if ((s[i] > 0) != (s[j] > 0))
            {
                var u = s[i] / (s[i] - s[j]);
                kept[n++] = p[i] + (p[j] - p[i]) * u;
            }
        }

        return n;
    }

    /// <summary>
    /// Whether a flat ceiling is held at both sides, and its span. Held along an edge of its outline where the face across
    /// that edge goes down from it, to material below. Across each of its outline's hull's widths (the directions square to
    /// the hull's sides), it is held at both sides where held edges lie within a quarter of that width of each side; its
    /// span is the narrowest such width, the way a bridge is printed across. Failing that, it is held at both sides where,
    /// in some direction (every 5°), every line a slicer could lay across it ends on a held edge at both ends (24 lines
    /// evenly across it), as a triangle held on two sides that meet is, printed along the third; its span is then the
    /// longest such line, in the direction where that is shortest. (*Added* with nut traps, 23 November 2026: a stepped
    /// bridging layer's piece, held on the hexagon's two sides, read as an overhang.) Where neither, it is a ledge or a
    /// roof over nothing, and its span is its hull's least width.
    /// <para>
    /// <b>Pierced</b>, where a loop of its outline has no held edge at all and isn't its outside (a hole going on up through
    /// the ceiling, as over a counterbore or a nut trap's pocket printed upside down): the longest piece, held at one end
    /// only, that the hole cuts the lines laid across the ceiling into, in the way its span is measured (<see cref="Pieces"/>).
    /// Null where it has no such hole, or is no bridge. <paramref name="nozzle"/> and <paramref name="wall"/> are the
    /// printer's line and its thinnest wall, which decide what a hole cuts and what a held side holds.
    /// </para>
    /// </summary>
    public (bool Held, double Span, double? Pierced) Held((int First, int Count) range, Vector3 d, double nozzle, double wall)
    {
        // The face's own edges seen once are its outline; the triangle across each, in another face, is beside it.
        var mine = new Dictionary<(int, int), int>();
        for (var t = range.First; t < range.First + range.Count; t++)
        {
            for (var k = 0; k < 3; k++)
            {
                mine[(Triangles[3 * t + k], Triangles[3 * t + (k + 1) % 3])] = t;
            }
        }

        var outline = mine.Keys.Where(e => !mine.ContainsKey((e.Item2, e.Item1))).ToList();
        if (outline.Count == 0)
        {
            return (false, 0, null);
        }

        // The plane's own axes, to measure across it.
        var u = Vector3.Normalize(MathF.Abs(d.X) < 0.9f ? Vector3.Cross(d, Vector3.UnitX) : Vector3.Cross(d, Vector3.UnitY));
        var v = Vector3.Cross(d, u);
        Vector2 Flat(Vector3 p) => new(Vector3.Dot(p, u), Vector3.Dot(p, v));
        var points = outline.SelectMany(e => new[] { Point(e.Item1), Point(e.Item2) }).Select(Flat).ToList();
        var widths = Widths(points);
        if (widths.Count == 0)
        {
            return (false, 0, null);
        }

        // Each outline edge, and whether it is held from below.
        var beside = Beside();
        var isHeld = new Dictionary<(int, int), bool>();
        var held = new List<Vector2>();
        foreach (var e in outline)
        {
            isHeld[e] = false;
            if (!beside.TryGetValue((e.Item2, e.Item1), out var other))
            {
                continue;
            }

            var (a, b) = (Point(e.Item1), Point(e.Item2));
            var (oa, ob, oc) = Corners(other);
            // The neighbour goes down from the edge where its far corner is further along d (lower) than the edge.
            var edgeHeight = Vector3.Dot((a + b) / 2, d);
            var far = MathF.Max(Vector3.Dot(oa, d), MathF.Max(Vector3.Dot(ob, d), Vector3.Dot(oc, d)));
            if (far > edgeHeight + 1e-4f)
            {
                held.Add(Flat((a + b) / 2));
                isHeld[e] = true;
            }
        }

        var holes = Holes(outline, isHeld, Flat);
        var holeEdges = holes.SelectMany(h => h.Edges).ToHashSet();
        var segments = outline.Select(e => (A: Flat(Point(e.Item1)), B: Flat(Point(e.Item2)), Held: isHeld[e], Hole: holeEdges.Contains(e))).ToList();
        var allHoles = holes.Select(h => h.Points).ToList();
        foreach (var (width, across) in widths)
        {
            var along = points.Select(p => Vector2.Dot(p, across)).ToList();
            var (low, high) = (along.Min(), along.Max());
            if (held.Any(h => Vector2.Dot(h, across) - low <= width / 4) && held.Any(h => high - Vector2.Dot(h, across) <= width / 4))
            {
                return (true, width, holes.Count > 0 ? Pieces(segments, allHoles, across, nozzle, wall) : null);
            }
        }

        // Lines laid across it in some direction, each ending on a held edge at both ends.
        double? best = null;
        var bestDir = Vector2.UnitX;
        for (var degrees = 0; degrees < 180; degrees += 5)
        {
            var angle = degrees * Math.PI / 180;
            var dir = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
            var normal = new Vector2(-dir.Y, dir.X);
            var offsets = points.Select(p => Vector2.Dot(p, normal)).ToList();
            var (lo, hi) = (offsets.Min(), offsets.Max());
            if (hi - lo < 1e-6f)
            {
                continue;
            }

            var longest = 0.0;
            var all = true;
            for (var k = 1; k < 24 && all; k++)
            {
                var o = lo + (hi - lo) * k / 24;
                var crossings = new List<(float At, bool Held)>();
                foreach (var (a, b, h, _) in segments)
                {
                    var (sa, sb) = (Vector2.Dot(a, normal) - o, Vector2.Dot(b, normal) - o);
                    if (sa < 0 != sb < 0)
                    {
                        var t = sa / (sa - sb);
                        crossings.Add((Vector2.Dot(a + (b - a) * t, dir), h));
                    }
                }

                crossings.Sort((p, q) => p.At.CompareTo(q.At));
                if (crossings.Count < 2 || crossings.Count % 2 != 0)
                {
                    all = false;
                    break;
                }

                for (var c = 0; c + 1 < crossings.Count; c += 2)
                {
                    all &= crossings[c].Held && crossings[c + 1].Held;
                    longest = Math.Max(longest, crossings[c + 1].At - crossings[c].At);
                }
            }

            if (all && (best is null || longest < best))
            {
                best = longest;
                bestDir = dir;
            }
        }

        return best is { } span ? (true, span, holes.Count > 0 ? Pieces(segments, allHoles, bestDir, nozzle, wall) : null) : (false, widths[0].Width, null);
    }

    /// <summary>
    /// The longest piece the holes cut the lines laid across a ceiling into, held at one end only (the nut traps' second
    /// review, 23 November 2026, which found one line through each hole's middle took its shortest pieces, not its longest).
    /// Lines are laid along the direction the bridge's lines run, a tenth of a nozzle line apart across each hole's whole
    /// width (up to 2,000). On each line a hole cuts it only where its chord is at least a nozzle line: a narrower one is
    /// bridged over, as a slicer lays a line across it. A piece then counts where one end is held and the other a hole's
    /// edge, and at least a
    /// nozzle line of it lies more than a wall's width (two nozzle lines) from every held edge, as nearer, the lines laid
    /// along that edge hold it (a stepped layer's square round the hole: its corners' pieces lie along its held sides).
    /// Null where none counts.
    /// </summary>
    private static double? Pieces(List<(Vector2 A, Vector2 B, bool Held, bool Hole)> segments, List<List<Vector2>> holes, Vector2 dir, double nozzle, double wall)
    {
        var normal = new Vector2(-dir.Y, dir.X);
        var held = segments.Where(x => x.Held).ToList();
        double Nearest(Vector2 p)
        {
            var best = double.MaxValue;
            foreach (var (a, b, _, _) in held)
            {
                var ab = b - a;
                var t = Math.Clamp(Vector2.Dot(p - a, ab) / Math.Max(Vector2.Dot(ab, ab), 1e-12f), 0, 1);
                best = Math.Min(best, (p - (a + ab * (float)t)).Length());
            }

            return best;
        }

        double? longest = null;
        foreach (var hole in holes)
        {
            var (lo, hi) = (hole.Min(p => Vector2.Dot(p, normal)), hole.Max(p => Vector2.Dot(p, normal)));
            var lines = (int)Math.Clamp(Math.Ceiling((hi - lo) / (nozzle / 10)), 8, 2000);
            for (var k = 0; k < lines; k++)
            {
                var o = lo + (hi - lo) * (k + 0.5f) / lines;
                var crossings = new List<(float At, bool Held, bool Hole)>();
                foreach (var (a, b, h, isHole) in segments)
                {
                    var (sa, sb) = (Vector2.Dot(a, normal) - o, Vector2.Dot(b, normal) - o);
                    if (sa < 0 != sb < 0)
                    {
                        var t = sa / (sa - sb);
                        crossings.Add((Vector2.Dot(a + (b - a) * t, dir), h, isHole));
                    }
                }

                crossings.Sort((p, q) => p.At.CompareTo(q.At));
                // The stretches of ceiling on the line, those a gap narrower than a nozzle line apart made one.
                var stretches = new List<((float At, bool Held, bool Hole) From, (float At, bool Held, bool Hole) To)>();
                for (var c = 0; c + 1 < crossings.Count; c += 2)
                {
                    if (stretches.Count > 0 && crossings[c].At - stretches[^1].To.At < nozzle)
                    {
                        stretches[^1] = (stretches[^1].From, crossings[c + 1]);
                    }
                    else
                    {
                        stretches.Add((crossings[c], crossings[c + 1]));
                    }
                }

                foreach (var (from, to) in stretches)
                {
                    if (from.Held && to.Held)
                    {
                        continue;
                    }

                    // Held at one end, its other the hole's edge: a stretch held at neither end isn't the hole's to say (it is
                    // the ceiling's own, a ledge or a roof over nothing).
                    var length = to.At - from.At;
                    if (!(from.Held && to.Hole && !to.Held) && !(to.Held && from.Hole && !from.Held))
                    {
                        continue;
                    }

                    // How much of it lies beyond the lines laid along its held edges, sampled half a nozzle line apart.
                    var steps = Math.Max(1, (int)Math.Ceiling(length / (nozzle / 2)));
                    var free = 0.0;
                    for (var q = 0; q < steps; q++)
                    {
                        if (Nearest(normal * o + dir * (from.At + length * (q + 0.5f) / steps)) > wall)
                        {
                            free += length / steps;
                        }
                    }

                    if (free >= nozzle - 1e-6)
                    {
                        longest = Math.Max(longest ?? 0, length);
                    }
                }
            }
        }

        return longest;
    }

    // The holes through a ceiling, each its outline's points: a loop of its outline with no held edge, other than the loop
    // that reaches furthest (its outside).
    private List<(List<(int, int)> Edges, List<Vector2> Points)> Holes(List<(int, int)> outline, Dictionary<(int, int), bool> isHeld, Func<Vector3, Vector2> flat)
    {
        var from = new Dictionary<int, (int, int)>();
        foreach (var e in outline)
        {
            from.TryAdd(e.Item1, e);
        }

        var seen = new HashSet<(int, int)>();
        var loops = new List<(List<(int, int)> Edges, float Reach)>();
        foreach (var e in outline)
        {
            if (seen.Contains(e))
            {
                continue;
            }

            var loop = new List<(int, int)>();
            for (var at = e; seen.Add(at); )
            {
                loop.Add(at);
                if (!from.TryGetValue(at.Item2, out at))
                {
                    break;
                }
            }

            var flats = loop.Select(x => flat(Point(x.Item1))).ToList();
            var (min, max) = (flats.Aggregate(Vector2.Min), flats.Aggregate(Vector2.Max));
            loops.Add((loop, (max - min).Length()));
        }

        if (loops.Count < 2)
        {
            return [];
        }

        var outside = loops.MaxBy(l => l.Reach);
        return [.. loops.Where(l => l != outside && l.Edges.Count >= 3 && l.Edges.All(x => !isHeld[x])).Select(l => (l.Edges, l.Edges.Select(x => flat(Point(x.Item1))).ToList()))];
    }

    /// <summary>The mesh's edges between faces, and its sharp edges and tips, for the walls' rule.</summary>
    public EdgeIndex Edges(ModelShape shape)
    {
        var beside = Beside();
        var segments = new Dictionary<int, List<(Vector3 A, Vector3 B, int Other)>>();
        var sharp = new List<(int Face, int Other, Vector3 A, Vector3 B)>();
        foreach (var ((i, j), t) in beside)
        {
            if (!beside.TryGetValue((j, i), out var u) || FaceOf[t] == FaceOf[u])
            {
                continue;
            }

            var (a, b) = (Point(i), Point(j));
            (segments.TryGetValue(FaceOf[t], out var list) ? list : segments[FaceOf[t]] = []).Add((a, b, FaceOf[u]));
            if (FaceOf[t] > FaceOf[u])
            {
                continue; // each edge once for sharpness
            }

            // Convex, and meeting at less than 60° in the material (a knife edge; a square edge, or one a few degrees under,
            // prints as it is): the faces' outward normals more than 120° apart, and
            // the other side's far corner behind this side's plane.
            var (n1, n2) = (Facet(t), Facet(u));
            var (ua, ub, uc) = Corners(u);
            var far = new[] { ua, ub, uc }.OrderByDescending(q => MathF.Min(Vector3.Distance(q, a), Vector3.Distance(q, b))).First();
            if (Vector3.Dot(n1, n2) < -0.5f && Vector3.Dot(far - a, n1) < 0)
            {
                sharp.Add((FaceOf[t], FaceOf[u], a, b));
            }
        }

        // Tips: a corner of the part where the faces round it close in, their normals more than 93° apart, not on a sharp
        // edge already said (a cone's point, a pyramid's apex).
        var tips = new List<(int Face, Vector3 At)>();
        var corners = new Dictionary<(float, float, float), List<int>>();
        var faces = shape.Faces();
        var vertexOf = new Dictionary<(float, float, float), int>();
        for (var f = 0; f < faces.Count; f++)
        {
            foreach (var v in faces[f].Vertices())
            {
                vertexOf.TryAdd(((float)v.X + 0.0f, (float)v.Y + 0.0f, (float)v.Z + 0.0f), f);
            }
        }

        for (var t = 0; t < TriangleCount; t++)
        {
            for (var k = 0; k < 3; k++)
            {
                var q = Point(Triangles[3 * t + k]);
                var key = (q.X, q.Y, q.Z);
                if (vertexOf.ContainsKey(key))
                {
                    (corners.TryGetValue(key, out var list) ? list : corners[key] = []).Add(t);
                }
            }
        }

        var onEdges = sharp.SelectMany(e => new[] { e.A, e.B }).ToHashSet();
        foreach (var (key, around) in corners)
        {
            var at = new Vector3(key.Item1, key.Item2, key.Item3);
            if (onEdges.Contains(at))
            {
                continue;
            }

            var normals = around.Select(Facet).ToList();
            var closest = 1f;
            for (var x = 0; x < normals.Count; x++)
            {
                for (var y = x + 1; y < normals.Count; y++)
                {
                    closest = MathF.Min(closest, Vector3.Dot(normals[x], normals[y]));
                }
            }

            // Closing in, not opening out: the part's material lies on the inner side of every face round it. A point of one
            // face closing on itself (a cone's) is a tip under 87°; a corner of several faces only as sharp as a sharp edge,
            // under 60°, so a corner where a slightly-under-square edge ends isn't one.
            var single = around.All(t => FaceOf[t] == FaceOf[around[0]]);
            if (closest < (single ? -0.05f : -0.5f) && around.All(t => Vector3.Dot(Centroid(around) - at, Facet(t)) < 0))
            {
                tips.Add((FaceOf[around[0]], at));
            }
        }

        // Each face's corners, for a ray that leaves by its own face round a tip.
        var faceCorners = new Dictionary<int, List<Vector3>>();
        for (var f = 0; f < faces.Count; f++)
        {
            faceCorners[f] = [.. faces[f].Vertices().Select(v => new Vector3((float)v.X, (float)v.Y, (float)v.Z))];
        }

        return new EdgeIndex(segments, sharp, tips, faceCorners);
    }

    private Vector3 Centroid(List<int> triangles) =>
        triangles.Aggregate(Vector3.Zero, (c, t) => c + (Corners(t).A + Corners(t).B + Corners(t).C) / 3) / triangles.Count;

    private Vector3 Facet(int t)
    {
        var (a, b, c) = Corners(t);
        var n = Vector3.Cross(b - a, c - a);
        return n.LengthSquared() > 0 ? Vector3.Normalize(n) : n;
    }

    // Each directed edge of every triangle, to the triangle that has it, so the one across an edge can be found.
    private Dictionary<(int, int), int>? _edges;

    private Dictionary<(int, int), int> Beside()
    {
        if (_edges is { } known)
        {
            return known;
        }

        var edges = new Dictionary<(int, int), int>(Triangles.Length);
        for (var t = 0; t < TriangleCount; t++)
        {
            for (var k = 0; k < 3; k++)
            {
                edges[(Triangles[3 * t + k], Triangles[3 * t + (k + 1) % 3])] = t;
            }
        }

        return _edges = edges;
    }

    // The widths of points' convex hull across each of its sides' normals, narrowest first (rotating calipers).
    private static List<(double Width, Vector2 Across)> Widths(List<Vector2> points)
    {
        var hull = Hull(points);
        var widths = new List<(double Width, Vector2 Across)>();
        if (hull.Count < 3)
        {
            return widths;
        }

        for (var i = 0; i < hull.Count; i++)
        {
            var edge = hull[(i + 1) % hull.Count] - hull[i];
            if (edge.Length() < 1e-9f)
            {
                continue;
            }

            var normal = Vector2.Normalize(new Vector2(-edge.Y, edge.X));
            var along = hull.Select(p => Vector2.Dot(p - hull[i], normal)).ToList();
            widths.Add((along.Max() - along.Min(), normal));
        }

        return [.. widths.OrderBy(w => w.Width)];
    }

    private static List<Vector2> Hull(List<Vector2> points)
    {
        var sorted = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (sorted.Count < 3)
        {
            return sorted;
        }

        static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var hull = new List<Vector2>();
        foreach (var pass in new[] { sorted, Enumerable.Reverse(sorted).ToList() })
        {
            var start = hull.Count;
            foreach (var p in pass)
            {
                while (hull.Count >= start + 2 && Cross(hull[^2], hull[^1], p) <= 0)
                {
                    hull.RemoveAt(hull.Count - 1);
                }

                hull.Add(p);
            }

            hull.RemoveAt(hull.Count - 1);
        }

        return hull;
    }

    /// <summary>The faces among these that touch (share a point), in groups, each group's faces in order.</summary>
    public List<HashSet<int>> Touching(List<int> faces)
    {
        var groups = new List<HashSet<int>>();
        var pointsOf = faces.ToDictionary(f => f, f =>
        {
            var range = Faces.First(x => x.Face == f).Range;
            var set = new HashSet<int>();
            for (var t = range.First; t < range.First + range.Count; t++)
            {
                set.Add(Triangles[3 * t]);
                set.Add(Triangles[3 * t + 1]);
                set.Add(Triangles[3 * t + 2]);
            }

            return set;
        });
        foreach (var f in faces)
        {
            var joined = groups.Where(g => g.Any(o => pointsOf[o].Overlaps(pointsOf[f]))).ToList();
            var group = new HashSet<int> { f };
            foreach (var g in joined)
            {
                group.UnionWith(g);
                groups.Remove(g);
            }

            groups.Add(group);
        }

        return [.. groups.OrderBy(g => g.Min())];
    }

    /// <summary>How many edges of these triangles aren't between exactly two of them, running opposite ways.</summary>
    public int OpenEdges(int[] triangles)
    {
        var directed = new Dictionary<(int, int), int>();
        foreach (var t in triangles)
        {
            for (var k = 0; k < 3; k++)
            {
                var edge = (Triangles[3 * t + k], Triangles[3 * t + (k + 1) % 3]);
                directed[edge] = directed.GetValueOrDefault(edge) + 1;
            }
        }

        return directed.Count(p => p.Value != 1 || directed.GetValueOrDefault((p.Key.Item2, p.Key.Item1)) != 1);
    }

    /// <summary>
    /// Points on a triangle to measure from, each with the surface's normal there (its corners' normals, weighted by where
    /// it is). Along its longest side, a column every <paramref name="h"/>; in each column, a point every
    /// <paramref name="h"/> across the triangle, and its middle where the column is narrower than that. So no point of the
    /// triangle is further than about h from a point measured, however long and thin the triangle (a cylinder's or a
    /// cone's are slivers the face's whole length), and it costs its area over h² and its length over h.
    /// </summary>
    public List<(Vector3 At, Vector3 Normal)> Samples(int t, float h)
    {
        var (a, b, c) = Corners(t);
        var (na, nb, nc) = (CornerNormal(t, 0), CornerNormal(t, 1), CornerNormal(t, 2));
        var points = new List<(Vector3, Vector3)>();
        // The longest side first, from a to b, so every column crosses the triangle from it to c's side.
        if (Vector3.DistanceSquared(b, c) > Vector3.DistanceSquared(a, b) && Vector3.DistanceSquared(b, c) >= Vector3.DistanceSquared(c, a))
        {
            (a, b, c, na, nb, nc) = (b, c, a, nb, nc, na);
        }
        else if (Vector3.DistanceSquared(c, a) > Vector3.DistanceSquared(a, b))
        {
            (a, b, c, na, nb, nc) = (c, a, b, nc, na, nb);
        }

        var ab = b - a;
        var length = ab.Length();
        var plane = Vector3.Cross(ab, c - a);
        if (length <= 0 || plane.Length() <= 0)
        {
            return points;
        }

        var u = ab / length;
        var w = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(plane), u));
        var (cx, cy) = (Vector3.Dot(c - a, u), Vector3.Dot(c - a, w)); // 0 ≤ cx ≤ length, cy > 0: c's foot is on ab
        void Add(float x, float y)
        {
            var gamma = y / cy;
            var beta = (x - gamma * cx) / length;
            var alpha = 1 - beta - gamma;
            points.Add((a * alpha + b * beta + c * gamma, Normal(na * alpha + nb * beta + nc * gamma)));
        }

        // Columns and the points in each spread evenly, none further than h apart and the first and last half a spacing
        // from the triangle's sides, so a thin band along a side, narrower than h, is still met.
        var columns = Math.Max(1, (int)MathF.Ceiling(length / h));
        for (var i = 0; i < columns; i++)
        {
            var x = (i + 0.5f) * length / columns;
            // The column's height at x: rising to c's foot, then falling to b.
            var top = x <= cx ? (cx > 0 ? cy * x / cx : cy) : (length - cx > 0 ? cy * (length - x) / (length - cx) : cy);
            var rows = Math.Max(1, (int)MathF.Ceiling(top / h));
            for (var j = 0; j < rows; j++)
            {
                Add(x, (j + 0.5f) * top / rows);
            }
        }

        if (points.Count == 0)
        {
            points.Add(((a + b + c) / 3, Normal((na + nb + nc) / 3)));
        }

        return points;
    }

    private static Vector3 Normal(Vector3 n) => n.LengthSquared() > 0 ? Vector3.Normalize(n) : n;
}
