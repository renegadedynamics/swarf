using System.Globalization;
using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.State;

/// <summary>What a hole put on a face by "Hole here" is held to (C15, proposed): where it goes, and so what it follows when
/// the model changes. Not an edge's middle, though the brief offered it: a hole centred on the face's edge is half off the
/// part, and a Hole refuses a point on an edge between faces (which way to drill isn't clear), so the snap would only ever
/// make a node that fails.</summary>
public enum HoleSnap
{
    /// <summary>The face's centre: the sketch is drawn on the plane of the face with its origin at the face's centre
    /// (<c>plane.of-face</c>, Origin the face's centre), the point held to that origin, so it follows the face's centre
    /// as the face is resized or moved.</summary>
    FaceCentre,

    /// <summary>The centre of a round edge of the face that lies on the face (a rounded corner's, a boss's rim): the edge
    /// is a model edge of the sketch, the point held to its centre, so it follows that edge. A hole's own rim has its
    /// centre in the hole, off the face, and is never snapped to.</summary>
    RoundCentre,

    /// <summary>Where the click was, nothing near: the point is fixed there on the face's plane (its place measured from
    /// the model's origin dropped onto the face, as every sketch on a face is), so it stays where it was clicked when the
    /// face grows, and moves only with the face's plane. Dimension it in the sketch to hold it to something.</summary>
    Clicked,
}

/// <summary>Where "Hole here" would put a hole, and why: <see cref="Commands.HoleSpotOn"/> finds it from a click on a flat
/// face, so the menu and the picks' panel can say it, and the view show it, before anything is made.</summary>
/// <param name="Snap">What it is held to.</param>
/// <param name="At">Where, in the model's coordinates (on the face's plane).</param>
/// <param name="Edge">The round edge it is held to, by its number in the solid's edges.</param>
public sealed record HoleSpot(HoleSnap Snap, Vector3 At, int? Edge = null)
{
    /// <summary>How near the click, in pixels on screen, a centre must be to be snapped to.</summary>
    public const double SnapPixels = 12;

    /// <summary>Where it goes, in words, for the menu's entry and the panel's button: "at the face's centre".</summary>
    public string Where => Snap switch
    {
        HoleSnap.FaceCentre => "at the face's centre",
        HoleSnap.RoundCentre => "at the round edge's centre",
        _ => "where you clicked",
    };

    /// <summary>Why a centre near the click wasn't used, where that is Kerf's warning, not the centre's place (so it is
    /// said, never left to vanish): null otherwise.</summary>
    public string? Passed { get; init; }

    /// <summary>What it follows when the model changes, in words, said once it is made.</summary>
    public string Follows => Snap switch
    {
        HoleSnap.Clicked when Passed is { } why => $"{why}. So it is fixed where you clicked, on the face's plane: it stays there when the face grows. " +
                                                   "Drag it or dimension it in its sketch to hold it to something.",
        HoleSnap.FaceCentre => "It is held to the face's centre, so it follows the face when the model changes.",
        HoleSnap.RoundCentre => "It is held to the round edge's centre (a model edge of its sketch), so it follows that edge when the model changes.",
        _ => "Nothing was near the click to hold it to, so it is fixed where you clicked, on the face's plane: it stays there when the face " +
             "grows. Drag it or dimension it in its sketch to hold it to something.",
    };
}

public static partial class Commands
{
    /// <summary>
    /// Where "Hole here" puts a hole for a click on a flat face (C15, proposed): the click dropped onto the face's plane,
    /// then snapped to the nearer of the face's centre and the centre of a round edge of the face, within
    /// <paramref name="tolerance"/> (the model's length of <see cref="HoleSpot.SnapPixels"/> on screen there), the round
    /// edge's first where both are as near (a cylinder's top, whose centres are one); either only where it lies on the
    /// face, clear of its edges, where a hole can go; otherwise where it was clicked. Null for a face that isn't flat, or a
    /// number that isn't one of the solid's faces.
    /// </summary>
    public static HoleSpot? HoleSpotOn(Part solid, int face, Vector3 clicked, double tolerance)
    {
        var faces = solid.Faces();
        if (face < 0 || face >= faces.Count || Planes.FrameOf(faces[face]) is not { } frame)
        {
            return null;
        }

        var f = faces[face];
        var origin = new Vector3((float)frame.Origin.X, (float)frame.Origin.Y, (float)frame.Origin.Z);
        var normal = Vector3.Normalize(new Vector3((float)frame.ZDir.X, (float)frame.ZDir.Y, (float)frame.ZDir.Z));
        var on = clicked - normal * Vector3.Dot(clicked - origin, normal);
        var edges = solid.Edges();
        int IndexOf(Edge e)
        {
            for (var i = 0; i < edges.Count; i++)
            {
                if (edges[i].IsSame(e))
                {
                    return i;
                }
            }

            return -1;
        }

        // On the face, and clear of its edges by more than a hair: where a Hole can drill. A spot Kerf can't place on the
        // face or off it (Kerf 0.10.0, near a curved face's edge), or prove clear of an edge (0.10.0-offline.7), isn't
        // offered: only a spot known to be on it is.
        string? passed = null;
        bool Drillable(Vector3 at)
        {
            var point = new Kerf.Geometry.Point3D(at.X, at.Y, at.Z);
            try
            {
                // Through Distances.Between, as no node holds this command's warnings: a spot whose distance to an edge Kerf
                // couldn't measure, or gave a warning with (an approximation kept past its tolerance), isn't offered, and
                // the warning is said with the spot used instead.
                return f.IsInside(point, 1e-6) && f.Edges().All(e =>
                {
                    var taken = Distances.Between(e, Kerf.Construction.ShapeFactory.At(point));
                    if (taken.Said.Count > 0)
                    {
                        passed ??= $"A centre near the click wasn't used: Kerf couldn't measure it clear of the face's edges without a warning ({taken.Said[0].Message})";
                        return false;
                    }

                    return taken.Apart is { } apart && !apart.Within(1e-4, () => true);
                });
            }
            catch (ModelingException e) when (e.Error.Code == ModelingDiagnostics.ClassificationUnknown)
            {
                return false;
            }
        }

        var candidates = new List<(HoleSpot Spot, int Order)>();
        var centre = f.Center();
        candidates.Add((new HoleSpot(HoleSnap.FaceCentre, new Vector3((float)centre.X, (float)centre.Y, (float)centre.Z)), 1));
        foreach (var e in f.Edges().Where(e => e.GeomType == GeomType.Circle))
        {
            if (IndexOf(e) is var index && index >= 0 && e.ArcCenter is { } c)
            {
                candidates.Add((new HoleSpot(HoleSnap.RoundCentre, new Vector3((float)c.X, (float)c.Y, (float)c.Z), index), 0));
            }
        }

        var near = candidates.Select(c => (c.Spot, c.Order, Distance: Vector3.Distance(c.Spot.At, on)))
                             .Where(c => c.Distance <= tolerance && Drillable(c.Spot.At))
                             .OrderBy(c => Math.Round(c.Distance / Math.Max(tolerance, 1e-9) * 1000)) // as near, to a thousandth of the reach
                             .ThenBy(c => c.Order)
                             .FirstOrDefault();
        return near.Spot ?? new HoleSpot(HoleSnap.Clicked, on) { Passed = passed };
    }

    /// <summary>
    /// "Hole here" (the roadmap's phase 3; C15, proposed): a Hole at one point on one flat face of a solid, as one edit and
    /// one undo step: a sketch on the face holding one point, held by what <paramref name="spot"/> says (the face's centre,
    /// by a plane of the face with its origin there; a round edge's centre, by a model edge;
    /// otherwise fixed where it was clicked), and a Hole after it at that sketch's points, drilling the solid, its size the
    /// document's first, selected so its size can be chosen. What the add changes below is said, as any add's is.
    /// </summary>
    /// <param name="s">The state.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="source">The node whose solid the face is on.</param>
    /// <param name="solid">That solid, as shown.</param>
    /// <param name="face">The face, by its number in the solid's faces.</param>
    /// <param name="steps">The rule that selects the face (the picks' rule).</param>
    /// <param name="expect">What the rule selects now, where worked out on the solid; else owed, as a pick's is (D6).</param>
    /// <param name="spot">Where, and held to what (<see cref="HoleSpotOn"/>).</param>
    public static AppState AddHoleHere(AppState s, Registry registry, NodeId source, Part solid, int face, SelectorSteps steps, Expectation? expect, HoleSpot spot)
    {
        if (s.Graph.Find(source) is null || face < 0 || face >= solid.Faces().Count || registry.Find("op.hole") is not { } hole || registry.Find(Flow.Sketch) is not { } sketchOp)
        {
            return s;
        }

        expect = Choose.Remembers(s, source) ? expect : null; // as in AddForSelection (D6)
        var picked = Selectors.Make(Selects.Faces, steps.Bound(new NodeReference(source)), new NodeReference(source), expect);
        var graph = s.Graph;
        var after = source;
        Argument plane = picked;
        if (spot.Snap == HoleSnap.FaceCentre && registry.Find("plane.of-face") is { } ofFace)
        {
            // The face's plane with its origin at the face's centre: the sketch's origin follows the centre.
            var work = Node.Create(ofFace.Id, ofFace.Version, ("face", picked), ("origin", new Literal(new ChoiceValue("centre"))));
            graph = graph.InsertAfter(after, work).EnsureNamed(work.Id, ofFace.NameStem);
            after = work.Id;
            plane = new NodeReference(work.Id);
        }

        var sketch = Node.Create(sketchOp.Id, sketchOp.Version, ("plane", plane)).WithBlocks([.. Flow.BlocksOf(sketchOp.Id).Select(b => Block.Of(b))]);
        var lines = HoleLines(solid.Faces()[face], spot);
        if (spot.Edge is { } index && spot.Snap == HoleSnap.RoundCentre)
        {
            var found = SelectorSearch.Suggest(solid, Selects.Edges, [index], count: 1);
            var edgeSteps = found.Count > 0 ? found[0] : SelectorSteps.Numbered([index]);
            var of = new NodeReference(source);
            var edge = Selectors.Make(Selects.Edges, edgeSteps.Bound(of), of, Choose.Remembers(s, source) ? Selectors.Picked(solid, Selects.Edges, edgeSteps) : null);
            sketch = ModelEdges.Add(sketch, edge, "edge1").Sketch;
        }

        if (lines.Length == 0 || SketchNodes.Add(sketch, lines).Sketch is not { } drawn)
        {
            return s with { Refusal = "No hole was added: the point couldn't be drawn on that face." };
        }

        graph = graph.InsertAfter(after, drawn).EnsureNamed(drawn.Id, "holeat");
        var mid = s with { Graph = graph };
        var node = NewNode(mid, registry, hole, Spot.AfterNode(graph.Find(drawn.Id)!));
        graph = WithTarget(graph.InsertAfter(drawn.Id, node), registry, node.Id, keepResult: false);
        var (placed, told) = Settled(graph, registry, node.Id, copy: false);
        return ExpandNew(Edit(s, Names.OnDemand(placed, registry), node.Id, told), node);
    }

    // The sketch's drawing for a hole's point: where it goes in the sketch's own coordinates, and what holds it there.
    private static string[] HoleLines(Face face, HoleSpot spot)
    {
        if (spot.Snap == HoleSnap.FaceCentre)
        {
            return ["point hole (0, 0)", "coincident hole origin"];
        }

        // The plane Swarf gives a sketch on a face (D10): the model's origin dropped onto it.
        if (Planes.FrameOf(face) is not { } frame)
        {
            return [];
        }

        var (dx, dy, dz) = (spot.At.X - frame.Origin.X, spot.At.Y - frame.Origin.Y, spot.At.Z - frame.Origin.Z);
        var u = dx * frame.XDir.X + dy * frame.XDir.Y + dz * frame.XDir.Z;
        var v = dx * frame.YDir.X + dy * frame.YDir.Y + dz * frame.YDir.Z;
        var point = $"point hole ({N(u)}, {N(v)})";
        return spot.Snap switch
        {
            HoleSnap.RoundCentre => [point, "coincident hole edge1.center"],
            _ => [point, "fix hole"],
        };
    }

    private static string N(double x) => (Math.Round(x, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture); // + 0.0: never "-0"
}
