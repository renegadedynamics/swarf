using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

// Kerf has a Figure of its own from 0.13.0, a number and how sure it is; this is Swarf's, a line said to a maker.
using Figure = Kerf.Swarf.Core.Values.Figure;

/// <summary>One line a loft's sides meet along, or a surface's open side: from a point of one section to the point of the next
/// it runs to, and on, as far as it goes.</summary>
/// <param name="Line">The line, as places along the solid's own edges.</param>
/// <param name="At">Where it passes each section, in order.</param>
public sealed record LoftJoin(IReadOnlyList<Point3D> Line, IReadOnlyList<Point3D> At);

/// <summary>
/// What a loft did (step 12d of docs/kerf-features.md): a few figures in a maker's words, and the lines that join its sections,
/// for the view to draw. All of it is read from the loft as it was made, before it was joined to or cut from anything, and
/// worked out only when somebody asks, as a loft of many corners has many edges to follow. The app asks for it off its own
/// thread (<see cref="Ask"/>), and shows it when it is there.
/// <para>
/// Kerf's report gives the angles at the ends, the rails and the bends, each checked against the solid (docs/conventions.md). What it
/// doesn't give as a maker would read it is measured here: how far the loft goes past its sections, which Kerf gives as a share of a
/// size it doesn't state; how far each pair of sections turns, which Kerf gives for the outline alone; and which points are joined, as
/// Kerf lists only those with a corner on both sections, and none at a point.
/// </para>
/// <para>What can't be measured is said not to be: never left out as if there were nothing to say, nor given as none.</para>
/// </summary>
public sealed class LoftFound(ModelShape made, LoftReport report, IReadOnlyList<Shape> sections, ModelLoftOptions options)
{
    // The constructor only keeps what it is given: nothing in this report, right or wrong, may fail a loft that built.
    private readonly object _gate = new();
    private (IReadOnlyList<LoftJoin> Joins, IReadOnlyList<Figure> Figures)? _found;

    /// <summary>The lines its sections are joined along: chains of the solid's own edges, each from a section to the next and on. A loft
    /// always has some, so none means they couldn't be found.</summary>
    public IReadOnlyList<LoftJoin> Joins => Work(null).Joins;

    /// <summary>What it did, a line each.</summary>
    public IReadOnlyList<Figure> Figures => Work(null).Figures;

    // Once, whatever comes of it: a fault, or running out of time, is as final as an answer.
    private (IReadOnlyList<LoftJoin> Joins, IReadOnlyList<Figure> Figures) Work(TimeSpan? within)
    {
        lock (_gate)
        {
            if (_found is not { } found)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                void Check()
                {
                    if (within is { } most && clock.Elapsed >= most)
                    {
                        throw new RanOut();
                    }
                }

                try
                {
                    var sides = new Lazy<LoftSides>(() => new LoftSides(made, sections, options.Closed, Check));
                    var joins = Kept(() => sides.Value.Joins()) ?? [];
                    found = (joins, Kept(() => FindFigures(sides.Value)) ?? [new Figure(WhatItDid, "not measured")]);
                }
                catch (RanOut)
                {
                    TooBig = true;
                    found = ([], [new Figure(WhatItDid, "not measured: it is too big to work out here")]);
                }

                _found = found;
            }

            return found;
        }
    }

    /// <summary>What the figures are of as a whole, where there is one thing to say of them all.</summary>
    public const string WhatItDid = "What it did";

    // The time given for it is up.
    private sealed class RanOut : Exception;

    // Every fault, Kerf's or Swarf's own: the loft is as good as it was, and what isn't measured is said not to be.
    private static List<T>? Kept<T>(Func<List<T>> find)
    {
        try
        {
            return find();
        }
        catch (Exception e) when (e is not RanOut)
        {
            return null;
        }
    }

    // ----- Off the app's thread

    /// <summary>Whether it is worked out, so that reading it waits for nothing.</summary>
    public bool Ready => Volatile.Read(ref _asked) == Done;

    /// <summary>Raised, on the thread that did the work, when a loft asked for (<see cref="Ask"/>) is worked out.</summary>
    public static event Action? Landed;

    /// <summary>Whether it was given up, as it would have taken longer than it was given (<see cref="Ask"/>).</summary>
    public bool TooBig { get; private set; }

    private const int Asked = 1, Done = 2;
    private int _asked;
    private TimeSpan? _within;

    // Lofts asked for and not begun, the newest last, held weakly: one edited away meanwhile is passed over.
    private static readonly List<WeakReference<LoftFound>> Waiting = [];
    private static bool s_working;

    /// <summary>
    /// Asks for it to be worked out off the caller's thread, once; <see cref="Landed"/> says when it is. One loft at a time, the
    /// newest asked for first, so dragging a size through many lofts keeps the machine to one of them.
    /// </summary>
    /// <param name="within">The longest it may take, where the app has one thread and stands still while it is done: past it, it is given up
    /// (<see cref="TooBig"/>). A time and not a size, as what a loft costs hangs on its curves more than on how many there are.</param>
    public void Ask(TimeSpan? within = null)
    {
        if (Interlocked.CompareExchange(ref _asked, Asked, 0) != 0)
        {
            return;
        }

        _within = within;
        lock (Waiting)
        {
            Waiting.Add(new WeakReference<LoftFound>(this));
            if (s_working)
            {
                return;
            }

            s_working = true;
        }

        // In no flow of the asker's, whose warnings and cancellation aren't this work's (as Volumes does).
        if (ExecutionContext.IsFlowSuppressed())
        {
            _ = Task.Run(WorkThrough, CancellationToken.None);
        }
        else
        {
            using (ExecutionContext.SuppressFlow())
            {
                _ = Task.Run(WorkThrough, CancellationToken.None);
            }
        }
    }

    private static void WorkThrough()
    {
        while (true)
        {
            WeakReference<LoftFound> next;
            lock (Waiting)
            {
                if (Waiting.Count == 0)
                {
                    s_working = false;
                    return;
                }

                next = Waiting[^1];
                Waiting.RemoveAt(Waiting.Count - 1);
            }

            if (next.TryGetTarget(out var loft))
            {
                _ = loft.Work(loft._within); // which keeps every fault to itself
                Volatile.Write(ref loft._asked, Done);
                foreach (var heard in Landed?.GetInvocationList() ?? [])
                {
                    try
                    {
                        ((Action)heard)();
                    }
                    catch (Exception)
                    {
                        // A listener's own fault: the rest must still hear, and the lofts waiting behind this one still be worked out,
                        // or they would be said to be working for ever.
                    }
                }
            }
        }
    }

    // ----- The figures

    private List<Figure> FindFigures(LoftSides sides)
    {
        var figures = new List<Figure>();
        if (Bulge(sides) is { } bulge)
        {
            figures.Add(bulge);
        }

        figures.Add(Twist(sides));

        // How far its sides lean where it leaves and arrives; at a point it has no sides to lean.
        foreach (var (name, end, section, which) in new[] { ("At the start", report.Start, sides.Sections[0], "leaves the first section"), ("At the end", report.End, sides.Sections[^1], "arrives at the last section") })
        {
            if (section.Point is null && end?.AngleFromNormal is { Degrees: var lean } && double.IsFinite(lean))
            {
                figures.Add(lean < 0.05
                    ? new Figure(name, $"{which} square to it")
                    : new Figure(name, $"{which} at up to about {{0}} from square", Degrees(lean)));
            }
        }

        if (options.Rails.Length > 0)
        {
            // The bound each was held to (Lofts) and not Kerf's own figure, which is rounding alone: how it is known is Kerf's.
            var known = report.Rails.Max(r => r.Deviation.Basis);
            figures.Add(new Figure("Rails", $"its sides run along {(options.Rails.Length == 1 ? "the rail" : $"all {options.Rails.Length}")}, within {{0}}", Length(Lofts.RailHeld)) { Basis = known });
        }

        if (report.Centerline is { TightestRatio: > 0 } centre && double.IsFinite(centre.TightestRadius))
        {
            // Kerf's is the bend the loft comes nearest to folding at, which is seldom the sharpest where the sections grow.
            figures.Add(new Figure(NearestToFolding, "where the centreline's radius is {0}, and the loft reaches {1} towards its inside",
                Length(centre.TightestRadius), Length(centre.TightestRadius * centre.TightestRatio)));
        }

        return figures;
    }

    /// <summary>What a loft and a sweep call the bend whose radius their sides reach the most of.</summary>
    internal const string NearestToFolding = "Bend nearest to folding";

    // Straying Kerf warns of, by its own measure: past this share for a Smooth loft, and at all for one meant to keep between.
    private bool KerfSaysItStrays => report.Overshoot is { Largest.Value: var largest } &&
        largest > (options.Interpolation == LoftInterpolation.Smooth ? 0.05 : 1e-6);

    /// <summary>
    /// How far the loft goes past the two sections it is between: sideways, seen along the line from the middle of one to the
    /// middle of the other, as how far each place is from the straight way between the two places it runs between; and lengthways, past the plane
    /// of the section it left or the one it is going to. Null for a Straight loft, which does neither.
    /// </summary>
    private Figure? Bulge(LoftSides sides)
    {
        Figure Not(string why) => new("Bulge", $"not measured{why}");
        if (options.Interpolation == LoftInterpolation.Straight)
        {
            return KerfSaysItStrays ? Not("") : null;
        }

        if (options.Closed)
        {
            return Not(" round a ring");
        }

        if (report.Centerline is { } centre && double.IsFinite(centre.TightestRadius))
        {
            return Not(" along a centreline that bends");
        }

        var planes = sides.Sections;
        for (var n = 0; n + 1 < planes.Count; n++)
        {
            if (planes[n].Facing is { } a && planes[n + 1].Facing is { } b && a.Cross(b).Magnitude > 0.0175)
            {
                return Not($", as sections {n + 1} and {n + 2} aren't parallel");
            }
        }

        if (sides.Past() is not { } past)
        {
            return Not(", as its sides couldn't be followed all the way");
        }

        var (across, along) = (past.Across.Far >= Nothing, past.Along.Far >= Nothing);
        if (!across && !along)
        {
            return KerfSaysItStrays ? Not("") : new Figure("Bulge", "none past its sections");
        }

        var between = $"past its sections, seen along the loft, between {Pair(past.Across.Stretch)}";
        return (across, along) switch
        {
            (true, true) => new Figure("Bulge", $"about {{0}} {between}; and about {{1}} past the plane of section {past.Along.Section + 1}", Length(past.Across.Far), Length(past.Along.Far)),
            (true, _) => new Figure("Bulge", $"about {{0}} {between}", Length(past.Across.Far)),
            _ => new Figure("Bulge", $"about {{0}} past the plane of section {past.Along.Section + 1}", Length(past.Along.Far)),
        };
    }

    // As near as nothing: a hundredth of what Swarf calls close enough anywhere, and well over Kerf's own rounding.
    private const double Nothing = 1e-5;

    /// <summary>How near one another the turns of the lines between two sections are, in degrees, for the loft to be said to turn by one
    /// figure. Further apart, as a turned oval's are, no one figure is true of them, and the least and the most are said.</summary>
    internal const double Together = 0.5;

    private Figure Twist(LoftSides sides)
    {
        var turns = sides.Turns();
        var known = turns.Where(t => t.Degrees is not null).Select(t => (t.Stretch, t.Hole, t.Degrees!.Value.Least, t.Degrees.Value.Most)).ToList();
        var missed = turns.Where(t => t.Degrees is null).Select(t => t.Hole).Distinct().ToList();
        if (known.Count == 0 || missed.Contains(false))
        {
            return new Figure("Twist", "not measured");
        }

        // The outline's first, and a hole's only where it turns further: one that turns with its outline is no news of the hole.
        static double Furthest((int, bool, double Least, double Most) t) => Math.Max(Math.Abs(t.Least), Math.Abs(t.Most));
        var (stretch, hole, least, most) = known.OrderBy(t => t.Hole).Aggregate((most, next) => Furthest(next) > Furthest(most) + 0.05 ? next : most);
        var where = $"between {Pair(stretch)}{(hole ? ", round a hole" : "")}{(missed.Count > 0 ? "; not measured round a hole" : "")}";
        if (most - least <= Together)
        {
            var turn = Math.Abs(least + most) / 2;
            return turn < Together / 2 ? new Figure("Twist", missed.Count > 0 ? "none; not measured round a hole" : "none") : new Figure("Twist", $"about {{0}} {where}", Degrees(turn));
        }

        // Round a middle that is outside the outline, as a thin L's is, lines turn every way there is, and the least and the most say nothing.
        if (most - least >= 180)
        {
            return new Figure("Twist", $"uneven: its lines turn every way, {where}");
        }

        // One way or both: which way is which isn't said, as it hangs on which end the loft is looked at from.
        var (low, high) = (Math.Min(Math.Abs(least), Math.Abs(most)), Math.Max(Math.Abs(least), Math.Abs(most)));
        return least < -0.05 && most > 0.05
            ? new Figure("Twist", $"uneven: its lines turn from {{0}} one way to {{1}} the other, {where}", Degrees(high), Degrees(low))
            : new Figure("Twist", $"uneven: its lines turn from {{0}} to {{1}}, {where}", Degrees(low), Degrees(high));
    }

    private string Pair(int section) => $"sections {section + 1} and {(section + 1) % sections.Count + 1}";

    // As measured: how closely it is said waits for the unit it is said in (Figure.Text).
    private static NumberValue Length(double mm) => new(mm, Dimension.Length);

    // As near as Kerf's angles are to be trusted: a free end is looked at in nine places across each face, which on a turned ellipse
    // read 16.3° where the solid leans 16.6°.
    private static NumberValue Degrees(double degrees) => new(Math.Round(degrees, degrees < 9.95 ? 1 : 0), Dimension.Angle);
}
