using Kerf.Meshing;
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
            ? Diagnostic.Warning(Kerf.Geometry.GeometryDiagnostics.ConversionInexact, "Kerf's words: kept past it.").WithValue("largest", l).WithValue("tolerance", 1e-7)
            : Diagnostic.Warning(Kerf.Geometry.GeometryDiagnostics.ConversionInexact, "Kerf's words: unconfirmed.").WithValue("tolerance", 1e-7);

    private static readonly Part A = new Box(10, 10, 10);

    private static readonly Part B = new Box(10, 10, 10).Translated(new Vector3D(10.2, 0, 0));

    // Kerf's names for a distance, a mesh or a Boolean, matched across lines (whatever the receiver, the options' name, or
    // their absence): its measurement class (a call, or brought in by a using static), a shape's Distance(…), a shape's or
    // the mesher's Mesh(…), the shorthands' Triangulate and Tessellate, the drawing renderer's ToScene and Render, which mesh
    // inside, and the Booleans' class. Vector2 and Vector3's own Distance are geometry of Swarf's floats, and a sketch's
    // Distance(id, …) its constraint, not a measurement, and BodyMeshes.Mesh and ViewCube.Mesh are Swarf's own (an export's
    // body through SolidMesh.Of, the viewer's cube): those are read past by the pattern itself.
    private static readonly (string Name, Regex Call)[] KerfCalls =
    [
        ("measurement", new Regex(@"\bMeasureOperations\s*\.\s*Distance\b|using\s+static\s+Kerf\.(Measurement|Meshing)\b")),
        ("distance", new Regex(@"(?<!Vector[23])\.\s*Distance\s*\((?!\s*(id|c\.Id)\b)")),
        ("mesh", new Regex(@"(?<!\b(BodyMeshes|ViewCube))\.\s*Mesh\s*\(|\bMesher\s*\.\s*(Mesh|Triangulate)\b")),
        ("triangles", new Regex(@"\.\s*(Triangulate|TriangulateTree|Tessellate)\s*\(")),
        ("render", new Regex(@"\bToScene\s*\(|\bRenderer\s*\.\s*Render\s*\(")),
        ("boolean", new Regex(@"\bBooleanOperations\s*\.|using\s+static\s+Kerf\.Booleans\b")),
    ];

    // A Boolean by a shape's or a part's own name for it (Kerf's Common, Cut, Fuse and Section of a shape, Kerf.Modeling's
    // Common and Subtract of a part), by Kerf.Modeling's operations (Split, Intersect, the holes' cuts, a shell's CutSheet),
    // outside the code that runs as a node's work: there no node keeps its warnings, so every one must go through the entry
    // point or be counted here. A join (Add) can't be told by its name from a list's, so is read by type instead (NodeJoinsTests). The view's own
    // section (Model.Section) and the entry point itself (Intersections.Common) are Swarf's.
    private static readonly Regex OutsideBoolean =
        new(@"(?<!\b(Model|Intersections))\.\s*(Common|Cut|Fuse|Section|Subtract)\s*\(|\bOperations\s*\.\s*(Split|Intersect)\s*\(|\b(CutHole|CutCounterBoreHole|CutCounterSinkHole|CutSheet)\s*\(");

    // Kerf.Modeling's operations called bare, in a file that brings them in by a using static: a Split, Intersect or Section
    // not after a dot (a method of a value's own, such as a string's Split, is).
    private static readonly Regex UsingOperations = new(@"using\s+static\s+Kerf\.Modeling\.Operations\s*;");

    private static readonly Regex BareBoolean = new(@"(?<!\.\s*)\b(Split|Intersect|Section)\s*\(");

    // A Boolean by a shape's or a part's name inside a node's work: its result must be the node's value or go through what
    // keeps its warnings for the node, the call's whole receiver the first argument of Warned.Kept (a result the node goes
    // on with), Checks.Ask (one it only asks a question of) or Results.From (the node's value); any other is counted below.
    private static readonly Regex NodeBoolean = new(@"(?<!\b(Model|Intersections|BooleanOperations))\.\s*(Common|Cut|Fuse|Section|Subtract)\s*\(");

    // Kerf.Modeling's operations that are Booleans (Split and Intersect by the class, the holes' cuts and a shell's however
    // called) inside a node's work: kept as a shape's Boolean is (S-21's review: only the shape's names were read there).
    private static readonly Regex NodeOperation = new(@"\bOperations\s*\.\s*(Split|Intersect)\s*\(|\b(CutHole|CutCounterBoreHole|CutCounterSinkHole|CutSheet)\s*\(");

    // A call of Kerf's Booleans' class, with the dot before the operation's name.
    private static readonly Regex ClassCall = new(@"\bBooleanOperations\s*(?<dot>\.)\s*\w+\s*\(");

    private static readonly Regex Keeping = new(@"(\bWarned\s*\.\s*(Kept|Value)|\bChecks\s*\.\s*Ask|(?<![\w.])Ask|\bResults\s*\.\s*From)\s*\(\s*$");

    // The folders of Swarf's core whose code runs as a node's work, whose Booleans keep their warnings for the node.
    private static readonly string[] NodeFolders = ["Operations", "Sketching", "Evaluation", "Selection"];

    // Where each is allowed, file by file, how many times, and why: a new call in an allowed file changes the count, and
    // fails the test as a call anywhere else does.
    private static readonly Dictionary<(string File, string Name), (int Count, string Why)> Allowed = new()
    {
        [("Distances.cs", "distance")] = (1, "the entry point for Swarf's checks outside a node"),
        [("Checks.cs", "measurement")] = (2, "Checks.Measured, a node's entry point that the exported code shares, and Checks.Hinted, named for the hint and the remembered point"),
        [("Checks.cs", "distance")] = (2, "the two calls of the measurement class above, which the shape's pattern reads too"),
        [("SpaceCurves.cs", "measurement")] = (1, "OffFace, how far a place Kerf found on a curve and a face is off the face: kept by Warned.Kept, so that Kerf's doubt of the distance itself is the node's warning, where Checks.Measured would leave it to this check to say"),
        [("SpaceCurves.cs", "distance")] = (1, "the same call, which the shape's pattern reads too"),
        [("SolidMesh.cs", "mesh")] = (1, "the entry point for every mesh an export writes or a check measures"),
        [("Boxes.cs", "triangles")] = (1, "Boxes.Triangulated, the box seam's mesh at a shape's viewing fineness (C32), behind SolidMesh.Triangulated, the entry point for triangles whose figures are read, and the view's dragged sketch"),
        [("SketchFaces.cs", "triangles")] = (1, "exported code, a sketch's planar face's triangles for a point inside it, each confirmed by Good before it is used"),
        [("ThickenedFaces.cs", "triangles")] = (2, "exported code, a curved face's triangles and its thickness's, for whether it hangs over itself and runs into itself: a warning only, never a figure; and a solid's whose faces were moved, coarse or finer, for whether they cross (FaceMoves)"),
        [("Clashes.cs", "boolean")] = (1, "exported code, what two parts of an assembly share: its warnings kept by Warned.KeepOnce, and one that leaves it in doubt says the pair isn't known (Checks.Doubts)"),
        [("Clashes.cs", "mesh")] = (2, "exported code, a solid's triangles to compare with a mesh's, kept by Warned.Value: at Check fit's tolerance, whose own go through SolidMesh.Of; and finer ones (Finer), used only where Kerf warns of nothing in them but their distance, which is measured"),
        [("Clashes.cs", "triangles")] = (1, "exported code, a mesh's own triangles read back from Kerf's face of them, its warnings kept by Warned.KeepOnce"),
        [("SceneItem.cs", "triangles")] = (1, "the view's display mesh: drawn, never measured"),
        [("ModelView.cs", "triangles")] = (1, "the view's display meshes, every body's through MeshOf, at ViewTolerances' fineness: drawn, never measured"),
        [("Pictures.cs", "mesh")] = (1, "an assistant's picture: drawn, never measured"),
        [("Pictures.cs", "render")] = (1, "an assistant's picture: drawn, never measured"),
        [("Intersections.cs", "boolean")] = (1, "the entry point for Swarf's intersections outside a node: Kerf's code for an empty result (its call, Common until Kerf 0.11.0, is Intersect, which this can't tell from LINQ's)"),
        [("FaceRules.cs", "unkept")] = (2, "Split by a plane and along faces, the node's value either way, its warnings kept by hand (Warned.Keep), but modeling.not-split where Swarf says its own"),
        [("BuiltIn.Merged.cs", "unkept")] = (1, "Apply, the Join or Cut node's own Boolean of one tool, whose one caller keeps it (Warned.Kept); the Intersect node's, Common until Kerf 0.11.0, is Intersect, unread here"),
    };

    [Fact]
    public void No_source_takes_a_distance_a_mesh_or_a_Boolean_from_Kerf_but_through_its_entry_point()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src", "Kerf.Swarf.Core")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var problems = new List<string>();
        var seen = new Dictionary<(string, string), int>();
        var core = Path.Combine(root.FullName, "src", "Kerf.Swarf.Core") + Path.DirectorySeparatorChar;
        var nodes = NodeFolders.Select(f => core + f + Path.DirectorySeparatorChar).ToList();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var sep = Path.DirectorySeparatorChar;
            if (path.Contains($"{sep}obj{sep}", StringComparison.Ordinal) || path.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
            {
                continue;
            }

            var file = Path.GetFileName(path);
            // Comments and the words of strings and characters left out (a message may name a call), an interpolated
            // string's holes kept (they are code), the rest read whole, so a call split over lines is still one.
            var text = Code(File.ReadAllText(path));
            var calls = KerfCalls.AsEnumerable();
            var full = Path.GetFullPath(path);
            var inNode = nodes.Any(n => full.StartsWith(n, StringComparison.Ordinal));
            calls = inNode ? calls.Append(("unkept", NodeBoolean)).Append(("unkept", NodeOperation)) : calls.Append(("boolean", OutsideBoolean));
            if (UsingOperations.IsMatch(text))
            {
                // Called bare: in a node, kept or counted as any Boolean there is.
                calls = calls.Append((inNode ? "unkept" : "operations", BareBoolean));
            }

            foreach (var (name, call) in calls)
            {
                foreach (Match m in call.Matches(text))
                {
                    // In a node, a Boolean whose result goes straight to what keeps its warnings is kept: read back from the dot
                    // before its name, or where it is called bare, from its name.
                    if (name == "unkept" && Kept(text, Anchor(m)))
                    {
                        continue;
                    }

                    // In a node, Kerf's Booleans by their class (from Kerf 0.11.0 the only Booleans of a kernel shape, its
                    // shapes' own gone) are kept as a shape's are: the call's result the first argument of what keeps its
                    // warnings for the node.
                    if (name == "boolean" && inNode && ClassCall.Match(text, m.Index) is { Success: true } byClass && byClass.Index == m.Index
                        && Kept(text, byClass.Groups["dot"].Index))
                    {
                        continue;
                    }

                    if (Allowed.ContainsKey((file, name)))
                    {
                        seen[(file, name)] = seen.GetValueOrDefault((file, name)) + 1;
                        continue;
                    }

                    var line = text[..m.Index].Count(c => c == '\n') + 1;
                    problems.Add($"{file}:{line}: {name}: {m.Value}");
                }
            }
        }

        Assert.True(problems.Count == 0, "Kerf's distance, mesh or Boolean taken outside its entry point:\n" + string.Join("\n", problems));
        // Every allowance is still needed, and holds as many calls as it says: a call added to an allowed file, or one gone
        // from it, fails here, so the list can neither hide a new call nor keep a reason for one that has gone.
        var allowed = Allowed.OrderBy(a => a.Key).Select(a => $"{a.Key.File} {a.Key.Name}: {a.Value.Count}").ToList();
        var found = seen.OrderBy(a => a.Key).Select(a => $"{a.Key.Item1} {a.Key.Item2}: {a.Value}").ToList();
        Assert.True(allowed.SequenceEqual(found), "The allowances and the calls found differ:\nallowed:\n" + string.Join("\n", allowed) + "\nfound:\n" + string.Join("\n", found));
    }

    // Where a match's call is read back from: the dot before the operation's name (Operations.Split, a.Subtract), or the
    // name itself where it is called bare (CutHole), whose receiver, if any, Before reads back over.
    private static int Anchor(Match m)
    {
        var name = Regex.Match(m.Value, @"(\w+)\s*\($");
        var at = m.Index + name.Index;
        var dot = m.Value.LastIndexOf('.', name.Index > 0 ? name.Index - 1 : 0);
        return dot >= 0 && m.Value[(dot + 1)..name.Index].Trim().Length == 0 ? m.Index + dot : at;
    }

    /// <summary>
    /// Whether the call whose dot is at <paramref name="dot"/> is the first argument of what keeps its warnings for the
    /// node (<see cref="Keeping"/>): its receiver read back whole (names, dots, a call's or an index's brackets, a
    /// <c>new</c>), and what is before it; or an arm of a switch expression that is (<c>Warned.Kept(id switch { "a" =&gt;
    /// x.Subtract(y), … })</c>).
    /// </summary>
    internal static bool Kept(string code, int dot)
    {
        var before = Before(code, dot);
        if (before.EndsWith("=>", StringComparison.Ordinal))
        {
            // An arm: the switch whose braces hold it, and what is before its subject.
            var depth = 0;
            var i = before.Length - 3;
            for (; i >= 0; i--)
            {
                depth += before[i] is ')' or ']' or '}' ? 1 : before[i] is '(' or '[' or '{' ? -1 : 0;
                if (depth < 0)
                {
                    break;
                }
            }

            var head = i >= 0 && before[i] == '{' ? Regex.Match(before[..i], @"[\w.]+\s+switch\s*$") : Match.Empty;
            before = head.Success ? before[..head.Index].TrimEnd() : before;
        }

        return Keeping.IsMatch(before);
    }

    // What is before the receiver of the call whose dot is at dot.
    private static string Before(string code, int dot)
    {
        var i = dot - 1;
        while (i >= 0 && char.IsWhiteSpace(code[i]))
        {
            i--;
        }

        while (i >= 0)
        {
            var c = code[i];
            if (c is ')' or ']')
            {
                var (close, open) = (c, c == ')' ? '(' : '[');
                var depth = 0;
                for (; i >= 0; i--)
                {
                    depth += code[i] == close ? 1 : code[i] == open ? -1 : 0;
                    if (depth == 0)
                    {
                        break;
                    }
                }

                i--;
            }
            else if (char.IsLetterOrDigit(c) || c is '_' or '.' or '?' or '!')
            {
                i--;
            }
            else if (c == ':' && i > 0 && code[i - 1] == ':')
            {
                // An alias's qualifier (global::).
                i -= 2;
            }
            else
            {
                break;
            }
        }

        // A receiver made with new: the word before it.
        var before = code[..(i + 1)].TrimEnd();
        if (before.EndsWith("new", StringComparison.Ordinal) && (before.Length == 3 || !char.IsLetterOrDigit(before[^4])))
        {
            before = before[..^3].TrimEnd();
        }

        return before;
    }

    /// <summary>
    /// C#'s code with its comments and its literals' words blanked, each by a space, so lines and places stay where they
    /// were: a string's, verbatim or raw, and a character's (<c>'"'</c> opens no string); an interpolated string's text
    /// blanked but its holes (<c>{a.Distance(b)}</c>) kept and read as code, their own strings blanked in turn.
    /// </summary>
    internal static string Code(string source)
    {
        var code = new System.Text.StringBuilder(source.Length);
        var i = 0;
        Scan(source, ref i, code, inHole: false);
        return code.ToString();
    }

    // Reads code from i, appending it; in a hole, stops at the brace that closes it.
    private static void Scan(string s, ref int i, System.Text.StringBuilder code, bool inHole)
    {
        var depth = 0;
        while (i < s.Length)
        {
            var c = s[i];
            var next = i + 1 < s.Length ? s[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                while (i < s.Length && s[i] != '\n')
                {
                    Blank(s[i++], code);
                }

                continue;
            }

            if (c == '/' && next == '*')
            {
                var end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? s.Length : end + 2;
                while (i < end)
                {
                    Blank(s[i++], code);
                }

                continue;
            }

            if (c == '\'')
            {
                // A character literal: '"', '\'', '\n', or a lone quote that is none (left as it is).
                var end = s[Math.Min(i + 1, s.Length - 1)] == '\\' ? s.IndexOf('\'', i + 3) : i + 2;
                if (end > i && end < s.Length && s[end] == '\'' && end - i <= 8)
                {
                    while (i <= end)
                    {
                        Blank(s[i++], code);
                    }

                    continue;
                }
            }

            var start = i;
            var dollars = 0;
            var verbatim = false;
            while (i < s.Length && (s[i] == '$' || s[i] == '@'))
            {
                dollars += s[i] == '$' ? 1 : 0;
                verbatim |= s[i] == '@';
                i++;
            }

            if (i < s.Length && s[i] == '"')
            {
                for (var k = start; k < i; k++)
                {
                    Blank(s[k], code);
                }

                Literal(s, ref i, code, dollars, verbatim);
                continue;
            }

            i = start;
            if (inHole && c == '{')
            {
                depth++;
            }
            else if (inHole && c == '}')
            {
                if (depth == 0)
                {
                    return;
                }

                depth--;
            }

            code.Append(c);
            i++;
        }
    }

    // A string literal from its opening quote: its words blanked; an interpolated one's holes scanned as code. A raw one
    // with n dollars opens and closes a hole at exactly n braces, and fewer are its words ($$"""{x} {{a.Distance(b)}}""":
    // the first is text, the second a hole); the last n of a longer run open the hole. Any other interpolated string opens
    // a hole at one brace, and two are a brace in its words.
    private static void Literal(string s, ref int i, System.Text.StringBuilder code, int dollars, bool verbatim)
    {
        var interpolated = dollars > 0;
        var quotes = 0;
        while (i + quotes < s.Length && s[i + quotes] == '"')
        {
            quotes++;
        }

        var raw = quotes >= 3;
        quotes = raw ? quotes : 1;
        for (var k = 0; k < quotes; k++)
        {
            Blank(s[i++], code);
        }

        while (i < s.Length)
        {
            var c = s[i];
            if (raw && string.CompareOrdinal(s, i, new string('"', quotes), 0, quotes) == 0)
            {
                for (var k = 0; k < quotes; k++)
                {
                    Blank(s[i++], code);
                }

                return;
            }

            if (!raw && c == '"')
            {
                if (verbatim && i + 1 < s.Length && s[i + 1] == '"')
                {
                    Blank(s[i++], code);
                    Blank(s[i++], code);
                    continue;
                }

                Blank(s[i++], code);
                return;
            }

            if (!raw && !verbatim && c == '\\' && i + 1 < s.Length)
            {
                Blank(s[i++], code);
                Blank(s[i++], code);
                continue;
            }

            if (interpolated && c == '{')
            {
                var run = 0;
                while (i + run < s.Length && s[i + run] == '{')
                {
                    run++;
                }

                // How many of the run are words, and how many open the hole (none where the run is too short).
                var (text, opens) = raw ? (run < dollars ? (run, 0) : (run - dollars, dollars)) : (run - run % 2, run % 2);
                for (var k = 0; k < text; k++)
                {
                    Blank(s[i++], code);
                }

                if (opens == 0)
                {
                    continue;
                }

                for (var k = 0; k < opens; k++)
                {
                    code.Append(' ');
                    i++;
                }

                Scan(s, ref i, code, inHole: true);
                // The hole closes at its first brace at depth nought; a raw one's takes as many as opened it.
                for (var k = 0; k < (raw ? dollars : 1) && i < s.Length && s[i] == '}'; k++)
                {
                    code.Append(' ');
                    i++;
                }

                continue;
            }

            if (!raw && !verbatim && c == '\n')
            {
                return; // an unclosed string ends with its line
            }

            Blank(s[i++], code);
        }
    }

    private static void Blank(char c, System.Text.StringBuilder code) => code.Append(c is '\n' or '\r' ? c : ' ');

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
            Assert.True(KerfCalls.Any(c => c.Call.IsMatch(Code(source))), source);
        }

        // Inside an interpolated string's hole a call is code; a '"' opens no string that would hide the next one.
        string[] hidden =
        [
            "var said = $\"{a.Distance(b).Value}\";", "var said = $\"at {x} and {a.Distance(b, \"q\")} too\";", "var q = '\"'; var d = a.Distance(b);",
            "var said = $@\"{{not a hole}} {s.Mesh()}\";", "var d = \"\"\"\n  raw \"text\"\n  \"\"\"; var m = s.Mesh();",
            // A raw string's dollars say how many braces make a hole: two in $$"""…""", where one is its words. The second
            // review's escapes: a hole of two braces read as words, and a lone brace read as a hole that hid what followed.
            "var s = $$\"\"\"x {{a.Distance(b)}} y\"\"\";", "var s = $$\"\"\"open { brace\"\"\"; var d = a.Distance(b);",
            "var s = $$\"\"\"{x} {{{a.Distance(b)}}}\"\"\";", "var s = $$\"\"\"shut } brace\"\"\"; var d = a.Distance(b);",
            "var s = $\"\"\"{s.Mesh()}\"\"\";", "var s = $$$\"\"\"{{x}} {{{s.Mesh()}}}\"\"\";", "var s = $\"{{{a.Distance(b)}}}\";",
            "var s = $$\"\"\"\n  {{ new { X = 1 }.X }} \n  \"\"\"; var d = a.Distance(b);",
            "using static Kerf.Booleans.BooleanOperations;", "var c = BooleanOperations\n  .Common([a], [b]);",
        ];
        foreach (var source in hidden)
        {
            Assert.True(KerfCalls.Any(c => c.Call.IsMatch(Code(source))), source);
        }

        // And a call named only in a string's words, or a comment, is no call.
        string[] words =
        [
            "var said = \"use a.Distance(b) here\";", "// s.Mesh(o) was here", "var said = $\"Mesh(o) {x}\";", "/* a.Distance(b) */",
            "var s = $$\"\"\"{a.Distance(b)} is words\"\"\";", "var s = $\"{{a.Distance(b)}}\";", "var s = $$$\"\"\"{{a.Distance(b)}}\"\"\";",
        ];
        foreach (var source in words)
        {
            Assert.False(KerfCalls.Any(c => c.Call.IsMatch(Code(source))), source);
        }

        // And what is Swarf's own isn't caught.
        string[] own = ["Vector3.Distance(a, b)", "Vector2.Distance(p, q)", "s.Distance(id, r[0], r[1])", "made.Distance(c.Id, r[0], r[1], d)", "BodyMeshes.Mesh(body, called)", "ViewCube.Mesh()"];
        foreach (var source in own)
        {
            Assert.False(KerfCalls.Any(c => c.Call.IsMatch(Code(source))), source);
        }

        // Outside Swarf's core, a Boolean by a shape's or a part's name for it; never the view's own section.
        foreach (var source in (string[])["var c = sa.Common(sb);", "var c = part\n  .Subtract(tool);", "var f = a.Fuse(b);", "var k = a.Cut(b);", "var e = a.Section(b);"])
        {
            Assert.Matches(OutsideBoolean, Code(source));
        }

        Assert.DoesNotMatch(OutsideBoolean, Code("() => Model.Section(SectionAxis.X)"));

        // Kerf.Modeling's operations that are Booleans: by the class, and the holes' cuts and a shell's cut however called.
        foreach (var source in (string[])["var s = Kerf.Modeling.Operations.Split(p, plane);", "var s = Operations\n  .Intersect(a, b);", "var h = CutHole(part, at, 3, null);",
                                          "var h = Operations.CutCounterBoreHole(part, at, 3, 5, 2);", "var h = CutCounterSinkHole(part, at, 3, 6);", "var c = shell.CutSheet(tools);"])
        {
            Assert.Matches(OutsideBoolean, Code(source));
        }

        // Called bare, after a using static of them; a value's own Split (a string's) is no Kerf call.
        Assert.Matches(UsingOperations, Code("using static Kerf.Modeling.Operations;"));
        foreach (var source in (string[])["var s = Split(part, plane);", "var s = Section(part);", "var i = Intersect(a, b);"])
        {
            Assert.Matches(BareBoolean, Code(source));
        }

        Assert.DoesNotMatch(BareBoolean, Code("var words = text.Split(',');"));
        Assert.DoesNotMatch(BareBoolean, Code("var words = text\n  .Split(',');"));

        // In a node, a Boolean straight into what keeps its warnings is kept; any other is caught.
        string[] kept =
        [
            "var c = Warned.Kept(a.Subtract(b)).Value;", "var c = Checks.Ask(new Part(a).Common(b), a, b);", "var c = Ask(shape.Common(moved), shape.Shape, moved);",
            "var v = Results.From(target.Subtract(tools));", "var c = Warned.Kept(id switch { \"j\" => t.Add(x), \"c\" => t.Subtract(x), _ => t.Common(x) }).Value;",
            "var c = Checks.Ask(regions[0].Subtract(under), r, u);",
        ];
        foreach (var source in kept)
        {
            var code = Code(source);
            Assert.All(NodeBoolean.Matches(code), m => Assert.True(Kept(code, m.Index), source));
        }

        string[] unkept =
        [
            "if (a.Common(b).TryGetValue(out var c)) { }", "var r = parts[0].Subtract(x);", "var c = Warned.Kept(a).Value.Common(b);", "var c = new Part(a).Common(b);",
            "var c = id switch { \"c\" => t.Subtract(x), _ => t.Common(x) };", "var c = Keep(a.Fuse(b));",
        ];
        foreach (var source in unkept)
        {
            var code = Code(source);
            Assert.Contains(NodeBoolean.Matches(code), m => !Kept(code, m.Index));
        }

        // And Kerf.Modeling's operations that are Booleans, by the class or however called, the same way in a node.
        string[] operationsKept =
        [
            "var s = Warned.Kept(Kerf.Modeling.Operations.Split(p, plane, Keep.All)).Value;", "var h = Warned.Kept(CutHole(part, at, 3, null));",
            "var h = Results.From(Operations\n  .Intersect(a, b));", "var c = Checks.Ask(Operations.CutSheet(shell, tools), a, b);",
        ];
        foreach (var source in operationsKept)
        {
            var code = Code(source);
            var found = NodeOperation.Matches(code);
            Assert.NotEmpty(found);
            Assert.All(found, m => Assert.True(Kept(code, Anchor(m)), source));
        }

        string[] operationsUnkept =
        [
            "var s = Kerf.Modeling.Operations.Split(p, plane, Keep.All).Value;", "if (CutHole(part, at, 3, null).TryGetValue(out var h)) { }",
            "var c = Operations.CutCounterSinkHole(part, at, 3, 6);", "var c = Warned.Kept(a).Value.CutSheet(tools);",
        ];
        foreach (var source in operationsUnkept)
        {
            var code = Code(source);
            Assert.Contains(NodeOperation.Matches(code), m => !Kept(code, Anchor(m)));
        }
    }

    [Fact]
    public void Triangles_read_in_a_node_give_each_warning_once()
    {
        // In a node, Kerf's capture scope already has what its shorthand raises, so the entry point passes on only what no
        // scope of Kerf's saw (the seam's here): one warning, said once on the node's value.
        using (KerfSeam.Adding(Inexact(0.002)))
        {
            var value = KerfWarnings.Around(() =>
            {
                SolidMesh.Triangulated(A.Shape);
                SolidMesh.Triangulated(A.Shape);
                return new PartValue(A);
            });
            Assert.Single(value.Warnings, w => w.Code == "geometry.conversion-inexact");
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
        var points = Diagnostic.Warning(MeshDiagnostics.PointsUnshared, "Kerf's words: unshared.");
        var holes = Diagnostic.Warning(MeshDiagnostics.FacesNotMeshed, "Kerf's words: not meshed.");
        using (KerfSeam.Adding(Inexact(0.002), points, holes))
        {
            var taken = SolidMesh.Of(A.Shape, new Kerf.Meshing.MeshOptions { LinearDeflection = 0.01, IsRelative = false }, cancellationToken: Token);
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
        var touching = new Part([A.Shape, new Box(10, 10, 10).Translated(new Vector3D(10, 3, 3)).Shape]);
        var target = new ExportTarget(new("n"), "The cubes", touching, [new("a", touching.Solids()[0]), new("b", touching.Solids()[1])]);
        using (KerfSeam.Adding(Inexact(0.002)))
        {
            var file = ShapeExport.Write(target, ShapeFormat.Stl, ExportSettings.Default, cancellationToken: Token);
            Assert.Equal(2, file.Warnings.Count(w => w.Message.StartsWith("Kerf kept an approximation in the mesh of ", StringComparison.Ordinal)));
            Assert.Single(file.Warnings, w => w.Message.StartsWith("Kerf kept an approximation in the measurement ", StringComparison.Ordinal));
            // Measured through the approximation, even a figure of nought is of shapes Kerf moved: whether they meet isn't
            // settled, and the figure is only "about" (Apart.Approximated), never "Kerf found them 0 mm apart".
            Assert.DoesNotContain(file.Warnings, w => w.Code == "swarf.export-stl-bodies-meet");
            var unsettled = Assert.Single(file.Warnings, w => w.Code == "swarf.export-stl-meeting-unchecked");
            Assert.Contains("a and b, found about 0 mm apart, and may touch", unsettled.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void An_stls_bodies_measured_through_an_approximation_are_only_about_so_far_apart()
    {
        // Two cubes 0.3 apart, nearer than the mesh's tolerance and a hair (their boxes meet), so Kerf's distance decides
        // whether they meet: through the approximation, the figure is "about" and nothing is proved of the least.
        var near = new Part([A.Shape, new Box(10, 10, 10).Translated(new Vector3D(10.003, 0, 0)).Shape]);
        var target = new ExportTarget(new("n"), "The cubes", near, [new("a", near.Solids()[0]), new("b", near.Solids()[1])]);
        Assert.DoesNotContain(ShapeExport.Write(target, ShapeFormat.Stl, ExportSettings.Default, cancellationToken: Token).Warnings,
                              w => w.Code is "swarf.export-stl-meeting-unchecked" or "swarf.export-stl-bodies-meet");
        using (KerfSeam.Adding(Inexact(0.002)))
        {
            var file = ShapeExport.Write(target, ShapeFormat.Stl, ExportSettings.Default, cancellationToken: Token);
            var unsettled = Assert.Single(file.Warnings, w => w.Code == "swarf.export-stl-meeting-unchecked");
            Assert.Contains("a and b, found about 0.003 mm apart, and may touch", unsettled.Message, StringComparison.Ordinal);
        }
    }
}
