using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// The assistants' "Result" reads a solid's volume as every place does (Volumes): finer where Kerf's usual measure can be
/// quietly off, as on a bowl turned from a spline and shelled outside (Kerf 0.10.0-offline.13, the review of K-34).
/// </summary>
public sealed class ShownVolumeToolTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Node Op(string id, string name, params (string, Argument)[] args) => Node.Create(id, Registry.Default.Find(id)!.Version, args).WithName(name);

    [Fact]
    public async Task Describe_gives_a_shelled_bowls_volume_measured_finely_and_a_plain_solids_as_Kerf_measures_it()
    {
        var sketch = SketchNodes.Create("""
            spline side (20, 0) (35, 10) (30, 40) (40, 60)
            line rim (40, 60) (0, 60)
            line axis (0, 60) (0, 0)
            line floor (0, 0) (20, 0)
            coincident side.end rim.start
            coincident rim.end axis.start
            coincident axis.end floor.start
            coincident floor.end side.start
            fix side
            fix axis
            """).WithName("outline");
        var turned = Op("op.revolve", "bowl", ("sketch", new NodeReference(sketch.Id)));
        var top = new Selector(Selects.Faces, new NodeReference(turned.Id), SelectorSteps.Parse(".GroupBy(Axis.Y).Last()"), null);
        var shell = Op("op.shell", "cup", ("openings", top), ("thickness", new Literal(new NumberValue(0.5, Dimension.Length))), ("side", new Literal(new ChoiceValue("outside"))));
        var plate = Op("part.box", "plate", ("length", new Literal(new NumberValue(40, Dimension.Length))), ("width", new Literal(new NumberValue(30, Dimension.Length))),
                       ("height", new Literal(new NumberValue(10, Dimension.Length))));
        var w = new FileWorkspace(Graph.Of(sketch, turned, shell, plate));
        var tools = new AssistantTools(w);

        var described = await tools.Describe("cup", Token);
        var cup = Assert.IsType<PartValue>(w.ResultOf(shell.Id)).Part;
        var finer = Kerf.Measurement.MeasureOperations.IntegrateVolume((Kerf.Topology.Shape)cup, new Kerf.Measurement.MassOptions { Tolerance = 1e-10 }).Value;
        var settings = w.State.Graph.Settings;
        Assert.Contains($"Result: a solid, volume {settings.Volume(finer)}, area", described, StringComparison.Ordinal);
        // Kerf's usual figure, 0.15% low here until Kerf 0.12 (which made Volume right on such parts, its changes 3.2), is
        // never what it says where the two differ at the places said.
        if (settings.Volume(cup.Volume) != settings.Volume(finer))
        {
            Assert.DoesNotContain(settings.Volume(cup.Volume), described, StringComparison.Ordinal);
        }

        // A box has no offset face: Kerf's usual figure, as it was.
        Assert.Contains($"Result: a solid, volume {settings.Volume(12000)}, area", await tools.Describe("plate", Token), StringComparison.Ordinal);
    }
}
