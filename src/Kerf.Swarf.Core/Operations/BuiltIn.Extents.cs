using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// How far an Extrude goes and how its sides lean (phase 3's feature depth, 21 November 2026): a distance one way, as it
/// always went; symmetric about the profile; up to a face; or through the target; and a taper. Each is what Kerf 0.9.0
/// does exactly, and what it can't do is refused, saying so, never done some other way.
/// </summary>
public static partial class BuiltIn
{
    /// <summary>The Extent that goes up to a chosen face.</summary>
    public const string UpToFace = "up-to-face";

    /// <summary>How far an extrusion goes (D13), by key: the distance one way; symmetric, the distance in all, half on each
    /// side; up to a face; or through, right through the target, as a Hole's Through goes.</summary>
    public static ChoiceOption[] Extents => [new("distance", "One way"), new("symmetric", "Symmetric"), new(UpToFace, "Up to a face"), new(Through, "Through")];

    /// <summary>The error of an Extrude up to a face that hasn't one face to go up to.</summary>
    public const string UpToOneFace = "swarf.up-to-one-face";

    /// <summary>The error of an Extrude up to a face that lies nowhere in the profile's way, either way.</summary>
    public const string UpToNotReached = "swarf.up-to-not-reached";

    /// <summary>The error of an Extrude up to a face that would end partly on something else: the profile is wider than
    /// the face where it meets it, or another face of that solid is in the way first.</summary>
    public const string UpToPastTheFace = "swarf.up-to-past-the-face";

    /// <summary>The error of an Extrude through the target that only cuts or intersects can do.</summary>
    public const string ThroughNeedsACut = "swarf.through-needs-a-cut";

    /// <summary>The error of a taper Kerf can't make here: up to a face, which Kerf extrudes only straight.</summary>
    public const string TaperUpToFace = "swarf.taper-up-to-face";

    /// <summary>The error of a taper that closes the profile before the distance is reached, or makes its sides cross.</summary>
    public const string TaperCloses = "swarf.taper-closes";

    private static Operation Extrude() => new()
    {
        Id = "op.extrude", DisplayName = "Extrude", Category = "Features", Icon = "arrow-up-from-line", NameStem = "extrusion",
        Documentation = "Extrudes a sketch along its plane's normal, or faces picked on a solid along theirs: a new solid, or joined to the target, " +
                        "cut from it or intersected with it. Cutting or intersecting goes into the material; a negative distance goes the other " +
                        "way. Symmetric goes half the distance each way, so the solid is the distance long; Up to a face goes as far as a face you " +
                        "pick; Through cuts right through the target. A taper leans the sides in or out as they go.",
        Parameters =
        [
            new Parameter("profile", "Profile", ValueKind.Sketch)
            {
                AlsoAccepts = [ValueKind.Faces], NothingChosen = "nothing is extruded", Picking = "to extrude",
                Documentation = "What to extrude: a sketch, placed where the solid should start (on a plane or a face), or faces of a solid, picked in the view.",
            },
            SignedLength("distance", "Distance", 10) with
            {
                OnlyWhen = new UsedWhen("extent", ["distance", "symmetric"]),
                Documentation = "How far, along the normal; negative goes the other way. Cut and intersect go into the material. Symmetric, the whole length.",
            },
            ChoiceOf("extent", "Extent", Extents, "distance") with
            {
                Documentation = "One way, the distance from the profile; symmetric, half the distance each side of it, so the solid is the distance long; " +
                                "up to a face, as far as the face you pick, whichever way it is; or through, right through the target, for a cut.",
            },
            new Parameter("face", "Face", ValueKind.Faces)
            {
                OnlyWhen = new UsedWhen("extent", [UpToFace]), OfSolid = true, Picking = "to extrude up to",
                Documentation = "The face it goes up to: one face of any solid, picked in the view. The profile must meet the face whole: where the " +
                                "profile is wider than the face, or another face is in the way first, it says so.",
                WhenMissing = "Choose A selector for its Face, then click the face to extrude up to in the view.",
            },
            new Parameter("taper", "Taper", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(0, Dimension.Angle), Minimum = -89, Maximum = 89, Tucked = true,
                Documentation = "How far the sides lean as they go: a positive angle leans them in, so the solid narrows away from the profile (a " +
                                "boss that comes out of a mould, a pocket narrower at the bottom); negative leans them out. Holes in the profile " +
                                "lean the other way. 0° is straight.",
            },
            .. Combining("extrusion"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("profile", carriesOn: null).OrCarriesOn("target"),
        Evaluate = EvaluateExtrude,
        Export = ExportExtrude,
    };

    private static Value EvaluateExtrude(Inputs i)
    {
        var extent = i.Choice("extent");
        var taper = i.Number("taper");
        if (i["profile"] is SketchValue s && NoFaces(s.Sketch, "extrude") is { } empty)
        {
            return empty;
        }

        var profile = ProfileOf(i);
        if (extent == UpToFace)
        {
            return taper != 0
                ? new ErrorValue(TaperUpToFace, $"A taper can't go up to a face: Kerf extrudes up to a face only straight, so the taper of {NumberValue.Format(taper)}° would be left out.")
                {
                    Try = "Set the Taper to 0°; or, to keep the taper, choose One way for the Extent and give the distance to the face.",
                }
                : UpTo(i, profile);
        }

        if (extent == Through)
        {
            return ThroughTarget(i, profile, taper);
        }

        var symmetric = extent == "symmetric";
        var distance = symmetric ? i.Number("distance") / 2 : Into(i) ? -i.Number("distance") : i.Number("distance");
        return NotZero(i, "distance") ?? Extruded(i, profile, distance, symmetric, taper);
    }

    // The faces to extrude, with the shape they are of: a sketch's, or faces picked on a solid.
    private static (Shape Shape, IReadOnlyList<Face> Faces) ProfileOf(Inputs i) => i["profile"] switch
    {
        SketchValue s => (s.Sketch, s.Sketch.Faces()),
        var faces => (((FacesValue)faces).Of, ((FacesValue)faces).Faces),
    };

    /// <summary>The profile extruded by a distance (each way where symmetric), straight or tapered, and combined as the
    /// node says. A taper Kerf can't build, or one whose sides cross, is said, with how far each side narrows.</summary>
    private static Value Extruded(Inputs i, (Shape Shape, IReadOnlyList<Face> Faces) profile, double distance, bool symmetric, double taper)
    {
        var options = new Kerf.Modeling.Operations.ExtrudeOptions { Both = symmetric, Taper = taper };
        Result<Part> made;
        try
        {
            made = i["profile"] is SketchValue s
                ? Kerf.Modeling.Operations.Extrude(s.Sketch, distance, options)
                : Kerf.Modeling.Operations.Extrude(profile.Faces, distance, options);
        }
        catch (InvalidOperationException) when (taper != 0)
        {
            // Kerf throws, rather than failing its result, where the taper closes the profile (its loft falls through).
            return TaperClosed(taper, distance);
        }

        if (taper != 0 && made.TryGetValue(out var tapered) && !tapered.IsValid)
        {
            return TaperClosed(taper, distance);
        }

        return Combined(i, "extrusion", made);
    }

    private static ErrorValue TaperClosed(double taper, double distance)
    {
        var narrowing = Math.Abs(distance) * Math.Tan(Math.Abs(taper) * Math.PI / 180);
        return new ErrorValue(TaperCloses,
            $"A taper of {NumberValue.Format(taper)}° over {NumberValue.Format(Math.Abs(distance))} mm can't be made: each side moves {NumberValue.Format(Math.Round(narrowing, 3))} mm, " +
            "which closes the profile, or a hole in it, before the end, or makes its sides cross.")
        {
            Try = "Make the taper smaller or the distance shorter, so each side moves less than half the profile's narrowest width (and less than " +
                  "the gap between a hole and the edge).",
        };
    }

    /// <summary>
    /// Through: right through the target, as a Hole's Through goes, for a cut or an intersection only (a join through
    /// everything means nothing). It goes into the material, the way a Cut of a positive distance goes, if the target has
    /// any there; else the other way, where all of it is; and as far as the target's farthest point that way, and 1 mm
    /// more, so a target made larger later is still cut through. Worked out from the target's box, which is never smaller
    /// than the target.
    /// </summary>
    private static Value ThroughTarget(Inputs i, (Shape Shape, IReadOnlyList<Face> Faces) profile, double taper)
    {
        if (!Into(i))
        {
            return new ErrorValue(ThroughNeedsACut, "Through cuts right through the target, so it works only for a cut or an intersection: a new solid or a join has nothing to go through.")
            {
                Try = "Choose Cut (or Intersect) for the Result; or, for a new solid or a join, choose One way and give the distance, or Up to a face.",
            };
        }

        if (ThroughDistance(i.Part("target"), profile.Faces) is not { } distance)
        {
            return new ErrorValue(ThroughNeedsACut, "The profile's faces don't all face the same way, so there is no one way through the target.")
            {
                Try = "Extrude faces that lie side by side, facing the same way, or give each its own Extrude.",
            };
        }

        return Extruded(i, profile, distance, symmetric: false, taper);
    }

    /// <summary>How far, and which way (by its sign), a profile goes right through a target: into the material (against the
    /// profile's normal) if the target has any there, else along it; null if the faces don't all face one way.</summary>
    public static double? ThroughDistance(Part target, IReadOnlyList<Face> faces)
    {
        if (faces.Count == 0)
        {
            return null;
        }

        // Each face's normal as Kerf extrudes along it: its plane's.
        var normal = new Plane(faces[0]).ZDir.ToVector();
        if (faces.Any(f => new Plane(f).ZDir.ToVector().Dot(normal) < 1 - 1e-9))
        {
            return null;
        }

        var box = target.Shape.Bounds();
        var corners = new[] { box.Min.X, box.Max.X }.SelectMany(x => new[] { box.Min.Y, box.Max.Y }.SelectMany(y => new[] { box.Min.Z, box.Max.Z }.Select(z => new Point3D(x, y, z)))).ToList();
        var from = faces.Select(f => f.Center()).ToList();
        // The farthest any corner is behind every face's plane (into the material), and in front.
        var behind = corners.Max(c => from.Max(p => (p - c).Dot(normal)));
        var ahead = corners.Max(c => from.Max(p => (c - p).Dot(normal)));
        return behind > 1e-9 ? -(behind + 1) : ahead + 1;
    }

    /// <summary>
    /// Up to a face: the profile extruded until it meets the face, whichever way the face is, ending on the face's own
    /// surface (curved or slanted as it is) and only where the face is. Kerf 0.9.0 extrudes up to the next (or last) face
    /// of a solid it is given, not up to one face alone, so the face's own solid is given, and each way Kerf can go is
    /// tried (into the material first for a cut or an intersection, else outwards); the one kept is the one whose far end
    /// lies wholly on the chosen face. Where none does, the face is out of the profile's way, or the profile is wider than
    /// it, or another face is reached first: each said, never a solid that ends somewhere else.
    /// </summary>
    private static Value UpTo(Inputs i, (Shape Shape, IReadOnlyList<Face> Faces) profile)
    {
        var chosen = i.Faces("face");
        if (chosen.NoRule || chosen.Count != 1)
        {
            return new ErrorValue(UpToOneFace, chosen.NoRule || chosen.Count == 0
                ? "No face chosen yet to extrude up to."
                : $"Up to a face goes up to one face, and {chosen.Count} are chosen.")
            {
                Try = "Click the one face to extrude up to in the view, or choose a rule that selects one face.",
            };
        }

        if (chosen.Of is not Part solid)
        {
            return new ErrorValue("swarf.wrong-argument", "The face to extrude up to is a sketch's, and an extrusion goes up to a solid's face.")
            {
                Try = "Select the face of a solid.",
            };
        }

        var face = chosen.Faces[0];
        var attempts = UpToAttempts(profile.Faces, face, solid, Into(i));
        if (attempts.Made is { } made)
        {
            return Combined(i, "extrusion", made);
        }

        return attempts.Reached
            ? new ErrorValue(UpToPastTheFace, "The extrusion meets the face, but wouldn't end wholly on it: the profile is wider than the face where they " +
                                              "meet, or another face of that solid is in the way first.")
            {
                Try = "Make the profile fit inside the face where it meets it, or pick the face it reaches first; or choose One way and give a distance.",
            }
            : new ErrorValue(UpToNotReached, "The face is nowhere in the profile's way: extruded either way, the profile never meets it.")
            {
                Try = "Pick a face that lies across the profile's path, or move the sketch so the face is in front of or behind it.",
            };
    }

    /// <summary>Each way Kerf extrudes a profile up to a solid's faces, in turn, until one ends wholly on the chosen face:
    /// that one, or none, with whether any reached the solid at all.</summary>
    private static (Part? Made, bool Reached) UpToAttempts(IReadOnlyList<Face> faces, Face face, Part solid, bool into)
    {
        // Kerf's Next and Last go along the profile's normal; Previous and First against it, into the material.
        Until[] order = into ? [Until.Previous, Until.First, Until.Next, Until.Last] : [Until.Next, Until.Last, Until.Previous, Until.First];
        var reached = false;
        foreach (var until in order)
        {
            Result<Part> made;
            try
            {
                made = Kerf.Modeling.Operations.Extrude(faces, until, solid);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException)
            {
                continue; // Kerf throws where this way doesn't reach the solid, or the surface it reaches doesn't cut the extrusion
            }

            if (!made.TryGetValue(out var part))
            {
                reached = true; // it reached the solid, and Kerf couldn't finish (the surface reached wouldn't sew)
                continue;
            }

            reached = true;
            if (EndsOn(part, faces, face))
            {
                return (part, true);
            }
        }

        return (null, reached || ReachesAtAll(faces, face));
    }

    /// <summary>Whether an extrusion's far end lies wholly on the face: every corner of it not on the profile's plane is on
    /// the face. A prism split by a surface has corners only where it starts and where it ends; one off the face is where
    /// it ended on something else.</summary>
    private static bool EndsOn(Part part, IReadOnlyList<Face> faces, Face face)
    {
        const double tolerance = 1e-5;
        var planes = faces.Select(f => (Point: f.Center(), Normal: f.NormalAt())).ToList();
        return part.Vertices().All(v =>
        {
            var p = v.Center();
            return planes.Any(plane => Math.Abs((p - plane.Point).Dot(plane.Normal)) <= tolerance) || face.DistanceTo(p) <= tolerance;
        });
    }

    // Whether the face is in the profile's way at all, either way: a prism of the profile, long enough to reach past the
    // face both ways, touches it.
    private static bool ReachesAtAll(IReadOnlyList<Face> faces, Face face)
    {
        var box = face.Bounds();
        var reach = faces.Select(f => (f.Center() - box.Center()).Magnitude).Max() + box.Diagonal + 1;
        var prism = Kerf.Modeling.Operations.Extrude(faces, reach, new Kerf.Modeling.Operations.ExtrudeOptions { Both = true });
        return prism.TryGetValue(out var through) && through.Shape.DistanceTo(face) <= 1e-5;
    }

    /// <summary>The Extrude as C#: Kerf's own calls; up to a face and through, by the helpers the class is given
    /// (<see cref="ExtentsCode"/>), which do as the node does.</summary>
    private static string ExportExtrude(ExportInputs e)
    {
        var extent = (e.Literal("extent") as ChoiceValue)?.Choice ?? "distance";
        var tapered = e.Literal("taper") is NumberValue { Number: 0 } ? null : e["taper"];
        var taper = tapered is null ? "" : $"Taper = {tapered}";
        var faces = e.Kind("profile") == ValueKind.Faces ? e["profile"] : $"{e["profile"]}.Faces()";
        if (extent == UpToFace)
        {
            return Combined(e, $"ExtrudeUpTo({faces}, {e["face"]}.First(), {e.Of("face")}, {(Into(e) ? "true" : "false")})");
        }

        if (extent == Through)
        {
            return Combined(e, $"Extrude({e["profile"]}, ThroughDistance({e["target"]}, {faces}){(tapered is null ? "" : $", new ExtrudeOptions {{ {taper} }}")}).Value");
        }

        var symmetric = extent == "symmetric";
        var distance = symmetric ? Halved(e["distance"]) : Into(e) ? Negated(e["distance"]) : e["distance"];
        var options = string.Join(", ", new[] { symmetric ? "Both = true" : null, tapered is null ? null : taper }.Where(o => o is not null));
        return Combined(e, $"Extrude({e["profile"]}, {distance}{(options.Length == 0 ? "" : $", new ExtrudeOptions {{ {options} }}")}).Value");
    }

    /// <summary>
    /// Up to a face and through, as C# for an exported graph that has them (C9: it runs without Swarf): the same rules as
    /// the node's, and an extrusion that can't end wholly on the face throws, as the node's error.
    /// </summary>
    public const string ExtentsCode = """

            /// <summary>How far, and which way, a profile goes right through a target (Swarf's Extrude, Through): into the
            /// material if the target has any there, else along the normal; as far as the target's farthest corner, and 1 mm.</summary>
            private static double ThroughDistance(Part target, System.Collections.Generic.IReadOnlyList<Face> faces)
            {
                var normal = new Plane(faces[0]).ZDir.ToVector();
                var box = target.Shape.Bounds();
                var corners = new[] { box.Min.X, box.Max.X }.SelectMany(x => new[] { box.Min.Y, box.Max.Y }.SelectMany(y => new[] { box.Min.Z, box.Max.Z }.Select(z => new Point3D(x, y, z)))).ToList();
                var from = faces.Select(f => f.Center()).ToList();
                var behind = corners.Max(c => from.Max(p => (p - c).Dot(normal)));
                var ahead = corners.Max(c => from.Max(p => (c - p).Dot(normal)));
                return behind > 1e-9 ? -(behind + 1) : ahead + 1;
            }

            /// <summary>A profile extruded up to a face of a solid (Swarf's Extrude, Up to a face): each way Kerf goes, into the
            /// material first for a cut, until one ends wholly on the face.</summary>
            private static Part ExtrudeUpTo(System.Collections.Generic.IReadOnlyList<Face> profile, Face face, Part solid, bool into)
            {
                Until[] order = into ? [Until.Previous, Until.First, Until.Next, Until.Last] : [Until.Next, Until.Last, Until.Previous, Until.First];
                var planes = profile.Select(f => (Point: f.Center(), Normal: f.NormalAt())).ToList();
                foreach (var until in order)
                {
                    Part part;
                    try
                    {
                        if (!Extrude(profile, until, solid).TryGetValue(out part))
                        {
                            continue;
                        }
                    }
                    catch (Exception e) when (e is ArgumentException or InvalidOperationException)
                    {
                        continue;
                    }

                    if (part.Vertices().All(v => planes.Any(p => Math.Abs((v.Center() - p.Point).Dot(p.Normal)) <= 1e-5) || face.DistanceTo(v.Center()) <= 1e-5))
                    {
                        return part;
                    }
                }

                throw new InvalidOperationException("The extrusion can't end wholly on the face it goes up to.");
            }

        """;
}
