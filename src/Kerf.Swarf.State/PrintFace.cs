using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Face = Kerf.Topology.Face;

namespace Kerf.Swarf.State;

/// <summary>
/// Which way up the printed part goes, worked out from the face the maker chose, now: the face found again on the part
/// by its rule and checked against what it selected when chosen (D6), its outward normal the way down. Where the face
/// can't be found, or what is found isn't what was chosen, the way up is <see cref="Doubt"/>: said, and nothing is turned
/// by guesswork.
/// </summary>
/// <param name="Down">The way down onto the bed, a unit direction in the model's coordinates: −Z as drawn, and while in
/// doubt.</param>
public sealed record PrintWayUp(Vector3 Down)
{
    /// <summary>As drawn: −Z down.</summary>
    public static PrintWayUp AsDrawn { get; } = new(-Vector3.UnitZ);

    /// <summary>Why the face chosen for the bed can't be trusted now, in Swarf's words; null where it can (or there is
    /// none: as drawn).</summary>
    public string? Doubt { get; init; }

    /// <summary>The face on the bed now, by its number in the printed part's faces; null as drawn or in doubt.</summary>
    public int? Face { get; init; }

    /// <summary>Whether a face was chosen and found, so the part is turned.</summary>
    public bool Turned => Face is not null && Doubt is null;

    /// <summary>In words: "as drawn, its Z up", or "on the face chosen for the bed (its outward normal (0, −1, 0))".</summary>
    public string Said => Turned ? $"with the face chosen for the bed down (it faces {Describe(Down)} in the model)" : "as drawn, its Z up";

    /// <summary>"−Y" for an axis, "(0.71, 0, −0.71)" for any other direction.</summary>
    public static string Describe(Vector3 d)
    {
        foreach (var (axis, v) in new[] { ("X", Vector3.UnitX), ("Y", Vector3.UnitY), ("Z", Vector3.UnitZ) })
        {
            if (Vector3.Distance(d, v) < 1e-5f)
            {
                return "+" + axis;
            }

            if (Vector3.Distance(d, -v) < 1e-5f)
            {
                return "−" + axis;
            }
        }

        return $"({NumberValue.Format(Math.Round(d.X, 3))}, {NumberValue.Format(Math.Round(d.Y, 3))}, {NumberValue.Format(Math.Round(d.Z, 3))})";
    }
}

/// <summary>
/// The face on the bed (C29): chosen on a pick, kept as a selector of the printed part, found again each time it is
/// needed. One place, for the checks, the exports and the panel.
/// </summary>
public static class PrintFace
{
    /// <summary>The printed part: what an export of the graph writes (the graph's result, or a list's or a group's shapes
    /// together), and its node; null where it is no solid.</summary>
    public static (NodeId Node, ModelShape Shape)? Printed(AppState s, NodeId? node = null)
    {
        try
        {
            var (id, _, shape, _) = Exports.Items(s, ShapeFormat.ThreeMf, node ?? GraphResult.Of(s)?.Id);
            return shape is Part ? (id, shape) : null;
        }
        catch (ShapeExportException)
        {
            return null;
        }
    }

    /// <summary>
    /// Which way up <paramref name="shape"/> goes, by the document's print settings: as drawn; or the face chosen, found on
    /// it by its rule and checked against what it selected when chosen. In doubt where its rule finds nothing, more than
    /// one face, a face that isn't flat, or one unlike what was chosen (D6's judgement, the selectors' own words).
    /// </summary>
    public static PrintWayUp Of(PrintSettings print, ModelShape shape)
    {
        if (print.Face is not { Steps: { } steps } face)
        {
            return print.Face is null ? PrintWayUp.AsDrawn : PrintWayUp.AsDrawn with { Doubt = "The face chosen for the bed has no rule, so it can't be found." };
        }

        var selected = BuiltIn.Select(shape, Selects.Faces, steps);
        if (selected is ErrorValue error)
        {
            return PrintWayUp.AsDrawn with { Doubt = $"The face chosen for the bed can't be found on the part now: {error.Message}" };
        }

        var faces = ((FacesValue)selected).Faces;
        if (faces.Count != 1)
        {
            return PrintWayUp.AsDrawn with { Doubt = $"The face chosen for the bed is {faces.Count} faces on the part now, so which goes down can't be told." };
        }

        if (BuiltIn.Remembered(selected, face.Expect, Selects.Faces).Warnings.FirstOrDefault(w => w.Code is BuiltIn.SelectionChanged or BuiltIn.NotRemembered) is { } changed)
        {
            return PrintWayUp.AsDrawn with { Doubt = $"The face chosen for the bed isn't the face it was: {changed.Message}" };
        }

        // Beyond D6's judgement, which takes "the top face" for the top face however it changed (right for a fillet's
        // edges): a face for the bed must still be that face, so one of another size by more than half as much again (or two thirds of it), or
        // facing another way, is in doubt. A face resized within that, facing the same way, is still it.
        if (face.Expect?.Elements is [var was] && Expectation.Of(faces, shape).Elements is [var now])
        {
            if (was.Measure > 0 && (now.Measure < was.Measure / 1.5 || now.Measure > was.Measure * 1.5))
            {
                return PrintWayUp.AsDrawn with
                {
                    Doubt = $"The face chosen for the bed isn't the face it was: its rule finds a face of {NumberValue.Format(Math.Round(now.Measure, 1))} mm², where the face chosen was {NumberValue.Format(Math.Round(was.Measure, 1))} mm².",
                };
            }

            if (was.Facing.Count > 0 && now.Facing.Count > 0 && Dot(was.Facing[0], now.Facing[0]) < Math.Cos(Math.PI / 180))
            {
                return PrintWayUp.AsDrawn with { Doubt = "The face chosen for the bed isn't the face it was: its rule finds a face facing another way." };
            }

            // Another face can sit just where the chosen one was, as large and facing the same way (the part turned half
            // round, mirrored, or a square part turned a quarter). What tells them apart is where the rest of the part
            // lies from the face: how far the part's middle (the mean of its corners, D6's) is behind the face, along
            // its normal, then and now. Beyond a twentieth of the part's diagonal (at least 0.5 mm) it has moved
            // relative to the face, and the face is in doubt; a part alike either way (a plain box turned) reads the same,
            // and the same shape is down, which is right.
            if (face.Expect.Mean is { Length: 3 } meanThen && Expectation.Of(faces, shape) is { Mean: { Length: 3 } meanNow, Shape: { } box } &&
                was.Facing.Count > 0 && now.Facing.Count > 0)
            {
                var behindThen = Dot(Minus(meanThen, was.At), was.Facing[0]);
                var behindNow = Dot(Minus(meanNow, now.At), now.Facing[0]);
                var diagonal = Math.Sqrt(box.Size[0] * box.Size[0] + box.Size[1] * box.Size[1] + box.Size[2] * box.Size[2]);
                if (Math.Abs(behindThen - behindNow) > Math.Max(0.5, diagonal / 20))
                {
                    return PrintWayUp.AsDrawn with
                    {
                        Doubt = $"The face chosen for the bed isn't the face it was: the face its rule finds now is where the chosen one was, but the rest of the part lies {NumberValue.Format(Math.Round(-behindNow, 1))} mm behind it, where it lay {NumberValue.Format(Math.Round(-behindThen, 1))} mm behind the chosen one (the part was turned or mirrored).",
                    };
                }
            }
        }

        var found = faces[0];
        if (found.IsPlanar is null)
        {
            return PrintWayUp.AsDrawn with { Doubt = "The face chosen for the bed isn't flat now, so it can't lie on the bed." };
        }

        var n = found.NormalAt();
        var index = shape.Faces().Select((f, i) => (f, i)).First(x => x.f.IsSame(found)).i;
        return new PrintWayUp(Vector3.Normalize(new Vector3((float)n.X, (float)n.Y, (float)n.Z))) { Face = index };
    }

    private static double[] Minus(double[] a, double[] b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];

    private static double Dot(double[] a, double[] b) => a.Length == 3 && b.Length == 3 ? a[0] * b[0] + a[1] * b[1] + a[2] * b[2] : 1;

    /// <summary>
    /// The document's face on the bed set from a face picked on a node's result: found on the printed part (the graph's
    /// result) as the same face, a rule found for it there that selects it alone, and what it selects remembered. Refused,
    /// saying why, for a face that isn't flat, or isn't on the printed part (a later step makes it another face, or none).
    /// </summary>
    public static AppState PutOnBed(AppState s, ModelShape pickedOn, int faceIndex)
    {
        var all = pickedOn.Faces();
        if (faceIndex < 0 || faceIndex >= all.Count)
        {
            return s with { Refusal = "That face isn't on the part any more: pick it again." };
        }

        Face picked = all[faceIndex];
        if (picked.IsPlanar is null)
        {
            return s with { Refusal = "Only a flat face can lie on the bed: pick a flat one." };
        }

        if (Printed(s) is not var (node, printed))
        {
            return s with { Refusal = "The model's result isn't a solid, so there's nothing to put on the bed." };
        }

        var index = printed.Faces().Select((f, i) => (f, i)).Where(x => x.f.IsSame(picked)).Select(x => x.i).DefaultIfEmpty(-1).First();
        if (index < 0)
        {
            return s with
            {
                Refusal = "That face isn't on the finished part: a later step changes it or moves it. Pick the face on the model's last step (select nothing, or the last node) and put that on the bed.",
            };
        }

        // A rule of the part's own geometry that selects this face alone: no step naming another node, nor numbers.
        foreach (var steps in SelectorSearch.Suggest(printed, Selects.Faces, [index], count: 12))
        {
            if (steps.Numbers is not null || steps.Steps.Any(st => st.Arguments.Any(a => a.Value is not Literal)))
            {
                continue;
            }

            try
            {
                if (SelectorSearch.Selected(printed, Selects.Faces, steps) is not [var only] || only != index)
                {
                    continue;
                }

                var faces = steps.Faces(printed);
                var face = new Selector(Selects.Faces, new NodeReference(node), steps, Expectation.Of(faces, printed));
                return Commands.SetPrint(s, s.Graph.Settings.Print with { Face = face });
            }
            catch (SelectorException)
            {
                // Not a rule this part can take: the next.
            }
        }

        return s with { Refusal = "No rule could be found that picks out that face alone on the part, so it can't be kept for the bed: try another flat face." };
    }

    /// <summary>The face on the bed remembered anew as what its rule finds now (the selectors' remedy, Remember this
    /// selection): an edit, undone as any is. Nothing where there is no face or its rule finds nothing.</summary>
    public static AppState Remember(AppState s)
    {
        if (s.Graph.Settings.Print.Face is not { Steps: { } steps } face || Printed(s) is not var (_, printed))
        {
            return s;
        }

        try
        {
            var faces = steps.Faces(printed);
            return faces.Count == 1 ? Commands.SetPrint(s, s.Graph.Settings.Print with { Face = face with { Expect = Expectation.Of(faces, printed) } })
                : s with { Refusal = "The face chosen for the bed isn't one face on the part now: put another on the bed." };
        }
        catch (SelectorException)
        {
            return s with { Refusal = "The face chosen for the bed can't be found on the part now: put another on the bed." };
        }
    }
}
