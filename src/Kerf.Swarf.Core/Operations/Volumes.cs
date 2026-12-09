using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// A solid's volume as Swarf shows it, the one figure every place that shows or reports a volume reads (a value's summary,
/// the graph's rows, the inspector, Measure, the assistants' results, an export's check of its mesh, Check fit's overlap, a
/// part placed into another, a hole's cut).
/// <para>
/// Kerf.Modeling's <c>Volume</c> integrates to a relative 1e-6, each curved face checked against one ten times finer, yet a
/// face on an offset surface can agree with itself there and still be far out (Kerf 0.10.0-offline.13, the review of K-34;
/// Kerf request 60): the leaning bowl shelled outward 0.5 mm reads 7115.3737 mm³ at 1e-6 and 7115.3741 at 1e-8, and
/// 7126.2127 at 1e-10, against 7126.2145 by Pappus worked apart from Kerf (0.15% low, unsaid). So the volume of a solid with
/// a face on an offset surface is measured to 1e-10, and shown so; where that measure fails, Kerf's usual figure is shown
/// marked unconfirmed. Any other solid's is Kerf's usual figure, as faces of planes, cylinders, cones, spheres, tori and the
/// like are measured in closed form or confirmed. The check belongs where the volume is read, not where the solid is made: a
/// moved, joined or filleted copy of the solid is shown by the same rule (a warning on the node that made it was lost at the
/// next).
/// </para>
/// <para>
/// <b>The measuring service.</b> The finer measure can take seconds (the leaning bowl shelled inside 2 mm: 10 s on a loaded
/// machine), Kerf can't stop it once begun (it checks for cancellation only between faces, and such a solid's time is all in
/// one: Kerf request 61), and the app mustn't wait for it. So every fine measure goes through one queue, served by at most
/// <see cref="Workers"/> workers, newest asked first. A shape is measured once, whoever asks: one already queued or begun is
/// joined, never queued again. Before a queued shape is begun it is dropped if its solid is gone or nobody wants it any more
/// (the evaluator's wait for it cancelled, its node superseded, and the app not having asked); once begun it runs to its end,
/// and its figure is kept. The evaluator asks after each node that gives a solid (<see cref="Warm(ModelShape)"/>), waiting
/// under the node's cancellation, so the app finds its results measured; what the app shows asks without waiting
/// (<see cref="Shown"/>), says <see cref="Working"/> meanwhile, never Kerf's usual figure, and is told when a figure lands
/// (<see cref="Measured"/>), so "working…" always clears by itself.
/// </para>
/// <para>
/// <b>A compound</b> of several shapes (a part of several bodies, the shapes a node shows together, <c>Shown.Combined</c>) is
/// the sum of its top-level shapes' figures, each kept and measured as a shape of its own: a shape's volume is the sum of its
/// parts' (Kerf's own measure of a compound integrates each part's faces and adds them, overlaps counted in each, so the sum
/// is that figure), and the parts are usually shapes measured already, nodes' own results.
/// </para>
/// <para>
/// <b>A cache</b>, the one static state here: each figure is kept by the shape it is of, found by Kerf's partner (a moved copy
/// is the same geometry placed elsewhere, so the same figure) through an index on the shape's own hash, and held only weakly
/// (by the solid that holds the shape), so a collected solid takes its entry with it. Every entry, the index and the queue
/// are read and written under one lock, never held while measuring, finding faces or raising an event, so there is no second
/// lock to meet it in another order; dropping an entry only ever costs measuring again.
/// </para>
/// <para>
/// <b>A figure's warnings travel with it.</b> Whatever Kerf warns in a measure is kept on the entry with the figure
/// (<see cref="Figure.Warnings"/>), so every reader, the first or the hundredth, in a node or not, finds them; a measure is
/// made apart from whoever asked for it (<see cref="Apart"/>), so its warnings never land in the asker's own capture by
/// accident, and a worker inherits nobody's flow, so a node that happened to start one never says the warnings of what
/// it measures for others. A node is given them only where its own decision reads the figure (<see cref="ForDecision"/>:
/// a part placed into another, a hole's cut, a solid refused for having no volume); its warm discards them, so a shell's
/// warning isn't repeated by every Move after it.
/// </para>
/// </summary>
public static class Volumes
{
    /// <summary>A volume (or an area) as shown: the figure, and whether it is confirmed (false where the finer measure failed,
    /// or Kerf couldn't confirm even its usual figure).</summary>
    public readonly record struct Figure(double Value, bool Confirmed)
    {
        private readonly IReadOnlyList<Diagnostic>? _warnings;

        /// <summary>Every warning Kerf gave in measuring it (a compound's, each part's), kept with the figure for whoever
        /// shows it or decides by it; none where Kerf gave none.</summary>
        public IReadOnlyList<Diagnostic> Warnings
        {
            get => _warnings ?? [];
            init => _warnings = value;
        }

        /// <summary>Whether Kerf failed to measure it at all (<see cref="FailedWith"/>): no figure.</summary>
        public bool Failed => double.IsNaN(Value);

        /// <summary>Whether it is of a part Kerf can't bound (its loose box isn't finite, C32): a part whose faces may reach
        /// the whole space has no figure to trust (a cone thickened across its tip measured 3.7e102 mm³), so it is never
        /// confirmed, and says why.</summary>
        public bool Unbounded { get; init; }

        /// <summary>Whether it failed for a fault, a bug in Kerf or Swarf's own, to be reported (<see cref="Values.FaultCodes"/>),
        /// rather than Kerf's refusal.</summary>
        public bool Faulted => Failed && Warnings.FirstOrDefault()?.Code.Value is { } code && Values.FaultCodes.IsFault(code);

        /// <summary>The figure as a place says it, marked where it isn't confirmed, and where Kerf warned in measuring it (a
        /// summary has no room for the words, which the inspector, Measure and the assistants' describe say in full). Why it
        /// isn't confirmed (<see cref="IsDoubt"/>) is among the warnings, so every place that says them says it, but it is
        /// what "unconfirmed" already marks, so it alone isn't "Kerf warned" too.</summary>
        public string Said(string figure) => Failed ? Warnings.FirstOrDefault()?.Code.Value switch
            {
                KerfFaults.Fault => "not measured: a bug in Kerf",
                SwarfFault => "not measured: a fault in Swarf",
                UnknownFault => "not measured: a fault or Kerf's refusal",
                _ => "not measured: Kerf failed",
            }
            : Unbounded ? $"{figure} (not confirmed: {Boxes.Unconfirmed})"
            : (Confirmed, Warnings.Any(w => !IsDoubt(w))) switch
        {
            (true, false) => figure,
            (false, false) => $"{figure} (unconfirmed)",
            (true, true) => $"{figure} (Kerf warned)",
            (false, true) => $"{figure} (unconfirmed; Kerf warned)",
        };
    }

    /// <summary>
    /// Kerf failed to measure it at all, off the app's thread, for the app (<see cref="ShownArea"/>, <see cref="Shown"/>): no
    /// figure, said so, and why among its warnings, in Kerf's words. Only the app is given one; work off its thread measures
    /// for itself, and fails where it does.
    /// </summary>
    public static Figure FailedWith(Diagnostic why) => new(double.NaN, false) { Warnings = [why] };

    /// <summary>
    /// Whether a figure's warning is why it isn't confirmed: Kerf's own <c>measurement.unconfirmed</c>, said as a warning,
    /// carrying the precision asked (<c>asked</c>), the precision Kerf did confirm the figure shown to (<c>confirmed</c>; 0
    /// where it confirmed none) and what it measures (<c>dimension</c>: 3 a volume, 2 an area).
    /// </summary>
    public static bool IsDoubt(Diagnostic warning) => warning.Code == MeasurementDiagnostics.AccuracyUnconfirmed && warning.Severity == Severity.Warning;

    /// <summary>What a volume not yet measured finely is said as, where the app shows it.</summary>
    public const string Working = "volume: working…";

    /// <summary>The most fine measures made at once: Kerf's integration of one shape keeps a core busy, and the rest of the
    /// app (meshing, evaluating) needs the others.</summary>
    public static int Workers { get; } = Math.Clamp(Environment.ProcessorCount / 4, 1, 2);

    /// <summary>Raised, on the worker's thread, when a fine measure lands: what shows a volume finds it now.</summary>
    public static event Action? Measured;

    /// <summary>Raised, on the worker's thread, as a fine measure begins, with how many are begun then (this one too): for
    /// the tests that the queue keeps to its workers and begins nothing superseded.</summary>
    internal static event Action<Part, int>? Beginning;

    /// <summary>Raised as a caller waits for a fine measure, with the waiting thread: for the tests that the app's thread
    /// never waits for one.</summary>
    internal static event Action<int>? Waiting;

    /// <summary>A measure to make in Kerf's place for a solid: only tests of the queue give one, slow, for solids of their
    /// own, so no other test's figure is touched.</summary>
    internal static System.Runtime.CompilerServices.ConditionalWeakTable<Part, Func<double>> StandIns { get; } = new();

    /// <summary>Warnings a test has a solid's measures (fine or usual) raise, as Kerf would raise them into whatever capture
    /// is open where the measure runs: only tests give them, for solids of their own.</summary>
    internal static System.Runtime.CompilerServices.ConditionalWeakTable<Part, Diagnostic[]> Warns { get; } = new();

    // Finer than Kerf's usual 1e-6: at 1e-8 the bowl above still reads 7115.374.
    private const double Finer = 1e-10;

    // Kerf.Modeling's usual precision for an area or a volume (its Volume and Area properties).
    private const double UsualPrecision = 1e-6;

    // The precisions a figure Kerf can't confirm at its usual one is asked for in turn, each ten times coarser; then Kerf's
    // fixed rule, which confirms nothing.
    private static readonly double[] CoarserPrecisions = [1e-5, 1e-4, 1e-3];

    private static double Fine(Part part) => FigureOrRefusal(((Shape)part.Shape).IntegrateVolume(new MassOptions { Tolerance = Finer }));

    /// <summary>
    /// A measure's figure, or its failure thrown with Kerf's diagnostic (<see cref="KerfRefusal"/>): from Kerf 0.11.0 (its
    /// unit A1b-K) Kerf's measures return a Result, and reading a failed one's Value throws an exception that carries no
    /// diagnostic, so a failure Swarf reads by its code (measurement.accuracy-unconfirmed) would be said as a fault.
    /// </summary>
    public static double FigureOrRefusal(Result<double> measured) => measured.TryGetValue(out var figure) ? figure : throw new KerfRefusal(measured.Error!);

    /// <summary>A failed measure of Kerf's, its diagnostic kept (<see cref="FigureOrRefusal"/>).</summary>
    public sealed class KerfRefusal(Diagnostic error) : InvalidOperationException(error.ToString())
    {
        /// <summary>Kerf's error, as it gave it.</summary>
        public Diagnostic Error { get; } = error;
    }

    /// <summary>
    /// Kerf's usual figure for a shape's volume or area (Kerf.Modeling's <c>Volume</c> or <c>Area</c>, to 1e-6, bit for bit),
    /// or, where Kerf can't confirm it (<c>measurement.unconfirmed</c>: a face whose figures finer integrations don't agree
    /// with, or whose boundary can't be read), Kerf.Modeling's own sum made piece by piece (<see cref="Piece"/>), each piece
    /// Kerf can't confirm measured at the first coarser precision Kerf confirms, and failing those by its fixed rule. Kerf
    /// gives no figure where it can't confirm one, so a STEP file's solid with such a face (NIST's CTC-02 in its AP203 file
    /// with PMI, face 369: confirmed to 1e-5, not 1e-6) was refused whole, said as a file that "couldn't be read". Such a
    /// figure is shown, never as confirmed: each piece's doubt, Kerf's own words as a warning (<see cref="IsDoubt"/>), is
    /// added to <paramref name="doubts"/>. Where the caller mustn't wait (<paramref name="retry"/> false: the app's thread),
    /// the coarser tries, which take a whole integration each (about 25 s on that file), aren't made here: <see cref="Later"/>
    /// is thrown, for them to be made off it.
    /// </summary>
    private static double Confirmed(Shape shape, int dimension, bool retry, List<Diagnostic> doubts, Func<double>? standIn = null)
    {
        try
        {
            return standIn is null ? UsualFigure(shape, dimension) : standIn();
        }
        catch (ModelingException e) when (e.Error.Code == MeasurementDiagnostics.AccuracyUnconfirmed)
        {
            if (!retry)
            {
                throw new Later();
            }

            return shape.Type is ShapeKind.Compound or ShapeKind.CompositeSolid
                ? shape.Children.Sum(child => Piece(child, dimension, doubts))
                : Coarser(shape, dimension, e.Error, doubts);
        }
    }

    // Kerf.Modeling's usual figure of a shape.
    private static double UsualFigure(Shape shape, int dimension) => dimension == 3 ? shape.Volume : shape.Area;

    // A piece of a compound as Kerf.Modeling adds it: a compound's volume is its solids' and shells' alone, at any depth
    // (CompoundExtensions.VolumeOf: a loose face, edge or point adds nothing), its area every face's. The whole compound
    // integrated coarser counted a loose face's integral too: a box and a loose face read 660.71 "(unconfirmed)", where Kerf
    // says 1000.
    private static double Piece(Shape shape, int dimension, List<Diagnostic> doubts)
    {
        if (shape.Type is ShapeKind.Compound or ShapeKind.CompositeSolid)
        {
            return shape.Children.Sum(child => Piece(child, dimension, doubts));
        }

        if (dimension == 3 && shape.Type is not (ShapeKind.Solid or ShapeKind.Shell))
        {
            return 0;
        }

        try
        {
            return UsualFigure(shape, dimension);
        }
        catch (ModelingException e) when (e.Error.Code == MeasurementDiagnostics.AccuracyUnconfirmed)
        {
            return Coarser(shape, dimension, e.Error, doubts);
        }
    }

    // One piece Kerf couldn't confirm (kerf, its error), measured as Kerf.Modeling measures it (a shell's volume is the solid
    // it closes, nought where it closes none), at the first coarser precision Kerf confirms, and failing those its fixed rule.
    private static double Coarser(Shape shape, int dimension, Diagnostic kerf, List<Diagnostic> doubts)
    {
        // From Kerf 0.11.0 (its unit A1b-K, decision 42001) Kerf's measures return a Result: a figure it can't confirm is the
        // result's error (measurement.accuracy-unconfirmed), read here, no longer an exception to catch.
        Func<MassOptions, Result<double>> at = dimension == 2 ? o => shape.IntegrateArea(o)
            : shape.Type == ShapeKind.Shell ? o => shape.IsManifold ? ((Shape)global::Kerf.Healing.HealingOperations.MakeSolid(shape.As<Shell>()).Value.Shape).IntegrateVolume(o) : 0
            : o => shape.IntegrateVolume(o);
        foreach (var precision in CoarserPrecisions)
        {
            var measured = at(new MassOptions { Tolerance = precision });
            if (measured.TryGetValue(out var figure))
            {
                doubts.Add(Doubt(kerf, UsualPrecision, precision, dimension));
                return figure;
            }

            if (measured.Error?.Code != MeasurementDiagnostics.AccuracyUnconfirmed)
            {
                // Any other failure goes on as it did, thrown, for the node to say.
                return measured.Value;
            }

            // Not confirmed at this precision either: the next, coarser.
        }

        doubts.Add(Doubt(kerf, UsualPrecision, 0, dimension));
        return at(new MassOptions { Tolerance = 0 }).Value;
    }

    // Kerf couldn't confirm a usual figure asked for on the app's thread: its coarser tries are made off it (Confirmed).
    private sealed class Later : Exception;

    // Kerf's error of a measure it couldn't confirm, as the warning a figure shown unconfirmed carries (IsDoubt).
    private static Diagnostic Doubt(Diagnostic kerf, double asked, double confirmed, int dimension) =>
        (kerf with { Severity = Severity.Warning }).WithValue("asked", asked).WithValue("confirmed", confirmed).WithValue("dimension", dimension);

    // A shape kept: by the solid holding it, weakly, and which of its top-level shapes it is (−1: its whole shape).
    private sealed class Entry(ModelShape holder, int child)
    {
        public WeakReference<ModelShape> Holder { get; } = new(holder);
        public int Child { get; } = child;
        public Figure? Usual { get; set; }
        public Figure? Shown { get; set; }
        public Figure? Area { get; set; }
        public bool UsualLater { get; set; } // the usual figure's coarser tries begun off the app's thread
        public bool AreaLater { get; set; } // the area measured off the app's thread
        public Diagnostic? UsualFailed { get; set; } // why Kerf failed to measure the usual figure off the app's thread
        public Diagnostic? AreaFailed { get; set; } // why Kerf failed to measure the area off the app's thread
        public bool? Offset { get; set; }
        public TaskCompletionSource<Figure?>? Landing { get; set; } // while queued or begun; null given: dropped, look again
        public bool Queued { get; set; }
        public bool Begun { get; set; }
        public bool AppWants { get; set; }
        public int Waiters { get; set; }
        public long Asked { get; set; }
    }

    private static readonly object Gate = new();
    private static readonly Dictionary<int, List<Entry>> Index = [];
    private static readonly List<Entry> Queue = [];
    private static int s_workers;
    private static int s_begun;
    private static long s_asked;

    /// <summary>
    /// The volume shown of a solid, waiting for its fine measure if need be (under the cancellation in force): for work off
    /// the app's thread that reports a volume (an export, the assistants, Check fit, Measure, the evaluator's warm).
    /// <para>Read within a surface's taking (<see cref="KerfWarnings.Taken{T}"/>), the figure's warnings are given it too, so a
    /// surface that reports a volume deep in its work (Check fit's overlap, an export's check of its mesh) says them.</para>
    /// </summary>
    public static Figure Of(ModelShape part) => Given(Bound(part, Measure(part, owed: null)));

    // A figure of a part Kerf can't bound (C32), marked so: never confirmed, and said why, wherever it is shown or decided by.
    private static Figure Bound(ModelShape part, Figure figure) =>
        figure.Failed || Boxes.Loose(part).IsKnown ? figure : figure with { Confirmed = false, Unbounded = true };

    // A figure read: its warnings given to the surface taking it, if one is (none in a node's work).
    private static Figure Given(Figure figure)
    {
        KerfWarnings.Figure(figure.Warnings);
        return figure;
    }

    // As Of; where owed is given, the warnings this call's own asking measured are added to it: a usual figure measured
    // afresh here (not one kept already), and a fine figure this call waited for (it wasn't kept when asked). A figure kept
    // already (a Move's partner, a second reader) owes nothing: whoever measured it was given its warnings.
    private static Figure Measure(ModelShape part, List<Diagnostic>? owed)
    {
        var awaited = new List<Entry>();
        while (true)
        {
            var (figure, waits) = Look(part, app: false, wait: true, owed);
            if (figure is { } ready)
            {
                if (owed is not null)
                {
                    foreach (var entry in awaited.Distinct())
                    {
                        owed.AddRange(Kept(entry)?.Warnings ?? []);
                    }
                }

                return ready;
            }

            awaited.AddRange(waits.Select(w => w.Entry));

            Waiting?.Invoke(Environment.CurrentManagedThreadId);
            try
            {
                foreach (var (_, landing) in waits)
                {
                    landing.WaitAsync(Kerf.Cancellation.Current).GetAwaiter().GetResult();
                }
            }
            finally
            {
                Unwait(waits);
            }
        }
    }

    /// <summary>
    /// The volumes shown of the solids a node's own decision reads (a part placed into another, a hole's cut), as
    /// <see cref="Of(ModelShape)"/>: their warnings are kept as the node's, as they bear on what it says, each distinct one
    /// once for the decision however many of its figures share it (a shell's warning on the shell and on the part it shares
    /// with another is one warning, not "×2").
    /// </summary>
    public static IReadOnlyList<Figure> ForDecision(params IEnumerable<ModelShape> parts)
    {
        var figures = parts.Select(Of).ToList();
        Warned.KeepOnce(figures.SelectMany(f => f.Warnings).Distinct());
        return figures;
    }

    /// <summary>The volume shown of a shape not held as a solid (an export's body), as <see cref="Of(ModelShape)"/>.</summary>
    public static Figure OfShape(Shape shape) => Of(new Part(shape));

    /// <summary>
    /// The area of a shape's faces as Swarf shows it: Kerf's usual figure, or where Kerf can't confirm it, Kerf's own sum made
    /// piece by piece and shown unconfirmed with Kerf's words (<see cref="Confirmed"/>), as a volume is; kept with the shape's
    /// other figures. Read within a surface's taking, its warnings are given it, as a volume's are. Off the app's thread
    /// only: the app's own reading is <see cref="ShownArea"/>.
    /// </summary>
    public static Figure AreaOf(ModelShape part)
    {
        var entry = Find(part, -1, (Shape)part.Shape);
        return Given(Bound(part, KeptArea(entry) ?? MeasureArea(entry, part)));
    }

    /// <summary>
    /// The area as the app shows it, never measuring on the app's thread: the figure kept, or null (said "working…") while it
    /// is measured off it, asked for here once, and the app told when it lands (<see cref="Measured"/>). Kerf's usual area of
    /// NIST's CTC-02 in its AP203 file with PMI can't be confirmed, and the coarser tries took the inspector about 25 s.
    /// </summary>
    public static Figure? ShownArea(ModelShape part)
    {
        var entry = Find(part, -1, (Shape)part.Shape);
        if (KeptArea(entry) is { } kept)
        {
            return Given(Bound(part, kept));
        }

        lock (Gate)
        {
            if (entry.AreaFailed is { } failed)
            {
                return Given(FailedWith(failed));
            }

            if (entry.AreaLater)
            {
                return null;
            }

            entry.AreaLater = true;
        }

        OffTheAppsThread(() =>
        {
            try
            {
                MeasureArea(entry, part);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Kept as a failure the app says, never "working…" for ever on an exception lost in a task.
                lock (Gate)
                {
                    entry.AreaFailed = Failure(e);
                    entry.AreaLater = false;
                }
            }
        });
        return null;
    }

    private static Figure? KeptArea(Entry entry)
    {
        lock (Gate)
        {
            return entry.Area;
        }
    }

    private static Figure MeasureArea(Entry entry, ModelShape part)
    {
        var doubts = new List<Diagnostic>();
        var (area, warnings, _) = Apart(part, () => AreaStandIn(part) is { } standIn ? standIn() : Confirmed((Shape)part.Shape, 2, retry: true, doubts), volume: false);
        var figure = new Figure(area, doubts.Count == 0) { Warnings = [.. warnings, .. doubts] };
        lock (Gate)
        {
            entry.Area = figure;
        }

        return figure;
    }

    /// <summary>A measure to make in Kerf's place for a solid's area: only the tests that the app's thread never measures an
    /// area give one, slow, for solids of their own.</summary>
    internal static System.Runtime.CompilerServices.ConditionalWeakTable<Part, Func<double>> AreaStandIns { get; } = new();

    private static Func<double>? AreaStandIn(ModelShape part) =>
        AreaStandIns.FirstOrDefault(given => ((Shape)given.Key.Shape).SharesGeometryWith((Shape)part.Shape)).Value;

    // Why Kerf failed to measure a figure for the app, in its words, as a warning the app says.
    /// <summary>The warning of a figure the app was to show that work off its thread failed to measure because of a fault in
    /// Swarf's own code, not Kerf's (<see cref="Failure"/>).</summary>
    public const string SwarfFault = "swarf.measure-fault";

    /// <summary>The warning of a figure the app was to show that work off its thread failed to measure where this build
    /// can't tell why (<see cref="FaultOf.Unknown"/>): a fault in Swarf or Kerf, or Kerf refusing it. Offered Report a
    /// problem…, as it may be a fault; never guessed as any of the three.</summary>
    public const string UnknownFault = "swarf.measure-fault-unknown";

    /// <summary>The warning of a figure the app was to show that Kerf failed to measure, refusing it (not a bug in Kerf).</summary>
    public const string KerfFailed = "swarf.measure-failed";

    // Why a measure for the app failed, as a warning the app says, by Swarf's one answer to whose fault it is
    // (KerfFaults.Whose, C10): a bug in Kerf said as Kerf's bug, in its words (engine.fault); Kerf's refusal as Kerf's
    // failure, its code and words kept; a fault in Swarf's own code as Swarf's, never put on Kerf; one this build can't
    // tell as that, with what was thrown, never guessed. Any other answer is a FaultOf this doesn't know, and throws.
    internal static Diagnostic Failure(Exception e)
    {
        static Diagnostic Warn(string code, string words) => Diagnostic.Warning(new DiagnosticCode(code), words);
        switch (KerfFaults.Whose(e))
        {
            case FaultOf.KerfBug:
                var fault = (e switch { KerfFaulted f => f.Diagnostics, ModelingException m => m.Diagnostics, _ => [] }).FirstOrDefault(d => d.Code.Value == KerfFaults.Fault)
                            ?? Diagnostic.FromException(e);
                return fault.Code.Value == KerfFaults.Fault ? fault with { Severity = Severity.Warning } : Warn(KerfFaults.Fault, fault.Message);
            case FaultOf.KerfRefused:
                return Warn(KerfFailed, e is ModelingException modeling ? modeling.Error.ToString() : Diagnostic.FromException(e).ToString());
            case FaultOf.Unknown:
                return Warn(UnknownFault, $"{e.GetType().Name}: {e.Message}");
            case FaultOf.Swarf:
                return Warn(SwarfFault, $"{e.GetType().Name}: {e.Message}");
            default:
                throw new ArgumentOutOfRangeException(nameof(e), KerfFaults.Whose(e), "An answer to whose fault it is that a measure doesn't know.");
        }
    }

    /// <summary>A measure to make in Kerf's place for a solid's usual volume, on whichever thread measures it: only the tests
    /// of what the app's thread does with a figure Kerf can't confirm give one, for solids of their own.</summary>
    internal static System.Runtime.CompilerServices.ConditionalWeakTable<Part, Func<double>> UsualStandIns { get; } = new();

    private static Func<double>? UsualStandIn(ModelShape part) =>
        UsualStandIns.FirstOrDefault(given => ((Shape)given.Key.Shape).SharesGeometryWith((Shape)part.Shape)).Value;

    // Work for the app, begun off its thread, in no flow of the app's (as a worker is), and the app told when it is done.
    private static void OffTheAppsThread(Action work)
    {
        void Run()
        {
            try
            {
                work();
            }
            finally
            {
                Measured?.Invoke();
            }
        }

        if (ExecutionContext.IsFlowSuppressed())
        {
            _ = Task.Run(Run, CancellationToken.None);
        }
        else
        {
            using (ExecutionContext.SuppressFlow())
            {
                _ = Task.Run(Run, CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// The volume as the app shows it, never waiting: the figure kept, or for a shape with no face on an offset surface Kerf's
    /// usual figure (measured now if need be, as it always was); null where the fine measure hasn't landed, which this asks
    /// for (the app is told when it lands: <see cref="Measured"/>).
    /// </summary>
    public static Figure? Shown(ModelShape part) => Look(part, app: true, wait: false, owed: null).Figure is { } figure ? Given(Bound(part, figure)) : null;

    /// <summary>The volume as the app says it, by <paramref name="said"/>; <see cref="Working"/> where it isn't measured yet.</summary>
    public static string Showing(ModelShape part, Func<Figure, string> said) => Shown(part) is { } figure ? said(figure) : Working;

    /// <summary>
    /// Measures a solid's volume finely, if it has a face on an offset surface, waiting under the cancellation in force (the
    /// evaluator's, for the node that made it): cancelled, it throws at once, and the shape, if not yet begun and wanted by
    /// nobody else, is dropped from the queue. The figure's warnings go with it to its readers; the node warming it is given
    /// them only where its own asking measured it (it wasn't kept already), so the node that made a shell says its measure's
    /// warning, and a Move of it after, whose figure is the shell's kept, doesn't say it again.
    /// </summary>
    public static void Warm(ModelShape part)
    {
        var owed = new List<Diagnostic>();
        _ = Measure(part, owed);
        Warned.KeepOnce(owed);
    }

    /// <summary>As <see cref="Warm(ModelShape)"/>, under <paramref name="token"/>.</summary>
    public static void Warm(ModelShape part, CancellationToken token)
    {
        using (Kerf.Cancellation.Use(token))
        {
            Warm(part);
        }
    }

    /// <summary>
    /// Kerf's usual figure (its <c>Volume</c>, to 1e-6), kept as the shown one is, with its warnings: for a step's check that
    /// it made a volume at all. Never shown for a solid with a face on an offset surface. Where this call measured it afresh,
    /// its warnings are kept as the calling node's (it is the node that measured it); <paramref name="said"/> is whether the
    /// node has them so (that way, or as Kerf raised them into its capture), so a refusal by the figure adds them only where
    /// it hasn't.
    /// </summary>
    public static Figure Usual(ModelShape part, out bool said)
    {
        var owed = new List<Diagnostic>();
        var usual = UsualOf(Find(part, -1, (Shape)part.Shape), part, owed, out said, retry: true)!.Value;
        Warned.KeepOnce(owed);
        return usual;
    }

    /// <summary>
    /// Begins listening for what Kerf warns in measuring a solid's usual figure elsewhere (a threaded hole's check measures
    /// its result in its node's work), to be kept with the figure by <see cref="Seed"/>: the node still says the warnings, as
    /// Kerf raises them into its scope too, and every later reader of the figure finds them on it.
    /// </summary>
    internal static KerfWarnings.Listening Seeding() => KerfWarnings.Listen();

    /// <summary>Keeps Kerf's usual figure measured elsewhere (a threaded hole's check measures its result), with what Kerf
    /// warned in measuring it (<paramref name="heard"/>, from <see cref="Seeding"/>), which stops listening.</summary>
    internal static void Seed(ModelShape part, double volume, KerfWarnings.Listening heard)
    {
        IReadOnlyList<Diagnostic> warnings;
        using (heard)
        {
            var forced = WarnsOf(part, WarnsWhen.Value) ?? [];
            Warned.Relay?.Invoke(forced); // as Kerf would raise a test's warning into the node's capture
            warnings = [.. heard.Heard, .. forced];
        }

        var entry = Find(part, -1, (Shape)part.Shape);
        lock (Gate)
        {
            entry.Usual = new Figure(volume, true) { Warnings = warnings };
        }
    }

    /// <summary>Whether a solid's fine measure is queued, begun or kept, looked at without making an entry for it: for the
    /// tests of the queue.</summary>
    internal static (bool Queued, bool Begun, bool Kept) StateOf(ModelShape part)
    {
        var shape = (Shape)part.Shape;
        var hash = shape.Located(default).GetHashCode();
        lock (Gate)
        {
            var entry = Index.TryGetValue(hash, out var bucket)
                ? bucket.FirstOrDefault(e => e.Holder.TryGetTarget(out var held) && (ReferenceEquals(held, part) && e.Child < 0 || PartnerOf(e, held, shape)))
                : null;
            return entry is null ? (false, false, false) : (entry.Queued, entry.Begun, entry.Shown is not null);
        }
    }

    // The figure if every shape it needs is known; else, each missing one asked for, what to wait on (each counted as a
    // waiter if waiting, kept wanted if the app asked).
    private static (Figure? Figure, List<(Entry Entry, Task<Figure?> Landing)> Waits) Look(ModelShape part, bool app, bool wait, List<Diagnostic>? owed)
    {
        var shape = (Shape)part.Shape;
        var whole = Find(part, -1, shape);
        if (Kept(whole) is { } kept)
        {
            return (kept, []);
        }

        // The app's thread never makes the coarser tries of a usual figure Kerf can't confirm (UsualOf).
        var retry = wait || !app;
        if (!HasOffset(whole, part))
        {
            // A failure is the app's alone, never kept for work off its thread to decide by.
            return UsualOf(whole, part, owed, out _, retry) is { } usual ? (usual.Failed ? usual : Keep(whole, usual), []) : (null, []);
        }

        // A compound of several shapes: the sum of theirs (see the class's remarks), each its own entry.
        var children = shape.Type == ShapeKind.Compound ? shape.Children.ToList() : [];
        var units = children.Count > 1 ? children.Select((c, i) => (Entry: Find(part, i, c), Part: (ModelShape?)null, Shape: c)).ToList() : [(Entry: whole, Part: part, Shape: shape)];

        var waits = new List<(Entry, Task<Figure?>)>();
        double sum = 0;
        var confirmed = true;
        var warnings = new List<Diagnostic>();
        foreach (var (entry, own, unit) in units)
        {
            var known = Kept(entry);
            if (known is null && own is null)
            {
                var piece = new Part(unit);
                if (!HasOffset(entry, piece))
                {
                    if (UsualOf(entry, piece, owed, out _, retry) is not { } usual)
                    {
                        return (null, []);
                    }

                    if (usual.Failed)
                    {
                        return (usual, []);
                    }

                    known = Keep(entry, usual);
                }
            }

            if (known is { } k)
            {
                sum += k.Value;
                confirmed &= k.Confirmed;
                warnings.AddRange(k.Warnings);
            }
            else
            {
                waits.Add((entry, Ask(entry, app, wait)));
            }
        }

        return waits.Count > 0 ? (null, waits) : (Keep(whole, new Figure(sum, confirmed) { Warnings = warnings }), waits);
    }

    private static Figure? Kept(Entry entry)
    {
        lock (Gate)
        {
            return entry.Shown;
        }
    }

    private static Figure Keep(Entry entry, Figure figure)
    {
        lock (Gate)
        {
            entry.Shown = figure;
        }

        return figure;
    }

    // Asks for a shape's fine measure: joins it if queued or begun, queues it (newest first) otherwise, and starts a worker
    // if one is free. The app's asking keeps it wanted; a waiter is counted until it stops waiting.
    private static Task<Figure?> Ask(Entry entry, bool app, bool wait)
    {
        var start = false;
        Task<Figure?> landing;
        lock (Gate)
        {
            if (entry.Shown is { } kept)
            {
                // Landed since it was looked at: nothing to wait for (a waiter is still counted, as Unwait takes one off).
                if (wait)
                {
                    entry.Waiters++;
                }

                return Task.FromResult<Figure?>(kept);
            }

            entry.AppWants |= app;
            if (wait)
            {
                entry.Waiters++;
            }

            entry.Asked = ++s_asked;
            entry.Landing ??= new TaskCompletionSource<Figure?>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!entry.Queued && !entry.Begun)
            {
                entry.Queued = true;
                Queue.Add(entry);
            }

            if (s_workers < Workers && Queue.Count > 0)
            {
                s_workers++;
                start = true;
            }

            landing = entry.Landing.Task;
        }

        if (start)
        {
            // Started with no flow of the asker's: a worker measures for everyone, one shape after another, and the asker's
            // capture scopes (a node's, Kerf's) flowing into it would take in the warnings of every shape it measures,
            // long after the asker has moved on. Its cancellation is its own (none), as before.
            if (ExecutionContext.IsFlowSuppressed())
            {
                _ = Task.Run(Work, CancellationToken.None);
            }
            else
            {
                using (ExecutionContext.SuppressFlow())
                {
                    _ = Task.Run(Work, CancellationToken.None);
                }
            }
        }

        return landing;
    }

    // Waiters stop waiting: a shape queued but not begun that nobody wants any more is dropped.
    private static void Unwait(List<(Entry Entry, Task<Figure?> Landing)> waits)
    {
        lock (Gate)
        {
            foreach (var (entry, _) in waits)
            {
                entry.Waiters--;
                if (entry.Queued && entry.Waiters <= 0 && !entry.AppWants)
                {
                    _ = Drop(entry);
                }
            }
        }
    }

    // Under the gate: a queued shape taken out unmeasured. Whoever still waits on it (a partner's caller, where the solid it
    // was kept by is gone) is woken with nothing, and looks again by its own solid; whether the app had asked for it is
    // returned, so the caller, once out of the gate, can tell the app to look again too (Measured), never leaving "working…"
    // waiting on a rebuild for some other cause. Asked again, it is queued afresh.
    private static bool Drop(Entry entry)
    {
        Queue.Remove(entry);
        entry.Queued = false;
        entry.Landing?.TrySetResult(null);
        entry.Landing = null;
        return entry.AppWants;
    }

    // A worker: takes the newest shape asked for that is still wanted and still held, measures it outside the gate, keeps
    // the figure, says so, and goes on until the queue is empty.
    private static void Work()
    {
        while (true)
        {
            Entry? entry = null;
            ModelShape? holder = null;
            var begun = 0;
            var redraw = false;
            lock (Gate)
            {
                while (Queue.Count > 0)
                {
                    var newest = Queue.MaxBy(e => e.Asked)!;
                    if (!newest.Holder.TryGetTarget(out var held) || (newest.Waiters <= 0 && !newest.AppWants))
                    {
                        redraw |= Drop(newest);
                        continue;
                    }

                    Queue.Remove(newest);
                    newest.Queued = false;
                    newest.Begun = true;
                    (entry, holder) = (newest, held);
                    break;
                }

                if (entry is null)
                {
                    s_workers--;
                }
                else
                {
                    begun = ++s_begun;
                }
            }

            if (redraw)
            {
                Measured?.Invoke();
            }

            if (entry is null)
            {
                return;
            }

            var part = PartOf(entry, holder!);
            Beginning?.Invoke(part, begun);
            Figure figure;
            try
            {
                // Under no caller's cancellation (Kerf's ambient one flows into tasks): the measure is shared.
                using (Kerf.Cancellation.Use(CancellationToken.None))
                {
                    var (value, warnings, _) = Apart(part, () => StandIn(part) is { } standIn ? standIn() : Fine(part));
                    figure = new Figure(value, true) { Warnings = warnings };
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Kerf's usual figure, unconfirmed, and why, in Kerf's words (they were dropped, so "(unconfirmed)" was said
                // with no reason anywhere): where the usual figure is unconfirmed already, its own doubt says more.
                var usual = UsualOf(entry, part, owed: null, out _, retry: true)!.Value;
                var failed = e is KerfRefusal refusal ? refusal.Error : Diagnostic.FromException(e);
                figure = usual.Confirmed
                    ? usual with
                    {
                        Confirmed = false,
                        Warnings = [.. usual.Warnings, failed.Code == MeasurementDiagnostics.AccuracyUnconfirmed ? Doubt(failed, Finer, UsualPrecision, 3) : failed with { Severity = Severity.Warning }],
                    }
                    : usual;
            }

            TaskCompletionSource<Figure?>? landing;
            lock (Gate)
            {
                entry.Shown = figure;
                entry.Begun = false;
                s_begun--;
                landing = entry.Landing;
                entry.Landing = null;
            }

            landing?.TrySetResult(figure);
            Measured?.Invoke();
        }
    }

    // A test's stand-in for this shape, if one was given for it or its partner (a compound's part is measured as a part of
    // its own, not as the solid the test made).
    private static Func<double>? StandIn(Part part) =>
        StandIns.FirstOrDefault(given => ((Shape)given.Key.Shape).SharesGeometryWith((Shape)part.Shape)).Value;

    // The part an entry is of: its holder's whole shape, or one of its top-level shapes.
    private static Part PartOf(Entry entry, ModelShape holder) =>
        entry.Child < 0 ? holder as Part ?? new Part(holder.Shape) : new Part(((Shape)holder.Shape).Children.ElementAt(entry.Child));

    // Kerf's usual figure, kept, or measured now: where measured now, its warnings are added to owed (the caller's own),
    // unless Kerf gave them to the caller already (said: measured in place, inside its capture), or said is true where the
    // caller has them either way.
    // Where retry is false (the app's thread) and Kerf can't confirm the figure, it is null, and Kerf's coarser figures are
    // measured and kept off the app's thread, the app told when they land, as a fine measure is.
    private static Figure? UsualOf(Entry entry, ModelShape part, List<Diagnostic>? owed, out bool said, bool retry)
    {
        lock (Gate)
        {
            if (entry.Usual is { } kept)
            {
                said = false;
                return kept;
            }

            // The app's thread asks again on every drawing: once Kerf's first try has failed there, it isn't made again
            // (about 19 s on NIST CTC-02 with PMI, each time), the figure is working, or failed, off it.
            if (!retry && entry.UsualFailed is { } failed)
            {
                said = false;
                return FailedWith(failed);
            }

            if (!retry && entry.UsualLater)
            {
                said = false;
                return null;
            }
        }

        var doubts = new List<Diagnostic>();
        double volume;
        IReadOnlyList<Diagnostic> warnings;
        bool delivered;
        try
        {
            (volume, warnings, delivered) = Apart(part, () => Confirmed((Shape)part.Shape, 3, retry, doubts, UsualStandIn(part)));
        }
        catch (Later)
        {
            said = false;
            lock (Gate)
            {
                if (entry.UsualLater)
                {
                    return null;
                }

                entry.UsualLater = true;
            }

            OffTheAppsThread(() =>
            {
                try
                {
                    Keep(entry, UsualOf(entry, part, owed: null, out _, retry: true)!.Value);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // Kept as a failure the app says, never "working…" for ever on an exception lost in a task.
                    lock (Gate)
                    {
                        entry.UsualFailed = Failure(e);
                        entry.UsualLater = false;
                    }
                }
            });
            return null;
        }

        var usual = new Figure(volume, doubts.Count == 0) { Warnings = [.. warnings, .. doubts] };
        if (!delivered)
        {
            owed?.AddRange(usual.Warnings);
        }
        else
        {
            // Kerf raised its own warnings into the caller's capture as it measured in place, but the doubts are Swarf's
            // keeping of Kerf's errors, raised by nobody.
            owed?.AddRange(doubts);
        }

        said = delivered || owed is not null;
        lock (Gate)
        {
            entry.Usual = usual;
        }

        return usual;
    }

    /// <summary>
    /// A measure of <paramref name="part"/> and every warning Kerf raised in it, made apart from whoever asked: in an empty
    /// flow, so neither Kerf's capture scopes nor a node's (<see cref="KerfWarnings"/>) open where it was asked see them,
    /// and they are kept on the entry instead, where every reader finds them. <c>Delivered</c> is whether the asker's own
    /// capture had them too (measured in place, below), so they aren't given it again.
    /// </summary>
    /// <remarks>
    /// The one thing of the asker's flow carried in is its cancellation (Kerf's, in force). Nothing else of it is: no
    /// AsyncLocal at all, so not Kerf's operation context, its parallel settings for the kernel (serial forced, the most
    /// threads), its recorder of inexact fits, its test seams, nor a culture set on the flow. Swarf sets none of those round a
    /// volume today; one that came to need them would carry it in here as the cancellation is.
    /// </remarks>
    private static (double Value, IReadOnlyList<Diagnostic> Warnings, bool Delivered) Apart(ModelShape part, Func<double> measure, bool volume = true)
    {
        var token = Kerf.Cancellation.Current;
        var when = volume ? WarnsWhen.Value : null; // a test's rule, read here, as the empty flow carries none
        (double Value, IReadOnlyList<Diagnostic> Warnings) taken = (0, []);
        void Gather()
        {
            using (Kerf.Cancellation.Use(token))
            {
                taken = KerfWarnings.Gathered(() =>
                {
                    var value = measure();
                    if (volume && WarnsOf(part, when) is { } forced)
                    {
                        // As Kerf raises a warning: into whatever is open where the measure runs (a trial's depth aside).
                        Warned.Relay?.Invoke(forced);
                    }

                    return value;
                });
            }
        }

        if (!InPlace.Value && EmptyFlow.Value is { } empty)
        {
            ExecutionContext.Run(empty, _ => Gather(), null);
            return (taken.Value, taken.Warnings, false);
        }

        if (KerfWarnings.InNode)
        {
            // No empty flow to be had (a browser without threads), inside a node's work: a capture of Kerf's own round the
            // measure takes what Kerf raises for the entry, while Kerf raises it into the node's capture too (into every
            // scope open, innermost first), so the node says it, and the caller doesn't give it the node again.
            using (Kerf.Cancellation.Use(token))
            using (var scope = Kerf.Modeling.Warnings.Capture())
            {
                var value = measure();
                var forced = volume ? WarnsOf(part, when) ?? [] : [];
                Warned.Relay?.Invoke(forced); // as Kerf would raise it into the node's capture
                return (value, [.. scope.Diagnostics, .. forced], true);
            }
        }

        // No empty flow, and no node's capture open: measured here, gathered as it would be apart.
        Gather();
        return (taken.Value, taken.Warnings, false);
    }

    /// <summary>A test's way to have this flow's measures made in place, as where no empty flow can be had (a browser
    /// without threads).</summary>
    internal static AsyncLocal<bool> InPlace { get; } = new();

    /// <summary>As <see cref="Warns"/>, for solids a test can't hold before they are measured (made in a node's work, as the
    /// app makes them): those its rule picks, on this flow and the flows it starts. A measure runs apart, in an empty flow
    /// (<see cref="Apart"/>), so the rule is read where it was asked for and carried in, as the cancellation is.</summary>
    internal static AsyncLocal<(Func<ModelShape, bool> Which, Diagnostic[] Warnings)?> WarnsWhen { get; } = new();

    // The test's warnings for this shape, if one gave them for it or its partner, or for shapes its rule picks (the rule as
    // it was where the measure was asked for).
    private static Diagnostic[]? WarnsOf(ModelShape part, (Func<ModelShape, bool> Which, Diagnostic[] Warnings)? when)
    {
        if (Warns.FirstOrDefault(given => ((Shape)given.Key.Shape).SharesGeometryWith((Shape)part.Shape)).Value is { } given)
        {
            return given;
        }

        return when is { } rule && rule.Which(part) ? rule.Warnings : null;
    }

    // A flow with nothing in it: no capture scope of Kerf's or of a node's, no cancellation. .NET gives it only to a thread
    // that inherits none, so one is started once, flow suppressed, to take it; null where threads can't be started.
    private static readonly Lazy<ExecutionContext?> EmptyFlow = new(() =>
    {
        ExecutionContext? empty = null;
        try
        {
            using (ExecutionContext.SuppressFlow())
            {
                var thread = new Thread(() => empty = ExecutionContext.Capture()) { IsBackground = true, Name = "Swarf empty flow" };
                thread.Start();
                thread.Join();
            }
        }
        catch (Exception)
        {
            // Any failure to start it (not only a platform without threads): Lazy would keep a thrown factory and throw it
            // at every measure after, so each is measured in place instead.
            return null;
        }

        return empty;
    });

    // Whether the shape has a face on an offset surface, found once for each.
    private static bool HasOffset(Entry entry, ModelShape part)
    {
        lock (Gate)
        {
            if (entry.Offset is { } known)
            {
                return known;
            }
        }

        var offset = part.Faces().Any(f => f.GeomType == GeometryKind.Offset);
        lock (Gate)
        {
            entry.Offset = offset;
        }

        return offset;
    }

    // The entry for a shape, or one sharing it (its partner), made if there is none, held by the solid given; entries whose
    // holder is gone are dropped as their bucket is read. The index is by the shape's hash with its placement taken off (Kerf
    // hashes a shape by its geometry and its placement, and a partner has the same geometry), confirmed by Kerf's partner
    // test, so a lookup reads one bucket, not every entry.
    private static Entry Find(ModelShape holder, int child, Shape shape)
    {
        var hash = shape.Located(default).GetHashCode();
        var redraw = false;
        try
        {
            return Found(holder, child, shape, hash, ref redraw);
        }
        finally
        {
            if (redraw)
            {
                Measured?.Invoke();
            }
        }
    }

    private static Entry Found(ModelShape holder, int child, Shape shape, int hash, ref bool redraw)
    {
        lock (Gate)
        {
            if (Index.TryGetValue(hash, out var bucket))
            {
                for (var i = bucket.Count - 1; i >= 0; i--)
                {
                    var candidate = bucket[i];
                    if (!candidate.Holder.TryGetTarget(out var held))
                    {
                        if (!candidate.Begun)
                        {
                            if (candidate.Queued)
                            {
                                redraw |= Drop(candidate);
                            }

                            bucket.RemoveAt(i);
                        }

                        continue;
                    }

                    if ((ReferenceEquals(held, holder) && candidate.Child == child) || PartnerOf(candidate, held, shape))
                    {
                        return candidate;
                    }
                }

                if (bucket.Count == 0)
                {
                    Index.Remove(hash);
                }
            }
            var made = new Entry(holder, child);
            if (!Index.TryGetValue(hash, out bucket))
            {
                Index[hash] = bucket = [];
            }

            bucket.Add(made);
            return made;
        }
    }

    // Under the gate: whether an entry's shape is the partner of the one given (reading a holder's top-level shapes, which
    // takes no lock of Swarf's).
    private static bool PartnerOf(Entry entry, ModelShape held, Shape shape)
    {
        var own = entry.Child < 0 ? (Shape)held.Shape : ((Shape)held.Shape).Children.ElementAtOrDefault(entry.Child);
        return !own.IsDefault && own.SharesGeometryWith(shape);
    }
}
