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
/// Each figure is kept by the solid it is of, weakly (a collected solid takes its entry with it), and found again for any
/// solid sharing its shape (Kerf's partner: a moved copy is the same geometry placed elsewhere), so it is measured once:
/// Kerf integrates afresh each time it is asked, which for a part with threads, hundreds of spline faces, takes seconds. Every
/// step's result is measured for a volume of nothing (<see cref="BuiltIn.WithVolume"/>), which reads Kerf's usual figure
/// (<see cref="Usual"/>), so the finer measure is paid only where a volume is shown, once.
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

    // Entries kept at most, the least lately used dropped past it.
    private const int Kept = 64;

    // Finer than Kerf's usual 1e-6: at 1e-8 the bowl above still reads 7115.374.
    private const double Finer = 1e-10;

    private sealed class Entry(ModelShape of)
    {
        public WeakReference<ModelShape> Of { get; } = new(of);
        public double? Usual { get; set; }
        public Figure? Shown { get; set; }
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

        Figure figure;
        if (!part.Faces().Any(f => f.GeomType == GeomType.Offset))
        {
            figure = new Figure(Usual(part), true);
        }
        else
        {
            try
            {
                figure = new Figure(((Shape)part.Shape).IntegrateVolume(new MassOptions { Tolerance = Finer }), true);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                figure = new Figure(Usual(part), false);
            }
        }

        lock (entry)
        {
            entry.Shown = figure;
        }

        return figure;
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

            var made = new Entry(part);
            Recent.AddFirst(made);
            while (Recent.Count > Kept)
            {
                Recent.RemoveLast();
            }

            return made;
        }
    }
}
