using System.Text.RegularExpressions;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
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

    // Kerf's names for a distance or a mesh, matched across lines (whatever the receiver, the options' name, or their
    // absence): its measurement class (a call, or brought in by a using static), a shape's Distance(…), a shape's or the
    // mesher's Mesh(…), the shorthands' Triangulate and Tessellate, and the drawing renderer's ToScene and Render, which
    // mesh inside. Vector2 and Vector3's own Distance are geometry of Swarf's floats, and a sketch's Distance(id, …) its
    // constraint, not a measurement, and BodyMeshes.Mesh and ViewCube.Mesh are Swarf's own (an export's body through
    // SolidMesh.Of, the viewer's cube): those are read past by the pattern itself.
    private static readonly (string Name, Regex Call)[] KerfCalls =
    [
        ("measurement", new Regex(@"\bMeasureOperations\s*\.\s*Distance\b|using\s+static\s+Kerf\.(Measurement|Meshing)\b")),
        ("distance", new Regex(@"(?<!Vector[23])\.\s*Distance\s*\((?!\s*(id|c\.Id)\b)")),
        ("mesh", new Regex(@"(?<!\b(BodyMeshes|ViewCube))\.\s*Mesh\s*\(|\bMesher\s*\.\s*(Mesh|Triangulate)\b")),
        ("triangles", new Regex(@"\.\s*(Triangulate|TriangulateTree|Tessellate)\s*\(")),
        ("render", new Regex(@"\bToScene\s*\(|\bRenderer\s*\.\s*Render\s*\(")),
    ];

    // Where each is allowed, file by file, and why. Anything else fails the test.
    private static readonly Dictionary<(string File, string Name), string> Allowed = new()
    {
        [("Distances.cs", "distance")] = "the entry point for Swarf's checks outside a node",
        [("Checks.cs", "measurement")] = "Checks.Measured, a node's entry point that the exported code shares, and Checks.Hinted, named for the hint and the remembered point",
        [("Checks.cs", "distance")] = "Checks.Distance, the refusal of a point Kerf can't place, called by Checks.Measured only where Kerf's result failed",
        [("SolidMesh.cs", "mesh")] = "the entry point for every mesh an export writes or a check measures",
        [("SolidMesh.cs", "triangles")] = "SolidMesh.Triangulated, the entry point for triangles whose figures are read",
        [("SketchFaces.cs", "triangles")] = "exported code, a sketch's planar face's triangles for a point inside it, each confirmed by Good before it is used",
        [("SceneItem.cs", "triangles")] = "the view's display mesh: drawn, never measured",
        [("ModelView.cs", "triangles")] = "the view's display meshes: drawn, never measured",
        [("ModelView.Context.cs", "triangles")] = "the view's display mesh of another body: drawn, never measured",
        [("Pictures.cs", "mesh")] = "an assistant's picture: drawn, never measured",
        [("Pictures.cs", "render")] = "an assistant's picture: drawn, never measured",
    };

    [Fact]
    public void No_source_takes_a_distance_or_a_mesh_from_Kerf_but_through_its_entry_point()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "Kerf.Swarf.Core")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var problems = new List<string>();
        var seen = new HashSet<(string, string)>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var sep = Path.DirectorySeparatorChar;
            if (path.Contains($"{sep}obj{sep}", StringComparison.Ordinal) || path.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
            {
                continue;
            }

            var file = Path.GetFileName(path);
            // Comments and strings left out (a message may name a call), the rest read whole, so a call split over lines is
            // still one.
            var text = Regex.Replace(File.ReadAllText(path), @"//[^\r\n]*|""(?:[^""\\\r\n]|\\.)*""", " ");
            foreach (var (name, call) in KerfCalls)
            {
                foreach (Match m in call.Matches(text))
                {
                    if (Allowed.ContainsKey((file, name)))
                    {
                        seen.Add((file, name));
                        continue;
                    }

                    var line = text[..m.Index].Count(c => c == '\n') + 1;
                    problems.Add($"{file}:{line}: {name}: {m.Value}");
                }
            }
        }

        Assert.True(problems.Count == 0, "Kerf's distance or mesh taken outside its entry point:\n" + string.Join("\n", problems));
        // Every allowance is still needed, so the list can't keep a reason for a call that has gone.
        Assert.Equal(Allowed.Keys.Order().ToList(), seen.Order().ToList());
    }

    [Fact]
    public void The_net_catches_the_ways_round_it()
    {
        // The review's escapes: no DistanceOptions in the call, options named otherwise, a mesh with no options or the
        // mesher's, a using static, a call split over lines, and the renderer's meshing.
        string[] escapes =
        [
            "var d = a.Distance(b);", "var d = a.Distance(b, o, token);", "var m = s.Mesh();", "var m = s.Mesh(o);", "var m = Mesher.Mesh(s, o);",
            "using static Kerf.Measurement.MeasureOperations;", "var d = MeasureOperations\n    .Distance(a, b);", "var d = a\n    .Distance(\n b);",
            "var scene = part.ToScene();", "var image = Renderer.Render(scene, camera);", "var t = s.Triangulate();",
        ];
        foreach (var source in escapes)
        {
            Assert.True(KerfCalls.Any(c => c.Call.IsMatch(source)), source);
        }

        // And what is Swarf's own isn't caught.
        string[] own = ["Vector3.Distance(a, b)", "Vector2.Distance(p, q)", "s.Distance(id, r[0], r[1])", "made.Distance(c.Id, r[0], r[1], d)", "BodyMeshes.Mesh(body, called)", "ViewCube.Mesh()"];
        foreach (var source in own)
        {
            Assert.False(KerfCalls.Any(c => c.Call.IsMatch(source)), source);
        }
    }

    [Fact]
    public void Triangles_whose_figures_are_read_keep_Kerfs_warnings_as_the_nodes()
    {
        using (KerfSeam.Adding(Inexact(0.002)))
        {
            Warned.Begin();
            var mesh = SolidMesh.Triangulated(A.Shape);
            Assert.True(mesh.TriangleCount > 0);
            Assert.Contains(Warned.Said, w => w.Code == "geometry.conversion-inexact");
        }
    }

    [Fact]
    public async Task A_nodes_check_says_a_distances_warning_on_its_value_once()
    {
        // An M5 threaded hole 7 from a 20 mm plate's middle, so 3 from its side, checks its wall by Kerf's distance
        // (Checks.Near, through Checks.Measured), more than once. Forced, the distance's warning is said on the hole's
        // value, once.
        var plate = S.Node("part.box", ("length", S.Mm(20)), ("width", S.Mm(20)), ("height", S.Mm(5)));
        var hole = S.Node("op.hole", ("at", S.Vector(7, 0, 5)), ("target", S.Ref(plate)), ("kind", S.Choice("threaded")), ("thread", S.Choice("M5")));
        var graph = S.Linked(plate, hole) with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };
        // The same warning said already on this thread, as by an exported Build before: it must still reach the node (the
        // full run once kept it off, as KeepOnce took what Said held for the node's too).
        Warned.Begin();
        Warned.KeepOnce([Inexact(0.002)]);
        using (KerfSeam.Adding(Inexact(0.002)))
        {
            var results = await new Kerf.Swarf.Core.Evaluation.Evaluator().Evaluate(graph, Token);
            var made = Assert.IsType<PartValue>(results[hole.Id]);
            var said = Assert.Single(made.Warnings, w => w.Code == "geometry.conversion-inexact");
            Assert.StartsWith("Kerf kept an approximation in the hole", said.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_distance_with_an_approximation_kept_past_its_tolerance_is_unproved_and_said()
    {
        using (KerfSeam.Adding(Inexact(0.001)))
        {
            var taken = Distances.Between(A.Shape, B.Shape, cancellationToken: Token);
            var apart = Assert.NotNull(taken.Apart);
            // Never read as proved, so never a quiet clear; and as Kerf's `largest` isn't a bound in millimetres on how far
            // the shapes moved, nothing is proved of the least: they may even meet.
            Assert.False(apart.Proved);
            Assert.Equal(0, apart.Least);
            Assert.Equal("they may even touch or overlap", apart.Lowest);
            var said = Assert.Single(taken.Said);
            Assert.Equal("Kerf kept an approximation in the measurement further from the true shape than its tolerance of 0.0000001: Kerf's approximation was off by up to 0.001 " +
                         "(by its own measure, which may not be in millimetres), and there is no exact form for it.", said.Message);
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
        Assert.Equal(0, apart.Least);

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
            Assert.StartsWith("Kerf kept an approximation in the mesh of lid further from the true shape than its tolerance of 0.0000001: Kerf's approximation was off by up to 0.002 ",
                              said[0].Message, StringComparison.Ordinal);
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
