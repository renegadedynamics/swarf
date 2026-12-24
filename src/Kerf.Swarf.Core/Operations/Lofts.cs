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
/// read back from Kerf's report, so a loft that didn't make it is refused rather than shown as if it had (<see cref="Held"/>);
/// and that a rail or a centreline is a path as a Sweep's is, one connected run (<see cref="Following"/>).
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

    /// <summary>A loft told to join at named points whose sections have none, or have lost them.</summary>
    public const string NoNames = "swarf.loft-no-names";

    /// <summary>A name that isn't on every section, or not on its outline.</summary>
    public const string NameMissing = "swarf.loft-name-missing";

    /// <summary>One name on two points of a section.</summary>
    public const string NameTwice = "swarf.loft-name-twice";

    /// <summary>Named points of one outline that all share a corner, so nothing says where round it the loft starts.</summary>
    public const string NamesShare = "swarf.loft-names-share";

    /// <summary>A loft built with a named point, or a corner between two, joined to another place than its own.</summary>
    public const string NamesMissed = "swarf.loft-names-missed";

    /// <summary>The warning of a loft whose sections have names it doesn't join by.</summary>
    public const string NamesUnused = "swarf.loft-names-unused";

    /// <summary>A loft told to follow rails, given none.</summary>
    public const string NoRails = "swarf.loft-no-rails";

    /// <summary>A loft built off one of its rails, by Kerf's report or by the solid itself.</summary>
    public const string RailMissed = "swarf.loft-rail-missed";

    /// <summary>A loft Kerf's own report says isn't square to its centreline.</summary>
    public const string CentrelineMissed = "swarf.loft-centreline-missed";

    /// <summary>The warning of a section that isn't square to the centreline, where the loft can't be either.</summary>
    public const string SectionTilted = "swarf.loft-section-tilted";

    /// <summary>One curve given as two of a loft's rails.</summary>
    public const string RailTwice = "swarf.loft-rail-twice";

    /// <summary>What a closed ring is refused by where its list isn't one it can go round.</summary>
    public const string Ring = "swarf.loft-ring";

    /// <summary>A ring joined by shape whose corners don't come back to themselves, so that one pair of sections is joined
    /// otherwise than those two would be alone.</summary>
    public const string RingTurned = "swarf.loft-ring-turned";

    /// <summary>The warning of a loft at named points that joins without names its sections' points had, as steps on the way
    /// dropped them.</summary>
    public const string NamesDropped = "swarf.loft-names-dropped";

    /// <summary>The warning of a section or a rail that is off in the List it comes in, and so was left out.</summary>
    public const string ItemOff = "swarf.loft-item-off";

    /// <summary>A loft that carries on a curvature, which took longer than it was given.</summary>
    public const string OutOfTime = "swarf.loft-out-of-time";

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

    // How near its rail the loft must run where it is measured, in millimetres; how near it is proved to run everywhere between,
    // in millimetres or as a share of the rail's length, whichever is more; and how nearly square to its centreline. Kerf
    // fits a centreline to 5e-8 mm, which over a section a hundredth of a millimetre across is 5e-6 rad.
    private const double RailHeld = 1e-5, RailProved = 1e-3, RailProvedShare = 1e-6, SquareHeld = 1e-5;

    // How much further than two sections alone a pair of a ring's may turn and still be joined as they are, in degrees.
    private const double TurnedMore = 1;

    // A section leaning less than this from square to the centreline, in degrees, leans by rounding, not by how it was drawn.
    private const double LeastTilt = 0.01;

    /// <summary>The loft through a list's items, as the exported code makes it before any target: the node's own three steps,
    /// Kerf's warnings and Swarf's kept as every step's are (<see cref="Warned"/>).</summary>
    /// <param name="named">Join corners is At named points.</param>
    /// <param name="rails">The rails it follows, if any.</param>
    /// <param name="centreline">The centreline it is kept square to, if any.</param>
    /// <param name="sectionsOff">Which items of the sections' List are off, counted from 1 (<see cref="LeftOut"/>).</param>
    /// <param name="railsOff">The same of the rails'.</param>
    /// <param name="gone">Gives the names a section's points lost on the way to it (PointNames.GoneFrom), for a loft at named points.</param>
    /// <param name="seconds">How long it may take, where it carries on a curvature (<see cref="InTime"/>).</param>
    public static Part Made(System.Collections.Generic.IEnumerable<object> items, ModelLoftOptions options, bool named = false, System.Collections.IEnumerable? rails = null,
        object? centreline = null, int[]? sectionsOff = null, int[]? railsOff = null,
        System.Func<object, System.Collections.Generic.IReadOnlyList<(string Step, System.Collections.Generic.IReadOnlyList<string> Names)>>? gone = null, double seconds = 20)
    {
        System.Collections.Generic.IReadOnlyList<object> given = [.. items];
        var sections = SectionsOf(given, options.Closed);
        options = Following(options, rails, centreline);
        var lofted = Warned.Value(InTime(options, seconds, o => Joining(given, sections, o, named)));
        Warned.Keep([.. Held(lofted, sections, options), .. named ? [] : Unjoined(given, sections)]);
        foreach (var words in new[] { LeftOut("sections", sectionsOff ?? []), LeftOut("rails", railsOff ?? []) }.OfType<string>())
        {
            Warned.Add("swarf.loft-item-off", words);
        }

        if (named && gone is not null && Without(given.SelectMany(gone)) is { } without)
        {
            Warned.Add("swarf.loft-names-dropped", without);
        }

        return lofted.Part;
    }

    /// <summary>A loft made in the time given it, where it is to carry on a curvature: the proof that it does can go on for minutes, and Kerf
    /// has no limit of time of its own. Any other loft takes as long as it takes. The longer it may take, the more Kerf may do to prove it, as
    /// Kerf counts its work out: else a loft refused for want of work would be refused again however long it was given.</summary>
    /// <param name="seconds">How long; 20 is the usual, for the work Kerf allows itself.</param>
    public static T InTime<T>(ModelLoftOptions options, double seconds, System.Func<ModelLoftOptions, T> made)
    {
        if (options.Start is not SectionCondition.Curvature && options.End is not SectionCondition.Curvature)
        {
            return made(options);
        }

        static string Said(double x) => x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var outer = global::Kerf.Cancellation.Current;
        try
        {
            // Kerf takes no limit of nought.
            using (global::Kerf.Cancellation.Within(System.TimeSpan.FromSeconds(System.Math.Max(1e-3, seconds))))
            {
                return made(options with { WorkLimitScale = System.Math.Max(1, seconds / 20) });
            }
        }
        catch (System.OperationCanceledException) when (!outer.IsCancellationRequested)
        {
            throw new Refused("swarf.loft-out-of-time", $"The time ran out ({(seconds < 60 ? $"{Said(seconds)} seconds" : $"{Said(seconds / 60)} minutes")}) making the loft and proving that it bends as the faces do, so it was refused unfinished. Nothing was found wrong with it.",
                seconds < 600 ? "Choose a longer Try for (under More options). A busy computer takes longer, so the same loft tried again when it is quiet may build."
                    : "Try the same loft again when the computer is quiet; or make that end Carry on faces, without their curvature, which needs no such proof.") { RanOutOfTime = true };
        }
    }

    /// <summary>Kerf's loft with its corners joined as asked: at named points, or by itself; a ring joined by shape held to
    /// joining every pair as those two sections are joined alone.</summary>
    public static global::Kerf.Result<LoftedPart> Joining(System.Collections.Generic.IReadOnlyList<object> items, System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options, bool named) =>
        named ? AtNames(items, sections, options) : options.Closed && options.CornerPairing == CornerPairing.Matched ? RoundByShape(sections, options) : Lofted(sections, options);

    /// <summary>What a loft at named points says of the names its sections' points lost on the way to it, or null where they lost
    /// none: it joins at those that are left, which may not be how it was meant.</summary>
    public static string? Without(System.Collections.Generic.IEnumerable<(string Step, System.Collections.Generic.IReadOnlyList<string> Names)> gone)
    {
        static string And(System.Collections.Generic.IReadOnlyList<string> all) => all.Count == 1 ? all[0] : $"{string.Join(", ", all.Take(all.Count - 1))} and {all[^1]}";
        var steps = gone.GroupBy(g => g.Step).Select(by => (Step: by.Key, Names: by.SelectMany(g => g.Names).Distinct(System.StringComparer.Ordinal).Order(System.StringComparer.Ordinal).ToList())).ToList();
        if (steps.Count == 0)
        {
            return null;
        }

        var said = And([.. steps.Select(s => $"{s.Step} dropped the name{(s.Names.Count == 1 ? "" : "s")} {And(s.Names)}")]);
        return $"{char.ToUpperInvariant(said[0])}{said[1..]} from the points of this loft's sections, so it joins them without {(steps.Sum(s => s.Names.Count) == 1 ? "it" : "them")}.";
    }

    /// <summary>What is said of the items of a List that are off, and so were left out, or null where none is: a loft without one
    /// of its sections or rails is another loft.</summary>
    public static string? LeftOut(string input, System.Collections.Generic.IReadOnlyList<int> items) => items.Count == 0 ? null
        : items.Count == 1 ? $"Item {items[0]} of the list of {input} is off, so the loft was made without it."
        : $"Items {string.Join(", ", items.Take(items.Count - 1))} and {items[^1]} of the list of {input} are off, so the loft was made without them.";

    /// <summary>The same loft, following rails, a centreline or both: each a path as a Sweep's is (a curve, a sketch's open
    /// curves, edges picked on a solid), so one connected run, or refused by its number. Which way it runs is no matter to a
    /// loft.</summary>
    public static ModelLoftOptions Following(ModelLoftOptions options, System.Collections.IEnumerable? rails = null, object? centreline = null)
    {
        if (rails is not null)
        {
            options = options with { Rails = [.. rails.Cast<object>().Select((rail, n) => new LoftRail(Track(rail, $"Rail {n + 1}")))] };
            if (options.Rails.IsEmpty)
            {
                throw new Refused("swarf.loft-no-rails", "The loft is to follow rails, and its list of them has none in it, or none that is on.",
                    "Add a rail to the list: a curve that crosses every section's outline. Or set Follow to The sections alone.");
            }

            for (var n = 1; n < options.Rails.Length; n++)
            {
                for (var before = 0; before < n; before++)
                {
                    if (Alike(options.Rails[before].Path, options.Rails[n].Path))
                    {
                        throw new Refused("swarf.loft-rail-twice", $"Rail {n + 1} is the same curve as rail {before + 1}.", "Take one of them out of the list.");
                    }
                }
            }
        }

        return centreline is null ? options : options with { Centerline = Track(centreline, "The centreline") };
    }

    // Whether two rails lie along each other from end to end, either way.
    private static bool Alike(Curve a, Curve b)
    {
        bool Same(bool back) => Enumerable.Range(0, 17).All(k => a.PositionAt(k / 16.0).DistanceTo(b.PositionAt(back ? 1 - k / 16.0 : k / 16.0)) <= RailHeld);
        return System.Math.Abs(a.Length - b.Length) <= RailHeld && (Same(false) || Same(true));
    }

    private static Curve Track(object given, string what)
    {
        if (given is not (Sketch or System.Collections.Generic.IEnumerable<Edge> or System.Collections.Generic.IEnumerable<Curve> or System.ValueTuple<ModelShape, ShapeList<Edge>>))
        {
            throw new Refused("swarf.wrong-argument", $"{what} isn't a curve, a sketch's curves or edges.", "Give a curve, a sketch of one curve, or edges picked on a solid that join end to end.");
        }

        try
        {
            return new Curve(SpaceCurves.CourseOf(given).Stretches.Select(s => s.Run));
        }
        catch (Refused refused)
        {
            throw new Refused(refused.Code, $"{what} isn't one curve to follow. {refused./*<*/Carrying./*>*/Said}", refused./*<*/Carrying./*>*/Try);
        }
    }

    /// <summary>
    /// Kerf's loft joined at the sections' named points: its tags. Every section with edges has every name, once, on its
    /// outline or a hole's, or the loft is refused; a point takes none, as the loft runs to it from everywhere. Between two
    /// neighbouring named points the corners join in order where both sections have as many there (Kerf's connectors), and
    /// by how far round they are where they haven't, which is Kerf's own rule. So one name says only where to start, and the
    /// rest follow in order. An outline or a hole with no name joins as if the loft had none.
    /// </summary>
    public static global::Kerf.Result<LoftedPart> AtNames(System.Collections.Generic.IReadOnlyList<object> items, System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options)
    {
        var outlines = sections.Select((s, n) => s.Type == ShapeKind.Vertex ? null : new Outline(n, (Sketch)items[n])).ToList();
        var edged = outlines.OfType<Outline>().ToList();
        var names = edged.SelectMany(o => o.Section.Tags).Distinct(System.StringComparer.Ordinal).Order(System.StringComparer.Ordinal).ToList();
        if (names.Count == 0)
        {
            throw new Refused("swarf.loft-no-names", "The loft joins at named points, and no section has one.",
                "Name the point to start from on every section, with the same name: in the sketch, or with Name a point, after any step that makes a new sketch of it, " +
                "as such a step doesn't keep names (it says which it dropped). Or set Join corners to By shape.");
        }

        foreach (var outline in edged)
        {
            foreach (var name in names)
            {
                outline.Find(name, edged.First(o => o.Section.Tags.Contains(name)).Number);
            }
        }

        // A point two names share, on any section, can't be where the loft starts round: another of that outline's is.
        var sharing = names.Where(a => names.Any(b => a != b && edged.Any(o => o.At[a].DistanceTo(o.At[b]) <= Same))).ToList();
        foreach (var together in edged.SelectMany(o => names.GroupBy(n => o.On[n].Loop)).Where(g => g.Count() > 1 && g.All(sharing.Contains)))
        {
            throw new Refused("swarf.loft-names-share", $"The points named {string.Join(" and ", together)} share a corner of a section, and no other point of that outline is named, so where the loft starts round it can't be told.",
                "Name one more corner of that outline, on every section, that no other name is on.");
        }

        // Which way round a section runs is seen along the loft there: from the section before it to the one after.
        var middles = sections.Select((x, n) => outlines[n]?.Centre ?? x.Center()).ToList();
        // In a ring the last section is followed by the first, and is before it.
        int Next(int n) => (n + 1) % outlines.Count;
        Vector3D Along(int n) => options.Closed ? middles[Next(n)] - middles[(n + middles.Count - 1) % middles.Count]
            : middles[System.Math.Min(n + 1, middles.Count - 1)] - middles[System.Math.Max(n - 1, 0)];
        var pairs = Enumerable.Range(0, options.Closed ? outlines.Count : outlines.Count - 1).Select(n => outlines[n] is { } from && outlines[Next(n)] is { } to
            ? Between(from, to, names, sharing, sameWay: from.Forward(Along(n)) == to.Forward(Along(Next(n)))) : []).ToList();

        // The names that share no corner first, as Kerf starts the loft's sides at the first.
        var result = Ordered(sections, options with { Tags = [.. names.OrderBy(n => sharing.Contains(n) ? 1 : 0)] }, pairs,
            [.. sections.Select((x, n) => x.Type == ShapeKind.Vertex ? x : (IShape)items[n])]);
        if (result.TryGetValue(out var lofted))
        {
            Joined(lofted, outlines, names, pairs);
        }

        return result;
    }

    // Kerf's loft with the corners between names joined in order. On a bend, which way round a section runs can be nearer
    // than a rule of Swarf's can tell, and Kerf is the judge: the two ways differ only where three points or more are joined
    // round one loop, and three joined the wrong way round cross, which Kerf refuses, naming the pair, before it builds
    // anything. So a pair refused is tried the other way, once; what Kerf then builds is the right way, and what it
    // refuses both ways is refused. The way that joins more is tried first, as only a way with joins can be refused.
    private static global::Kerf.Result<LoftedPart> Ordered(System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options,
        System.Collections.Generic.List<System.Collections.Generic.List<System.Collections.Generic.List<(Point3D From, Point3D To)>>> pairs, System.Collections.Generic.IReadOnlyList<IShape> tagged)
    {
        var joined = pairs.SelectMany((ways, n) => ways.Count == 0 ? [] : ways[0].Select(c => new LoftConnector(n, new SectionPoint.Near(c.From), new SectionPoint.Near(c.To))));
        var result = Lofted(sections, options with { Connectors = [.. joined] }, tagged: tagged);
        if (result.Diagnostics.FirstOrDefault(d => d.IsError) is { } crossed && crossed.Code.Value == "modeling.loft-connectors-cross" &&
            crossed.TryGetValue("section", out var at) && (int)at < pairs.Count && pairs[(int)at].Count > 1)
        {
            pairs[(int)at].RemoveAt(0);
            return Ordered(sections, options, pairs, tagged);
        }

        return result;
    }

    // The solid held to its names: an edge of it runs from each named point, and each corner joined between two, to its own on
    // the next section, as Kerf says every joined line is an edge. Read from the solid, not from what was asked for.
    private static void Joined(LoftedPart lofted, System.Collections.Generic.IReadOnlyList<Outline?> outlines, System.Collections.Generic.IReadOnlyList<string> names,
        System.Collections.Generic.List<System.Collections.Generic.List<System.Collections.Generic.List<(Point3D From, Point3D To)>>> pairs)
    {
        var edges = lofted.Part.Edges().ToList();
        // Round a ring every place is reached from every other, the long way if not the short, so there an edge's run shows only that
        // the two are on one line; which pair joins them is Kerf's report's to say as well.
        var ring = pairs.Count == outlines.Count;
        var joins = lofted.Report.Connectors.Concat(lofted.Report.Holes.SelectMany(h => h.Connectors)).ToList();
        bool Reported(int pair, Point3D a, Point3D b) => joins.Any(j => j.Section == pair && j.From.DistanceTo(a) <= 1e-5 && j.To.DistanceTo(b) <= 1e-5);
        for (var n = 0; n < pairs.Count; n++)
        {
            var next = (n + 1) % outlines.Count; // a ring's last section joins its first
            if (outlines[n] is not { } from || outlines[next] is not { } to)
            {
                continue;
            }

            foreach (var (a, b, what) in names.Select(x => (from.At[x], to.At[x], $"the point named {x}")).Concat(pairs[n].Take(1).SelectMany(w => w).Select(c => (c.From, c.To, "a corner between named points"))))
            {
                if (!Runs(edges, a, b) || ring && !Reported(n, a, b))
                {
                    throw new Refused("swarf.loft-names-missed", $"The loft was built with {what} on section {n + 1} joined to another place on section {next + 1} than its own, so it was refused.",
                        "Name more of the corners, on every section; and please report it, with the file.");
                }
            }
        }
    }

    // Whether the solid has an edge from one place to another, or edges that carry straight on from one to the next: along a
    // centreline Kerf cuts a loft's faces between sections, where a straight meets a bend, and every joined line with them.
    private static bool Runs(System.Collections.Generic.IReadOnlyList<Edge> edges, Point3D from, Point3D to)
    {
        const double near = 1e-5, straightOn = 0.9999;
        static double Off(Edge e, Point3D p) => ((Shape)e).DistanceTo(p);
        foreach (var first in edges.Where(e => Off(e, from) <= near))
        {
            var (edge, at) = (first, from);
            for (var steps = 0; steps < edges.Count; steps++)
            {
                if (Off(edge, to) <= near)
                {
                    return true;
                }

                var backwards = edge.PositionAt(0).DistanceTo(at) > near;
                at = edge.PositionAt(backwards ? 0 : 1);
                var way = edge.TangentAt(backwards ? 0 : 1) * (backwards ? -1 : 1);
                double On(Edge e) => e.PositionAt(0).DistanceTo(at) <= near ? e.TangentAt(0).Dot(way) : e.PositionAt(1).DistanceTo(at) <= near ? -e.TangentAt(1).Dot(way) : -1;
                var here = edge;
                var onwards = edges.Where(e => !e.IsSame(here) && On(e) > straightOn).ToList();
                if (onwards.Count == 0)
                {
                    break;
                }

                edge = onwards.MaxBy(On);
            }
        }

        return false;
    }

    // A ring joined by shape. Kerf joins each pair in turn, and closes a ring only where the corners, followed all the way
    // round, come back to themselves; where they'd come back to others, it joins one pair otherwise, twisting it back, and says
    // nothing. So each pair is held to how those two sections are joined alone. Where one isn't so, Kerf is given that pair's
    // own joins and tried again, which settles a ring where two ways are as good (a square to one turned 45 degrees); where that only
    // moves the twist to another pair, no ring of these sections is joined by shape, and it is refused.
    private static global::Kerf.Result<LoftedPart> RoundByShape(System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options)
    {
        var result = Lofted(sections, options);
        if (!result.TryGetValue(out var ring))
        {
            return result;
        }

        var alone = Enumerable.Range(0, sections.Count).Select(n => Alone(sections[n], sections[(n + 1) % sections.Count])).ToList();
        if (Twisted(ring.Report, alone, sections) is not { } off)
        {
            return result;
        }

        if (alone[off.Pair] is { } own)
        {
            var joins = own.Values.SelectMany(j => j).Select(j => new LoftConnector(off.Pair, new SectionPoint.Near(j.From), new SectionPoint.Near(j.To)));
            var again = Lofted(sections, options with { Connectors = [.. joins] });
            if (again.TryGetValue(out var settled) && Twisted(settled.Report, alone, sections) is null)
            {
                return again;
            }
        }

        static string Degrees(double x) => System.Math.Round(System.Math.Abs(x)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        throw new Refused("swarf.loft-ring-turned", $"The sections can't all be joined by shape: followed round the ring, their corners don't come back to where they started. " +
            $"Section {off.Pair + 1} would twist {Degrees(off.Turn)}° to section {(off.Pair + 1) % sections.Count + 1}{(alone[off.Pair] is null ? "" : $", where by shape it is {Degrees(off.Alone)}°")}, so the loft was refused.",
            "Turn the sections so that the last lies nearly as the first does, as every other pair does. Or set Join corners to At named points, and name a corner alike on every section, to say which runs to which.");
    }

    // Which points of two sections a loft of those two alone joins, by shape: the outline's (-1), and each hole's, by its place in the
    // first section. Null where the two can't be lofted. A trial: only the places are kept, and its warnings are of no loft.
    private static System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<(Point3D From, Point3D To)>>? Alone(Shape one, Shape other) => Warned.Trying(() =>
    {
        if (!Lofted([one, other], new ModelLoftOptions { Interpolation = LoftInterpolation.Straight }).TryGetValue(out var pair))
        {
            return null;
        }

        var joined = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<(Point3D From, Point3D To)>> { [-1] = [.. pair.Report.Connectors.Select(c => (c.From, c.To))] };
        foreach (var hole in pair.Report.Holes)
        {
            joined[hole.InnerWires[0]] = [.. hole.Connectors.Select(c => (c.From, c.To))];
        }

        return joined;
    });

    // The first pair of a ring's sections joined otherwise than alone, and turned further by it than they are alone (as far either
    // way is as good): its outline, or a hole. Two that can't be lofted alone are allowed an eighth of a turn.
    private static (int Pair, double Turn, double Alone)? Twisted(LoftReport ring, System.Collections.Generic.IReadOnlyList<System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<(Point3D From, Point3D To)>>?> alone, System.Collections.Generic.IReadOnlyList<Shape> sections)
    {
        var faces = sections.Select(s => s.Faces()[0]).ToList();
        // By the length of their edges: Kerf's own centre of a wire is one of its corners.
        static Point3D Middle(Wire round)
        {
            var places = ((Shape)round).Edges().SelectMany(e => Enumerable.Range(0, 8).Select(k => (At: e.PositionAt((k + 0.5) / 8), e.Length))).ToList();
            var all = places.Sum(p => p.Length);
            return new Point3D(places.Sum(p => p.At.X * p.Length) / all, places.Sum(p => p.At.Y * p.Length) / all, places.Sum(p => p.At.Z * p.Length) / all);
        }

        var middles = faces.Select(f => Middle(Warned.Value(f.OuterWire()))).ToList();
        System.Collections.Generic.List<(Point3D From, Point3D To)>? Own(int pair, int loop) => alone[pair] is { } of && of.TryGetValue(loop, out var joined) ? joined : null;
        for (var n = 0; n < sections.Count; n++)
        {
            var next = (n + 1) % sections.Count;
            var way = middles[next] - middles[n];
            var loops = new[] { (Joins: ring.Connectors, Own: Own(n, -1), From: middles[n], To: middles[next]) }.Concat(ring.Holes.Select(hole =>
                (Joins: hole.Connectors, Own: Own(n, hole.InnerWires[n]), From: Middle(faces[n].InnerWires()[hole.InnerWires[n]]), To: Middle(faces[next].InnerWires()[hole.InnerWires[next]]))));
            foreach (var (joins, own, from, to) in loops)
            {
                System.Collections.Generic.List<(Point3D From, Point3D To)> here = [.. joins.Where(c => c.Section == n).Select(c => (c.From, c.To))];
                if (here.Count == 0 || own is { } same && here.Count == same.Count && here.All(c => same.Any(o => o.From.DistanceTo(c.From) <= RailHeld && o.To.DistanceTo(c.To) <= RailHeld)))
                {
                    continue;
                }

                var turn = Turn(here, from, to, faces[n].NormalAt(), faces[next].NormalAt(), way);
                var by = own is { } theirs ? Turn(theirs, from, to, faces[n].NormalAt(), faces[next].NormalAt(), way) : 45;
                if (System.Math.Abs(turn) > System.Math.Abs(by) + TurnedMore)
                {
                    return (n, turn, by);
                }
            }
        }

        return null;
    }

    // How far joins turn about the way between two sections, in degrees, from the one's middle to the other's: the second section stood
    // square with the first, by the least tilt that does it.
    private static double Turn(System.Collections.Generic.IEnumerable<(Point3D From, Point3D To)> joins, Point3D from, Point3D to, Vector3D facing, Vector3D next, Vector3D way)
    {
        (facing, next) = (facing.Dot(way) < 0 ? facing * -1 : facing, next.Dot(way) < 0 ? next * -1 : next);
        var (axis, cosine) = (next.Cross(facing), next.Dot(facing));
        Vector3D Stood(Vector3D v) => v * cosine + axis.Cross(v) + axis * (axis.Dot(v) / System.Math.Max(1 + cosine, 1e-9));
        var (across, along) = (0.0, 0.0);
        foreach (var join in joins)
        {
            var (a, b) = (join.From - from, Stood(join.To - to));
            across += a.Cross(b).Dot(facing);
            along += a.Dot(b);
        }

        return System.Math.Atan2(across, along) * 180 / System.Math.PI;
    }

    /// <summary>The warning where every section has a point of one name, and the loft isn't set to join at them: a name is only
    /// ever for a loft, so it was most likely meant.</summary>
    public static System.Collections.Generic.IEnumerable<global::Kerf.Diagnostic> Unjoined(System.Collections.Generic.IReadOnlyList<object> items, System.Collections.Generic.IReadOnlyList<Shape> sections)
    {
        var named = sections.Select((s, n) => s.Type == ShapeKind.Vertex ? null : ((Sketch)items[n]).Tags).OfType<System.Collections.Generic.IReadOnlyList<string>>().ToList();
        if (named.Count > 1 && named[0].FirstOrDefault(name => named.All(t => t.Contains(name))) is { } both)
        {
            yield return global::Kerf.Diagnostic.Warning(new global::Kerf.DiagnosticCode("swarf.loft-names-unused"),
                $"Every section has a point named {both}, and the loft doesn't join them, as its Join corners isn't At named points.");
        }
    }

    /// <summary>Kerf's loft through the sections, its result as Kerf gives it. An edge or an axis gives a line, and which way
    /// along it is nobody's choice: only one way leaves the first section for the next, or goes on into the last. So where
    /// Kerf finds a direction pointing back, it is turned round, and any other failure is Kerf's to say. Kerf checks both
    /// before it builds anything.</summary>
    public static global::Kerf.Result<LoftedPart> Lofted(System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options, int turned = 0,
        System.Collections.Generic.IReadOnlyList<IShape>? tagged = null)
    {
        PointEnds(sections, options);
        // The sketches themselves where the loft joins at their names, which are the sketch's, not its bare shape's.
        var result = tagged is null ? global::Kerf.Modeling.Operations.Loft(sections, options) : global::Kerf.Modeling.Operations.Loft(tagged, options);
        return turned < 2 && TurnedRound(result.Diagnostics, options) is { } round ? Lofted(sections, round, turned + 1, tagged) : result;
    }

    /// <summary>Both ends, the rails and the centreline held to what was asked of them, refused where one isn't so; and what there
    /// is to warn of.</summary>
    public static System.Collections.Generic.List<global::Kerf.Diagnostic> Held(LoftedPart lofted, System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options) =>
        [.. Followed(lofted, sections, options), .. Held(lofted.Report, sections)];

    /// <summary>Both ends alone, from Kerf's report, which a surface's loft gives too.</summary>
    public static System.Collections.Generic.List<global::Kerf.Diagnostic> Held(LoftReport report, System.Collections.Generic.IReadOnlyList<Shape> sections) =>
        [.. new[] { (End: report.Start, First: true), (End: report.End, First: false) }
            .SelectMany(e => e.End is null ? [] : Held(e.End, e.First, sections[e.First ? 0 : ^1].Type == ShapeKind.Vertex))];

    /// <summary>What Kerf is given for a list's items: sketches of one face each, and a point (a vector, or a sketch of one
    /// point alone) first or last, where the loft closes to a tip; refused by its place in the list where it is neither.</summary>
    /// <param name="closed">Whether the last section runs on to the first, in a ring, which has no end to be a point.</param>
    public static System.Collections.Generic.List<Shape> SectionsOf(System.Collections.Generic.IReadOnlyList<object> items, bool closed = false)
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
            Sketch s when s.Faces().Count == 0 => throw new Refused("swarf.no-faces", $"Section {n + 1} has no faces, so there's nothing to loft through.",
                "Draw a closed shape in its sketch; or, for a tip, one point and nothing else, first or last."),
            Sketch s when s.Faces().Count > 1 => throw new Refused("swarf.loft", $"Section {n + 1} has {s.Faces().Count} separate faces, and a loft carries one from section to section.",
                "Draw each in a sketch of its own and make a loft of each, joining them after; or join them into one shape."),
            Sketch s => (Shape)s.Shape,
            _ => throw new Refused("swarf.wrong-argument", $"Sections must all be sketches, or a point first or last; item {n} is neither."),
        }).ToList();
        if (closed)
        {
            Round(sections);
        }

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

    // What a ring can go round: three sections or more, each with edges, and the first given once.
    private static void Round(System.Collections.Generic.IReadOnlyList<Shape> sections)
    {
        if (sections.Count < 3)
        {
            throw new Refused("swarf.loft-ring", $"A ring needs at least three sections to go round; the list has {sections.Count}.",
                "Add another part-way round, in order; or set Ends to Open.");
        }

        if (sections.Select((s, n) => (Shape: s, Number: n + 1)).FirstOrDefault(s => s.Shape.Type == ShapeKind.Vertex) is { Number: > 0 } point)
        {
            throw new Refused("swarf.loft-ring", $"Section {point.Number} is a point, and a ring has no end to close to one.",
                "Give that section a shape, take it out, or set Ends to Open.");
        }

        var (first, last) = (sections[0], sections[^1]);
        if (first.Center().DistanceTo(last.Center()) < 1e-4 && first.Faces()[0].NormalAt() is var a && last.Faces()[0].NormalAt() is var b && a.Cross(b).Magnitude < 1e-6)
        {
            throw new Refused("swarf.loft-ring", "The last section lies where the first does, and a ring goes back to its first section by itself.",
                "Take the last section out of the list.");
        }
    }

    // How near two points are to be one: as near as a named point lies to its outline (PointNames).
    private const double Same = 1e-6;

    // A section's outline and holes, each a round of edges with its corners counted along it, and its named points on them.
    private sealed class Outline
    {
        public Outline(int index, Sketch section)
        {
            (Number, Section) = (index + 1, section);
            var face = section.Faces()[0];
            Centre = face.Center();
            var normal = face.NormalAt(Centre);
            Facing = new Vector3D(normal.X, normal.Y, normal.Z);
            Loops = [.. face.InnerWires().Prepend(Warned.Value(face.OuterWire())).Select(w => new Loop([.. w.Edges()]))];
        }

        public int Number { get; }

        public Sketch Section { get; }

        public Point3D Centre { get; }

        /// <summary>The way its plane faces.</summary>
        public Vector3D Facing { get; }

        /// <summary>Whether its outline runs one way or the other, seen along a direction.</summary>
        public bool Forward(Vector3D along) => Loops[0].Turns(along);

        public System.Collections.Generic.IReadOnlyList<Loop> Loops { get; }

        public System.Collections.Generic.Dictionary<string, Point3D> At { get; } = [];

        // Which loop a name's point is on (0 the outline, then the holes), and how far round: 2.5 is half way along the edge
        // after corner 2.
        public System.Collections.Generic.Dictionary<string, (int Loop, double Round)> On { get; } = [];

        public void Find(string name, int also)
        {
            var tagged = Section.TaggedPoints(name);
            if (!tagged.IsSuccess)
            {
                // A name in other letters is likely the one meant, and joining it unasked would be a guess.
                throw Section.Tags.FirstOrDefault(t => string.Equals(t, name, System.StringComparison.OrdinalIgnoreCase)) is { } alike
                    ? new Refused("swarf.loft-name-missing", $"Section {Number} has a point named {alike}, and section {also} one named {name}: a name must be written the same on every section.",
                        $"Rename one of them, so both are {name}.")
                    : new Refused("swarf.loft-name-missing", $"Section {Number} has no point named {name}, which section {also} has. A loft that joins at named points needs each name on every section.",
                        $"Name the point of section {Number} that {name} is to join, or take the name {name} off the others. If it was named before a step that makes a new sketch of it (a Cut, a Scale, a Round corners), " +
                        "which doesn't keep names and says which it dropped, name it again after that step, with Name a point.");
            }

            // One place counts once, however many vertices are there; and only on the outline or a hole, which is all a loft joins.
            var points = Warned.Value(tagged).Select(t => t.Point).ToList();
            var on = points.Where(p => Loops.Any(l => l.Place(p) is not null)).ToList();
            if (on.Count > 0 && on.Any(p => p.DistanceTo(on[0]) > Same))
            {
                throw new Refused("swarf.loft-name-twice", $"Section {Number} has more than one point named {name}, so which one to join can't be told.", "Give each point a name of its own.");
            }

            points = on.Count > 0 ? on : points;
            At[name] = points[0];
            for (var n = 0; n < Loops.Count; n++)
            {
                if (Loops[n].Place(points[0]) is { } round)
                {
                    On[name] = (n, round);
                    return;
                }
            }

            throw new Refused("swarf.loft-name-missing", $"The point named {name} isn't on section {Number}'s outline, nor a hole's, so nothing there can be joined.", "Name a corner of the section, or a point on its edge.");
        }
    }

    // One round of a section's edges, in order.
    private sealed class Loop
    {
        private readonly System.Collections.Generic.List<(Edge Edge, bool Back)> _edges = [];

        public Loop(System.Collections.Generic.IReadOnlyList<Edge> edges)
        {
            // Kerf gives a wire's edges in order round it; which way each runs is read from where it meets the next.
            foreach (var first in new[] { false, true })
            {
                _edges.Clear();
                var back = first;
                foreach (var edge in edges)
                {
                    back = _edges.Count == 0 ? first : edge.PositionAt(0).DistanceTo(End(_edges[^1])) > Same;
                    _edges.Add((edge, back));
                }

                if (Enumerable.Range(0, edges.Count).All(n => Start(_edges[n]).DistanceTo(End(_edges[(n + edges.Count - 1) % edges.Count])) <= Same))
                {
                    break;
                }
            }

            // A circle's one vertex is where it was drawn from, not a corner.
            Corners = edges.Count == 1 ? [] : [.. _edges.Select(Start)];
        }

        public System.Collections.Generic.IReadOnlyList<Point3D> Corners { get; }

        public int Count => _edges.Count;

        private static Point3D Start((Edge Edge, bool Back) e) => e.Edge.PositionAt(e.Back ? 1 : 0);

        private static Point3D End((Edge Edge, bool Back) e) => e.Edge.PositionAt(e.Back ? 0 : 1);

        public double? Place(Point3D point)
        {
            for (var n = 0; n < Corners.Count; n++)
            {
                if (Corners[n].DistanceTo(point) <= Same)
                {
                    return n;
                }
            }

            for (var n = 0; n < _edges.Count; n++)
            {
                if (((Shape)_edges[n].Edge).DistanceTo(point) <= Same)
                {
                    var along = System.Math.Clamp(_edges[n].Edge.ParameterAtPoint(point), 0, 1);
                    return (n + (_edges[n].Back ? 1 - along : along)) % _edges.Count;
                }
            }

            return null;
        }

        // Which way round it runs, seen along a direction: the sign of the area it goes round.
        public bool Turns(Vector3D along)
        {
            var points = _edges.SelectMany(e => new[] { 0, 0.25, 0.5, 0.75 }.Select(t => e.Edge.PositionAt(e.Back ? 1 - t : t))).ToList();
            var area = 0.0;
            for (var n = 1; n + 1 < points.Count; n++)
            {
                area += (points[n] - points[0]).Cross(points[n + 1] - points[0]).Dot(along);
            }

            return area > 0;
        }
    }

    // The corners joined between neighbouring named points of two sections, where both have as many there: for each way round
    // the one can run beside the other, the likelier first (`sameWay`: both outlines run alike, or not), but the one that
    // joins more before it. A way that puts the names themselves in another order isn't one; where neither fits, the names
    // cross, and are left to Kerf, which refuses them.
    private static System.Collections.Generic.List<System.Collections.Generic.List<(Point3D From, Point3D To)>> Between(Outline from, Outline to, System.Collections.Generic.IReadOnlyList<string> names,
        System.Collections.Generic.IReadOnlyList<string> sharing, bool sameWay)
    {
        var ways = new[] { sameWay, !sameWay }.Select(same => InOrder(from, to, names, sharing, same)).OfType<System.Collections.Generic.List<(Point3D From, Point3D To)>>().ToList();
        return [.. ways.OrderByDescending(w => w.Count)];
    }

    // The same for one way round, or null where the names come in another order that way.
    private static System.Collections.Generic.List<(Point3D From, Point3D To)>? InOrder(Outline from, Outline to, System.Collections.Generic.IReadOnlyList<string> names,
        System.Collections.Generic.IReadOnlyList<string> sharing, bool same)
    {
        const double tie = 1e-9;
        var joined = new System.Collections.Generic.List<(Point3D From, Point3D To)>();
        foreach (var on in names.GroupBy(n => from.On[n].Loop))
        {
            if (on.Select(n => to.On[n].Loop).Distinct().Count() > 1)
            {
                continue; // Kerf's to refuse
            }

            var (a, b) = (from.Loops[on.Key], to.Loops[to.On[on.First()].Loop]);
            // A hole's edges may be listed the other way round from its outline's, on one section and not the other.
            var alike = same == ((a.Turns(from.Facing) == from.Loops[0].Turns(from.Facing)) == (b.Turns(to.Facing) == to.Loops[0].Turns(to.Facing)));
            var start = on.First(n => !sharing.Contains(n) || on.Count() == 1);
            static double Past(double round, double begin, int count, bool forward)
            {
                var past = ((forward ? round - begin : begin - round) % count + count) % count;
                return past > count - tie ? 0 : past;
            }

            double OnA(double round) => Past(round, from.On[start].Round, a.Count, true);
            double OnB(double round) => Past(round, to.On[start].Round, b.Count, alike);
            var order = on.Select(n => (A: OnA(from.On[n].Round), B: OnB(to.On[n].Round))).OrderBy(p => p.A).ThenBy(p => p.B).Append((A: a.Count, B: b.Count)).ToList();
            if (Enumerable.Range(1, order.Count - 1).Any(n => order[n].B < order[n - 1].B - tie))
            {
                return null;
            }

            for (var n = 0; n + 1 < order.Count; n++)
            {
                var (left, right) = (order[n], order[n + 1]);
                var cornersA = Enumerable.Range(0, a.Corners.Count).Select(c => (At: a.Corners[c], Round: OnA(c))).Where(c => c.Round > left.A + tie && c.Round < right.A - tie).OrderBy(c => c.Round).ToList();
                var cornersB = Enumerable.Range(0, b.Corners.Count).Select(c => (At: b.Corners[c], Round: OnB(c))).Where(c => c.Round > left.B + tie && c.Round < right.B - tie).OrderBy(c => c.Round).ToList();
                if (cornersA.Count == cornersB.Count)
                {
                    joined.AddRange(cornersA.Zip(cornersB, (c, d) => (c.At, d.At)));
                }
            }
        }

        return joined;
    }

    private static Shape At(Point3D p) => global::Kerf.Construction.ShapeFactory.VertexAt(p);

    // What an end asks that a point hasn't got, said as that before Kerf refuses it as options that conflict.
    public static void PointEnds(System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options)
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

    /// <summary>The options with the end whose direction points back against the loft turned round, where that is all Kerf
    /// refused; null where it isn't.</summary>
    public static ModelLoftOptions? TurnedRound(System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> said, ModelLoftOptions options) =>
        Backwards(said) is not { } at ? null : at == 0 ? options with { Start = Turned(options.Start) } : options with { End = Turned(options.End) };

    // A place, in millimetres, to four figures after the point.
    private static string Figures(Point3D p)
    {
        static string One(double x)
        {
            var r = System.Math.Round(x, 4);
            return /*<*/Values.InWords.Figure(x, /*>*/(r == 0 ? 0 : r).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 4)/*>*/;
        }

        return $"({One(p.X)}, {One(p.Y)}, {One(p.Z)}) mm";
    }

    // Which end's direction points back against the loft (0 the first), where that is all Kerf refused.
    private static int? Backwards(System.Collections.Generic.IReadOnlyList<global::Kerf.Diagnostic> said) =>
        said.FirstOrDefault(d => d.IsError) is { } refused && refused.Code.Value == "modeling.loft-direction-not-along" &&
        refused.TryGetValue("cosine", out var cosine) && cosine < -1e-3 && refused.TryGetValue("section", out var section) ? (int)section : null;

    private static SectionCondition Turned(SectionCondition end) =>
        end is SectionCondition.Along along ? new SectionCondition.Along(along.Direction * -1, along.Weight) : end;

    // The loft held to what it follows. Kerf's report says each rail was followed even where it left one out, so each is proved
    // of the solid, as what is shown (Along). How square the loft is to a centreline is Kerf's measure alone, of the surface
    // it made; and where a section itself isn't, the loft beside it can't be, which Kerf's report holds and says nothing of.
    private static System.Collections.Generic.IEnumerable<global::Kerf.Diagnostic> Followed(LoftedPart lofted, System.Collections.Generic.IReadOnlyList<Shape> sections, ModelLoftOptions options)
    {
        for (var n = 0; n < options.Rails.Length; n++)
        {
            var report = n < lofted.Report.Rails.Length ? lofted.Report.Rails[n] : null;
            if (report is null || !(report.Deviation.Value <= RailHeld) || !Along(options.Rails[n].Path, report.Crossings, lofted.Part))
            {
                throw new Refused("swarf.loft-rail-missed", $"The loft was built away from rail {n + 1} between its sections, or couldn't be shown to run along it, so it was refused.",
                    // Kerf 0.12.1 leaves such a rail out and reports it followed exactly.
                    sections.Where(s => s.Type != ShapeKind.Vertex).ToList() is not [var shape] ? "Take that rail out, or ease it; and please report it, with the file."
                        // A circle's outline, all one curve, has no corner: it begins and ends at one place, which serves as one.
                        : shape.Vertices() is [var only] ? $"Between one shape and a point, or a point each side, a loft can follow a rail up a shape with no corners only from where its outline starts, at {Figures(only.Center())}. " +
                            "Start the rail there, or turn the shape so that it starts at the rail; or add a section between the shape and the point."
                        : "Between one shape and a point, or a point each side, a loft can follow a rail only from a corner of the shape. Take the rail through a corner, or add a section between the shape and the point.");
            }
        }

        if (options.Centerline is null)
        {
            yield break;
        }

        if (lofted.Report.Centerline is not { } centre || !(centre.LargestTilt.Radians <= SquareHeld))
        {
            throw new Refused("swarf.loft-centreline-missed", "The loft was built away from square to its centreline, by Kerf's own measure, so it was refused.",
                "Ease the centreline, or loft without it; and please report it, with the file.");
        }

        // Kerf gives none for a point, which stands in no plane.
        var planes = Enumerable.Range(0, sections.Count).Where(n => sections[n].Type != ShapeKind.Vertex).ToList();
        var tilts = (centre.Tilts.Length == sections.Count ? [.. Enumerable.Range(0, sections.Count)] : planes)
            .Zip(centre.Tilts, (section, t) => (t.Degrees, Section: section)).ToList();
        if (tilts.MaxBy(t => t.Degrees) is { Degrees: > LeastTilt } most)
        {
            yield return global::Kerf.Diagnostic.Warning(new global::Kerf.DiagnosticCode("swarf.loft-section-tilted"),
                $"Section {most.Section + 1} leans {most.Degrees.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}° from square to the centreline, so the loft beside it does too.")
                .WithValue("section", most.Section).WithValue("degrees", most.Degrees).WithValue("sections", tilts.Count(t => t.Degrees > LeastTilt));
        }
    }

    // Whether the solid has a line along a rail the whole way from the first section to the last: an edge that starts where the last
    // left off and lies along the rail to its other end, and so on. Where the rail runs up the middle of a face, as round a
    // disc Kerf makes one of several rails, the line is the face's own there, across it one way or the other. Kerf gives a place
    // on a curve by its share of the length, so a line along the rail is at the rail's place all the way.
    private static bool Along(Curve rail, System.Collections.Generic.IEnumerable<Point3D> crossings, Part part)
    {
        var length = rail.Length;
        var closed = rail.PositionAt(0).DistanceTo(rail.PositionAt(1)) <= Same;
        System.Collections.Generic.List<double> crossed = [.. crossings.Select(at => rail.ParameterAtPoint(at))];
        var (begins, ends) = (crossed[0], crossed[^1]);
        System.Collections.Generic.List<(double Length, System.Func<double, Point3D> At)> edges = [.. part.Edges().Select(e => (e.Length, (System.Func<double, Point3D>)(s => e.PositionAt(s))))];
        System.Collections.Generic.List<Face> faces = [.. part.Faces()];
        Point3D On(double t) => rail.PositionAt(closed ? t - System.Math.Floor(t) : System.Math.Clamp(t, 0, 1));
        // On an open rail there is one way from the one to the other; round a closed one, two.
        return (closed ? new[] { 1.0, -1.0 } : [ends > begins ? 1.0 : -1.0]).Any(way =>
        {
            double From(double t) => closed ? (way * (t - begins) % 1 + 1) % 1 : way * (t - begins);
            var left = From(ends);
            var gone = 0.0;
            while ((left - gone) * length > RailHeld)
            {
                var start = On(begins + way * gone);
                // A face's line is looked for half way to the next section: at a point the sides meet at, every line of them starts.
                var next = crossed.Select(From).Where(t => (t - gone) * length > RailHeld).Append(left).Min();
                var on = edges.Concat(faces.SelectMany(f => Across(f, On(begins + way * (gone + next) / 2)))).Cast<(double Length, System.Func<double, Point3D> At)?>().FirstOrDefault(found => found is { } line && line.Length > RailHeld && line.Length <= (left - gone) * length + RailHeld &&
                    new[] { false, true }.Any(back => line.At(back ? 1 : 0).DistanceTo(start) <= RailHeld &&
                        Together(s => line.At(back ? 1 - s : s), s => On(begins + way * (gone + s * line.Length / length)), line.Length, System.Math.Max(RailProved, RailProvedShare * length))));
                if (on is not { } followed)
                {
                    return false;
                }

                gone += followed.Length / length;
            }

            return true;
        });
    }

    // The lines across a face through a place on it, one each way, each its length and its places by their share of that; none where
    // the place isn't on the face.
    private static System.Collections.Generic.IEnumerable<(double Length, System.Func<double, Point3D> At)> Across(Face face, Point3D at)
    {
        double u, v;
        try
        {
            (u, v) = face.ParameterAtPoint(at, false);
        }
        catch (System.Exception off) when (off is System.ArgumentException or ModelingException)
        {
            // Not on this face, or not to be shown to be.
            yield break;
        }

        var surface = face.AsSurface();
        foreach (var line in new[] { surface.UIsoCurve(u), surface.VIsoCurve(v) })
        {
            var length = line.LengthBetween(line.FirstParameter, line.LastParameter);
            if (length > RailHeld)
            {
                yield return (length, s => line.Evaluate(s <= 0 ? line.FirstParameter : s >= 1 ? line.LastParameter : Warned.Value(line.ParameterAtLength(s * length, line.FirstParameter))));
            }
        }
    }

    // Whether two lines of one length, each a place by its share of that length, lie along each other, however far apart they are looked at. A
    // line of length l between places d apart strays no more than half the root of l² - d² from the straight way between them, so
    // where both do so little of that, and start and end together, neither can hide anything there; where they may, each half
    // is looked at in turn.
    private static bool Together(System.Func<double, Point3D> one, System.Func<double, Point3D> other, double length, double close)
    {
        bool Between(double a, double b, Point3D oneA, Point3D oneB, Point3D otherA, Point3D otherB, int deeper)
        {
            if (oneB.DistanceTo(otherB) > RailHeld)
            {
                return false;
            }

            var l = length * (b - a);
            double Strays(double d) => System.Math.Sqrt(System.Math.Max(0, l * l - d * d)) / 2;
            if (Strays(oneA.DistanceTo(oneB)) + Strays(otherA.DistanceTo(otherB)) <= close)
            {
                return true;
            }

            var m = (a + b) / 2;
            var (oneM, otherM) = (one(m), other(m));
            return deeper > 0 && Between(a, m, oneA, oneM, otherA, otherM, deeper - 1) && Between(m, b, oneM, oneB, otherM, otherB, deeper - 1);
        }

        var (oneStart, otherStart) = (one(0), other(0));
        return oneStart.DistanceTo(otherStart) <= RailHeld && Between(0, 1, oneStart, one(1), otherStart, other(1), 40);
    }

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
            end.Requested is SectionCondition.Curvature && !(end.CurvatureFromRequested?.Value <= CurvatureHeld))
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

    /// <summary>How near a rail so long the loft was proved to run all the way along it (<see cref="Followed"/>), in millimetres.</summary>
    internal static double RailWithin(double length) => System.Math.Max(RailProved, RailProvedShare * length);
}
