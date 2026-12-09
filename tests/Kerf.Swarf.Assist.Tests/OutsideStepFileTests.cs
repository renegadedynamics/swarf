using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Cli;
using Kerf.Topology;
using Xunit;

namespace Kerf.Swarf.Assist.Tests;

/// <summary>
/// NIST's CTC-02 through the command line, as a maker would bring it in: opt-in, as NIST's files aren't kept in Swarf's
/// repository. Set SWARF_NIST_STEP to a folder holding <c>nist_ctc_02_asme1_rc.stp</c> (AP203, geometry only) and
/// <c>nist_ctc_02_asme1_ap203.stp</c> (AP203 with PMI), from NIST's PMI STEP files, anywhere beneath it.
/// <list type="bullet">
/// <item>The first's volume Kerf confirms at every precision from 1e-6 to 1e-10, and Swarf shows Kerf's usual figure,
/// 47,100,608.3925 mm³; but Kerf can't confirm its centre or inertia (1e-9), which a
/// body's fingerprint read: Check fit and the print checks died on it. Its volume is shown, confirmed, as it should be.</item>
/// <item>The second's volume and area Kerf confirms only to 1e-5 (face 369), and Swarf refused the whole file as one that
/// "couldn't be read". It is imported, its volume and area shown unconfirmed, with Kerf's words.</item>
/// </list>
/// The same is made to happen on a box by Kerf's own switch in <c>UnconfirmedFigureTests</c> and <c>BodyPrintTests</c>.
/// </summary>
public sealed class OutsideStepFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("swarf-nist-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Nist(string name)
    {
        var folder = Environment.GetEnvironmentVariable("SWARF_NIST_STEP");
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            Assert.Skip("Set SWARF_NIST_STEP to a folder holding NIST's PMI STEP files to read CTC-02 for real.");
        }

        return Directory.EnumerateFiles(folder, name, SearchOption.AllDirectories).FirstOrDefault()
               ?? throw new FileNotFoundException($"{name} isn't under SWARF_NIST_STEP ({folder}).");
    }

    private async Task<string> Imported(string name)
    {
        var copy = Path.Combine(_folder, name);
        File.Copy(Nist(name), copy);
        var graph = Path.Combine(_folder, Path.ChangeExtension(name, ".swarf"));
        var data = Path.Combine(_folder, "data");
        await Program.Run(["new", graph], data);
        var said = await Program.Run(["import", graph, copy, "--embed", "no"], data);
        Assert.Contains($"Imported {name}", said, StringComparison.Ordinal);
        return graph;
    }

    [Fact]
    public async Task CTC_02_geometry_only_shows_its_confirmed_volume_and_its_bodies_can_be_checked()
    {
        var graph = await Imported("nist_ctc_02_asme1_rc.stp");
        var data = Path.Combine(_folder, "data");
        var check = await Program.Run(["check", graph], data);
        Assert.Contains("solid, 47100608.3925 mm³, from", check, StringComparison.Ordinal);
        Assert.DoesNotContain("unconfirmed", check, StringComparison.Ordinal);

        var fit = await Program.Run(["fit-check", graph], data);
        Assert.Contains("Found: one body, so nothing to check between.", fit, StringComparison.Ordinal);
        var print = await Program.Run(["print-check", graph], data);
        Assert.Contains("swarf.print-too-big", print, StringComparison.Ordinal);
    }

    [Fact]
    public void CTC_02_with_PMI_among_other_bodies_is_unconfirmed_alone_and_theirs_bit_for_bit()
    {
        // A compound of the one solid Kerf can't confirm and two it can: the sum Kerf's own, each box's figure exactly its
        // usual one, the solid's at 1e-5, and one doubt, the solid's.
        var read = Importers.ImportStep(Nist("nist_ctc_02_asme1_ap203.stp"), cancellationToken: TestContext.Current.CancellationToken);
        var solid = ((Shape)read.Value.Shape).AllSolids().Single();
        var a = (Shape)new Box(10, 10, 10).Translated(new Vector3D(1000, 0, 0)).Shape;
        var b = (Shape)new Box(1, 2, 3).Translated(new Vector3D(-1000, 0, 0)).Shape;
        var figure = Core.Operations.Volumes.Of(new Part([a, (Shape)solid, b]));

        Assert.False(figure.Confirmed);
        var doubt = Assert.Single(figure.Warnings, Core.Operations.Volumes.IsDoubt);
        Assert.True(doubt.TryGetValue("confirmed", out var confirmed));
        Assert.Equal(1e-5, confirmed);
        Assert.Equal(a.Volume + 47101330.5077 + b.Volume, figure.Value, 1e-3);
    }

    [Fact]
    public async Task CTC_02_with_PMI_is_imported_its_volume_and_area_said_unconfirmed_in_Kerfs_words()
    {
        var graph = await Imported("nist_ctc_02_asme1_ap203.stp");
        var data = Path.Combine(_folder, "data");
        var check = await Program.Run(["check", graph], data);
        Assert.Contains("solid, 47101330.5077 mm³ (unconfirmed), from", check, StringComparison.Ordinal);
        Assert.Contains("Kerf couldn't confirm this volume to 1 part in 1,000,000, so it is shown unconfirmed: Kerf confirms it only to 1 part in 100,000. (measurement.unconfirmed)",
                        check, StringComparison.Ordinal);
        Assert.Contains("face 369 (a BSplineSurface)", check, StringComparison.Ordinal);

        var described = await Program.Run(["describe", graph, "1"], data);
        Assert.Contains("mm³ (unconfirmed), area ", described, StringComparison.Ordinal);
        Assert.Contains("mm² (unconfirmed),", described, StringComparison.Ordinal);
        Assert.Contains("Kerf couldn't confirm this area to 1 part in 1,000,000", described, StringComparison.Ordinal);
    }
}
