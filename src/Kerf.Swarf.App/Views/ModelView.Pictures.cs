using System.Numerics;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// Reference images in the view (the roadmap's "a reference image scaled by two points"): each picture drawn where its
/// node lays it, under a sketch being drawn on its plane, never an item (not picked, measured or a body); and scaling one
/// by two points clicked on it, after which the inspector's Distance has the keyboard, for the true distance to be typed.
/// The same can be done with no pointer at all: the inspector's points and distance are boxes to type in.
/// </summary>
public sealed partial class ModelView
{
    // Each picture's pixels, decoded once by its file's hash (null: it couldn't be decoded, said); and those being decoded.
    private readonly Dictionary<string, (byte[] Rgba, int Width, int Height)?> _decoded = new(StringComparer.Ordinal);
    private readonly HashSet<string> _decoding = new(StringComparer.Ordinal);

    // Scaling by two points: the reference image's node, and the first point once it is clicked (in its pixels).
    private (NodeId Node, (double X, double Y)? First)? _scaling;

    /// <summary>Said once two points are picked: the node, so the window can give its Distance the keyboard.</summary>
    public event Action<NodeId>? PointsPicked;

    /// <summary>Whether two points are being picked on a reference image.</summary>
    public bool Scaling => _scaling is not null;

    /// <summary>Starts picking two points on a reference image (Scale reference image by two points): the next two clicks
    /// on its plane are the points.</summary>
    public void ScaleByTwoPoints(NodeId node)
    {
        _scaling = (node, null);
        Announcer.Say(this, ScalingWords() ?? "");
        Update();
    }

    /// <summary>Stops picking points, where it was: true where it was picking (Esc's).</summary>
    public bool StopScaling()
    {
        if (_scaling is null)
        {
            return false;
        }

        _scaling = null;
        Announcer.Say(this, "Stopped scaling the reference image; it is as it was.");
        Update();
        return true;
    }

    // The picture being scaled, while it can be: its node still a reference image with a picture shown, and no sketch open.
    private PictureValue? ScalingPicture()
    {
        if (_scaling is not { } scaling)
        {
            return null;
        }

        if (ReferenceImages.Unavailable(_store.State) is not null || _store.State.Selected != scaling.Node || _store.State.ResultOf(scaling.Node) is not PictureValue picture)
        {
            _scaling = null; // another node selected, the picture gone or hidden, a sketch begun: the picking ends
            return null;
        }

        return picture;
    }

    private string? ScalingWords()
    {
        if (_scaling is not { } scaling || _store.State.Graph.Find(scaling.Node) is null)
        {
            return null;
        }

        var name = Telling.Name(_store.State.Graph, scaling.Node);
        return scaling.First is null
            ? $"Scaling {name} by two points: click the first point on the picture, one whose true distance from another you know (Esc stops)"
            : $"Scaling {name}: click the second point on the picture (Esc stops)";
    }

    /// <summary>A click on the drawing plane while scaling: a point on the picture, the first or the second. True where it
    /// was the scaling's.</summary>
    internal bool ScalingClick(Vector3 point)
    {
        if (ScalingPicture() is not { } picture || _scaling is not { } scaling)
        {
            return false;
        }

        var at = picture.PixelAt(new Kerf.Geometry.Point3D(point.X, point.Y, point.Z));
        if (!picture.Holds(at.X, at.Y))
        {
            Announcer.Say(this, "That is off the picture: click a point on it.", urgent: true);
            return true;
        }

        if (scaling.First is not { } first)
        {
            _scaling = (scaling.Node, at);
            Announcer.Say(this, ScalingWords() ?? "");
            Update();
            return true;
        }

        _scaling = null;
        var before = _store.State.Graph;
        _store.Dispatch(s => ReferenceImages.Scale(s, scaling.Node, first, at));
        if (!ReferenceEquals(before, _store.State.Graph))
        {
            Announcer.Say(this, "Two points picked: type the true distance between them in Distance.");
            PointsPicked?.Invoke(scaling.Node);
        }

        Update();
        return true;
    }

    /// <summary>The pictures the view draws, each decoded once (off the UI thread) and laid where its node lays it.</summary>
    private void ShowPictures()
    {
        var frames = new List<PictureFrame>();
        foreach (var (node, picture) in ReferenceImages.Shown(_store.State))
        {
            if (_decoded.TryGetValue(picture.Hash, out var pixels))
            {
                if (pixels is { } p)
                {
                    var corners = picture.Corners.Select(c => new Vector3((float)c.X, (float)c.Y, (float)c.Z)).ToList();
                    frames.Add(new PictureFrame($"{node.Value}:{picture.Hash}", p.Rgba, p.Width, p.Height, corners, (float)picture.Opacity));
                }

                continue;
            }

            if (_decoding.Add(picture.Hash))
            {
                // Decoded at its stored size (its upright one turned back), then turned upright by its orientation.
                var (width, height) = picture.Orientation >= 5 ? (picture.PixelHeight, picture.PixelWidth) : (picture.PixelWidth, picture.PixelHeight);
                Ui.Observe(DecodeAsync(picture.Hash, picture.Content, width, height, picture.Orientation));
            }
        }

        // Pictures no longer drawn let go of their pixels, so a document's pictures cost only while they are shown.
        foreach (var gone in _decoded.Keys.Where(k => frames.All(f => !f.Key.EndsWith(k, StringComparison.Ordinal)) && !_decoding.Contains(k) && _decoded[k] is not null).ToList())
        {
            _decoded.Remove(gone);
        }

        if (!frames.Select(f => (f.Key, f.Opacity, f.Corners)).SequenceEqual(Session.Pictures.Select(f => (f.Key, f.Opacity, f.Corners)), PictureComparer.Instance))
        {
            Session.Pictures = frames;
        }
    }

    private async Task DecodeAsync(string hash, ReadOnlyMemory<byte> content, int width, int height, int orientation)
    {
        var pixels = await Task.Run(() => AvaloniaPictures.Decode(content, width, height, orientation));
        _decoding.Remove(hash);
        _decoded[hash] = pixels;
        Update();
    }

    /// <summary>What the status line says of the pictures: the scaling's next step, and a picture that couldn't be decoded
    /// (so isn't drawn), never quietly missing.</summary>
    private void PictureStatus(List<string> parts)
    {
        if (ScalingPicture() is not null && ScalingWords() is { } words)
        {
            parts.Insert(0, words);
        }

        foreach (var (node, picture) in ReferenceImages.Shown(_store.State))
        {
            if (_decoded.TryGetValue(picture.Hash, out var pixels) && pixels is null)
            {
                parts.Insert(0, $"{picture.Name} ({Telling.Name(_store.State.Graph, node)}) couldn't be decoded, so it isn't drawn: save it again as PNG or JPEG (swarf.image-not-decoded)");
            }
        }
    }

    private sealed class PictureComparer : IEqualityComparer<(string Key, float Opacity, IReadOnlyList<Vector3> Corners)>
    {
        public static PictureComparer Instance { get; } = new();

        public bool Equals((string Key, float Opacity, IReadOnlyList<Vector3> Corners) x, (string Key, float Opacity, IReadOnlyList<Vector3> Corners) y) =>
            x.Key == y.Key && x.Opacity.Equals(y.Opacity) && x.Corners.SequenceEqual(y.Corners);

        public int GetHashCode((string Key, float Opacity, IReadOnlyList<Vector3> Corners) obj) => obj.Key.GetHashCode(StringComparison.Ordinal);
    }
}
