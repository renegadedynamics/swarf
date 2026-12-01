using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// A solid's volume as Swarf shows it, the one figure every place that shows or reports a volume reads (a value's summary,
/// the inspector, Measure, the assistants' results, an export's check of its mesh, Check fit's overlap, a hole's cut).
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
/// Each figure is kept by the solid it is of, weakly (a collected solid takes its entry with it, and only that), and found again for any
/// solid sharing its shape (Kerf's partner: a moved copy is the same geometry placed elsewhere), so it is measured once:
/// Kerf integrates afresh each time it is asked, which for a part with threads, hundreds of spline faces, takes seconds. Every
/// step's result is measured for a volume of nothing (<see cref="BuiltIn.WithVolume"/>), which reads Kerf's usual figure
/// (<see cref="Usual"/>).
/// </para>
/// <para>
/// The finer measure can take seconds (the leaning bowl shelled inside 2 mm: 10 s on a loaded machine), so it is never
/// made on the app's thread: the evaluator asks for it after a node that gives such a solid (<see cref="Warm(ModelShape)"/>),
/// waiting under the node's cancellation, so a cancelled or superseded evaluation stops waiting at once (the measure itself,
/// which Kerf doesn't stop mid-face, runs on to its end on a task of its own and is kept), and what the app shows reads
/// <see cref="Shown"/>, which never measures finely: a figure not yet measured is said as <see cref="Working"/>, never as
/// Kerf's usual figure. This is a cache, the one static state here: its keys weak, every entry read and written under a
/// lock, and dropping an entry (its solid gone) only ever costs measuring again.
/// </para>
/// </summary>
public static class Volumes
{
    /// <summary>A volume as shown: the figure, and whether it is confirmed (false only where the finer measure failed).</summary>
    public readonly record struct Figure(double Value, bool Confirmed)
    {
        /// <summary>The figure as a place says it, marked where it isn't confirmed.</summary>
        public string Said(string figure) => Confirmed ? figure : $"{figure} (unconfirmed)";
    }

    // Finer than Kerf's usual 1e-6: at 1e-8 the bowl above still reads 7115.374.
    private const double Finer = 1e-10;

    /// <summary>What a volume not yet measured finely is said as, where the app shows it.</summary>
    public const string Working = "volume: working…";

    /// <summary>Raised as a fine measure is asked for and started, with the asking thread: for the tests that the app's thread
    /// never asks for one (it would wait seconds for it).</summary>
    internal static event Action<int>? Measuring;

    private sealed class Entry(ModelShape of)
    {
        public WeakReference<ModelShape> Of { get; } = new(of);
        public double? Usual { get; set; }
        public Figure? Shown { get; set; }
        public bool? Offset { get; set; }
        public Task<Figure>? Measuring { get; set; }
    }

    private static readonly LinkedList<Entry> Recent = new();

    /// <summary>The volume shown of a solid: to 1e-10 where it has a face on an offset surface, Kerf's usual figure otherwise.</summary>
    public static Figure Of(ModelShape part)
    {
        var entry = Find(part);
        lock (entry)
        {
            if (entry.Shown is { } kept)
            {
                return kept;
            }
        }

        if (!HasOffset(part, entry))
        {
            var usual = new Figure(Usual(part), true);
            lock (entry)
            {
                entry.Shown = usual;
            }

            return usual;
        }

        // One fine measure of a solid at a time, whoever asks, on a task of its own: Kerf's integration of a face doesn't stop
        // when cancelled (it checks only between faces, and an offset bowl's time is all in one face: Kerf request 61), so a
        // caller cancelled stops waiting at once, and the measure runs on to its end and is kept for the next who asks.
        Task<Figure> measuring;
        var started = false;
        lock (entry)
        {
            if (entry.Shown is { } kept)
            {
                return kept;
            }

            if (entry.Measuring is null)
            {
                entry.Measuring = Task.Run(() => Measure(part, entry), CancellationToken.None);
                started = true;
            }

            measuring = entry.Measuring;
        }

        if (started)
        {
            Measuring?.Invoke(Environment.CurrentManagedThreadId);
        }

        return measuring.WaitAsync(Kerf.Cancellation.Current).GetAwaiter().GetResult();
    }

    // The fine measure, kept when it ends: the figure to 1e-10, or where that fails Kerf's usual figure marked unconfirmed.
    private static Figure Measure(ModelShape part, Entry entry)
    {
        Figure figure;
        try
        {
            // Under no caller's cancellation (Kerf's ambient one flows into tasks): the measure is shared, so one caller
            // cancelled mustn't stop it for the rest, nor leave a cancelled measure kept.
            using (Kerf.Cancellation.Use(CancellationToken.None))
            {
                figure = new Figure(((Shape)part.Shape).IntegrateVolume(new MassOptions { Tolerance = Finer }), true);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            figure = new Figure(Usual(part), false);
        }

        lock (entry)
        {
            entry.Shown = figure;
        }

        return figure;
    }

    /// <summary>
    /// The volume as the app shows it, never measured finely here: the figure kept, or for a solid with no face on an offset
    /// surface Kerf's usual figure (measured now if need be, as it always was); null where the finer measure hasn't been made
    /// (the evaluator makes it: <see cref="Warm(ModelShape)"/>).
    /// </summary>
    public static Figure? Shown(ModelShape part)
    {
        var entry = Find(part);
        lock (entry)
        {
            if (entry.Shown is { } kept)
            {
                return kept;
            }
        }

        return HasOffset(part, entry) ? null : Of(part);
    }

    /// <summary>The volume as the app says it, by <paramref name="said"/>; <see cref="Working"/> where it isn't measured yet.</summary>
    public static string Showing(ModelShape part, Func<Figure, string> said) => Shown(part) is { } figure ? said(figure) : Working;

    /// <summary>
    /// Measures a solid's volume finely now, if it has a face on an offset surface, waiting under the cancellation in force
    /// (the evaluator's, for the node that made it): cancelled, it throws at once, and the measure runs on and is kept.
    /// </summary>
    public static void Warm(ModelShape part)
    {
        if (HasOffset(part, Find(part)))
        {
            _ = Of(part);
        }
    }

    /// <summary>As <see cref="Warm(ModelShape)"/>, under <paramref name="token"/>.</summary>
    public static void Warm(ModelShape part, CancellationToken token)
    {
        using (Kerf.Cancellation.Use(token))
        {
            Warm(part);
        }
    }

    // Whether the solid has a face on an offset surface, found once for each.
    private static bool HasOffset(ModelShape part, Entry entry)
    {
        lock (entry)
        {
            if (entry.Offset is { } known)
            {
                return known;
            }
        }

        var offset = part.Faces().Any(f => f.GeomType == GeomType.Offset);
        lock (entry)
        {
            entry.Offset = offset;
        }

        return offset;
    }

    /// <summary>The volume shown of a shape not held as a solid (an export's body), as <see cref="Of(ModelShape)"/>.</summary>
    public static Figure OfShape(Shape shape) => Of(new Part(shape));

    /// <summary>
    /// Kerf's usual figure (its <c>Volume</c>, to 1e-6), kept as the shown one is: for a step's check that it made a volume at
    /// all. Never shown for a solid with a face on an offset surface.
    /// </summary>
    public static double Usual(ModelShape part)
    {
        var entry = Find(part);
        lock (entry)
        {
            if (entry.Usual is { } kept)
            {
                return kept;
            }
        }

        var volume = part.Volume;
        lock (entry)
        {
            entry.Usual = volume;
        }

        return volume;
    }

    /// <summary>Keeps Kerf's usual figure measured elsewhere (a threaded hole's check measures its result).</summary>
    public static void Seed(ModelShape part, double volume)
    {
        var entry = Find(part);
        lock (entry)
        {
            entry.Usual = volume;
        }
    }

    // The entry for a solid or one sharing its shape, made if there is none; entries whose solid is gone are dropped.
    private static Entry Find(ModelShape part)
    {
        var shape = (Shape)part.Shape;
        lock (Recent)
        {
            for (var node = Recent.First; node is not null;)
            {
                var next = node.Next;
                if (!node.Value.Of.TryGetTarget(out var held))
                {
                    Recent.Remove(node);
                }
                else if (ReferenceEquals(held, part) || ((Shape)held.Shape).IsPartner(shape))
                {
                    Recent.Remove(node);
                    Recent.AddFirst(node);
                    return node.Value;
                }

                node = next;
            }

            // No bound beyond the solids' own lives: the keys are weak, so an entry pins nothing, and one dropped while its solid
            // lived would leave the app saying it was working on a figure nobody was measuring.
            var made = new Entry(part);
            Recent.AddFirst(made);
            return made;
        }
    }
}
