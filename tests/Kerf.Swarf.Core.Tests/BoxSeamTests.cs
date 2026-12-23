using System.Text.RegularExpressions;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Every box Swarf reads from Kerf goes through the box seam (<see cref="Values.Boxes"/>, C32), which gives it bounded or
/// unknown, never Kerf's whole space (±1e100) as a figure: a source test, as <see cref="KerfEntryPointTests"/> is, so a
/// new reader can't take a box past it. Kerf reads a box itself where it meshes or draws with its own defaults
/// (<c>MeshTolerances.For</c>, the renderer's <c>DefaultMeshOptions</c>, a <c>Triangulate()</c> given no tolerances), so
/// those are reads too.
/// </summary>
public sealed class BoxSeamTests
{
    private static readonly (string Name, Regex Read)[] Reads =
    [
        ("bounds", new Regex(@"\.\s*(Bounds|OptimalBounds)\s*\(")),
        // The kernel's own: its box as a result (from Kerf 0.10.0-offline.19), and its box of any shape, Kerf.Modeling's
        // Operations.BoundingBox (a solid of the box) among them.
        // Kerf 0.11.0 (R1, V12) names them CheckedBounds and MeshOptions.For: both names read, so neither hides a read.
        ("checked", new Regex(@"\bChecked(BoundingBox|Bounds)\s*\(")),
        ("kernel", new Regex(@"(?<!\bGeometry)\.\s*BoundingBox\s*\(")),
        ("tolerances", new Regex(@"\b(MeshTolerances|MeshOptions)\s*\.\s*For\s*\(")),
        ("picture", new Regex(@"\bDefaultMeshOptions\s*\(")),
        ("defaults", new Regex(@"\.\s*Triangulate\s*\(\s*\)")),
    ];

    // Where each is allowed, file by file, how many times, and why: a new read in an allowed file changes the count, and fails
    // the test as one anywhere else does.
    private static readonly Dictionary<(string File, string Name), (int Count, string Why)> Allowed = new()
    {
        [("Boxes.cs", "checked")] = (1, "the seam itself: a shape's box as Kerf's result, which says where it fell back, for a shape's box and its edges' for a viewing fineness where the shape's is unknown"),
        [("Boxes.cs", "picture")] = (1, "the seam's picture options, Kerf's own where the shape's loose box is known"),
        [("ThickenedFaces.cs", "defaults")] = (1, "exported code, a thickened face's triangles to see whether it runs into itself: asked only where the seam knows the shape's box, else it is said not to be known"),
        [("SketchFaces.cs", "defaults")] = (1, "exported code, a sketch's flat face's triangles for a point inside it: a flat face Kerf always bounds, and the seam's mesh isn't in the exported code"),
    };

    [Fact]
    public void No_source_reads_a_box_from_Kerf_but_through_the_seam()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "Kerf.Swarf.Core")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var problems = new List<string>();
        var seen = new Dictionary<(string, string), int>();
        var sep = Path.DirectorySeparatorChar;
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (path.Contains($"{sep}obj{sep}", StringComparison.Ordinal) || path.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
            {
                continue;
            }

            var file = Path.GetFileName(path);
            // Comments and strings' words left out, as KerfEntryPointTests reads code: a message may name a call.
            var text = KerfEntryPointTests.Code(File.ReadAllText(path));
            foreach (var (name, read) in Reads)
            {
                foreach (Match m in read.Matches(text))
                {
                    if (Allowed.ContainsKey((file, name)))
                    {
                        seen[(file, name)] = seen.GetValueOrDefault((file, name)) + 1;
                        continue;
                    }

                    problems.Add($"{file}:{text[..m.Index].Count(c => c == '\n') + 1}: {name}: {m.Value}");
                }
            }
        }

        Assert.True(problems.Count == 0, "A box read from Kerf outside the box seam (Boxes, C32):\n" + string.Join("\n", problems));
        // Every allowance is still needed, and holds as many reads as it says.
        Assert.Equal(Allowed.OrderBy(a => a.Key).Select(a => $"{a.Key.File} {a.Key.Name}: {a.Value.Count}"),
                     seen.OrderBy(a => a.Key).Select(a => $"{a.Key.Item1} {a.Key.Item2}: {a.Value}"));
    }
}
