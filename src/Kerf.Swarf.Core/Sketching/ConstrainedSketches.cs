using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Sketching;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A sketch node's result (C20, docs/constrained-sketches.md): its nodes, read for the solver (<see cref="SketchInput"/>),
/// solved by Kerf.Sketching with its dimensions' values, and the faces its curves enclose (Kerf's FindRegions, as the Regions node), construction left
/// out, with its points (those that aren't construction) as points of the sketch, where holes go. Wrong is loud: a solve that fails is the node's error, in Kerf's words; one that succeeds but isn't finished (free
/// geometry, a redundant constraint, a flip from the drawing) says so in a warning.
/// </summary>
public static class ConstrainedSketches
{
    /// <summary>A sketch's nodes worked out: its result, and the solution it came from (where a failed solve stopped, if it
    /// did); or, if the solve couldn't be built, the node at fault (<see cref="SketchInput.Refusal"/>).</summary>
    public sealed record Solving(Value Result, SketchSolution? Solution = null, bool Failed = false, SketchInput.Refusal? Refused = null);

    /// <summary>A sketch's nodes, read for the solver, worked out with the values its dimensions name: its errors and
    /// warnings said in Swarf's words, Kerf's kept as their detail (D17).</summary>
    /// <param name="everyClosedPath">The sketch's Faces from is Every closed path (<see cref="SketchFaces"/>): its faces the
    /// regions its closed curves enclose by the even-odd rule, not every region.</param>
    public static Solving Solve(SketchInput input, IReadOnlyDictionary<string, Value> values, bool everyClosedPath = false)
    {
        // The solve and its regions run outside the evaluator's operations, so the warnings Kerf raises in them are
        // kept here.
        Solving? outcome = null;
        var result = KerfWarnings.Around(() => (outcome = Solved(input, values, everyClosedPath)).Result);
        return outcome! with { Result = Explain.Value(Operations.Flow.Sketch, "Sketch", null, result) };
    }

    private static Solving Solved(SketchInput input, IReadOnlyDictionary<string, Value> values, bool everyClosedPath)
    {
        // Nothing drawn yet (D11): an empty sketch is a value, with no error and no warning, as a new sketch starts. What
        // needs faces says it has none, where it is given one.
        if (input.Items.Count == 0)
        {
            return new(Empty);
        }

        // A pattern or an offset whose source was deleted says so first: that is why there may be nothing left to draw.
        if (input.Items.FirstOrDefault(i => i.Lost is not null) is { } lost)
        {
            var refusal = new SketchInput.Refusal(lost.Node, lost.Lost!) { Code = SketchDerived.Source };
            return new(new ErrorValue(SketchDerived.Source, lost.Lost!), Refused: refusal);
        }

        if (input.Profile.Count == 0 && input.Points.Count == 0)
        {
            return new(new ErrorValue("swarf.drawing", "The sketch has no lines, circles, arcs, ellipses or splines that aren't construction, so it has no faces, and no points " +
                                                   "that aren't construction either."));
        }

        // Solved by following its model edges from where they were when it was last drawn (C20): what following met is said.
        var followed = input.Solve(values);
        var (sketch, refused, solving, said) = followed;
        if (sketch is null)
        {
            return new(new ErrorValue("swarf.drawing", refused!.Problem) { Detail = refused.Detail }, Refused: refused);
        }

        // A pattern or an offset that can't be made (C20), or what is held to a copy that isn't there: that node's error, and
        // the sketch's, never the sketch shown without it as if it were right.
        if (followed.DerivedRefused is { } wrong)
        {
            return new(new ErrorValue(wrong.Code ?? "swarf.drawing", wrong.Problem) { Warnings = [.. said] }, Refused: wrong);
        }

        var solved = solving!.Value;
        if (followed.Unfinished is { } unfinished)
        {
            // Following that couldn't be finished has no answer (C20): the sketch's error, in Swarf's words, with Kerf's where it
            // had them, and what was met on the way before it stopped. What the failure carries is only for the view.
            var shown = solved.TryGetInvalid(out var carried) ? carried : null;
            // Following's own words (SketchFollow), Swarf's; Kerf's are its detail.
            var words = unfinished.Carrying.Message;
            return new(new ErrorValue(unfinished.Code, words)
            {
                Try = unfinished.Carrying.Try, Detail = unfinished.CarryingDetail, Where = unfinished.Where, Warnings = [.. said],
            }, shown, Failed: true);
        }

        if (!solved.TryGetValue(out var solution))
        {
            // Where it stopped, the entities and constraints Kerf names in conflict are the places (D17).
            var at = solved.TryGetInvalid(out var stopped) ? stopped : null;
            // Its warnings, the fewest constraints Kerf suspects can't hold together among them, name what they're of as places.
            var named = at is null ? [] : InConflict(at.Diagnostics).Select(Explain.Sketch).ToList();
            var failed = ErrorValue.From(solved) with { Where = named };
            // Where Kerf names what holds a pattern's or an offset's copy (C20, request 36), Swarf's words say which value of
            // the pattern's can't move and what to do; Kerf's stay as the detail.
            if (followed.Failed is { } words)
            {
                failed = new ErrorValue(words.Code, words.Words + ".")
                {
                    Detail = failed.CarryingDetail ?? failed.Message, Where = [.. words.Geometry.Select(Explain.Sketch)], KerfCodes = [words.Code],
                    Try = words.Code == SketchingDiagnostics.Degenerate.Value
                        ? "Make the offset's distance less than the radius the sketch solves to, or the curve it offsets larger."
                        : "Change the dimension or constraint named, or the pattern's or offset's own value in the inspector; a pattern in a line's spacing left out is driven, set by the solve.",
                };
            }

            return new(at is null ? failed : failed with { Warnings = [.. at.Diagnostics.Where(i => i.Severity == Severity.Warning).Select(NoticeOf)] }, at, Failed: true);
        }

        var warnings = new List<Notice>(said);
        warnings.AddRange(solution.Diagnostics.Where(i => i.Severity == Severity.Warning).Select(NoticeOf));
        if (!solution.IsFullyConstrained)
        {
            warnings.Add(Free(solution));
        }

        // Its open curves (decision 2): a sketch of nothing else is a path, kept as its edges with no faces and nothing
        // said; beside faces, they're kept too, and Kerf's warning that they enclose nothing stands, as most often that's
        // a gap in an outline (said with Swarf's advice, Explain), unless Swarf's warning of crossing helpers already names them.
        // A pattern's copies and an offset's curves (C20) are the sketch's like its own: in its faces where what they stand for
        // is, open where it is, its points where it has points.
        var profile = SketchInput.ProfileWith(input.Profile, followed.Derived);
        var drawnLoose = input.Loose;
        var loose = drawnLoose.Concat(followed.Derived.Where(d => drawnLoose.Contains(d.From) && profile.Contains(d.Id)).Select(d => d.Id)).ToHashSet(StringComparer.Ordinal);
        var edges = solution.Edges(includeReferences: true).Where(e => loose.Contains(e.Id)).Select(e => (Shape)e.Edge).ToList();
        // Curves that cross where they aren't joined (C20, proposed 21 November 2026): said, with what it means for the faces.
        var ordered = input.Items.Where(i => profile.Contains(i.Id)).Select(i => i.Id).Concat(followed.Derived.Where(d => profile.Contains(d.Id)).Select(d => d.Id)).ToList();
        var crossings = Crossings.Of(ordered, solution);
        IEnumerable<Shape> faces = [];
        if (profile.Count > 0 && !profile.All(loose.Contains))
        {
            // The very curves given to Kerf, so a warning of its can be matched to the ones it names (each solve's edges are new).
            var curves = solution.Edges(includeReferences: true).Where(e => profile.Contains(e.Id)).ToList();
            var regions = Faces(curves);
            if (!regions.TryGetValue(out var made))
            {
                return new(ErrorValue.From(regions), solution);
            }

            // Every closed path (C20): of those regions, the ones inside an odd number of its closed loops; refused, naming
            // the place, where its closed paths branch or a region can't be judged.
            if (everyClosedPath)
            {
                try
                {
                    made = SketchFaces.Nested(made, curves.Select(e => (e.Id, (IShape)e.Edge)));
                }
                catch (Refused nested)
                {
                    return new(new ErrorValue(nested.Code, nested.Carrying.Said) { Try = nested.Carrying.Try }, solution);
                }
            }

            IReadOnlySet<string> helpers = new HashSet<string>();
            if (crossings.Count > 0)
            {
                var (notice, open) = Crossed(crossings, made, profile, loose, solution, everyClosedPath);
                warnings.Add(notice);
                helpers = open;
            }

            // Kerf's warning that curves enclose nothing, where Swarf's own (the helper-line form) names every curve it names, is
            // said once, by Swarf, which says what to do: matched by its code and the curves it names, never by its words.
            warnings.AddRange(Notice.Of(regions.Diagnostics.Where(d => !(helpers.Count > 0 && d.Code == ModelingDiagnostics.CurvesEncloseNothing &&
                                                                          Named(d, curves) is { Count: > 0 } named && named.All(helpers.Contains)))));
            if (SketchInput.PointsWith(input.Points, followed.Derived).Count == 0 && edges.Count == 0)
            {
                return WithNames(input, new SketchValue(made) { Warnings = warnings }, solution);
            }

            faces = made.Faces().Select(f => (Shape)f);
        }
        else if (profile.Count > 0)
        {
            // No face: every curve is open. Said, in one warning, where a face looks meant: curves that cross as an outline
            // would, ends that nearly meet, an end lying on a curve. A path whose ends are far apart, crossing and resting on
            // nothing, is a path, and says nothing (decision 2). Beside crossings, ends near one another (a grid's tails, a
            // millimetre apart) would only be noise, so only ends lying on a curve are said with them.
            var held = input.Items.Where(i => i.Kind == "on" && i.References.Count >= 1).Select(i => i.References[0]).ToHashSet(StringComparer.Ordinal);
            var openings = Crossings.Open(ordered, solution, held);
            if (crossings.Count > 0)
            {
                openings = openings with { Gaps = [] };
            }

            if (crossings.Count > 0 || openings.Any)
            {
                warnings.Add(Crossings.NoFace(crossings, openings));
            }
        }

        // The points go in the sketch as vertices of their own, beside the faces: placing the sketch moves them with it,
        // extruding ignores them (Kerf extrudes faces), and a hole node finds them (Holes.PointsOf). The C# export makes the
        // same sketch (Drawing.CSharp).
        var points = SketchInput.PointsWith(input.Points, followed.Derived).Select(p => (Shape)global::Kerf.Construction.ShapeFactory.VertexAt(solution.GlobalPoint(p)));
        return WithNames(input, new SketchValue(new Sketch(faces.Concat(edges).Concat(points))) { Warnings = warnings }, solution);
    }

    // The sketch with its named points' names on them (step 12c of docs/kerf-features.md), each where the solve put the point
    // the name is held to, by its id; or that name's error, and the sketch's, where its point is no part of the sketch.
    private static Solving WithNames(SketchInput input, SketchValue made, SketchSolution solution)
    {
        var sketch = made.Sketch;
        foreach (var item in input.Items.Where(i => i.Kind == SketchNodes.NameKind))
        {
            var reference = item.References[0];
            var entity = reference.Split('.')[0];
            var geometry = solution.Entities.FirstOrDefault(e => e.Id == entity);
            if (!SketchNodes.IsOrigin(reference) && (geometry is null || SketchGeometry.Points(geometry).All(p => p.Reference != reference)))
            {
                // A pattern's copy gone with a smaller count, or what isn't a point at all.
                var points = geometry is null ? [] : SketchGeometry.Points(geometry).Select(p => p.Reference).ToList();
                var (code, words) = geometry is null && !SketchNodes.IsAxis(reference)
                    ? (SketchNodes.CopyGone, SketchNodes.Gone(input.Items, item, entity))
                    : ("swarf.drawing", $"{item.Name} names {reference}, which isn't a point. " +
                                        (points.Count == 0 ? "Name a corner, or a point drawn there." : $"Name one of its points: {string.Join(", ", points)}."));
                return new(new ErrorValue(code, words) { Warnings = made.Warnings }, solution, Refused: new SketchInput.Refusal(item.Node, words) { Code = code });
            }

            try
            {
                sketch = PointNames.Named(sketch, (item.Name!, solution.GlobalPoint(reference)));
            }
            catch (Refused refused)
            {
                return new(new ErrorValue(refused.Code, refused.Carrying.Said) { Try = refused.Carrying.Try, Warnings = made.Warnings }, solution,
                    Refused: new SketchInput.Refusal(item.Node, refused.Carrying.Said) { Code = refused.Code });
            }
        }

        return new(ReferenceEquals(sketch, made.Sketch) ? made : new SketchValue(sketch) { Warnings = made.Warnings }, solution);
    }

    // Curves that cross in a sketch with faces: where each crossing is with an open curve and the faces are what they would
    // be without the open curves (two short lines crossed inside a circle), nothing is said of faces changing; else that the
    // faces are the areas between the crossings. The faces without the open curves are worked out only then: rarely, and
    // only where curves cross.
    // The warning, with the open curves it names as helpers (none where it says the faces changed).
    private static (Notice Notice, IReadOnlySet<string> Helpers) Crossed(IReadOnlyList<Crossings.Crossing> crossings, Sketch made, IReadOnlySet<string> profile,
        IReadOnlySet<string> loose, SketchSolution solution, bool everyClosedPath)
    {
        if (crossings.All(c => loose.Contains(c.A) || loose.Contains(c.B)) &&
            Faces(profile.Where(p => !loose.Contains(p)).ToHashSet(StringComparer.Ordinal), solution, everyClosedPath).TryGetValue(out var without) &&
            without.Faces().Count == made.Faces().Count &&
            Math.Abs(without.Faces().Sum(f => f.Area) - made.Faces().Sum(f => f.Area)) <= 1e-6 * Math.Max(1, made.Faces().Sum(f => f.Area)))
        {
            return (Crossings.Helper(crossings, loose), Crossings.Helpers(crossings, loose).ToHashSet(StringComparer.Ordinal));
        }

        return (Crossings.Cutting(crossings, made.Faces().Count), new HashSet<string>());
    }

    // The sketch's ids for the curves a diagnostic of Kerf's names, by their shapes among those given it; null where one isn't.
    private static IReadOnlyList<string>? Named(Diagnostic diagnostic, IReadOnlyList<SketchEdge> edges)
    {
        var named = new List<string>();
        foreach (var shape in diagnostic.Shapes)
        {
            if (edges.Where(e => e.Edge.AsShape().IsSame(shape)).Select(e => e.Id).FirstOrDefault() is not { } id)
            {
                return null;
            }

            named.Add(id);
        }

        return named;
    }

    /// <summary>An empty sketch: what a sketch with nothing drawn in it gives (D11).</summary>
    public static SketchValue Empty => new(new Sketch(Enumerable.Empty<Shape>()));

    // The warning on a solve with freedom left: how much, and what's free.
    // The warning on a solve with freedom left: how much, and what's free, in the maker's words. A pattern's or an offset's
    // copies (C20, request 36) move with what they stand for, so they are said with it ("hole (center.x) (and its copies in
    // row)"), never one by one: a row of a thousand is one phrase. What Swarf adds is said by the pattern's value it holds
    // ("row's spacing"), never by its id.
    private static Notice Free(SketchSolution solution)
    {
        static string RuleOf(string id) => id.Split('/')[0].Split('[')[0];
        var from = SketchDerived.ShapesOf(solution).ToDictionary(d => d.Id, d => d.From, StringComparer.Ordinal);
        var own = solution.FreeEntities.Where(f => !f.Id.Contains('/', StringComparison.Ordinal)).ToList();
        var copies = solution.FreeEntities.Where(f => f.Id.Contains('/', StringComparison.Ordinal) && !SketchDerived.IsOwn(f.Id)).ToList();
        var steps = solution.FreeEntities.Where(f => SketchDerived.IsOwn(f.Id)).Select(f => Explain.Sketch(f.Id).Description).Distinct(StringComparer.Ordinal).ToList();
        var said = new List<string>();
        foreach (var f in own)
        {
            var rules = copies.Where(c => from.GetValueOrDefault(c.Id) == f.Id).Select(c => RuleOf(c.Id)).Distinct(StringComparer.Ordinal).ToList();
            var coordinates = string.Join(", ", f.Coordinates.Select(c => c.StartsWith(f.Id + ".", StringComparison.Ordinal) ? c[(f.Id.Length + 1)..] : c));
            said.Add($"{f.Id} ({coordinates}){(rules.Count > 0 ? $" (and its copies in {string.Join(", ", rules)})" : "")}");
        }

        // Copies free where what they stand for isn't (a driven spacing moves them alone): by their pattern.
        var alone = copies.Where(c => !own.Any(f => f.Id == from.GetValueOrDefault(c.Id))).Select(c => RuleOf(c.Id)).Distinct(StringComparer.Ordinal)
            .Select(r => $"{r}'s copies").ToList();
        said.AddRange(steps);
        said.AddRange(alone);
        return new Notice(NotFullyConstrained, $"Not fully constrained: {solution.DegreesOfFreedom} degree{(solution.DegreesOfFreedom == 1 ? "" : "s")} of freedom left. " +
                                               $"Free: {string.Join("; ", said)}.")
        {
            Try = "Add dimensions or constraints until nothing is free: a Fix holds a point where it is.",
            Where = [.. own.Select(f => Explain.Sketch(f.Id)), .. solution.FreeEntities.Where(f => SketchDerived.IsOwn(f.Id)).Select(f => Explain.Sketch(f.Id)).DistinctBy(p => p.Description)],
        };
    }

    /// <summary>The faces a solution's curves enclose, of those in <paramref name="profile"/> (the curves that aren't
    /// construction).</summary>
    /// <param name="everyClosedPath">Its faces by Every closed path (<see cref="SketchFaces.Nested"/>, which throws
    /// <see cref="Refused"/> where that can't be said).</param>
    public static Result<Sketch> Faces(IReadOnlySet<string> profile, SketchSolution solution, bool everyClosedPath = false)
    {
        var curves = solution.Edges(includeReferences: true).Where(e => profile.Contains(e.Id)).ToList();
        var regions = Faces(curves);
        return everyClosedPath && regions.TryGetValue(out var made) ? Kerf.Result<Sketch>.Success(SketchFaces.Nested(made, curves.Select(e => (e.Id, (IShape)e.Edge))), regions.Diagnostics) : regions;
    }

    private static Result<Sketch> Faces(IReadOnlyList<SketchEdge> curves) => Kerf.Modeling.Operations.FindRegions(curves.Select(e => (IShape)e.Edge));

    /// <summary>The warning on a sketch with freedom left (C20).</summary>
    public const string NotFullyConstrained = "swarf.sketch-free";

    /// <summary>The codes of what a sketch says of following its model edges (C20, D11; <see cref="SketchFollow"/>): a
    /// relation's side changed on the way (a point gone to the other side of a model edge, a line or the origin, measured
    /// by a driven dimension; an angle turning the other way; a circle touching another now round it, where it was drawn
    /// inside), a warning; part of it turned over or went through nothing on the way on an unbroken path (a line now running
    /// the other way), a warning; a sketch Kerf places only loosely all of, so that following could judge none of it, a
    /// warning; and, each the sketch's error with no answer, an answer not where it was predicted at a step that couldn't be
    /// made smaller, or following not finished (too many solves, or no answer part way).</summary>
    public const string SideChanged = SketchFollow.SideChanged, FollowFlipped = SketchFollow.Flipped, FollowJumped = SketchFollow.Jumped,
                        NotFollowed = SketchFollow.NotFollowed, FollowUnchecked = SketchFollow.Unchecked;

    /// <summary>
    /// What a failed solve names as in conflict: the ids of its errors (a not-converged error's are the constraints still
    /// unmet), and the fewest constraints Kerf suspects, not certainly, can't hold together, which it gives as a warning beside the error
    /// (Kerf 0.10.0, <c>sketching.suspected-conflict</c>). Each once, in the order named.
    /// </summary>
    public static IReadOnlyList<string> InConflict(IEnumerable<Kerf.Diagnostic> issues) =>
        [.. issues.Where(i => i.Severity == Severity.Error || i.Code == SketchingDiagnostics.SuspectedConflict).SelectMany(i => i.Ids).Distinct(StringComparer.Ordinal)];

    /// <summary>One of the solver's issues as a warning: its code, its words as the detail, the entities it names.</summary>
    public static Notice NoticeOf(Kerf.Diagnostic issue) => issue.Code == SketchingDiagnostics.OtherAnswerNear ? Nearness(issue) : new(issue.Code.Value, Explain.GeneralWarning)
    {
        Detail = issue.Message,
        Where = [.. issue.Ids.Select(Explain.Sketch)],
        Unexplained = true,
    };

    /// <summary>
    /// Another answer near (Kerf request 24, asked of a sketch that follows its model edges, <see cref="SketchFollow.Nearness"/>)
    /// in Swarf's words, from its values. Where another answer is found or estimated within the distance, how far, and
    /// which constraints only just tell the two apart; where Kerf can only say it can't prove none is there (a long row of
    /// copies, or one run along a line, is beyond its proof: C20), plainly that another answer can't be ruled out, never
    /// that one is near. Either way the patterns and offsets it concerns are named, by what Kerf names or what their
    /// copies stand for (<paramref name="shapes"/>, the solution's derived geometry).
    /// </summary>
    public static Notice Nearness(Kerf.Diagnostic issue)
    {
        static string Mm(double x) => $"{InWords.Figure(x, x.ToString(x < 0.01 ? "0.######" : "0.###", System.Globalization.CultureInfo.InvariantCulture), 3)} mm";
        var within = issue.TryGetValue(SketchValues.Within, out var w) ? w : SketchFollow.Distinct;
        var apart = issue.TryGetValue(SketchValues.Apart, out var a) ? a : (double?)null;
        var found = issue.TryGetValue(SketchValues.Found, out var f) && f == 1;
        // What Kerf names, in words: the maker's own by name, what Swarf adds by the pattern's value it holds ("row's
        // spacing"), a pattern's copies as its copies ("row's copies": never one by one, a row of a thousand one phrase), each once.
        var named = issue.Ids.Select(i => i.Contains('/', StringComparison.Ordinal) && !SketchDerived.IsOwn(i) ? $"{i.Split('/')[0].Split('[')[0]}'s copies" : Explain.Sketch(i).Description)
            .Distinct(StringComparer.Ordinal).ToList();
        var which = named.Count == 0 ? "the sketch's constraints" : string.Join(", ", named);
        // The patterns and offsets concerned: only those whose own holds Kerf names.
        var patterns = issue.Ids.Where(SketchDerived.IsOwn).Select(i => i.Split('/')[0].Split('[')[0]).Distinct(StringComparer.Ordinal).ToList();
        var concerns = patterns.Count == 0 ? "" : $" It concerns {(patterns.Count == 1 ? "the pattern or offset" : "the patterns or offsets")} {string.Join(", ", patterns)}.";
        var limit = $"the {Mm(within)} Swarf can tell apart when it follows the model's edges";
        if (apart is { } d && d <= within)
        {
            var how = found ? $"lies {Mm(d)} from this one (found by solving there)" : $"lies about {Mm(d)} from this one, by Kerf's estimate";
            return new Notice(issue.Code.Value, $"Another answer of the sketch {how}, within {limit}: {which} only just tell{(named.Count == 1 ? "s" : "")} them apart, " +
                                                $"so a change to the model could land the sketch on the other with nothing else said.{concerns}")
            {
                Try = "Move the geometry those hold further apart, or dimension the position directly.",
                Detail = issue.Message,
                Where = [.. issue.Ids.Select(Explain.Sketch)],
            };
        }

        var nearest = apart is { } far ? $" (the nearest Kerf {(found ? "found" : "estimates")} is {Mm(far)} away)" : "";
        // A long row is the cause where what Kerf names is a pattern's own hold and it can estimate nothing nearer: a long
        // chain of copies, or a step held at an angle to a line, is beyond Kerf's proof (C20).
        var longRow = patterns.Count > 0 && apart is null;
        return new Notice(issue.Code.Value, $"Another answer of the sketch can't be ruled out within {limit}: Kerf can't prove that none lies that near{nearest}, " +
                                            $"so a change to the model might land the sketch on another with nothing else said. Kerf names {which}.{concerns}")
        {
            Try = longRow
                ? "A long row of copies, or one run along a line, is more than Kerf can prove clear: fewer copies, or a spacing and angle given from the sketch's X rather than driven or along a line, can be."
                : "Dimension the geometry Kerf names more directly.",
            Detail = issue.Message,
            Where = [.. issue.Ids.Select(Explain.Sketch)],
        };
    }

    /// <summary>One of the solver's errors, as the error of the node it names: its code, its words as the detail.</summary>
    public static ErrorValue ErrorOf(Kerf.Diagnostic issue) => Explain.Error(Operations.Flow.Sketch, "Sketch", null, new ErrorValue(issue.Code.Value, Explain.General)
    {
        Detail = issue.Message,
        Where = [.. issue.Ids.Select(Explain.Sketch)],
        KerfCodes = [issue.Code.Value],
        Unexplained = true,
    });

    /// <summary>
    /// The faces a solution's curves enclose, construction left out: the node's result, and the faces sketch mode shows
    /// as a drag goes (the same call, so what's seen while dragging is what letting go will give).
    /// </summary>
    /// <param name="everyClosedPath">By Every closed path: throws <see cref="Refused"/> where that can't be said.</param>
    public static Result<Sketch> Faces(Drawing drawing, SketchSolution solution, bool everyClosedPath = false) =>
        Faces(SketchDerived.With(solution, drawing.Profile), solution, everyClosedPath);
}
