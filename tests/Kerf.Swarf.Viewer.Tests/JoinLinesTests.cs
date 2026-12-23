using System.Numerics;
using Kerf.Modeling;
using Kerf.Swarf.Scene;
using Xunit;

namespace Kerf.Swarf.Viewer.Tests;

/// <summary>A loft's joins drawn in the view (step 12d of docs/kerf-features.md): through the model, under what is picked.</summary>
public sealed class JoinLinesTests
{
    private static readonly Vector3 Violet = new(0.52f, 0.22f, 0.78f);

    private readonly RecordingGl _gl = new();
    private readonly ViewerSession _session;

    public JoinLinesTests()
    {
        _session = new ViewerSession(labels: null, time: new ManualTime());
        _session.Resize(800, 600, 1);
        _session.GlReady(_gl);
        _session.Scene = new SceneModel([SceneItem.FromShape("box", new Box(30, 20, 10))]);
    }

    private static JoinLines Joins() => new(Violet, [new MeasureLine(new Vector3(15, 10, -5), new Vector3(15, 10, 5))], [new Vector3(15, 10, -5), new Vector3(15, 10, 5)]);

    [Fact]
    public void They_are_drawn_through_the_model_with_a_halo_and_dots_under_what_is_picked()
    {
        _session.Joins = Joins();
        _session.Highlighted = new HashSet<ElementRef> { new("box", ElementKind.Edge, 0) };
        _gl.Draws.Clear();
        _gl.DrawUniforms.Clear();
        _session.Render();

        var thick = _gl.DrawUniforms.Select((u, i) => (Width: u.TryGetValue("width", out var w) ? w : 0, At: i)).ToList();
        var halo = Assert.Single(thick, t => t.Width == 5);
        var line = Assert.Single(thick, t => t.Width == JoinLines.Width);
        Assert.Equal(halo.At + 1, line.At);
        Assert.All(new[] { halo.At, line.At, line.At + 1 }, i => Assert.False(_gl.Draws[i].DepthTest || _gl.Draws[i].DepthWrite));
        Assert.StartsWith("DrawArrays 0", _gl.Draws[line.At + 1].Call, StringComparison.Ordinal); // its dots
        Assert.Contains(thick, t => t.Width == 3 && t.At > line.At + 1); // the picked edge, over them
    }

    [Fact]
    public void They_go_when_the_host_takes_them_away()
    {
        _session.Joins = Joins();
        _session.Render();
        _session.Joins = null;
        _gl.Draws.Clear();
        _gl.DrawUniforms.Clear();
        _session.Render();
        Assert.DoesNotContain(_gl.DrawUniforms, u => u.TryGetValue("width", out var w) && w == JoinLines.Width);
    }
}
