using Kerf.Modeling;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The volumes of solids lately measured, kept by the shape they are of (proposed, 22 November 2026). Kerf integrates a
/// solid's volume afresh each time it is asked, which for a part with threads, hundreds of spline faces, takes seconds; and
/// every step's result is measured (<see cref="BuiltIn.WithVolume"/>), so a Move after eight threaded holes cost two
/// seconds of measuring the same solid again. A moved copy shares its shape (Kerf's partner: the same geometry placed
/// elsewhere), and so its volume. Only the last few are kept.
/// </summary>
public static class Volumes
{
    private const int Kept = 64;

    private static readonly LinkedList<(Shape Shape, double Volume)> Recent = new();

    /// <summary>The part's volume: the one measured before for its shape, or measured now.</summary>
    public static double Of(Part part)
    {
        var shape = (Shape)part.Shape;
        lock (Recent)
        {
            for (var node = Recent.First; node is not null; node = node.Next)
            {
                if (node.Value.Shape.IsPartner(shape))
                {
                    Recent.Remove(node);
                    Recent.AddFirst(node);
                    return node.Value.Volume;
                }
            }
        }

        var volume = part.Volume;
        Seed(part, volume);
        return volume;
    }

    /// <summary>Keeps a volume measured elsewhere (a threaded hole's check measures its result).</summary>
    public static void Seed(Part part, double volume)
    {
        lock (Recent)
        {
            Recent.AddFirst(((Shape)part.Shape, volume));
            while (Recent.Count > Kept)
            {
                Recent.RemoveLast();
            }
        }
    }
}
