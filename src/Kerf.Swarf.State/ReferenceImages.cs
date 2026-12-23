using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// Reference images (the roadmap's "a reference image scaled by two points"): which the view draws, hiding one in the view,
/// and scaling one by two points on it and the true distance between them. A picture is never the model's (no solid, no
/// body, never exported, picked or checked for printing), so nothing here touches anything but its own node.
/// </summary>
public static class ReferenceImages
{
    /// <summary>The words of the command that scales one, everywhere it is offered.</summary>
    public const string ScaleCommand = "Scale reference image by two points";

    /// <summary>
    /// The pictures the view draws: every reference image node's picture, wherever it is in the graph, that has one (a
    /// suppressed one hands on nothing; a failed one has none, and its node says why), less those hidden in the view.
    /// </summary>
    public static IReadOnlyList<(NodeId Node, PictureValue Picture)> Shown(AppState s)
    {
        var shown = new List<(NodeId, PictureValue)>();
        foreach (var node in s.Graph.EveryNode())
        {
            if (node.Operation == BuiltIn.ImportImageId && s.ResultOf(node.Id) is PictureValue picture && !s.View.HiddenPictures.Contains(node.Id))
            {
                shown.Add((node.Id, picture));
            }
        }

        return shown;
    }

    /// <summary>Whether a node is a reference image's.</summary>
    public static bool Is(Node? node) => node?.Operation == BuiltIn.ImportImageId;

    /// <summary>
    /// Hides a reference image in the view, or shows it again: only the view's, as a body's eye is (never the model's, the
    /// file's or undone), and kept while its node is in the graph.
    /// </summary>
    public static AppState Show(AppState s, NodeId node, bool shown)
    {
        var hidden = s.View.HiddenPictures.Where(n => s.Graph.Find(n) is not null).ToHashSet();
        if (!(shown ? hidden.Remove(node) : hidden.Add(node)) && hidden.Count == s.View.HiddenPictures.Count)
        {
            return s;
        }

        return Commands.View(s, v => v with { HiddenPictures = hidden });
    }

    /// <summary>
    /// Why the selected node can't be scaled by two points now, in the maker's words, or null where it can: it must be a
    /// reference image with a picture (its file read), shown in the view.
    /// </summary>
    public static string? Unavailable(AppState s)
    {
        if (s.SelectedNode is not { } node)
        {
            return "Nothing is selected to scale: select a reference image first.";
        }

        if (!Is(node))
        {
            return $"{Telling.Name(s.Graph, node.Id)} isn't a reference image: select one (Reference image… brings a picture in).";
        }

        if (s.Sketching is not null)
        {
            return "Finish or leave the sketch first: the two points are picked on the picture in the view.";
        }

        return s.ResultOf(node.Id) switch
        {
            PictureValue when s.View.HiddenPictures.Contains(node.Id) => $"{Telling.Name(s.Graph, node.Id)} is hidden in the view: show it to pick on it.",
            PictureValue => null,
            null => $"{Telling.Name(s.Graph, node.Id)} is being worked out: scale it once it is shown.",
            _ => $"{Telling.Name(s.Graph, node.Id)} has no picture to pick on: its node says why.",
        };
    }

    /// <summary>
    /// A reference image scaled by two points on it, in its own pixels, and the true distance between them (the maker's
    /// last, or the one given): written as asked, so it can be read and changed later, not only the scale it gives. One
    /// edit, one undo step. Refused, saying why, where the points are less than a pixel apart or off the picture.
    /// </summary>
    public static AppState Scale(AppState s, NodeId id, (double X, double Y) from, (double X, double Y) to, double? distance = null)
    {
        if (s.Graph.Find(id)?.Node is not { } node || !Is(node))
        {
            return s with { Refusal = "Only a reference image is scaled by two points. (swarf.image-not-a-picture)" };
        }

        if (s.ResultOf(id) is PictureValue picture && (!picture.Holds(from.X, from.Y) || !picture.Holds(to.X, to.Y)))
        {
            return s with { Refusal = $"Both points must be on the picture, which is {picture.PixelWidth} × {picture.PixelHeight} pixels. (swarf.image-point-outside)" };
        }

        if (Math.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y))) < 1)
        {
            return s with { Refusal = "The two points are less than a pixel apart, so they can't scale the picture: pick two far apart whose true distance you know. (swarf.image-points-same)" };
        }

        static Literal Pixel(double x) => new(new NumberValue(Math.Round(x, 2), Dimension.None));
        var changed = node.WithArgument("scale", new Literal(new ChoiceValue(BuiltIn.ScaleByPoints)))
                          .WithArgument("from-x", Pixel(from.X)).WithArgument("from-y", Pixel(from.Y))
                          .WithArgument("to-x", Pixel(to.X)).WithArgument("to-y", Pixel(to.Y));
        if (distance is { } d)
        {
            if (!(d > 0) || !double.IsFinite(d))
            {
                return s with { Refusal = "The distance between the two points must be more than nothing. (swarf.image-distance)" };
            }

            changed = changed.WithArgument("distance", new Literal(new NumberValue(d, Dimension.Length)));
        }
        else
        {
            // New points with no distance given: any distance there was is for other points, so it goes, and the picture
            // says the distance is wanted until it is typed.
            changed = changed with { Arguments = changed.Arguments.Remove("distance") };
        }

        return Commands.Edit(s, s.Graph.Replace(changed), id);
    }
}
