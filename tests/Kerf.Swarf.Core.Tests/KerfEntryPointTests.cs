using System.Text.RegularExpressions;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Every Kerf distance and mesh Swarf takes goes through one entry point that gives the value with all its warnings, each
/// said (<see cref="Distances.Between"/>, <see cref="Checks.Measured(Kerf.Topology.Shape, Kerf.Topology.Shape)"/> for a
/// node's own checks, <see cref="SolidMesh.Of"/>), so no path decides for itself which to keep. Kerf 0.10.0-offline.8 can
/// give <c>geometry.conversion-inexact</c> on any watched result, its distance and its mesher among them, and no ordinary
/// case meets it, so each path is shown saying it through <see cref="KerfSeam"/>.
/// </summary>
public sealed class KerfEntryPointTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Diagnostic Inexact(double? largest = 0.001) =>
        largest is { } l
            ? Diagnostic.Warning(Kerf.Geometry.GeometryOperations.ConversionInexact, "Kerf's words: kept past it.").WithValue("largest", l).WithValue("tolerance", 1e-7)
            : Diagnostic.Warning(Kerf.Geometry.GeometryOperations.ConversionInexact, "Kerf's words: unconfirmed.").WithValue("tolerance", 1e-7);

    private static readonly Part A = new Box(10, 10, 10);

    private static readonly Part B = new Box(10, 10, 10).Translate(new Vector3D(10.2, 0, 0));

    [Fact]
    public void No_source_takes_a_distance_or_a_mesh_from_Kerf_but_through_its_entry_point()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "Kerf.Swarf.Core")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        // Kerf's distance as a result (the measurement or a shape's, with options) and Kerf's mesh of a shape, each allowed
        // only in its entry point, with why.
        var calls = new (Regex Call, string[] Allowed)[]
        {
            (new Regex(@"MeasureOperations\.Distance\(|\.Distance\([^;]*\bDistanceOptions\b"), ["Distances.cs", "Checks.cs"]), // Checks: Measured and Hinted, the exported code's
            (new Regex(@"\.Mesh\([^;]*\b(options|MeshOptions)\b"), ["SolidMesh.cs"]),
        };
        var problems = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var sep = Path.DirectorySeparatorChar;
            if (path.Contains($"{sep}obj{sep}", StringComparison.Ordinal) || path.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
            {
                continue;
            }

            var file = Path.GetFileName(path);
            var text = Regex.Replace(File.ReadAllText(path), @"^\s*//.*$", "", RegexOptions.Multiline);
            foreach (var (call, allowed) in calls)
            {
                if (!allowed.Contains(file, StringComparer.Ordinal) && call.Match(text) is { Success: true } m)
                {
                    problems.Add($"{file}: {m.Value}");
                }
            }
        }

        Assert.True(problems.Count == 0, "Kerf's distance or mesh taken outside its entry point:\n" + string.Join("\n", problems));
    }

    [Fact]
    public void A_distance_with_an_approximation_kept_past_its_tolerance_is_unproved_and_said()
    {
        using (KerfSeam.Adding(Inexact(0.001)))
        {
            var taken = Distances.Between(A.Shape, B.Shape, cancellationToken: Token);
            var apart = Assert.NotNull(taken.Apart);
            Assert.False(apart.Proved); // never read as proved, so never a quiet clear
            Assert.Equal(0.2 - 1e-7 - 0.001, apart.Least, 9);
            var said = Assert.Single(taken.Said);
            Assert.Equal("Kerf kept an approximation in the measurement further from the true shape than its tolerance: up to 0.001 mm off, against 0.0000001 mm, " +
                         "as there is no exact form for it.", said.Message);
            Assert.Equal("Kerf's words: kept past it.", said.Detail);
        }

        using (KerfSeam.Adding(Inexact(null)))
        {
            var apart = Assert.NotNull(Distances.Between(A.Shape, B.Shape, cancellationToken: Token).Apart);
            Assert.False(apart.Proved);
            Assert.Equal(0, apart.Least); // no bound: nothing proved but nought
        }

        // Outside the seam's scope, nothing is added.
        Assert.Empty(Distances.Between(A.Shape, B.Shape, cancellationToken: Token).Said);
    }

    [Fact]
    public void Checks_proof_of_a_distance_Kerf_warned_inexact_is_unproved_and_a_nodes_check_keeps_the_warning_once()
    {
        var real = Kerf.Measurement.MeasureOperations.Distance(A.Shape, B.Shape, cancellationToken: Token);
        var warned = Result<Kerf.Measurement.DistanceResult>.Success(real.Value, [Inexact(0.0005)]);
        var apart = Assert.NotNull(Checks.Proof(warned));
        Assert.False(apart.Proved);
        Assert.Equal(0.2 - 1e-7 - 0.0005, apart.Least, 9);

        // The exported code's Warned.Said gives each distance warning once, however often a check measures.
        Warned.Begin();
        Warned.KeepOnce(warned.Diagnostics);
        Warned.KeepOnce(warned.Diagnostics);
        Assert.Single(Warned.Said);
    }

    [Fact]
    public void Every_warning_on_a_mesh_is_said_never_dropped_and_none_given_anothers_words()
    {
        var points = Diagnostic.Warning(Kerf.Meshing.Mesher.PointsUnshared, "Kerf's words: unshared.");
        var holes = Diagnostic.Warning(Kerf.Meshing.Mesher.FacesNotMeshed, "Kerf's words: not meshed.");
        using (KerfSeam.Adding(Inexact(0.002), points, holes))
        {
            var taken = SolidMesh.Of(A.Shape, new Kerf.Meshing.MeshOptions { LinearDeflection = 0.01, Relative = false }, cancellationToken: Token);
            Assert.Equal(3, taken.Warnings.Count);
            var said = taken.Said("lid", "0.01 mm");
            Assert.Equal(["geometry.conversion-inexact", "swarf.mesh-points-unshared", "swarf.mesh-faces-left-out"], said.Select(n => n.Code));
            Assert.StartsWith("Kerf kept an approximation in the mesh of lid further from the true shape than its tolerance: up to 0.002 mm off", said[0].Message, StringComparison.Ordinal);
            Assert.Equal(["Kerf's words: kept past it.", "Kerf's words: unshared.", "Kerf's words: not meshed."], said.Select(n => n.Detail));
        }
    }

    [Fact]
    public void An_exports_mesh_and_its_bodies_meeting_say_Kerfs_warnings()
    {
        // An STL of two cubes touching face to face, one moved 3 along Y and Z so their meshes share no point: each body's
        // mesh, and the distance that finds they meet, both through their entry points, so the warning given to both is
        // said (each mesh's, and the measurement's once).
        var touching = new Part([A.Shape, new Box(10, 10, 10).Translate(new Vector3D(10, 3, 3)).Shape]);
        var target = new ExportTarget(new("n"), "The cubes", touching, [new("a", touching.Solids()[0]), new("b", touching.Solids()[1])]);
        using (KerfSeam.Adding(Inexact(0.002)))
        {
            var file = ShapeExport.Write(target, ShapeFormat.Stl, ExportSettings.Default, cancellationToken: Token);
            Assert.Equal(2, file.Warnings.Count(w => w.Message.StartsWith("Kerf kept an approximation in the mesh of ", StringComparison.Ordinal)));
            Assert.Single(file.Warnings, w => w.Message.StartsWith("Kerf kept an approximation in the measurement ", StringComparison.Ordinal));
            Assert.Contains(file.Warnings, w => w.Code == "swarf.export-stl-bodies-meet");
        }
    }
}
