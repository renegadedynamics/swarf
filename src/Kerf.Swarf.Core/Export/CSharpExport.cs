using System.Globalization;
using System.Text;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Export;

/// <summary>
/// A graph that can't be exported, saying which node and why, with a code (C9's table): the graph's own where its node
/// fails there too (a missing input is <c>swarf.missing-argument</c>, as in the app), or the export's own where the graph
/// is fine and C# can't say it (<see cref="Unwritten"/>), or there is nothing to export (<see cref="Nothing"/>).
/// </summary>
public sealed class ExportException(string code, string message) : Exception(Values.InWords.Plain(message))
{
    /// <summary>The message in a document's unit.</summary>
    public string In(Values.NumberUnit unit) => Values.InWords.In(message, unit);

    /// <summary>The C# export can't write this part of a graph that Swarf works out.</summary>
    public const string Unwritten = "swarf.export-csharp-unwritten";

    /// <summary>There is nothing to export: no nodes, or every node is off with nothing to hand on.</summary>
    public const string Nothing = "swarf.export-nothing";

    /// <summary>What is wrong, as a code.</summary>
    public string Code { get; } = code;
}

/// <summary>
/// Exports a graph as readable C# over Kerf.Modeling (C9): one node is one statement (<c>Part topEdges = …;</c>), named
/// as the node is, the graph one static method returning the last node's result. Control flow maps one to one (C8): an
/// if is an if, a switch a switch, a loop a for loop over a running variable that starts as its From, a function a
/// static method, every input written by the name of the node it refers to (D1 of docs/format-4.md), parameters
/// the method's parameters with their values as defaults; groups and lists are immutable dictionaries and lists,
/// reached by indexers. It compiles and gives the graph's result; the tests check both. One-way: importing C# isn't a
/// goal.
/// </summary>
public static class CSharpExport
{
    /// <param name="graph">The graph to export. A node that is off (suppressed, or off with one: D2 of docs/format-4.md,
    /// "Suppress") is left out as the model is without it, so the code builds what Swarf shows.</param>
    /// <param name="className">The class's name.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="suppressed">The names of the suppressed nodes, said in a comment at the top, so code that leaves steps
    /// out is never taken for the whole model; by default, each node's name, or its operation.</param>
    /// <param name="results">The graph's results as Swarf showed them when it was exported, where the caller has them: the
    /// warnings among them are listed in the header, each by the name its node has in the code, so the code's silence on
    /// them is never taken for the graph's (C9).</param>
    public static string Export(Graph graph, string className = "Model", Registry? registry = null, IReadOnlyList<string>? suppressed = null,
                                IReadOnlyDictionary<NodeId, Value>? results = null) =>
        Export(graph, out _, className, registry, suppressed, results);

    /// <summary>The same, with each node's name in the code (for the tests that tell which node a refusal is thrown at).</summary>
    internal static string Export(Graph graph, out IReadOnlyDictionary<NodeId, string> names, string className = "Model", Registry? registry = null,
                                  IReadOnlyList<string>? suppressed = null, IReadOnlyDictionary<NodeId, Value>? results = null)
    {
        names = new Dictionary<NodeId, string>();
        registry ??= Registry.Default;
        if (graph.Nodes.Count == 0)
        {
            throw new ExportException(ExportException.Nothing, "An empty graph has nothing to export.");
        }

        // Written again keeping each sketch's plane as it runs, where a step needs one that the export can't follow the sketch to
        // (SketchPlanes): seldom, so the rest read as they do without.
        var (writer, methods, build) = Written(planes: false);
        if (writer.WantsPlanes)
        {
            (writer, methods, build) = Written(planes: true);
        }

        (Writer, StringBuilder, string) Written(bool planes)
        {
            var by = new Writer(graph, registry, planes, results);
            var written = new StringBuilder();
            foreach (var function in graph.Functions)
            {
                written.Append(by.Method(function));
            }

            return (by, written, by.Build());
        }

        names = writer.Names;
        var code = new StringBuilder();
        code.AppendLine("// Exported from a Swarf graph: one statement a node, in the graph's order.");
        suppressed ??= [.. HandingOn.Suppressed(graph).Select(n => n.Name ?? $"a {registry.Find(n.Operation)?.DisplayName ?? "node"} with no name")];
        if (suppressed is { Count: > 0 })
        {
            code.AppendLine($"// {(suppressed.Count == 1 ? "1 step was" : $"{suppressed.Count} steps were")} suppressed in Swarf, and left out here as the model is without " +
                            $"{(suppressed.Count == 1 ? "it" : "them")}: {Said(string.Join(", ", suppressed))}.");
        }

        if (Uncoloured(graph, results) is { Count: > 0 } uncoloured)
        {
            code.AppendLine($"// Exported before the model was worked out: the shapes in {Said(AssemblyValue.Listed(uncoloured))} have the colours of their own assemblies here, which may not be those the model shows.");
        }

        code.AppendLine("using System;");
        code.AppendLine("using System.Collections.Immutable;");
        code.AppendLine("using System.Linq;");
        code.AppendLine("using Kerf;");
        code.AppendLine("using Kerf.Geometry;");
        code.AppendLine("using Kerf.Modeling;");
        if (writer.UsesSketching)
        {
            code.AppendLine("using Kerf.Sketching;");
        }

        code.AppendLine("using Kerf.Topology;");
        code.AppendLine("using static Kerf.Modeling.Operations;");
        code.AppendLine();
        code.Append("public static class ").AppendLine(Identifier(className, "Model", pascal: true));
        code.AppendLine("{");
        var helpers = Helpers(writer, build + methods, out var qualify);
        code.Append(qualify(build + methods));
        code.Append(helpers);
        code.AppendLine("}");
        var text = code.ToString();
        // Whatever keeps a warning (Swarf's checks' Warned.Add, Kerf's warnings on a result through Warned.Kept), it is kept
        // only within a Build, so the program carries Warned exactly where it keeps one.
        var keeps = text.Contains("public static class Warned", StringComparison.Ordinal);
        var head = text.IndexOf("using System;", StringComparison.Ordinal);
        text = text.Insert(head, writer.Warned(results, keeps));
        // Where the code keeps warnings, each Build keeps its own: it begins afresh.
        if (!keeps)
        {
            return Lf(text);
        }

        var open = text.IndexOf("    {" + Environment.NewLine, text.IndexOf(" Build(", StringComparison.Ordinal), StringComparison.Ordinal) + 5 + Environment.NewLine.Length;
        return Lf(text.Insert(open, "        Warned.Begin();" + Environment.NewLine));

        // "\n" alone on every platform, so a model's code is the same wherever it is exported: on Windows AppendLine writes
        // "\r\n", and text built in from a checkout there may hold it. A "\r" in the document's own text is escaped, so none is lost.
        static string Lf(string code) => InWords.Shown(code).Replace("\r", "", StringComparison.Ordinal);
    }

    /// <summary>
    /// The parts that place an assembly, or may, whose shapes' colours the program can't have, by name: one shape has one colour through the whole model
    /// (C36), which only its result tells. None where the assembly they are in is worked out.
    /// </summary>
    public static IReadOnlyList<string> Uncoloured(Graph graph, IReadOnlyDictionary<NodeId, Value>? results)
    {
        var found = new List<string>();
        foreach (var assembly in graph.EveryNode().Where(n => n.Operation == Operations.Flow.Assembly && results?.ContainsKey(n.Id) != true))
        {
            var block = assembly.Block(Operations.Flow.BlocksOf(Operations.Flow.Assembly)[0])?.Nodes ?? [];
            found.AddRange(Enumerable.Range(0, block.Count).Where(i => block[i].Operation == Operations.Flow.Part && MayPlaceOne(block[i])).Select(i => AssemblyShapes.Called(block, i)));
        }

        return found;

        // A function, a loop or a choice gives what only running it tells.
        bool MayPlaceOne(Node part) => AssemblyShapes.Inner(graph, part) is not null ||
            part.Arguments.GetValueOrDefault("shape") is { } shape && (HandingOn.Resolve(graph, shape) is not { Left.Count: 0 } reached || graph.Find(reached.Target)?.Node is not { } made ||
                Operations.Flow.TakesFrom(made.Operation) || made.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal));
    }

    /// <summary>What a selector remembered (D6) as C#: the record built as the file holds it, every figure exact. Its lines end in
    /// \n, as every helper's text here does, which <c>Add</c> in <see cref="Helpers"/> turns into the file's own line ending.</summary>
    private static string Remembering(Expectation e, IDictionary<PartPlaces.Whole, int> shapes, string indent = "        ")
    {
        static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);
        static string A(IEnumerable<double> xs) => $"[{string.Join(", ", xs.Select(N))}]";
        static string X(Extent x) => $"new({A(x.Centre)}, {A(x.Size)})";
        if (e.Framed is { } frame)
        {
            return $"new({A(frame.Origin)}, {A(frame.X)}, {A(frame.Z)}, {A(frame.Of)}, {A(frame.Centre)}, {A(frame.Size)}, [{string.Join(", ", frame.How.Select(StringLiteral))}],\n{indent}[\n" +
                   string.Concat(frame.Marks.Select(m => $"{indent}    new({StringLiteral(m.Kind)}, {(m.Outline ? "true" : "false")}, {(m.Picked ? "true" : "false")}, {A(m.At)}, {N(m.Size)}, {A(m.Look)}, {A(m.Made)}, {A(m.Run)}),\n")) + $"{indent}])" +
                   (new[] { frame.FirstX is { } fx ? $"FirstX = {A(fx)}" : "", frame.FirstZ is { } fz ? $"FirstZ = {A(fz)}" : "", frame.Doubt is { } doubt ? $"Doubt = {StringLiteral(InWords.Plain(doubt))}" : "" }
                       .Where(p => p.Length > 0).ToArray() is { Length: > 0 } more ? $" {{ {string.Join(", ", more)} }}" : "");
        }

        var parts = new List<string>();
        if (e.Doubt is { } said)
        {
            parts.Add($"Doubt = {StringLiteral(InWords.Plain(said))}");
        }

        if (e.Missed)
        {
            parts.Add("Missed = true");
        }

        if (e.Shape is { } shape)
        {
            parts.Add($"Shape = {X(shape)}");
        }

        if (e.Mean is { } mean)
        {
            parts.Add($"Mean = {A(mean)}");
        }

        // The places of its shape, written once for every selection of that shape.
        if (e.Part is { } part)
        {
            if (!shapes.TryGetValue(part, out var number))
            {
                shapes[part] = number = shapes.Count + 1;
            }

            parts.Add($"Part = Shape{number.ToString(CultureInfo.InvariantCulture)}");
        }

        if (e.Others is { } others)
        {
            parts.Add($"Others = new([{string.Join(", ", others.Like.Select(o => $"({o.Of.ToString(CultureInfo.InvariantCulture)}, [{string.Join(", ", o.At.Select(A))}])"))}], {others.More.ToString(CultureInfo.InvariantCulture)})");
        }

        if (e.Elements is { } elements)
        {
            parts.Add($"Elements =\n{indent}    [\n" + string.Concat(elements.Select(el =>
                $"{indent}        new({StringLiteral(el.Type)}, {A(el.At)}, {A(el.Size)}, {N(el.Measure)}, [{string.Join(", ", el.Facing.Select(f => A(f)))}]){(el.Middle is { } middle ? $" {{ Middle = {A(middle)} }}" : "")},\n")) + $"{indent}    ]");
        }

        if (e.Box is { } box)
        {
            parts.Add($"Box = {X(box)}");
        }

        if (e.Places is { } places)
        {
            parts.Add($"Places = [{string.Join(", ", places.Select(A))}]");
            parts.Add($"Chosen = {e.Chosen.ToString(CultureInfo.InvariantCulture)}");
            parts.Add($"Run = [{string.Join(", ", e.Run.Select(n => n.ToString(CultureInfo.InvariantCulture)))}]");
            parts.Add($"Corners = [{string.Join(", ", e.Corners.Select(A))}]");
            parts.Add($"On = [{string.Join(", ", e.On.Select(o => $"({o.Edge.ToString(CultureInfo.InvariantCulture)}, {N(o.Part)})"))}]");
            if (e.Among is { } among)
            {
                parts.Add($"Among = [{string.Join(", ", among.Select(A))}]");
                parts.Add($"AmongChosen = {e.AmongChosen.ToString(CultureInfo.InvariantCulture)}");
                if (e.AmongNear is { } near)
                {
                    parts.Add($"AmongNear = {A(near)}");
                }
            }
        }

        if (e.FrameX is { } frameX && e.FrameNormal is { } frameNormal)
        {
            parts.Add($"FrameX = {A(frameX)}");
            parts.Add($"FrameNormal = {A(frameNormal)}");
        }

        if (e.Line is { } line)
        {
            parts.Add($"Line = {A(line)}");
        }

        return $"new({e.Count}, [{string.Join(", ", e.Types.Select(StringLiteral))}])\n{indent}{{\n" + string.Concat(parts.Select(x => $"{indent}    {x},\n")) + $"{indent}}}";
    }

    // A shape's places as C#, one to a line.
    private static string Placed(PartPlaces.Whole shape)
    {
        static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);
        static string A(IEnumerable<double> xs) => $"[{string.Join(", ", xs.Select(N))}]";
        return "new(\n        [\n" + string.Concat(shape.Marks.Select(m =>
            $"            PartPlaces.Whole.Mark({StringLiteral(m.Kind)}, {(m.Outline ? "true" : "false")}, {A(m.At)}, {N(m.Size)}, {A(m.Look)}, {A(m.Made)}),\n")) + "        ])";
    }

    /// <summary>The heading over everything Swarf adds to the maker's program, at its end (C9).</summary>
    public const string HelpersHeading = "// ----- Swarf's checks: what the app checks, so this program refuses where the app would.";

    /// <summary>
    /// What Swarf adds to the maker's program, after it and under one heading (C9), and only what it uses: each helper
    /// only where the program (or a helper it carries) calls it, and of Swarf's own source only the members used. Nothing
    /// at all for a program that uses none, such as a box alone.
    /// </summary>
    private static string Helpers(Writer writer, string program, out Func<string, string> qualify)
    {
        var added = new StringBuilder();
        string Uses() => program + added;
        bool Calls(params string[] names) => names.Any(n => Uses().Contains(n, StringComparison.Ordinal));
        void Add(string text) => added.Append(text.Replace("\n", Environment.NewLine, StringComparison.Ordinal));
        void Nested(string resource, string name, string summary, bool builtOn = false, string? on = null) => Add(ExportedSource.Nested(resource, name, summary, Uses(), builtOn, on));
        // Swarf's helpers written as text, each in a nested class of its own (never a bare member of the model's class,
        // where its name could hide a type the model names: Kerf's Unit), its calls in the model then qualified.
        var groups = new List<(string Name, IReadOnlyList<string> Members)>();
        void Group(string name, string summary, string text)
        {
            if (ExportedSource.Names(text).Count == 0)
            {
                return;
            }

            // What the model calls of it, by the class's name; its members reached from the model, so not private.
            groups.Add((name, Entries[name]));
            var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim('\n').Split('\n');
            var at = new string(' ', lines.Where(l => l.Trim().Length > 0).Min(l => l.Length - l.TrimStart().Length));
            var body = string.Join('\n', lines
                .Select(l => l.StartsWith(at + "private static ", StringComparison.Ordinal) ? at + "public static " + l[(at.Length + "private static ".Length)..] : l)
                .Select(l => l.Length == 0 ? l : "    " + l));
            Add($"\n    /// <summary>{summary}</summary>\n    private static class {name}\n    {{\n{body}\n    }}\n");
        }

        if (writer.UsesAttempt)
        {
            Group("Attempts", "A value that may have failed, as \"is error\" reads it (C8, C10).", AttemptCode);
        }

        if (writer.UsesHoles)
        {
            Group("HolePlaces", "Where a hole goes at each point, as the Hole node puts it.", ExportedSource.Only(Holes.ExportedCode, Uses()));
        }

        if (Calls("GroupPlace("))
        {
            Group("Places", "A group's place from a number, counted as the graph counts it (D5).", GroupPlaceCode);
        }

        // A sketch's model edges (F11b): the edge and the line's ends, and how the sketch follows them, Swarf's own code (C20).
        if (Calls("SketchEdge("))
        {
            Group("ModelEdges", "A sketch's model edges, as the Sketch node takes them (F11b).", Sketching.ModelEdges.CSharpHelper);
            Nested("Kerf.Swarf.Core.Sketching.SketchFollow.cs", "SketchFollow", "How a sketch follows its model edges (C9, C20): Swarf's own code, as Swarf runs it.");
        }

        // Whether a shell's walls reach its openings, and are as thick as asked: by distances, so written before the checks that take them.
        if (Calls("Shells."))
        {
            Nested("Kerf.Swarf.Core.Operations.Shells.cs", "Shells", "Whether a shell's walls reach its openings and are as thick as asked, which the node refuses it by too (C9).");
        }

        // What a fillet, a chamfer or an offset took away unasked.
        if (Calls("Losses."))
        {
            Nested("Kerf.Swarf.Core.Operations.Losses.cs", "Losses", "What a round or an offset took away unasked, said (C9).");
        }

        // Superellipse, Hull, Full round and Line to shape: Swarf's own code.
        if (Calls("SketchShapes."))
        {
            Nested("Kerf.Swarf.Core.Operations.SketchShapes.cs", "SketchShapes", "Swarf's rules for the shapes it makes of a sketch's curves (C9).");
        }

        // The outline of a line given a width, worked out: Swarf's own code. After the shapes, whose code runs it.
        if (Calls("Covering."))
        {
            Nested("Kerf.Swarf.Core.Operations.Covering.cs", "Covering", "Swarf's outline of all that a band's pieces cover (C9).");
        }

        // Section and Project: Swarf's own code. Before a sketch's faces, some of whose code Project runs.
        if (Calls("Sections."))
        {
            Nested("Kerf.Swarf.Core.Operations.Sections.cs", "Sections", "Swarf's rules for the sketch a plane cuts from a solid (C9).");
        }

        if (Calls("Projections."))
        {
            Nested("Kerf.Swarf.Core.Operations.Projections.cs", "Projections", "Swarf's rules for a shape drawn on a plane as it is seen from it (C9).");
        }

        // A sketch's faces by Every closed path (C20, draft 32): Swarf's own even-odd rule, as the node keeps them.
        if (Calls("SketchFaces."))
        {
            Nested("Kerf.Swarf.Core.Sketching.SketchFaces.cs", "SketchFaces", "Which regions of a sketch are its faces by Every closed path (C9, C20): Swarf's own code, as Swarf runs it.");
        }

        // Where an assembly goes, where only the running code can tell.
        if (Calls("Assemblies."))
        {
            Nested("Kerf.Swarf.Core.Operations.Assemblies.cs", "Assemblies", "Swarf's checks of an assembly: where one goes, and which part of it stays still (C9).");
        }

        // What an assembly placed in another has in it, only where the program holds or paints one by its parts.
        if (Calls("InnerParts."))
        {
            Nested("Kerf.Swarf.Core.Operations.InnerParts.cs", "InnerParts", "An assembly placed in another: its parts by name, and their colours (C9).");
        }

        // Where a joint holds a part, by Swarf's own rules, only where the program has one.
        if (Calls("JointFrames."))
        {
            Nested("Kerf.Swarf.Core.Operations.JointFrames.cs", "JointFrames", "Swarf's rules for a frame taken from a face or an edge of a part (C9): where it is, and which way it points.");
        }

        if (Calls("Bills."))
        {
            Nested("Kerf.Swarf.Core.Operations.Bills.cs", "Bills", "An assembly's parts counted by kind, and written as CSV (C9): Swarf's own code, as Swarf runs it.");
        }

        // Which parts overlap, and, where one is a mesh, their triangles compared: before the checks they use.
        if (Calls("Clashes."))
        {
            Nested("Kerf.Swarf.Core.Operations.Clashes.cs", "Clashes", "Which parts of an assembly overlap, but for those meant to (C9): Swarf's own code, as Swarf runs it.");
        }

        if (Calls("MeshMeeting."))
        {
            Nested("Kerf.Swarf.Core.Operations.FitGeometry.cs", "MeshMeeting", "Bodies compared on their triangles (C9): Swarf's own code, as Swarf runs it.");
        }

        // Where a tree of joints puts an assembly's parts.
        if (Calls("Joints."))
        {
            Nested("Kerf.Swarf.Core.Operations.Joints.cs", "Joints", "Swarf's rules for joints (C9): where one puts a part against another, and a tree of them every part of an assembly.");
        }

        // The plane each sketch is on, where the code must ask as it runs.
        if (Calls("SketchPlanes."))
        {
            Nested("Kerf.Swarf.Core.Operations.SketchPlanes.cs", "SketchPlanes", "The plane each sketch is on, kept as it is made for a step that needs it (C9): Swarf's own code.");
        }

        // Names on a sketch's points (step 12c of docs/kerf-features.md), put where Swarf puts them, by its own code. The loft
        // that joins by them finds them itself.
        if (Calls("PointNames."))
        {
            Nested("Kerf.Swarf.Core.Sketching.PointNames.cs", "PointNames", "Names on a sketch's points, for a loft to join by (C9): Swarf's own code, as Swarf runs it.");
        }

        // A sketch's patterns and offsets (C20): Swarf's own code, which works their geometry out.
        if (Calls("SketchDerived."))
        {
            Nested("Kerf.Swarf.Core.Sketching.SketchDerived.cs", "SketchDerived", "A sketch's patterns and offsets (C9, C20): Swarf's own code, as Swarf runs it.");
        }

        // Feature depth's rules (an Extrude up to a face, through or tapered; a Chamfer's first face; Scale's factor).
        if (Calls("FeatureDepth."))
        {
            Nested("Kerf.Swarf.Core.Operations.FeatureDepth.cs", "FeatureDepth",
                "Swarf's rules for an Extrude up to a face, through or tapered, a Chamfer's first face and Scale's factor (C9).");
        }

        // Part of a sphere (docs/kerf-features.md, step 4).
        if (Calls("PartTurns."))
        {
            Nested("Kerf.Swarf.Core.Operations.PartTurns.cs", "PartTurns", "Part of a sphere, its axis kept on Z (C9).");
        }

        // Threads (phase 3): their form, the tool that cuts them and its checks, Swarf's own code.
        if (Calls("Threads."))
        {
            Nested("Kerf.Swarf.Core.Operations.Threads.cs", "Threads", "Swarf's threads (C9): their form, the tool that cuts them, and its checks.");
        }

        // Nut traps: the pocket, its slot and bridging, and its checks, Swarf's own code.
        if (Calls("NutTraps."))
        {
            Nested("Kerf.Swarf.Core.Operations.NutTraps.cs", "NutTraps", "Swarf's nut traps (C9): the pocket, its slot and bridging, and its checks.");
        }

        // A mesh as the code holds it (D19): its face of triangles, and where each body's triangles are, so what is made of
        // it (Mesh to solid) makes each body from its own triangles, as the graph does.
        // An STL's helper (written below) makes one, so its call alone brings it.
        if (Calls("SwarfMesh", "ImportedStl("))
        {
            Add(BuiltIn.MeshExportedType);
        }

        // An import's helpers (D19): only those the code calls.
        if (Calls("ImportedStep(", "ImportedBrep(", "ImportedFreeCad(", "ImportedStl(", "MeshSolid(", "MeshAsSolid(", "SolidsOf(", "SolidIfMesh(", "Mended(", "DrawingRegions(", "DrawingUnited("))
        {
            Group("Imported", "What an import makes of its file, as the import's node makes it (D19).", ExportedSource.Only(BuiltIn.ImportsExportedCode, Uses()));
        }

        // A BREP read as the node reads it: Swarf's own reader (BrepFile), before the bounds and the count it takes from the
        // FreeCAD reader's.
        if (Calls("BrepFile."))
        {
            Nested("Kerf.Swarf.Core.Imports.BrepFile.cs", "BrepFile", "A BREP file's solids (C9, C28): Swarf's own reader, as Swarf runs it.");
        }

        // A FreeCAD document read as the node reads it: Swarf's own reader (FreeCadDocument).
        if (Calls("FreeCadDocument."))
        {
            Nested("Kerf.Swarf.Core.Imports.FreeCadDocument.cs", "FreeCadDocument", "A FreeCAD document's final solids (C9, C28): Swarf's own reader, as Swarf runs it.");
        }

        // What is so of any exact file's solids (ExactSolids): those inside out turned round, what isn't a solid counted.
        if (Calls("ExactSolids."))
        {
            Nested("Kerf.Swarf.Core.Imports.ExactSolids.cs", "ExactSolids", "An exact file's solids, one inside out turned round (C9, C28): Swarf's own code, as Swarf runs it.");
        }

        // The one rule for a body's name from a file (ImportNames), where the code reads a file whose bodies it names: a
        // FreeCAD document's, so that the program says a label changed as the node does.
        if (Calls("ImportNames."))
        {
            Nested("Kerf.Swarf.Core.Imports.ImportNames.cs", "ImportNames", "The one rule for a body's name from a file (C28): Swarf's own code, as Swarf runs it.");
        }

        // A mesh taken as its solid: Kerf's conversion, said in the node's words (MeshSolids).
        if (Calls("MeshSolids."))
        {
            Nested("Kerf.Swarf.Core.Imports.MeshSolids.cs", "MeshSolids", "A mesh taken as the solid it bounds (C9, C28): Kerf's conversion, in the node's words.");
        }

        // Text along a path or in a file's font: Swarf's own code. Before a pattern along a path's, whose reading of a path it uses.
        if (Calls("Lettering."))
        {
            Nested("Kerf.Swarf.Core.Operations.Lettering.cs", "Lettering", "Swarf's rules for text along a path, and in a font from a file (C9).");
        }

        // Pattern along a path's rules: Swarf's own code, as Swarf runs it.
        if (Calls("AlongAPath."))
        {
            Nested("Kerf.Swarf.Core.Operations.AlongAPath.cs", "AlongAPath", "Swarf's rules for a pattern along a path (C9): where it starts, where each copy goes.");
        }

        // The rules of curves taken from faces and other curves, before those they call: a Patch's reading of faces, and a curve's.
        if (Calls("FaceCurves."))
        {
            Nested("Kerf.Swarf.Core.Operations.FaceCurves.cs", "FaceCurves", "Swarf's rules for openings, bridges and curves on faces (C9): which of several is meant, and that each lies where it should.");
        }

        // A Patch's and an Enclose's rules, before those they call: a face's triangles and a surface's boundary.
        if (Calls("Patches."))
        {
            Nested("Kerf.Swarf.Core.Operations.Patches.cs", "Patches", "Swarf's rules for a patch and for faces that enclose a solid (C9): how close, which way it faces, and where a gap is.");
        }

        // Whether a patch passes through itself, before what gives it the patch's control points.
        if (Calls("SelfCrossing."))
        {
            Nested("Kerf.Swarf.Core.Operations.SelfCrossing.cs", "SelfCrossing", "Whether a surface passes through itself, proved from its control points (C9).");
        }

        // Whether a curved face turns back, which Up to the next face proves; and a surface's control points.
        if (Calls("Overhangs."))
        {
            Nested("Kerf.Swarf.Core.Operations.Overhangs.cs", "Overhangs", "Whether a curved face turns back on itself, proved from its control points (C9).");
        }

        // Faces moved, and what came of it judged as the node judges it: by a mesh's crossings, so written before what those need.
        if (Calls("FaceMoves."))
        {
            Nested("Kerf.Swarf.Core.Operations.FaceMoves.cs", "FaceMoves", "Faces of a solid moved, and whether what came of it is sound (C9): Swarf's own code, as Swarf runs it.");
        }

        // A Thicken's corners, which the node judges by the same code; it runs the solids' checks and the faces' rules, so it is written first.
        if (Calls("ThickenedFaces."))
        {
            Nested("Kerf.Swarf.Core.Operations.ThickenedFaces.cs", "ThickenedFaces", "Faces and surfaces thickened, and what is said of a corner between them (C9).");
        }

        // A mesh's points made one, and moved and turned, as the node does them: Swarf's own code (MeshCheck). A Thicken
        // asks it whether a face's thickness runs into itself, so it is written after that.
        if (Calls("MeshCheck."))
        {
            Nested("Kerf.Swarf.Core.Imports.MeshCheck.cs", "MeshCheck", "A mesh's points made one, moved and turned (C9, C28): Swarf's own code, as Swarf runs it.");
        }

        // A surface's rules, before those they call: a loft's, a curve's and those by faces.
        if (Calls("Surfaces."))
        {
            Nested("Kerf.Swarf.Core.Operations.Surfaces.cs", "Surfaces", "Swarf's rules for a surface (C9): what it is lofted through, and which side it may be thickened to.");
        }

        // A Split, and a Thicken to one side (docs/kerf-features.md, steps 1 and 3).
        if (Calls("FaceRules."))
        {
            Nested("Kerf.Swarf.Core.Operations.FaceRules.cs", "FaceRules", "Swarf's rules for a Split, and a Thicken of faces to one side (C9).");
        }

        // A sweep's rules through sections and beside a rail: Swarf's own code, as Swarf runs it. Before the curves' rules, which
        // it calls for its rail.
        if (Calls("Sweeping."))
        {
            Nested("Kerf.Swarf.Core.Operations.Sweeping.cs", "Sweeping", "Swarf's rules for a sweep through several sections, or turned to face a rail (C9): where each section goes, and what the sweep did.");
        }

        // How near Kerf is asked to keep a sweep, and what is done where it mistakes one for folding. After those rules, which ask it too.
        if (Calls("NearSweep."))
        {
            Nested("Kerf.Swarf.Core.Operations.NearSweep.cs", "NearSweep", "A profile swept along a path, as near as Swarf asks Kerf to keep it (C9).");
        }

        // Loft's rules: Swarf's own code, as Swarf runs it. Before the curves', which its rails are read by.
        if (Calls("Lofts."))
        {
            Nested("Kerf.Swarf.Core.Operations.Lofts.cs", "Lofts", "Swarf's rules for a loft (C9): which sections are points, which way a direction runs, and whether each end is as asked.");
        }

        // The rules of points and curves in space: Swarf's own code, as Swarf runs it.
        if (Calls("SpaceCurves."))
        {
            Nested("Kerf.Swarf.Core.Operations.SpaceCurves.cs", "SpaceCurves", "Swarf's rules for points and curves in space (C9): where a curve starts, which way it goes.");
        }

        // What a list was made without, for what is made of it to say. A Patch and an Enclose ask it themselves, so it is written after them.
        if (Calls("Lists."))
        {
            Nested("Kerf.Swarf.Core.Operations.Lists.cs", "Lists", "What a list was made without, its items that are off (C9): Swarf's own code.");
        }

        // Place against's rules: Swarf's own code, as Swarf runs it.
        if (Calls("Placing."))
        {
            Nested("Kerf.Swarf.Core.Operations.Placing.cs", "Placing", "Swarf's rules for placing a part against another by a face of each (C9).");
        }

        // Swarf's checks of a join, a cut or an intersection (D13), the node's own: of solids, and apart, of sketches.
        // The sketches' use some of the solids' checks, and the solids' take an untyped target by what it is, a sketch's
        // too: so whether the sketches' are wanted is asked of the solids' as they would be written, and they are written
        // first, the solids' then kept for both.
        const string solids = "Kerf.Swarf.Core.Operations.Booleans.cs", sketches = "Kerf.Swarf.Core.Operations.SketchBooleans.cs";
        var booleans = Calls("Booleans.");
        var solidChecks = booleans ? ExportedSource.Members(solids, 4, Uses()) : "";
        if (Calls("SketchBooleans.") || solidChecks.Contains("SketchBooleans.", StringComparison.Ordinal))
        {
            Add(ExportedSource.Nested(sketches, "SketchBooleans", "Swarf's checks of a join, a cut or an intersection of sketches (C9, D13).", Uses() + solidChecks));
        }

        if (booleans)
        {
            Nested(solids, "Booleans", "Swarf's checks of a join, a cut or an intersection of solids (C9, D13).");
        }

        // Swarf's own selector steps (D5).
        if (Selection.SwarfSteps.Used(Uses()))
        {
            Group("Steps", "Swarf's own selector steps, as the graph's selectors take them (D5).", ExportedSource.Only(Selection.SwarfSteps.ExportedCode, Uses()));
        }

        // What each selector remembered (D6), and Swarf's own comparison of a selection with it, as the app runs it.
        if (writer.Remembered.Count > 0)
        {
            var remembered = new StringBuilder("\n    /// <summary>What each selection selected when it was made (D6), as Swarf remembers it.</summary>\n    private static class Remembered\n    {\n");
            // Its shapes are made before the selections of them, as a class's fields are in the order they are written.
            var (head, shapes) = (remembered.Length, new Dictionary<PartPlaces.Whole, int>());
            for (var i = 0; i < writer.Remembered.Count; i++)
            {
                var (where, expect, body) = writer.Remembered[i];
                if (body is null)
                {
                    remembered.Append($"        // {Said(where)}\n        public static readonly {(expect!.Framed is null ? "Selections.Expectation" : "FrameMemory.Held")} Selection{i + 1} = {Remembering(expect, shapes)};\n");
                    continue;
                }

                // A selector in a function's or a loop's body: what it selected for each call and pass (C14), by Swarf's way to
                // it, each named as Swarf names it; where it holds the most a selector keeps, the last way it holds.
                var cases = Writer.Ran(body.Cases);
                var frames = writer.Frames.Contains(body);
                // Full as the evaluator judges it, by every case it keeps (a function's defaults' among them). Its other test,
                // that the selector has a rule, always holds here: one with none isn't exported.
                var full = body.Cases.Count >= CaseMap.Most ? $", {StringLiteral(body.Cases.Last!)}" : "";
                remembered.Append($"        // {Said(where)}: what it selected for each call and pass, by Swarf's way to it\n");
                remembered.Append($"        public static readonly Instance.{(frames ? "FrameCases" : "Cases")} Selection{i + 1} = new(\"{(body.Selects switch { Selects.Edges => "edges", Selects.Faces => "faces", _ => "places" })}\"{full}{(!frames && AxisSources.Has(writer.Graph, body) ? ", axis: true" : "")})");
                if (cases.Count == 0)
                {
                    remembered.Append(";\n");
                    continue;
                }

                remembered.Append("\n        {\n");
                foreach (var (way, entry) in cases)
                {
                    remembered.Append($"            // {Said(Ways.Named(writer.Graph, way))}{(entry.AsMade ? "; kept as it was made, which Swarf notes \"Not checked yet\"" : "")}\n");
                    remembered.Append($"            [{StringLiteral(way)}] = {Remembering(entry.Expect, shapes, "            ")},\n");
                }

                remembered.Append("        };\n");
            }

            remembered.Insert(head, string.Concat(shapes.OrderBy(p => p.Value).Select(p =>
                $"        // The places of a shape its selections were made on: its corners and the centres of its round edges\n        private static readonly PartPlaces.Whole Shape{p.Value.ToString(CultureInfo.InvariantCulture)} = {Placed(p.Key)};\n")));
            Add(remembered.Append("    }\n").ToString());
        }

        // Which call and pass the code is in, as Swarf keys its cases (C14), and the checks that read it: Swarf's own code.
        // By its entry points: "Instance." alone is also a word of Swarf's own source written above (a comparer's Instance).
        if (Calls("Instance.Call(", "Instance.Entered(", "Instance.Pass(", "Instance.Checked(", "Instance.NothingRemembered(", "Instance.Cases ", "Instance.FrameCases ", "Instance.CheckedFrame(", "Instance.CheckedPlaces(", "Instance.NoPlacesRemembered("))
        {
            Nested("Kerf.Swarf.Core.Selection.Instance.cs", "Instance",
                "Which call of a function and which pass of a loop the code is in, by the node ids Swarf keys a selector's cases by (C14), so each is checked against its own.");
        }

        // What a Joint frame remembers, and what it says of a change: only where the program has one.
        if (Calls("FrameMemory."))
        {
            Nested("Kerf.Swarf.Core.Selection.FrameMemory.cs", "FrameMemory", "Swarf's comparison of a joint's frame, and the part it is on, with what they were when it was made (C9, C34).", on: "PartPlaces");
        }

        if (Calls("Selections."))
        {
            Nested("Kerf.Swarf.Core.Selection.Expectation.cs", "Selections",
                "Swarf's comparison of a selection with what its selector selected when made (C9, D6), as Swarf runs it.");
        }

        // A part's places, and how it was turned or moved: what both of those go by.
        if (Calls("FrameMemory.", "PartPlaces."))
        {
            Nested("Kerf.Swarf.Core.Selection.PartPlaces.cs", "PartPlaces", "A part's places, and the motion that puts them where the part has them now (C9, C14, C34).", builtOn: true);
        }

        // A number's checks where the code works it out, a pattern's count, and what Kerf refuses with no code (Draft, Loft):
        // after the comparison of selections, which takes a point on a face by them.
        if (Calls("Checks."))
        {
            Nested("Kerf.Swarf.Core.Operations.Checks.cs", "Checks", "The node's checks of what it is given, where the program works it out (C9).");
        }

        // The face's frame and the axes' helpers (D10).
        if (Calls("FaceFrame(", "FaceCentre(", "EdgeAxis(", "FaceAxis(", "AxisThrough(", "SketchAxis(", "FramePlaced(", "FrameMoved(", "FrameTurned(", "OnePlane(",
                  "PlaneBetween(", "AxisAlong(", "DirectionOf("))
        {
            Group("Frames", "A face as a plane, an edge or a round face as an axis, and a sketch's own plane carried (D10).", ExportedSource.Only(Planes.ExportedCode, Uses()));
        }

        // Which way along a line an axis or a frame points, as it was given (C34): after both, which use it.
        if (Calls("KeptWays."))
        {
            Nested("Kerf.Swarf.Core.Operations.KeptWays.cs", "KeptWays", "Swarf's rule for which of the two ways along a line is meant, kept as it was picked (C9, C34).");
        }

        // Swarf's box seam (C32), where anything above reads a shape's box: the box, or a refusal where Kerf can't bound it,
        // as Swarf reads it. Before the refusal, which it uses.
        if (Calls("Boxes."))
        {
            Add(Environment.NewLine + ExportedSource.Members("Kerf.Swarf.Core.Values.Boxes.cs", 4, Uses()) + Environment.NewLine);
        }

        // Swarf's refusal and warnings (C9), where anything above refuses or warns, or sorts what Kerf threw (KerfFaults,
        // C10): only what is used of them.
        if (Calls("Refused", "Warned.", "KerfFaults."))
        {
            Add(Environment.NewLine + ExportedSource.Members("Kerf.Swarf.Core.Refused.cs", 4, Uses()) + Environment.NewLine);
        }

        // A call of a helper from the model, or from another helper, by its class's name: never a bare name the model's class
        // could hide or be hidden by.
        string Qualify(string text, string? within)
        {
            foreach (var (name, members) in groups.Where(g => g.Name != within))
            {
                foreach (var member in members)
                {
                    text = System.Text.RegularExpressions.Regex.Replace(text, $@"(?<![\w.@]){member}(?=\s*[(<])", $"{name}.{member}");
                }
            }

            return text;
        }

        qualify = text => Qualify(text, null);
        if (added.Length == 0)
        {
            return "";
        }

        // Each helper class's own text is qualified against the others'.
        var all = added.ToString();
        foreach (var (name, _) in groups)
        {
            var start = all.IndexOf($"    private static class {name}" + Environment.NewLine, StringComparison.Ordinal);
            var end = all.IndexOf(Environment.NewLine + "    }" + Environment.NewLine, start, StringComparison.Ordinal);
            all = all[..start] + Qualify(all[start..end], name) + all[end..];
        }

        return Environment.NewLine + "    " + HelpersHeading + Environment.NewLine + all;
    }

    /// <summary>The nested classes and types Swarf may write into the exported class, whose names no Kerf or System type a
    /// program names may share (a test holds it).</summary>
    public static readonly IReadOnlyList<string> HelperClasses =
    [
        "Attempts", "HolePlaces", "Places", "ModelEdges", "SketchFollow", "SketchDerived", "FeatureDepth", "Overhangs", "FaceRules", "PartTurns", "Threads", "NutTraps", "Imported", "SketchBooleans", "Booleans",
        "Checks", "Steps", "Frames", "Refused", "Warning", "Warned", "AlongAPath", "SpaceCurves", "Assemblies", "InnerParts", "JointFrames", "Joints", "FrameMemory", "PartPlaces", "KeptWays", "Bills", "Clashes", "MeshMeeting", "Lists", "SketchPlanes", "Lofts", "Surfaces", "Patches", "FaceCurves", "SelfCrossing", "ThickenedFaces", "Sweeping", "Lettering", "Losses", "Shells", "FaceMoves", "SketchShapes", "Covering", "Sections", "Projections", "Placing", "SwarfMesh", "BrepFile", "ExactSolids", "MeshCheck", "MeshSolids", "SketchFaces", "PointNames", "Instance",
    ];

    /// <summary>What the model calls of each helper class written as text: its entry points, qualified by the class's name
    /// where the model calls them.</summary>
    private static readonly IReadOnlyDictionary<string, string[]> Entries = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Attempts"] = ["Try"],
        ["HolePlaces"] = ["HoleLocations", "ThroughDepth", "Drilled"],
        ["Places"] = ["GroupPlace"],
        ["ModelEdges"] = ["SketchEdge", "SketchModelEdge"],
        ["Imported"] = ["ImportedStep", "ImportedBrep", "ImportedFreeCad", "ImportedStl", "MeshSolid", "MeshAsSolid", "SolidsOf", "SolidIfMesh", "Mended", "DrawingRegions", "DrawingUnited"],
        ["Steps"] = ["EdgesOf", "OuterEdgesOf", "HoleEdgesOf", "Chain", "Near", "MadeBy", "MadeEdges", "MadeFaces", "Maker"],
        ["Frames"] = ["FaceFrame", "FaceCentre", "EdgeAxis", "FaceAxis", "AxisThrough", "SketchAxis", "FramePlaced", "FrameMoved", "FrameTurned", "OnePlane",
                      "PlaneBetween", "AxisAlong", "DirectionOf"],
    };

    /// <summary>The names Swarf's helpers take in the exported class: its nested classes and types, and what the model
    /// calls of them. A maker's function is never named one of them (<see cref="Writer.MethodName"/>), so no call of the
    /// model's is taken for another's.</summary>
    internal static readonly IReadOnlySet<string> Reserved = new HashSet<string>(
        Entries.Values.SelectMany(e => e).Concat(HelperClasses).Append("Build"), StringComparer.Ordinal);

    // Which group a selector's step takes, where a number gives it (D5): counted as the graph counts, from 0, or from
    // the end when negative. Kerf's groups take an index or an index from the end, and a number is neither until read.
    private const string GroupPlaceCode = """

            /// <summary>A group's place from a number: from 0, or from the end when negative (-1 is the last).</summary>
            private static Index GroupPlace(double place) =>
                place != Math.Floor(place) ? throw new Refused("swarf.bad-selector", $"A group's place is a whole number, not {place}.")
                : place < 0 ? ^(int)(-place) : (int)place;

        """;

    // A node an "is error" node tests can't simply throw where it is computed, as C# would; it is kept as an attempt,
    // whose Value rethrows Kerf's own failure for the nodes that use it, and whose Failed the test reads (C8, C10).
    private const string AttemptCode = """

            /// <summary>A value that may have failed: <c>Failed</c> says whether; <c>Value</c> rethrows the failure.</summary>
            public readonly struct Attempt<T>
            {
                private readonly T _value;
                private readonly Exception? _error;

                public Attempt(T value, Exception? error) => (_value, _error) = (value, error);

                public bool Failed => _error is not null;

                public T Value
                {
                    get
                    {
                        if (_error is not null)
                        {
                            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(_error);
                        }

                        return _value;
                    }
                }
            }

            private static Attempt<T> Try<T>(Func<T> make)
            {
                try
                {
                    return new Attempt<T>(make(), null);
                }
                catch (Exception e)
                {
                    return new Attempt<T>(default!, e);
                }
            }

        """;

    /// <summary>What a value is, as far as the exporter can tell before running: its kind, and for a group its
    /// named nodes' and for a list its items', so a path's result can be cast to its C# type.</summary>
    private sealed record Shape(ValueKind Kind, IReadOnlyDictionary<string, Shape>? Named = null, Shape? Item = null)
    {
        /// <summary>A group's shape (Flow.ShapeOf): the C# of its last node that makes one, used where a shape goes.</summary>
        public (string Expression, Shape Shape)? Made { get; init; }

        /// <summary>Why a group's shape can't be written where it is (a call's group whose shape node has no name), said
        /// as the export's refusal where it is used as a shape.</summary>
        public string? Unreached { get; init; }

        /// <summary>
        /// For a selection the exporter can follow to its shape (D4 of docs/format-4.md: an inline selector, a selector
        /// node, a named reference to one): that shape's C#, so Kerf's call is written as it always was,
        /// <c>Fillet(plate, plate.Edges()…, 6)</c>. Null where it can't, or where the selection is <see cref="Carried"/>.
        /// </summary>
        public string? Of { get; init; }

        /// <summary>The kind of the shape <see cref="Of"/> is, as far as the exporter can tell: a solid, a sketch, or
        /// unknown.</summary>
        public ValueKind OfKind { get; init; } = ValueKind.Any;

        /// <summary>
        /// Whether a selection is carried with its shape, as the tuple <c>(ModelShape Of, ShapeList&lt;Edge&gt; Items)</c>
        /// (D4): where it arrives through a function's input or result, a list, a group or a branch, the graph's
        /// selection still knows its shape, and so must the C#.
        /// </summary>
        public bool Carried { get; init; }

        public bool IsSelection => Kind is ValueKind.Edges or ValueKind.Faces;

        public static Shape Unknown { get; } = new(ValueKind.Any);
    }

    /// <summary>
    /// What a block's nodes are written with: what the block works on (D3 of docs/format-4.md: the From of the if,
    /// switch or loop that owns it, or a loop's running variable), which an empty block gives; the loops' variables;
    /// what a reference to each node the block is inside means (no expression, for a node that gives its blocks nothing
    /// to work on: a group, a list, a sketch, or an if with no From); and a function's inputs.
    /// </summary>
    private sealed record Context(string? Seed, Shape? SeedShape, IReadOnlyDictionary<NodeId, string> Loops,
                                  IReadOnlyDictionary<NodeId, (string? Expression, Shape Shape)> Owners,
                                  IReadOnlyDictionary<string, (string Name, Shape Shape)>? Inputs, string Where);

    private sealed class Writer
    {
        private readonly Graph _graph;
        private readonly Registry _registry;
        private readonly Dictionary<NodeId, string> _ids = [];
        private readonly HashSet<string> _taken = new(StringComparer.Ordinal);
        private readonly HashSet<NodeId> _attempts = [];
        private readonly Dictionary<NodeId, Shape> _shapes = [];

        // What is off (D2, "Suppress"; HandingOn.Offs, the rule the evaluator reads), and the nodes that are off with nothing
        // to hand on, left out of the code: nothing refers to them, as what would is off too.
        private readonly IReadOnlyDictionary<NodeId, Off> _offs;
        private readonly HashSet<NodeId> _absent = [];

        // The plane each sketch written so far is drawn on, as C# (D10, D11): a Sketch's and a Text's, and a sketch placed,
        // offset or rounded from one, as the graph's sketch keeps it; so one of a sketch's own axes (a Revolve's vertical)
        // is worked out from it where the code runs.
        private readonly Dictionary<NodeId, string> _frames = [];

        // What each function written so far gives, where that is a selection: carried with its shape (D4), so a call's
        // result is typed as the tuple. A function not yet written gives what C# finds when it runs, as before.
        private readonly Dictionary<string, Shape> _returns = new(StringComparer.Ordinal);

        // For a function that gives a group: the name its shape node has in what it gives, or null where it has none.
        private readonly Dictionary<string, string?> _returnedShape = new(StringComparer.Ordinal);

        // Whether each sketch's plane is kept beside it as the code runs (SketchPlanes).
        private readonly bool _planes;

        public Writer(Graph graph, Registry registry, bool planes, IReadOnlyDictionary<NodeId, Value>? results = null)
        {
            _results = results;
            (_graph, _registry, _planes) = (graph, registry, planes);
            _offs = HandingOn.Offs(graph, registry);
            Name(graph.AllNodes());
            FindAttempts(graph.Nodes);
        }

        /// <summary>Whether a step asked for the plane of a sketch that the export can't follow it to.</summary>
        public bool WantsPlanes { get; private set; }

        public bool UsesAttempt { get; private set; }

        /// <summary>A maker's function's method name: its name in Pascal case, but never one of Swarf's helpers' names
        /// (<see cref="Reserved"/>), which would hide or be hidden by it: Chain becomes ChainFunction.</summary>
        public static string MethodName(string name) =>
            Identifier(name, "Function", pascal: true) is var id && Reserved.Contains(id) ? id + "Function" : id;

        /// <summary>The graph exported.</summary>
        public Graph Graph => _graph;

        /// <summary>Each node's name in the code.</summary>
        public IReadOnlyDictionary<NodeId, string> Names => _ids;

        /// <summary>
        /// What the header says of Swarf's warnings (C9): exported code has no banner, so what its own checks meet as it runs
        /// it keeps in <c>Warned.Said</c>; it checks no other (nor a selection against what was remembered), so those
        /// Swarf gave when it was exported are listed, by node, where the caller gave the results.
        /// </summary>
        public string Warned(IReadOnlyDictionary<NodeId, Value>? results, bool keeps)
        {
            var s = new StringBuilder();
            if (keeps)
            {
                s.AppendLine("// What Swarf would warn of that this program checks as it runs, and every warning Kerf gives on what it makes, is kept");
                s.AppendLine("// in Model.Warned.Said, each warning's code and words (the checks are at the end of the file); it checks no other warning.");
            }

            if (Remembered.Count > 0)
            {
                s.AppendLine("// It checks that each selection still selects what it did when it was made, element by element, as Swarf does, keeping");
                s.AppendLine("// Swarf's warning (swarf.selection-changed) where one doesn't.");
            }

            // Each call and pass checked against its own case (C14), by the way Instance keeps; so said, once, what Instance is.
            if (Remembered.Any(r => r.Body is not null))
            {
                s.AppendLine("// In a function or a loop, it checks each call's and each pass's selection against what Swarf remembers for that call");
                s.AppendLine("// or pass: Instance (at the end) keeps which call and pass the code is in, by the node ids Swarf keys them by.");
            }

            // A case kept as its call or pass was made, which Swarf notes as not checked yet: the code checks against it as
            // Swarf does, and says here that nobody has looked at it (C14).
            var asMade = Remembered.Where(r => r.Body is not null)
                .SelectMany(r => Ran(r.Body!.Cases).Where(e => e.Value.AsMade).Select(e => $"{r.Where}, {Ways.Named(_graph, e.Key)}")).ToList();
            if (asMade.Count > 0)
            {
                var listed = string.Join("; ", asMade.Take(3)) + (asMade.Count > 3 ? $"; and {asMade.Count - 3} more" : "");
                var sentence = $"{(asMade.Count == 1 ? "One case it checks against was" : $"{asMade.Count} cases it checks against were")} kept as " +
                               $"{(asMade.Count == 1 ? "its" : "their")} call or pass was made, and Swarf notes {(asMade.Count == 1 ? "it" : "them")} \"Not checked yet\" " +
                               $"({Said(listed)}): a selection that matches one is what Swarf selected then, which nobody has checked.";
                // Wrapped as the header's other lines are, short of 120 columns.
                var line = new StringBuilder("//");
                foreach (var word in sentence.Split(' '))
                {
                    if (line.Length + 1 + word.Length > 118)
                    {
                        s.AppendLine(line.ToString());
                        line.Clear().Append("//");
                    }

                    line.Append(' ').Append(word);
                }

                s.AppendLine(line.ToString());
            }

            var said = results is null ? [] : _graph.AllNodes().Where(n => _ids.ContainsKey(n.Id) && results.TryGetValue(n.Id, out _))
                .SelectMany(n => (OffValue.Shown(results[n.Id])?.Warnings ?? []).Select(w => $"//   {_ids[n.Id]}: {Said(w.Message)} ({Said(w.Code)})"))
                .Distinct(StringComparer.Ordinal).ToList();
            if (said.Count == 0)
            {
                return s.ToString();
            }

            s.AppendLine("// When it was exported, Swarf warned:");
            foreach (var line in said)
            {
                s.AppendLine(line);
            }

            return s.ToString();
        }

        /// <summary>Whether a Hole node is written, so the code needs its helpers (Holes.ExportedCode).</summary>
        public bool UsesHoles { get; private set; }

        /// <summary>What each selector the code checks remembered (D6), in the order written, with where it is: written
        /// after the model as <c>Remembered.Selection1</c> and on (C9). Outside every loop and function, its expect; inside
        /// one, the selector, whose cases (C14) are written as a table by way.</summary>
        public List<(string Where, Expectation? Expect, Selector? Body)> Remembered { get; } = [];

        // What is said in a comment above the next statement written: a selection that can't be checked, by the selector.
        private readonly List<string> _notes = [];

        /// <summary>The cases a selector's table in the code holds: every one but its function's defaults' (a way from a
        /// function's id), which only Swarf's preview reaches, never the program.</summary>
        public static List<KeyValuePair<string, CaseEntry>> Ran(CaseMap cases) =>
            [.. cases.Entries.Where(e => !e.Key.StartsWith(Function.Prefix, StringComparison.Ordinal))];

        // The functions whose bodies hold a selector in a block, directly or through the calls and loops in them: a call of
        // one is written through Instance.Call, so its body's selections are checked against that call's cases (C14).
        // Worked out to a fixed point, as functions may call each other.
        private HashSet<string>? _leading;

        private bool Leads(IEnumerable<Node> nodes)
        {
            if (_leading is null)
            {
                _leading = new HashSet<string>(StringComparer.Ordinal);
                for (var grew = true; grew;)
                {
                    grew = false;
                    foreach (var function in _graph.Functions.Where(f => !_leading.Contains(f.Id)))
                    {
                        if (Leads(function.Body))
                        {
                            _leading.Add(function.Id);
                            grew = true;
                        }
                    }
                }
            }

            return nodes.Any(n => SelectorPlace.In(n).Any() || _leading.Contains(n.Operation) || n.Blocks.Any(b => Leads(b.Nodes)));
        }

        /// <summary>Whether a sketch is written, so the code needs Kerf.Sketching.</summary>
        public bool UsesSketching { get; private set; }

        // ----- Names: every node's identifier, unique across a method, as C# needs for locals in nested blocks.

        private void Name(IEnumerable<Node> nodes)
        {
            var all = nodes.ToList();
            foreach (var node in all.Where(r => r.Name is not null))
            {
                // Names repeat in different groups (C7, scoped names): a repeat takes its group's name in front,
                // lid.body as lidBody, before a number.
                var plain = Identifier(node.Name!, "node");
                var qualified = Identifier($"{Qualifier(node.Id)} {node.Name}", "node");
                _ids[node.Id] = _taken.Contains(plain) && qualified != plain && _taken.Add(qualified) ? qualified : Unique(plain, numberFirst: false);
            }

            foreach (var node in all.Where(r => r.Name is null))
            {
                _ids[node.Id] = Unique(Identifier(Operation(node)?.NameStem ?? "node", "node"), numberFirst: true);
            }
        }

        // The groups a node is in, outermost first, as words: "base" for base.body.
        private string Qualifier(NodeId id) =>
            _graph.Find(id) is { } place
                ? string.Join(' ', place.Owners.Where(o => Operations.Flow.ScopesNames(o.Owner.Operation)).Select(o => o.Owner.Name ?? "group"))
                : "";

        // Where a model edge was when the sketch was last drawn, as the exported code holds it (SketchFollow.Was): with nothing
        // stored, its id alone, and nothing is followed.
        private static string Was(string id, Sketching.ModelEdges.Projection? stored)
        {
            static string N(double x)
            {
                var t = (x + 0.0).ToString("R", CultureInfo.InvariantCulture);
                return t.Contains('.', StringComparison.Ordinal) || t.Contains('E', StringComparison.Ordinal) ? t : t + ".0";
            }

            static string P(Kerf.Geometry.Point2D p) => $"new Point2D({N(p.X)}, {N(p.Y)})";
            var named = StringLiteral(id);
            return stored switch
            {
                { Shape: "line" } => $"new SketchFollow.Was({named}, Start: {P(stored.Points[0])}, End: {P(stored.Points[1])})",
                { Shape: "circle" } => $"new SketchFollow.Was({named}, Center: {P(stored.Points[0])}, Radius: {N(stored.Radius)})",
                { } arc => $"new SketchFollow.Was({named}, Start: {P(arc.Points[1])}, End: {P(arc.Points[2])}, Center: {P(arc.Points[0])}, Radius: {N(arc.Radius)})",
                null => $"new SketchFollow.Was({named})",
            };
        }

        private string Unique(string stem, bool numberFirst)
        {
            var candidate = numberFirst ? stem + "1" : stem;
            for (var n = 2; !_taken.Add(candidate); n++)
            {
                candidate = stem + n.ToString(CultureInfo.InvariantCulture);
            }

            return candidate;
        }

        private Operation? Operation(Node node) =>
            node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal) && _graph.Function(node.Operation) is { } f
                ? Functions.AsOperation(f)
                : _registry.Find(node.Operation);

        // The nodes "is error" nodes test, which are kept as attempts.
        private void FindAttempts(IEnumerable<Node> nodes)
        {
            var list = nodes.ToList();
            for (var i = 0; i < list.Count; i++)
            {
                var node = list[i];
                if (node.Operation == "value.is-error" && node.Arguments.TryGetValue("value", out var a))
                {
                    if (a is NodeReference r)
                    {
                        _attempts.Add(r.Node);
                    }
                    else
                    {
                        throw new ExportException(ExportException.Unwritten, $"{Describe(node)}: \"is error\" can be exported only of a node in the graph.");
                    }
                }

                foreach (var block in node.Blocks)
                {
                    FindAttempts(block.Nodes);
                }
            }
        }

        private string Describe(Node node) => node.Name is { } n ? $"\"{n}\"" : $"A {Operation(node)?.DisplayName ?? node.Operation} node";

        // ----- The build method and functions' methods

        public string Build()
        {
            _inputNames = new HashSet<string>(StringComparer.Ordinal); // Build's parameters are nodes, named already
            var signature = new List<string>();
            var checks = new List<string>();
            foreach (var p in _graph.Nodes.Where(r => r.IsParameter && !_offs.ContainsKey(r.Id))) // a suppressed one is left out
            {
                // A Choice node's key, as text: what the cases of a driven choice switch over (D15).
                if (p.Operation == BuiltIn.ChoiceNode && p.Arguments.GetValueOrDefault("value") is Literal { Value: ChoiceValue chosen })
                {
                    signature.Add($"string {_ids[p.Id]} = {Results.String(chosen.Choice)}");
                    _shapes[p.Id] = new Shape(ValueKind.Choice);
                    continue;
                }

                if (p.Operation != "value.number" || !p.Arguments.TryGetValue("value", out var a) || a is not Literal { Value: NumberValue } n)
                {
                    throw new ExportException(ExportException.Unwritten, $"{Describe(p)}: only a number or a choice written in its node can be a parameter.");
                }

                signature.Add($"double {_ids[p.Id]} = {Literal(n, Describe(p))}"); // in mm, with what was typed beside it
                // Given as the program runs, a parameter is checked as its Number node checks what it holds (a finite number), at
                // the top, where the maker sees it; what each step takes of it is checked where the step takes it.
                checks.Add($"        {_ids[p.Id]} = Checks.Number({_ids[p.Id]}, \"Value\");");
                _shapes[p.Id] = new Shape(ValueKind.Number);
            }

            var body = new StringBuilder();
            var context = new Context(null, null, new Dictionary<NodeId, string>(), new Dictionary<NodeId, (string?, Shape)>(), null, "Node");
            var last = Nodes(_graph.Nodes, context, body, "        ");
            // A graph whose result is a group gives the group's shape (Flow.ShapeOf), as the view, the shape exports and the
            // graph's result (GraphResult) take it; a group with nothing in it that makes a shape gives its named nodes.
            if (last.Shape is { Kind: ValueKind.Group, Made: { } shapeMade })
            {
                last = shapeMade;
            }

            var s = new StringBuilder();
            s.Append("    public static ").Append(TypeOf(last.Shape)).Append(" Build(").Append(string.Join(", ", signature)).AppendLine(")");
            s.AppendLine("    {");
            foreach (var check in checks)
            {
                s.AppendLine(check);
            }

            s.Append(body);
            s.Append("        return ").Append(last.Expression).AppendLine(";");
            s.AppendLine("    }");
            return s.ToString();
        }

        /// <summary>From which input on a function's inputs are C#'s optional parameters: those after it all have a default
        /// C# can hold as a constant (a vector's can't, so it and every one before it is said in a comment).</summary>
        private static int OptionalFrom(Function function)
        {
            var optional = function.Inputs.Count;
            while (optional > 0 && function.Inputs[optional - 1] is { Default: not null } last && Default(last, function.Name) is var d && !d.StartsWith("new ", StringComparison.Ordinal))
            {
                optional--;
            }

            return optional;
        }

        /// <summary>
        /// A call of a function, its arguments as the node gives them: an input the node leaves out, which C# holds as an
        /// optional parameter, is left out of the call too, so it takes the method's default as the graph takes the input's
        /// (every input after it named); one C# can't hold as a default is written in.
        /// </summary>
        private string Call(Node node, Operation operation, Context context, IReadOnlyList<Node> nodes, int index, string where)
        {
            var function = _graph.Function(node.Operation);
            var optional = function is null ? int.MaxValue : OptionalFrom(function);
            var written = new List<string>();
            var named = false;
            for (var n = 0; n < operation.Parameters.Count; n++)
            {
                var p = operation.Parameters[n];
                if (n >= optional && !node.Arguments.ContainsKey(p.Name))
                {
                    named = true;
                    continue;
                }

                var value = Argument(operation, p, node.Arguments, context, nodes, index, where).Expression;
                written.Add(named ? $"{Identifier(p.Name, "input")}: {value}" : value);
            }

            return $"{MethodName(operation.DisplayName)}({string.Join(", ", written)})";
        }

        /// <summary>A function as a static method: its inputs the parameters, its body's last node returned.</summary>
        public string Method(Function function)
        {
            if (function.Body.Count == 0)
            {
                throw new ExportException("swarf.empty-block", $"The function \"{function.Name}\" has no nodes.");
            }

            // Every step of it off with nothing to hand on (D2, "Suppress"), but for any that never hand anything on (a reference
            // image): every call of it is off with it, written as what
            // it hands on, so the method would never be called; it is left out, as its steps are, and said.
            if (function.Body.Any(n => _offs.ContainsKey(n.Id)) && function.Body.All(n => _offs.TryGetValue(n.Id, out var off) ? !off.Passes : Operation(n)?.HandsNothingOn == true))
            {
                return $"    // The function {Said(function.Name)}: every step of it is off, so every call of it is off: left out.{Environment.NewLine}";
            }

            Name(new Graph(function.Body).AllNodes());
            FindAttempts(function.Body);
            // A selection given to a function arrives with its shape (D4): the input is the tuple, and so is a selection
            // the function gives back.
            var inputs = function.Inputs.ToDictionary(i => i.Name, i => (Identifier(i.Name, "input"), InputShape(i.Kind)), StringComparer.Ordinal);
            // Its inputs' names, which no name the export makes up in its body may take (Instance's lines: the review's N1).
            _inputNames = new HashSet<string>(inputs.Values.Select(v => v.Item1), StringComparer.Ordinal);
            var body = new StringBuilder();
            var context = new Context(null, null, new Dictionary<NodeId, string>(), new Dictionary<NodeId, (string?, Shape)>(), inputs, $"In {function.Name}, node");
            var last = Carry(Nodes(function.Body, context, body, "        "), $"In {function.Name}");
            // What it gives, where that is known (a selection with its shape, a solid, a sketch): so a call of it is typed,
            // and C# doesn't bind what uses it by the run's own type (a Box, a Sphere), which Kerf's operators aren't
            // written for. Found with suppress, where a body's last step off leaves a primitive last (the review).
            if (last.Shape.IsSelection || last.Shape.Kind is not ValueKind.Any)
            {
                _returns[function.Id] = last.Shape;
            }

            // Where it gives a group, the name its shape node is reached by in what it gives (Flow.ShapeOf), if it has one.
            if (function.Body.LastOrDefault(n => !_absent.Contains(n.Id)) is { Operation: Operations.Flow.Group } given)
            {
                _returnedShape[function.Id] = Operations.Flow.ShapeOf(given, _registry.Find, _absent.Contains) is { Name: { } shapeName, Operation: not Operations.Flow.Group } ? shapeName : null;
            }

            // C#'s optional parameters take constants only, and only after the required ones. Every call in the graph
            // gives every input (its default where the call leaves it out), so a default that C# can't hold (a vector)
            // is said in a comment instead, and so is every default before it.
            var optional = OptionalFrom(function);

            var signature = function.Inputs.Select((i, n) =>
                $"{TypeOf(inputs[i.Name].Item2)} {inputs[i.Name].Item1}" + (i.Default is null ? "" : n >= optional ? $" = {Default(i, function.Name)}" : $" /* default: {Said(Literal(i.DefaultValue!, function.Name))} */"));
            var s = new StringBuilder();
            s.AppendLine();
            s.Append("    public static ").Append(TypeOf(last.Shape)).Append(' ').Append(MethodName(function.Name))
             .Append('(').Append(string.Join(", ", signature)).AppendLine(")");
            s.AppendLine("    {");
            // A body that checks selections is the call Instance.Call is making (C14), from here: its arguments were worked
            // out where the caller is, as Swarf works them out.
            if (Leading(function.Id))
            {
                var entered = Fresh("thisCall", keep: false);
                s.Append("        using var ").Append(entered).AppendLine(" = Instance.Entered();");
            }

            s.Append(body);
            s.Append("        return ").Append(last.Expression).AppendLine(";");
            s.AppendLine("    }");
            return s.ToString();
        }

        // ----- Nodes and blocks

        /// <summary>Writes a block's nodes; gives its result: its last node's, or what it works on if it has none.</summary>
        private (string Expression, Shape Shape) Nodes(IReadOnlyList<Node> nodes, Context context, StringBuilder s, string indent)
        {
            for (var i = 0; i < nodes.Count; i++)
            {
                Node(nodes, i, context, s, indent);
            }

            // The block's result: its last node, passing over one left out (off with nothing to hand on), as the
            // evaluator does.
            if (nodes.LastOrDefault(n => !_absent.Contains(n.Id)) is { } last)
            {
                return (Use(last.Id), _shapes[last.Id]);
            }

            return context.Seed is { } seed
                ? (seed, context.SeedShape ?? Shape.Unknown)
                : nodes.Count > 0 && nodes.All(n => Operation(n)?.HandsNothingOn == true) && ReferenceEquals(nodes, _graph.Nodes)
                    ? throw new ExportException(ExportException.Nothing, "The graph holds nothing but reference images, and a picture to draw over is never part of the model, so there is nothing to export. Make something to export first.")
                : nodes.Count > 0 && nodes.All(n => Operation(n)?.HandsNothingOn == true)
                    ? throw new ExportException("swarf.empty-block", $"{context.Where}s: there is nothing here but reference images, which hand nothing on (a picture to draw over is " +
                                                                     "never part of the model), so it is as an empty block, which gives what its node works on, its From, and it has none.")
                : nodes.Count > 0
                    ? throw new ExportException(ExportException.Nothing, $"{context.Where}s: every node here is off (suppressed, or off with one that is) and hands nothing on, so there is nothing to export. Switch one back on.")
                    : throw new ExportException("swarf.empty-block", $"{context.Where}s: an empty block gives what its node works on, its From, and it has none.");
        }

        // The plane a sketch-making node's sketch is on, as the graph's sketch keeps it (SketchValue.Frame, D10): a Text's, a Section's or a
        // Project's own;
        // a Place's, a Move's or a Rotate's, its sketch's carried as its points are (Planes.Carried, written into the class
        // as FrameCarried); an Offset's, a Round corners' or a Regions' of one sketch, its sketch's; a Join's, a Cut's or an
        // Intersect's of sketches, the target's where each tool is on its plane (OnePlane throws where one isn't, as the
        // graph's result then has none). Any other has none.
        private void KeepFrame(Node node, Operation operation, Context context, IReadOnlyList<Node> nodes, int index, string where)
        {
            string? Of(string input) => FrameNode(node.Arguments.GetValueOrDefault(input)) is { } id && _frames.TryGetValue(id, out var f) ? f : null;
            string Arg(string name) => Argument(operation, operation.Parameter(name)!, node.Arguments, context, nodes, index, where).Expression;
            var frame = operation.Id switch
            {
                "sketch.text" when (node.Arguments.GetValueOrDefault("lies") as Literal)?.Value is ChoiceValue { Choice: "path" } => Of("path"),
                "sketch.text" or "sketch.superellipse" or "sketch.section" or "sketch.project" => Arg("plane"),
                "sketch.place" => Of("sketch") is { } f ? $"FramePlaced({f}, {Arg("plane")})" : null,
                "op.move" => Of("shape") is { } f ? $"FrameMoved({f}, {Arg("by")})" : null,
                "op.rotate" => Of("shape") is { } f ? $"FrameTurned({f}, {Arg("axis")}, {Arg("angle")})" : null,
                "sketch.chamfer-corners" or "sketch.hull" or "sketch.line-to-shape" => Of("sketch"),
                "sketch.full-round" => Of("edge"),
                "select.edges" => Of("select"),
                "curve.of-edges" => Of("edges"), // a curve's: the sketch it was taken from's, for text along it
                "sketch.round-corners" or "sketch.name-point" or "sketch.regions" => Of(operation.Id == "sketch.regions" ? "curves" : "sketch"),
                "op.offset" => Of("shape"),
                "op.join" or "op.cut" or "op.intersect" => Of("target") is { } f && Of("tool") is { } t ? $"OnePlane({f}, {t})" : null,
                _ => null,
            };
            if (frame is not null)
            {
                _frames[node.Id] = frame;
            }
        }

        // The same as the code runs, for its sketch to keep (SketchPlanes): the plane written, where the export follows it, else what the
        // sketch it is made from has kept. Null for a node whose sketch has none. By KeepFrame's list, and never a refusal: a Join of
        // sketches on two planes is on none, and only what needs a plane minds.
        private string? PlaneAsItRuns(Node node, Operation operation, Context context, IReadOnlyList<Node> nodes, int index, string where)
        {
            string Arg(string name) => Argument(operation, operation.Parameter(name)!, node.Arguments, context, nodes, index, where).Expression;
            string? Given(string input)
            {
                var argument = node.Arguments.GetValueOrDefault(input);
                argument = argument is Selector selector ? selector.Of : argument; // of whose edges, not the selection, which would be checked twice
                if (argument is null or Graphs.Literal or Graphs.ArgumentList)
                {
                    return null;
                }

                var (expression, shape) = Value(argument, false, context, nodes, index, where);
                return shape.Kind is ValueKind.Part or ValueKind.Surface ? null : shape is { IsSelection: true, Carried: false } ? shape.Of : expression;
            }

            var single = operation.Id switch
            {
                "sketch.text" when (node.Arguments.GetValueOrDefault("lies") as Literal)?.Value is ChoiceValue { Choice: "path" } => "path",
                "sketch.place" or "sketch.chamfer-corners" or "sketch.hull" or "sketch.line-to-shape" or "sketch.round-corners" or "sketch.name-point" => "sketch",
                "sketch.full-round" => "edge",
                "curve.of-edges" => "edges",
                "op.move" or "op.rotate" or "op.offset" => "shape",
                _ => null,
            };
            if (operation.Id is "op.join" or "op.cut" or "op.intersect")
            {
                return Given("target") is { } target && Given("tool") is { } tool ? $"SketchPlanes.Shared({target}, {tool})" : null;
            }

            if (operation.Id == "sketch.regions")
            {
                return Given("curves") is { } curves ? $"SketchPlanes.Shared({curves})" : null;
            }

            // One written through a Join would refuse sketches on two planes (OnePlane), where here they are only on none.
            return _frames.TryGetValue(node.Id, out var plane) && !plane.Contains("OnePlane(", StringComparison.Ordinal) ? plane
                : single is null || Given(single) is not { } given ? null
                : operation.Id switch
                {
                    "sketch.place" => $"SketchPlanes.Moved({given}, p => FramePlaced(p, {Arg("plane")}))",
                    "op.move" => $"SketchPlanes.Moved({given}, p => FrameMoved(p, {Arg("by")}))",
                    "op.rotate" => $"SketchPlanes.Moved({given}, p => FrameTurned(p, {Arg("axis")}, {Arg("angle")}))",
                    _ => $"SketchPlanes.Of({given})",
                };
        }

        // The node an argument gives a sketch from, where it is one the export has written: a reference, or a path into a
        // group's or a list's own nodes (@parts.profile, @profiles[1]), which are written in place.
        private NodeId? FrameNode(Argument? argument)
        {
            switch (argument)
            {
                case NodeReference r:
                    return Shaped(r.Node);
                case Selector selector: // a selection's sketch is the one it is made of (SelectionValue.Frame)
                    return FrameNode(selector.Of);
                case PathReference { Root: NodeReference root } path:
                {
                    var at = root.Node;
                    foreach (var step in path.Steps)
                    {
                        var owner = _graph.Find(at)?.Node;
                        var block = owner?.Operation switch
                        {
                            Operations.Flow.Group => owner.Block("nodes")?.Nodes,
                            Operations.Flow.List => owner.Block("items")?.Nodes,
                            _ => null,
                        };
                        var next = (block, step) switch
                        {
                            ({ } b, NameStep n) => b.FirstOrDefault(x => x.Name == n.Name),
                            ({ } b, IndexStep i) when i.Position >= 0 && i.Position < b.Count => b[i.Position],
                            _ => null,
                        };
                        if (next is null)
                        {
                            return null;
                        }

                        at = next.Id;
                    }

                    return Shaped(at);
                }

                default:
                    return null;
            }

            // A group gives its shape's sketch (Flow.ShapeOf), as the graph gives it.
            NodeId Shaped(NodeId id) => ShapeNode(id);
        }

        /// <summary>The node whose shape a node gives: itself, or for a group its shape's node (Flow.ShapeOf, passing over
        /// what is left out), as deep as groups nest.</summary>
        private NodeId ShapeNode(NodeId id)
        {
            for (var guard = 0; guard < 256 && _graph.Find(id)?.Node is { Operation: Operations.Flow.Group } group &&
                                Operations.Flow.ShapeOf(group, _registry.Find, _absent.Contains) is { } made; guard++)
            {
                id = made.Id;
            }

            return id;
        }

        // The plane of the sketch a node is given, as C#, for one of that sketch's own axes; refused, saying so, where the
        // export can't follow it (a sketch come through a function's input or out of a call, a loop's pass, a branch, a
        // join of a list of sketches), rather than written to give another axis.
        private string FrameOf(Argument? sketch, Parameter parameter, string where, SketchFrame frame) =>
            FrameNode(sketch) is { } id && _frames.TryGetValue(id, out var plane)
                ? plane
                : throw new ExportException(ExportException.Unwritten, $"{where}: its axis is {frame.Words}, and the C# export can't follow its {parameter.DisplayName}'s plane here: it follows " +
                                            "a Sketch's or a Text's, through Place, Move, Rotate, Offset, Round corners, Regions and a Join, Cut or Intersect of " +
                                            "two sketches, and through a group's or a list's own nodes, but not a function's input or result, a loop's pass or " +
                                            "a branch. Choose a fixed axis to export it.");

        // Whether a path steps by place through a list one of whose items is left out (off with nothing to hand on).
        private bool ThroughAList(PathReference path)
        {
            if (_absent.Count == 0 || path.Root is not NodeReference root)
            {
                return false;
            }

            var at = root.Node;
            foreach (var step in path.Steps)
            {
                var owner = _graph.Find(at)?.Node;
                var block = owner?.Operation switch
                {
                    Operations.Flow.Group => owner.Block("nodes")?.Nodes,
                    Operations.Flow.List => owner.Block("items")?.Nodes,
                    _ => null,
                };
                if (owner?.Operation == Operations.Flow.List && block is not null && step is IndexStep && block.Any(n => _absent.Contains(n.Id)))
                {
                    return true;
                }

                var next = (block, step) switch
                {
                    ({ } b, NameStep n) => b.FirstOrDefault(x => x.Name == n.Name),
                    ({ } b, IndexStep i) when i.Position >= 0 && i.Position < b.Count => b[i.Position],
                    _ => null,
                };
                if (next is null)
                {
                    return false;
                }

                at = next.Id;
            }

            return false;
        }

        // Whether any sketch in the graph has a named point, and there is a loft to join at one.
        private bool Named => _named ??= _graph.EveryNode().Any(n => n.Operation is "sketch.name-point" or Sketching.SketchNodes.RelationPrefix + Sketching.SketchNodes.NameKind) &&
                                         _graph.EveryNode().Any(n => n.Operation is "op.loft" or BuiltIn.SurfaceLoftId);

        private bool? _named;

        private string Use(NodeId id) => _attempts.Contains(id) ? $"{_ids[id]}.Value" : _ids[id];

        private Shape ShapeOf(NodeId id) => _shapes.TryGetValue(id, out var shape) ? shape : Shape.Unknown;

        private void Node(IReadOnlyList<Node> nodes, int index, Context context, StringBuilder s, string indent)
        {
            var node = nodes[index];
            var where = $"{context.Where} \"{node.Name ?? Operation(node)?.DisplayName ?? node.Operation}\"";
            var operation = Operation(node) ?? throw new ExportException("swarf.unknown-operation", $"{where}: there is no operation \"{node.Operation}\".");
            var id = _ids[node.Id];
            if (node.IsParameter && context.Inputs is null && !_offs.ContainsKey(node.Id))
            {
                return; // a parameter of the build method, declared in its signature
            }

            if (_offs.TryGetValue(node.Id, out var off))
            {
                Suppressed(node, off, context, nodes, index, s, indent, where);
                return;
            }

            if (Flow.HasBlocks(operation))
            {
                Blocks(node, operation, nodes, index, context, s, indent);
                return;
            }

            // A reference image is never part of the model: a comment naming its file, no more, and nothing can use it.
            if (operation.HandsNothingOn)
            {
                var file = node.Arguments.GetValueOrDefault("file") is Graphs.Literal { Value: FileValue named } ? named.Name : null;
                s.Append(indent).Append("// ").Append(Said(node.Name ?? "A reference image")).Append(": a picture to draw over in Swarf")
                 .Append(file is null ? "" : $", {Said(file)}")
                 .AppendLine(", never part of the model.");
                _absent.Add(node.Id);
                return;
            }

            var inner = context;
            string expression;
            Shape shape;
            if (node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal))
            {
                expression = Call(node, operation, inner, nodes, index, where);
                // A call whose body checks selections runs as this call's instance (C14), so they are checked against its cases.
                if (Leading(node.Operation))
                {
                    expression = $"Instance.Call({StringLiteral(node.Id.Value)}, {StringLiteral(InstanceName(node.Id))}, () => {expression})";
                }
                shape = _returns.GetValueOrDefault(node.Operation) ?? new Shape(operation.Output); // a selection a function gives comes back with its shape
                // A group a call gives: its shape is what the call gives under its shape node's name, never the function's
                // own local, which isn't in scope here; where that node has no name, using it as a shape is refused.
                if (shape.Kind == ValueKind.Group && shape.Made is not null)
                {
                    shape = _returnedShape.TryGetValue(node.Operation, out var key) && key is not null && shape.Named?.GetValueOrDefault(key) is { } member
                        ? shape with { Made = ($"(({TypeOf(member)}){_ids[node.Id]}[{StringLiteral(key)}])", member) }
                        : shape with
                        {
                            Made = null,
                            Unreached = $"{where}: the group a call of {operation.DisplayName} gives has its shape in a node with no name, which the exported code can't reach; " +
                                        "name that node (its last that makes a shape) to export this.",
                        };
                }
            }
            else if (BuiltIn.IsSelectorNode(operation.Id))
            {
                // A named selection: its selector's C#, and the shape it is of, which whatever uses it by name writes.
                (expression, shape) = Value(node.Arguments.GetValueOrDefault("select") ?? throw new ExportException("swarf.missing-argument", $"{where}: {operation.DisplayName} needs its selector."),
                    false, inner, nodes, index, where);
            }
            else
            {
                expression = Expression(operation, node.Arguments, inner, nodes, index, where, out var makes);
                shape = operation.Id == "list.push" ? new Shape(ValueKind.List) : new Shape(makes);
            }

            UsesHoles |= operation.Id == "op.hole";
            _shapes[node.Id] = shape;
            KeepFrame(node, operation, inner, nodes, index, where);
            if (_planes && (shape.Kind is ValueKind.Sketch or ValueKind.Curve or ValueKind.Any) && PlaneAsItRuns(node, operation, inner, nodes, index, where) is { } on)
            {
                expression = $"SketchPlanes.On<{TypeOf(shape)}>({expression}, {on})";
            }

            // No rule chosen yet (D7): the statement gives the shape unchanged, as the node does, and a comment keeps the
            // node's warning, so the code says why a fillet rounds nothing.
            if (Unchosen(operation, node.Arguments) is var (lead, unchosen, _))
            {
                s.Append(indent).Append("// No ").Append(unchosen.Selects == Selects.Edges ? "edges" : "faces").Append(" chosen yet: ").Append(lead.NothingChosen).AppendLine(".");
            }

            Notes(s, indent);
            if (_attempts.Contains(node.Id))
            {
                UsesAttempt = true;
                s.Append(indent).Append("var ").Append(id).Append(" = Try(() => ").Append(expression).AppendLine(");");
            }
            else
            {
                s.Append(indent).Append(TypeOf(shape)).Append(' ').Append(id).Append(" = ").Append(expression).AppendLine(";");
            }
        }

        /// <summary>
        /// A node that is off (D2, "Suppress"), left out of the code as the model is without it, and said in a comment: one
        /// that hands on what it works on is that, by its own name, so what uses it reads as before; one with nothing to
        /// hand on is left out, and so is everything that would use it.
        /// </summary>
        private void Suppressed(Node node, Off off, Context context, IReadOnlyList<Node> nodes, int index, StringBuilder s, string indent, string where)
        {
            var label = node.Name ?? $"a {Operation(node)?.DisplayName ?? node.Operation}";
            var root = _graph.Find(off.Root)?.Node is { } r ? r.Name ?? $"a {Operation(r)?.DisplayName ?? r.Operation}" : "a node";
            var said = off.Root == node.Id ? $"{label} is suppressed" : $"{label} is off with {root}, which is suppressed";
            if (!off.Passes || HandingOn.BaseOf(_graph, _registry, node) is not { } @base)
            {
                s.Append(indent).Append("// ").Append(Said(said)).AppendLine(", and hands nothing on: left out.");
                _absent.Add(node.Id);
                return;
            }

            var (expression, shape) = Value(@base.Reference, false, context, nodes, index, where);
            _shapes[node.Id] = shape;
            if (FrameNode(@base.Reference) is { } framed && _frames.TryGetValue(framed, out var frame))
            {
                _frames[node.Id] = frame;
            }

            s.Append(indent).Append("// ").Append(Said(said)).AppendLine(": left out, handing on what it works on.");
            s.Append(indent).Append(TypeOf(shape)).Append(' ').Append(_ids[node.Id]).Append(" = ").Append(expression).AppendLine(";");
        }

        // Whether a list in the graph is made without an item that is off, and there is a loft, a curve through points, a Patch or an Enclose to say so. Then every such list
        // is written with what it was made without (Lists), which goes with it wherever it is handed on, as it does in the graph; the
        // rest read as they did.
        private bool Leaves => _leaves ??= _graph.EveryNode().Any(n => n.Operation is "op.loft" or "curve.polyline" or "curve.spline" or BuiltIn.SurfaceLoftId or BuiltIn.PatchId or BuiltIn.EncloseId or BuiltIn.OpeningId or BuiltIn.OnFacesId) &&
                                           _graph.EveryNode().Any(n => n.Operation == Operations.Flow.List && (n.Block("items")?.Nodes ?? []).Any(IsLeftOut));

        private bool? _leaves;

        private bool IsLeftOut(Node item) => _offs.TryGetValue(item.Id, out var off) && !off.Passes && Operation(item)?.HandsNothingOn != true;

        // ----- Selections and their shapes (D4)

        /// <summary>
        /// No rule chosen yet (D7): the input whose selector has none where the node then gives a shape unchanged, by the
        /// evaluator's two rules: its base is the selection, and it gives the selection's shape (a Fillet); or it carries
        /// another shape on, and gives that (an Extrude or a Thicken of faces joined to its target).
        /// </summary>
        private static (Parameter Lead, Selector Selector, bool Carries)? Unchosen(Operation operation, IReadOnlyDictionary<string, Argument> arguments)
        {
            if (operation.Base(arguments) is not { } @base)
            {
                return null;
            }

            if (Chain.IsSelection(@base.Kind))
            {
                // Another selection with no rule either (a Place against's Against) is a missing input to the node, which
                // fails before it gives its shape unchanged: so the code is refused as the node fails, not written giving it.
                var other = operation.Parameters.Any(p => p != @base && Chain.IsSelection(p.Kind) && !p.Optional && operation.Uses(p, arguments) &&
                                                          arguments.GetValueOrDefault(p.Name) is Selector { Steps: null });
                return !other && arguments.GetValueOrDefault(@base.Name) is Selector { Steps: null } own ? (@base, own, false) : null;
            }

            return Chain.IsShape(@base.Kind) && operation.Parameters.FirstOrDefault(p => p is { Lead: true, NothingChosen: not null } &&
                                                                                        arguments.GetValueOrDefault(p.Name) is Selector { Steps: null }) is { } lead
                ? (lead, (Selector)arguments[lead.Name], true)
                : null;
        }

        /// <summary>What a function's input or result of a kind is: a selection is carried with its shape.</summary>
        private static Shape InputShape(ValueKind kind) => new(kind) { Carried = kind is ValueKind.Edges or ValueKind.Faces };

        /// <summary>
        /// A value as it goes where the exporter can't follow a selection to its shape afterwards: into a function, a
        /// list, a group, or out of a branch (D4). A selection becomes the tuple of its shape and its edges or faces;
        /// anything else is given back as it is.
        /// </summary>
        private static (string Expression, Shape Shape) Carry((string Expression, Shape Shape) value, string where)
        {
            if (!value.Shape.IsSelection || value.Shape.Carried)
            {
                return value;
            }

            return value.Shape.Of is { } of
                ? ($"((ModelShape){of}, {value.Expression})", new Shape(value.Shape.Kind) { Carried = true })
                : throw new ExportException(ExportException.Unwritten, $"{where}: Swarf can't tell which shape this selection is of, to carry it.");
        }

        /// <summary>A selection's edges or faces, as Kerf's calls take them: a carried one's items.</summary>
        private static string Items((string Expression, Shape Shape) value) => value.Shape.Carried ? $"{value.Expression}.Items" : value.Expression;

        /// <summary>The solid a selection is of, as C#, for an operation that reshapes it (a fillet): followed to its
        /// node where the exporter can, else read from the tuple that carries it.</summary>
        private string SolidOf((string Expression, Shape Shape) value, string where) => value.Shape switch
        {
            { Carried: true } => $"(Part){value.Expression}.Of",
            { Of: { } of, OfKind: ValueKind.Part } => of,
            { Of: not null, OfKind: ValueKind.Sketch } => throw new ExportException("swarf.wrong-argument", $"{where}: it works on a solid's edges or faces, and these are a sketch's."),
            { Of: { } of, OfKind: var kind } when kind == ValueKind.Surface || MakesSurfaces => NoSurface(of, kind, value.Shape.Kind),
            { Of: { } of } => $"(Part){of}",
            _ => throw new ExportException(ExportException.Unwritten, $"{where}: Swarf can't tell which solid this selection is of."),
        };

        // The solid a selection is of, where that is a surface or may turn out to be one: its edges and faces aren't selected, so
        // the graph's refusal is thrown here.
        private static string NoSurface(string of, ValueKind kind, ValueKind selects)
        {
            var what = selects == ValueKind.Edges ? "edges" : "faces";
            return kind == ValueKind.Surface
                ? $"Refused.Throw<Part>(\"{Parameter.SurfaceNotTaken}\", \"The {what} are selected of a solid or a sketch, not a surface: a surface has no thickness and encloses nothing.\", {StringLiteral(Parameter.InsteadOfSurface)})"
                : $"(Part)Surfaces.Selectable({of}, \"{what}\")";
        }

        /// <summary>
        /// A node with blocks, as the matching C# (C8). Flow: its identifier is declared first and holds its result; for
        /// a loop, the running result, which starts as its From and which the block's nodes use by the loop's own name.
        /// A group or list: its nodes, then the dictionary or list made of them.
        /// </summary>
        private void Blocks(Node node, Operation operation, IReadOnlyList<Node> nodes, int index, Context context, StringBuilder s, string indent)
        {
            var id = _ids[node.Id];
            var where = $"{context.Where} \"{node.Name ?? operation.DisplayName}\"";
            var outer = context; // its own arguments are written where the node is, not where its blocks' nodes are
            string Arg(string name) => Argument(operation, operation.Parameter(name)!, node.Arguments, outer, nodes, index, where).Expression;
            var inner = indent + "    ";

            // What an if, a switch or a loop works on (D3 of docs/format-4.md): its From, which an empty branch gives,
            // a loop's running variable starts as, and a reference to the node from inside its blocks means. A group, a
            // list and a sketch give their nodes nothing, so neither does what they are inside reach through them.
            if (Operations.Flow.TakesFrom(operation.Id) && node.Arguments.ContainsKey(Operations.Flow.From))
            {
                var from = Argument(operation, operation.Parameter(Operations.Flow.From)!, node.Arguments, context, nodes, index, where);
                context = context with { Seed = from.Expression, SeedShape = from.Shape };
            }
            else
            {
                context = context with { Seed = null, SeedShape = null };
            }

            // A loop's running result that is a selection is carried with its shape from the start (D4): each pass may
            // give a selection of another shape, and the running variable has one type.
            if (operation.Id is Operations.Flow.Repeat or Operations.Flow.While or Operations.Flow.Until && context.Seed is { } start)
            {
                var carried = Carry((start, context.SeedShape ?? Shape.Unknown), where);
                context = context with { Seed = carried.Expression, SeedShape = carried.Shape };
            }

            var ownerAsSeed = With(context.Owners, node.Id, (context.Seed, context.SeedShape ?? Shape.Unknown));

            if (operation.Id == Operations.Flow.Assembly)
            {
                Assembly(node, where, context with { Owners = ownerAsSeed }, s, indent);
                return;
            }

            if (operation.Id == Operations.Flow.Sketch)
            {
                // Its Number nodes in place, as a group's are; then the same calls on Kerf's
                // ConstrainedSketch (C20, docs/sketch-nodes.md), each dimension's value from what it refers to.
                var inside = Sketching.SketchNodes.NodesOf(node);
                for (var i = 0; i < inside.Count; i++)
                {
                    if (Sketching.SketchNodes.InSketchOnly(inside[i].Operation))
                    {
                        continue;
                    }

                    if (Sketching.SketchNodes.UsesSolve(node, inside[i].Id))
                    {
                        throw new ExportException(ExportException.Unwritten, $"{where}: \"{inside[i].Name ?? inside[i].Operation}\" is worked out from the sketch's solve, which " +
                                                  "the C# export can't write.");
                    }

                    Node(inside, i, context with { Owners = ownerAsSeed }, s, indent);
                }

                var plans = Sketching.SketchNodes.Values(node);
                var sized = Sketching.SketchNodes.Sizes(node);
                var expressions = new Dictionary<string, string>(StringComparer.Ordinal);
                string? Key(Node constraint, Argument argument)
                {
                    // A pattern's or an offset's size (C20): its expression, as the parameter takes it.
                    if (sized.FirstOrDefault(z => z.Node == constraint.Id && ReferenceEquals(z.Argument, argument)) is { Parameter: { } size })
                    {
                        if (Sketching.SketchNodes.DependsOnSolve(node, argument))
                        {
                            throw new ExportException("swarf.sketch-value", $"{where}: {constraint.Name ?? constraint.Operation}'s {size} is worked out from the sketch's own solve, which it sizes.");
                        }

                        var place = Enumerable.Range(0, inside.Count).First(k => inside[k].Id == constraint.Id);
                        var made = Operations.Registry.Default.Find(constraint.Operation)!;
                        var written = Argument(made, made.Parameter(size)!, new Dictionary<string, Argument> { [size] = argument },
                            context with { Owners = ownerAsSeed }, inside, place, where).Expression;
                        var named = argument is NodeReference ownRef && inside.FirstOrDefault(n => n.Id == ownRef.Node) is { Name: { } local } ? local : $"value{expressions.Count + 1}";
                        expressions[named] = written;
                        return named;
                    }

                    if (!plans.TryGetValue(constraint.Id, out var plan))
                    {
                        return null;
                    }

                    if (plan.Problem is { } why)
                    {
                        throw new ExportException("swarf.sketch-value", $"{where}: {constraint.Name ?? constraint.Operation} can't take its value: {why}");
                    }

                    var at = Enumerable.Range(0, inside.Count).First(k => inside[k].Id == constraint.Id);
                    var dimension = Operations.Registry.Default.Find(constraint.Operation)!;
                    var expression = Argument(dimension, dimension.Parameter("value")!, new Dictionary<string, Argument> { ["value"] = plan.Argument! },
                        context with { Owners = ownerAsSeed }, inside, at, where).Expression;
                    // Named as in the graph where it's one of the sketch's own (Kerf's messages and ids read the same).
                    var key = plan.Argument is NodeReference r && inside.FirstOrDefault(n => n.Id == r.Node) is { Name: { } own } ? own : $"value{expressions.Count + 1}";
                    expressions[key] = expression;
                    return key;
                }

                // Its geometry and constraint nodes, through the drawing's text form, as the evaluator solves them.
                var written = Sketching.SketchNodes.Text(node, Key);
                if (written.Problem is { } unwritable)
                {
                    throw new ExportException("swarf.drawing", $"{where}: {unwritable}");
                }

                var (drawing, problem) = Sketching.Drawing.Read(written.Text);
                if (drawing is null)
                {
                    throw new ExportException("swarf.drawing", $"{where}: {problem}");
                }

                string Dimension(string name) =>
                    expressions.TryGetValue(name, out var expression) ? expression : throw new ExportException(ExportException.Unwritten, $"{where}: there's no value called {name}.");
                UsesSketching = true;
                // Drawn in its own XY, then put on its plane (D11), as the evaluator does: as it is on XY written in.
                var plane = node.Arguments.ContainsKey("plane") ? Arg("plane") : "Frame3D.XY";
                var literal = node.Arguments.GetValueOrDefault("plane") switch
                {
                    Literal { Value: var v } => v,
                    null => operation.Parameter("plane")?.Default,
                    _ => null, // a face, a node, a plane moved: put where it is worked out to be
                };

                // Each model edge's edge (F11b), as the evaluator takes it: its selector's one edge, in the sketch's own
                // coordinates, for Kerf's Project; and where it was when the sketch was last drawn, written in beside the
                // drawing, so the code follows the model edges from there as the app does, at any values (C9, C20).
                var edges = new Dictionary<string, string>(StringComparer.Ordinal);
                var was = new List<string>();
                var names = Sketching.SketchNodes.Names(node);
                for (var i = 0; i < inside.Count; i++)
                {
                    if (!Sketching.ModelEdges.Is(inside[i]))
                    {
                        continue;
                    }

                    var modelEdge = Operations.Registry.Default.Find(inside[i].Operation)!;
                    var selected = Argument(modelEdge, modelEdge.Parameter(Sketching.ModelEdges.Of)!, inside[i].Arguments, context with { Owners = ownerAsSeed }, inside, i, where);
                    var items = Items(selected);
                    edges[names[inside[i].Id]] = literal is PlaneValue { Key: "XY" } ? $"SketchEdge({items})" : $"SketchEdge({items}, {Wrapped(plane)})";
                    was.Add(Was(names[inside[i].Id], Sketching.ModelEdges.Projection.Stored(inside[i])));
                }

                string? held = null;
                if (was.Count > 0)
                {
                    held = Unique(id + "Was", numberFirst: false);
                    s.Append(indent).Append("var ").Append(held).AppendLine(" = new SketchFollow.Was[]").Append(indent).AppendLine("{");
                    foreach (var w in was)
                    {
                        s.Append(indent).Append("    ").Append(w).AppendLine(",");
                    }

                    s.Append(indent).AppendLine("};");
                }

                string Edge(string name) => edges.TryGetValue(name, out var edge) ? edge : throw new ExportException(ExportException.Unwritten, $"{where}: there's no model edge called {name}.");
                _shapes[node.Id] = new Shape(ValueKind.Sketch);
                _frames[node.Id] = plane;
                string Placed(string sketch) => _planes ? $"SketchPlanes.On<Sketch>({BuiltIn.OnPlane(sketch, plane, literal)}, {plane})" : BuiltIn.OnPlane(sketch, plane, literal);
                if (drawing.Lines.Count == 0)
                {
                    // Nothing drawn yet: an empty sketch, as the evaluator gives.
                    s.Append(indent).Append(TypeOf(ValueKind.Sketch)).Append(' ').Append(id).Append(" = ").Append(Placed("new Sketch(Enumerable.Empty<Shape>())")).AppendLine(";");
                    return;
                }

                if (drawing.Points.Count == 0 && drawing.Loose.Count == 0 && drawing.PointsNamed.Count == 0)
                {
                    s.Append(indent).Append(TypeOf(ValueKind.Sketch)).Append(' ').Append(id).Append(" = ").Append(Placed(drawing.CSharp(Dimension, indent, Edge, held, Sketching.SketchNodes.EveryClosedPath(node)))).AppendLine(";");
                    return;
                }

                // Its points, and its points' names, need the solution as well as its faces, so the solution is held first.
                var solved = Unique(id + "Solved", numberFirst: false);
                s.Append(indent).Append("var ").Append(solved).Append(" = ").Append(drawing.CSharpSolved(Dimension, indent, Edge, held)).AppendLine(";");
                s.Append(indent).Append(TypeOf(ValueKind.Sketch)).Append(' ').Append(id).Append(" = ").Append(Placed(drawing.CSharpNamed(drawing.CSharpWithPoints(solved, Sketching.SketchNodes.EveryClosedPath(node)), solved))).AppendLine(";");
                return;
            }

            if (operation.Id is Operations.Flow.Group or Operations.Flow.List)
            {
                // The nodes are written in place (their names are unique in the method, so no braces are needed); the
                // structure is made from them.
                var block = node.Block(operation.Id == Operations.Flow.Group ? "nodes" : "items")?.Nodes ?? [];
                for (var i = 0; i < block.Count; i++)
                {
                    Node(block, i, context with { Owners = ownerAsSeed }, s, indent); // an empty object or list is fine
                }

                if (operation.Id == Operations.Flow.Group)
                {
                    // A selection kept in a group or a list is kept with its shape (D4), and read back with it.
                    var named = block.Where(r => r.Name is not null && !_absent.Contains(r.Id)).ToList();
                    var kept = named.ToDictionary(r => r.Name!, r => Carry((Use(r.Id), ShapeOf(r.Id)), where), StringComparer.Ordinal);
                    var members = kept.ToDictionary(k => k.Key, k => k.Value.Shape, StringComparer.Ordinal);
                    _shapes[node.Id] = new Shape(ValueKind.Group, members)
                    {
                        Made = Operations.Flow.ShapeOf(node, _registry.Find, _absent.Contains) is not { } made ? null
                            : ShapeOf(made.Id) is { Kind: ValueKind.Group, Made: var nested } ? nested // a group ending in a group has that one's
                            : (Use(made.Id), ShapeOf(made.Id)),
                    };
                    var make = new StringBuilder("ImmutableDictionary<string, object>.Empty");
                    foreach (var r in named)
                    {
                        make.Append($".SetItem({StringLiteral(r.Name!)}, {kept[r.Name!].Expression})");
                    }

                    s.Append(indent).Append(TypeOf(ValueKind.Group)).Append(' ').Append(id).Append(" = ").Append(make).AppendLine(";");
                }
                else
                {
                    var items = block.Where(r => !_absent.Contains(r.Id)).Select(r => Carry((Use(r.Id), ShapeOf(r.Id)), where)).ToList();
                    var shapes = items.Select(i => i.Shape).Distinct().ToList();
                    _shapes[node.Id] = new Shape(ValueKind.List, Item: shapes.Count == 1 ? shapes[0] : Shape.Unknown);
                    var made = $"ImmutableList.Create<object>({string.Join(", ", items.Select(i => i.Expression))})";
                    if (Leaves)
                    {
                        // Counted as the graph counts them: what hands nothing on, off or not, is no item (a reference image).
                        var off = block.Where(r => Operation(r)?.HandsNothingOn != true).Select((r, k) => (r, k)).Where(x => IsLeftOut(x.r)).Select(x => x.k + 1).ToList();
                        if (off.Count > 0 && items.Count == 0 && _graph.EveryNode().Any(n => n.Operation == "list.push"))
                        {
                            // An empty list can't hold what it was made without, and one pushed onto it goes on to be a loft's or a curve's.
                            throw new ExportException(ExportException.Unwritten, $"{where}: every item of this list is off, and the C# export can't write that so what is made of it later, once more is added, says so. " +
                                                                                 "Delete the items that are off, or turn one on.");
                        }

                        made = off.Count == 0 ? made : $"Lists.Without({made}, {string.Join(", ", off)})";
                    }

                    s.Append(indent).Append(TypeOf(ValueKind.List)).Append(' ').Append(id).Append(" = ").Append(made).AppendLine(";");
                }

                return;
            }

            var body = new StringBuilder();
            Shape shape;
            switch (operation.Id)
            {
                case Operations.Flow.If:
                {
                    // A selection a branch gives is carried with its shape (D4): the two branches' may be of different shapes.
                    var then = new StringBuilder();
                    var a = Carry(Nodes(node.Block("then")?.Nodes ?? [], context with { Owners = ownerAsSeed }, then, inner), where);
                    var other = new StringBuilder();
                    var b = Carry(Nodes(node.Block("else")?.Nodes ?? [], context with { Owners = ownerAsSeed }, other, inner), where);
                    shape = Unify(a.Shape, b.Shape, where);
                    body.Append(indent).Append("if (").Append(Arg("condition")).AppendLine(")");
                    body.Append(indent).AppendLine("{").Append(then).Append(inner).Append(id).Append(" = ").Append(Assigned(a, shape)).AppendLine(";");
                    body.Append(indent).AppendLine("}").Append(indent).AppendLine("else");
                    body.Append(indent).AppendLine("{").Append(other).Append(inner).Append(id).Append(" = ").Append(Assigned(b, shape)).AppendLine(";");
                    body.Append(indent).AppendLine("}");
                    break;
                }

                case Operations.Flow.Switch:
                {
                    var value = node.Arguments.TryGetValue("value", out var v) && v is Literal { Value: var literal } ? CaseLiteral(literal) : Arg("value");
                    body.Append(indent).Append("switch (").Append(value).AppendLine(")");
                    body.Append(indent).AppendLine("{");
                    shape = Shape.Unknown;
                    var first = true;
                    foreach (var block in node.Blocks)
                    {
                        var label = block.Name == Operations.Flow.Default
                            ? "default:"
                            : block.Name.StartsWith(Operations.Flow.CasePrefix, StringComparison.Ordinal)
                                ? $"case {CaseKeyLiteral(block.Name[Operations.Flow.CasePrefix.Length..])}:"
                                : throw new ExportException(ExportException.Unwritten, $"{where}: a switch's block \"{block.Name}\" is neither a case nor default.");
                        var caseBody = new StringBuilder();
                        var r = Carry(Nodes(block.Nodes, context with { Owners = ownerAsSeed }, caseBody, inner + "    "), where);
                        shape = first ? r.Shape : Unify(shape, r.Shape, where);
                        first = false;
                        body.Append(inner).AppendLine(label).Append(inner).AppendLine("{").Append(caseBody);
                        body.Append(inner).Append("    ").Append(id).Append(" = ").Append(r.Expression).AppendLine(";");
                        body.Append(inner).AppendLine("    break;").Append(inner).AppendLine("}");
                    }

                    if (node.Block(Operations.Flow.Default) is null)
                    {
                        body.Append(inner).AppendLine("default:");
                        body.Append(inner).AppendLine("    throw new Refused(\"swarf.no-case\", \"No case matches, and there is no default.\");");
                    }

                    body.Append(indent).AppendLine("}");
                    break;
                }

                case Operations.Flow.Repeat:
                {
                    var pass = PassName(context);
                    var seedShape = context.SeedShape ?? Shape.Unknown;
                    var loopContext = context with
                    {
                        Seed = id, SeedShape = seedShape, Loops = WithLoop(context.Loops, node.Id, pass), Owners = With(context.Owners, node.Id, (id, seedShape)),
                    };
                    var loopBody = new StringBuilder();
                    var r = Carry(Nodes(node.Block("body")?.Nodes ?? [], loopContext, loopBody, inner), where);
                    shape = Unify(seedShape, r.Shape, where);
                    // A count the code works out as it runs is checked as the loop checks it; a literal, by the export.
                    var count = node.Arguments.GetValueOrDefault("count") is Graphs.Literal or null ? Arg("count") : $"Checks.Passes({Arg("count")})";
                    body.Append(indent).Append("for (var ").Append(pass).Append(" = 0; ").Append(pass).Append(" < ").Append(count).Append("; ").Append(pass).AppendLine("++)");
                    body.Append(indent).AppendLine("{").Append(PassLine(node, pass, inner)).Append(loopBody).Append(inner).Append(id).Append(" = ").Append(r.Expression).AppendLine(";");
                    body.Append(indent).AppendLine("}");
                    break;
                }

                case Operations.Flow.While or Operations.Flow.Until:
                {
                    var pass = PassName(context);
                    var seedShape = context.SeedShape ?? Shape.Unknown;
                    var loopContext = context with
                    {
                        Seed = id, SeedShape = seedShape, Loops = WithLoop(context.Loops, node.Id, pass), Owners = With(context.Owners, node.Id, (id, seedShape)),
                    };
                    var condition = new StringBuilder();
                    var loopBody = new StringBuilder();
                    var c = default((string Expression, Shape Shape));
                    var r = default((string Expression, Shape Shape));
                    if (operation.Id == Operations.Flow.While)
                    {
                        c = Nodes(node.Block("condition")?.Nodes ?? [], loopContext, condition, inner);
                        r = Carry(Nodes(node.Block("body")?.Nodes ?? [], loopContext, loopBody, inner), where);
                    }
                    else
                    {
                        r = Carry(Nodes(node.Block("body")?.Nodes ?? [], loopContext, loopBody, inner), where);
                        c = Nodes(node.Block("condition")?.Nodes ?? [], loopContext, condition, inner);
                    }

                    shape = Unify(seedShape, r.Shape, where);
                    var limit = $"{inner}if ({pass} >= {Arg("limit")})\n{inner}{{\n{inner}    throw new Refused(\"swarf.loop-limit\", \"The loop reached its limit of passes.\");\n{inner}}}\n";
                    body.Append(indent).Append("for (var ").Append(pass).Append(" = 0; ; ").Append(pass).AppendLine("++)");
                    body.Append(indent).AppendLine("{").Append(PassLine(node, pass, inner));
                    if (operation.Id == Operations.Flow.While)
                    {
                        body.Append(condition).Append(inner).Append("if (!").Append(c.Expression).AppendLine(")");
                        body.Append(inner).AppendLine("{").Append(inner).AppendLine("    break;").Append(inner).AppendLine("}");
                        body.Append(limit).Append(loopBody).Append(inner).Append(id).Append(" = ").Append(r.Expression).AppendLine(";");
                    }
                    else
                    {
                        body.Append(limit).Append(loopBody).Append(inner).Append(id).Append(" = ").Append(r.Expression).AppendLine(";");
                        body.Append(condition).Append(inner).Append("if (").Append(c.Expression).AppendLine(")");
                        body.Append(inner).AppendLine("{").Append(inner).AppendLine("    break;").Append(inner).AppendLine("}");
                    }

                    body.Append(indent).AppendLine("}");
                    break;
                }

                default:
                    throw new ExportException(ExportException.Unwritten, $"{where}: Swarf can't export {operation.DisplayName}.");
            }

            // A loop starts from its From; an if or switch is assigned in every branch.
            var isLoop = operation.Id is Operations.Flow.Repeat or Operations.Flow.While or Operations.Flow.Until;
            _shapes[node.Id] = shape;
            Notes(s, indent);
            s.Append(indent).Append(TypeOf(shape)).Append(' ').Append(id);
            if (isLoop)
            {
                s.Append(" = ").Append(context.Seed ?? throw new ExportException(ExportException.Unwritten, 
                    $"{where}: a loop with no From can't be exported: its running result has nothing to start as. Give it what its first pass works on."));
            }

            s.AppendLine(";").Append(body);
        }

        // An assembly: its nodes in place, a statement each, a part being its shape in its place with its name and colour; then
        // Kerf's assembly of the parts that are on. Which part is grounded is Swarf's own (an exploded view's), so of it the code
        // holds only that two don't say so.
        private void Assembly(Node node, string where, Context context, StringBuilder s, string indent)
        {
            var id = _ids[node.Id];
            if (_attempts.Contains(node.Id))
            {
                throw new ExportException(ExportException.Unwritten, $"{where}: \"is error\" of an assembly can't be exported yet.");
            }

            var block = node.Block(Operations.Flow.BlocksOf(Operations.Flow.Assembly)[0])?.Nodes ?? [];
            if (AssemblyShapes.NameProblem(node) is { } unusable)
            {
                throw new ExportException(BuiltIn.PartNames, $"{where}: its parts' names can't be used: {unusable}.");
            }

            var on = Enumerable.Range(0, block.Count).Where(i => block[i].Operation == Operations.Flow.Part && !_offs.ContainsKey(block[i].Id)).ToList();
            var kinds = new List<Node>();
            var shown = _results?.TryGetValue(node.Id, out var result) == true ? OffValue.Shown(result) as AssemblyValue : null;
            foreach (var i in on)
            {
                // Coloured as the assembly colours it: by its result, where there is one; else by the shapes that are written alike.
                var kind = kinds.FindIndex(k => PlacesTheSame(k, block[i]));
                if (kind < 0)
                {
                    kind = kinds.Count;
                    kinds.Add(block[i]);
                }

                var own = shown?.Parts.FirstOrDefault(p => p.Node == block[i].Id);
                kind = own?.Kind ?? kind;
                _inAssembly[block[i].Id] = (AssemblyShapes.Called(block, i), PartColours.Of(Math.Max(kind, 0)));
                if (own?.Placed.Inner is { } inner && shown!.Every.Where(l => l.Top == own.Node).Select(l => l.Part.Colour).ToList() is var colours &&
                    !colours.SequenceEqual(inner.Every.Select(l => l.Part.Colour)))
                {
                    _innerColours[block[i].Id] = colours.Distinct().Count() == 1 ? [colours[0]] : colours;
                }
            }

            var jointed = on.Any(i => !Fixed(block[i])) || AssemblyShapes.Ties(_graph, block, _offs).Any(t => t.Off is null);
            for (var i = 0; i < block.Count; i++)
            {
                // With joints, the parts come last: where each goes is known once every joint is.
                if (!jointed || block[i].Operation != Operations.Flow.Part)
                {
                    Node(block, i, context, s, indent);
                }
            }

            if (jointed)
            {
                Placed(block, on, where, context, s, indent);
                for (var i = 0; i < block.Count; i++)
                {
                    if (block[i].Operation == Operations.Flow.Part)
                    {
                        Node(block, i, context, s, indent);
                    }
                }
            }

            var grounded = on.Select(i => (i, Says: block[i].Arguments.GetValueOrDefault("grounded")))
                .Where(g => g.Says is not (null or Graphs.Literal { Value: BooleanValue { Boolean: false } })).ToList();
            if (grounded.Count > 1)
            {
                var part = _registry.Find(Operations.Flow.Part)!;
                var said = grounded.Select(g => $"({StringLiteral(AssemblyShapes.Called(block, g.i))}, {Argument(part, part.Parameter("grounded")!, block[g.i].Arguments, context, block, g.i, where).Expression})");
                s.Append(indent).Append("Assemblies.OneGrounded(").Append(string.Join(", ", said)).AppendLine(");");
            }

            if (on.Count == 0)
            {
                s.Append(indent).AppendLine($"Warned.Add(\"{BuiltIn.EmptyAssembly}\", {StringLiteral(BuiltIn.EmptyWords(block.Any(n => n.Operation == Operations.Flow.Part)))});");
            }

            // What a path reaches by name (C7): its parts and its numbers, as the graph's assembly has them.
            _shapes[node.Id] = new Shape(ValueKind.Assembly, block.Where(n => n.Name is not null && !_absent.Contains(n.Id)).ToDictionary(n => n.Name!, n => ShapeOf(n.Id), StringComparer.Ordinal));
            var made = $"new Assembly(new ModelShape[] {{ {string.Join(", ", on.Select(i => Use(block[i].Id)))}{(on.Count == 0 ? "" : " ")}}}, {StringLiteral(node.Name ?? "assembly")})";
            // Where a frame somewhere is on a part inside an assembly, each has what its parts place kept with it, as it was drawn.
            if (HoldsInside)
            {
                var part = _registry.Find(Operations.Flow.Part)!;
                // By its own name alone, as the graph reaches it (AssemblyShapes.Step): one with none is reached by nothing.
                var kept = on.Where(i => block[i].Name is not null).Select(i => (Name: block[i].Name!, Given: Argument(part, part.Parameter("shape")!, block[i].Arguments, context, block, i, where),
                        At: jointed ? _heldAt[block[i].Id] : Standing(block, i, context, where)))
                    .Where(p => p.Given.Shape.Kind != ValueKind.Mesh).Select(p => $"({StringLiteral(p.Name)}, {p.Given.Expression}, {p.At})").ToList();
                made = $"InnerParts.Keep({string.Join(", ", kept.Prepend(made))})";
            }

            s.Append(indent).Append(TypeOf(ValueKind.Assembly)).Append(' ').Append(id).Append(" = ").Append(made).AppendLine(";");

            // Which of its parts overlap, as the node says it, but for those meant to.
            var placer = _registry.Find(Operations.Flow.Part)!;
            var meant = on.Select(i => Argument(placer, placer.Parameter("overlaps")!, block[i].Arguments, context, block, i, where).Expression).ToList();
            if (on.Count > 1 || meant.Any(m => m != "\"\""))
            {
                var meshes = on.Any(i => MayHaveMesh(Argument(placer, placer.Parameter("shape")!, block[i].Arguments, context, block, i, where).Shape.Kind, block[i].Id));
                var off = Enumerable.Range(0, block.Count).Where(i => block[i].Operation == Operations.Flow.Part && !on.Contains(i)).Select(i => StringLiteral(AssemblyShapes.Called(block, i)));
                s.Append(indent).Append(meshes ? "Clashes.CheckWithMeshes(" : "Clashes.Check(").Append(id).Append(", [")
                 .Append(string.Join(", ", on.Select((i, k) => $"new({StringLiteral(AssemblyShapes.Called(block, i))}, {(block[i].Name is null ? "false" : "true")}, {meant[k]}){Unnamed(block[i])}"))).Append(']')
                 .Append(string.Concat(off.Concat(OffWithin()).Select(o => $", {o}"))).AppendLine(");");
            }

            // What a bill of it counts, where the program has one.
            if (_billed ??= _graph.EveryNode().Any(n => n.Operation == BuiltIn.BillId))
            {
                var shapes = on.Select(i => Argument(placer, placer.Parameter("shape")!, block[i].Arguments, context, block, i, where)).ToList();
                var meshes = shapes.Select((p, k) => MayHaveMesh(p.Shape.Kind, block[on[k]].Id)).Any(m => m);
                var off = Enumerable.Range(0, block.Count).Where(i => block[i].Operation == Operations.Flow.Part && !on.Contains(i)).Select(i => StringLiteral(AssemblyShapes.Called(block, i)));
                s.Append(indent).Append(meshes ? "Bills.KeepWithMeshes(" : "Bills.Keep(").Append(id).Append(", [").Append(string.Join(", ", on.Select((i, k) =>
                {
                    var (called, colour) = _inAssembly[block[i].Id];
                    var own = block[i].Arguments.GetValueOrDefault("colour") is Graphs.Literal { Value: ChoiceValue { Choice: BuiltIn.CustomColour } };
                    var custom = (block[i].Arguments.GetValueOrDefault("custom") as Graphs.Literal)?.Value is TextValue { Text: var text } ? text.Trim().ToLowerInvariant() : "#4a90d9";
                    var kind = shown?.Parts.FirstOrDefault(p => p.Node == block[i].Id)?.Kind ?? kinds.FindIndex(n => PlacesTheSame(n, block[i]));
                    var drawn = shapes[k].Shape.Kind == ValueKind.Mesh ? $"new Assembly((Shape)({shapes[k].Expression}).Face)" : shapes[k].Expression;
                    return $"new({StringLiteral(called)}, {(AssemblyShapes.Of(_graph, block[i]).Name is { } name ? StringLiteral(name) : "null")}, {kind}, \"{(own ? custom : colour)}\", {drawn}){Inside(block[i])}";
                }))).Append(']').Append(string.Concat(off.Concat(OffWithin()).Select(o => $", {o}"))).AppendLine(");");
            }

            // What the assemblies in it bring, as its result has it: which shapes they are among all, their colours, those with no name, and what is off in them.
            IEnumerable<AssemblyLeaf> Leaves(Node part) => shown?.Every.Where(l => l.Top == part.Id && l.Way.Count > 1) ?? [];
            string Inside(Node part) => Leaves(part).Select(l => $"({l.Part.Kind}, \"{l.Part.Colour}\")").ToList() is { Count: > 0 } all ? $" {{ Inside = [{string.Join(", ", all)}] }}" : "";
            string Unnamed(Node part) => part.Name is not null && Leaves(part).Select(l => l.Bare).OfType<string>().Distinct().Select(StringLiteral).ToList() is { Count: > 0 } all ? $" {{ Unnamed = [{string.Join(", ", all)}] }}" : "";
            IEnumerable<string> OffWithin() => shown?.LeftOut.Where(n => n.Contains('.', StringComparison.Ordinal)).Select(StringLiteral) ?? [];
            // One worked out as the program runs may be a mesh, or have one in it.
            bool MayHaveMesh(ValueKind kind, NodeId part) => kind == ValueKind.Mesh || kind is not ValueKind.Part && (shown is null || shown.Every.Any(l => l.Top == part && l.Part.Placed.Shape is MeshValue));
        }

        // Whether any joint frame is on a part inside an assembly another part places (C36).
        private bool HoldsInside => _holdsInside ??= _graph.EveryNode().Any(n => n.Operation == Operations.Flow.JointFrame && AssemblyShapes.FramePart(_graph, n) is { Inside.Count: > 0 });

        private bool? _holdsInside;

        // Where a fixed part's own figures put it.
        private string Standing(IReadOnlyList<Node> block, int i, Context context, string where)
        {
            var part = _registry.Find(Operations.Flow.Part)!;
            string Given(string name) => Argument(part, part.Parameter(name)!, block[i].Arguments, context, block, i, where).Expression;
            var still = block[i].Arguments.GetValueOrDefault("angle") is null or Graphs.Literal { Value: NumberValue { Number: 0 } } ? "" : $" * Placement.Rotation({Given("axis")}, Angle.FromDegrees({Given("angle")}))";
            return $"Placement.Translation({Given("offset")}){still}";
        }

        private static bool Fixed(Node part) => part.Arguments.GetValueOrDefault("placed-by") is null or Graphs.Literal { Value: ChoiceValue { Choice: BuiltIn.FixedPart } };

        // Where every part of an assembly with joints goes, as one statement: the tree the graph's evaluator walks (Joints.Places), run in the code.
        private void Placed(IReadOnlyList<Node> block, List<int> on, string where, Context context, StringBuilder s, string indent)
        {
            var part = _registry.Find(Operations.Flow.Part)!;
            string Given(int i, string name) => Argument(part, part.Parameter(name)!, block[i].Arguments, context, block, i, where).Expression;
            var parts = on.Select(i =>
            {
                var called = AssemblyShapes.Called(block, i);
                if (Fixed(block[i]))
                {
                    return $"({StringLiteral(called)}, {Standing(block, i, context, where)})";
                }

                if (!AssemblyShapes.ByJoints(block[i]))
                {
                    throw new ExportException(ExportException.Unwritten, $"{where}: \"{called}\"'s Placed by is worked out, and the C# export writes only one written in.");
                }

                if (block[i].Arguments.GetValueOrDefault("grounded") is not (null or Graphs.Literal { Value: BooleanValue { Boolean: false } }))
                {
                    s.Append(indent).AppendLine($"Joints.NotGrounded({StringLiteral(called)}, {Given(i, "grounded")});");
                }

                return $"({StringLiteral(called)}, null)";
            }).ToList();
            var ties = AssemblyShapes.Ties(_graph, block, _offs);
            string Several(IEnumerable<string> items) => items.ToList() is { Count: > 0 } any ? $"[{string.Join(", ", any)}]" : "[]";
            var places = Fresh("places", keep: true);
            s.Append(indent).Append("var ").Append(places).AppendLine(" = Joints.Places(")
             .Append(indent).Append("    ").Append(Several(parts)).AppendLine(",")
             .Append(indent).Append("    ").Append(Several(ties.Where(t => t.Off is null).Select(t => $"({StringLiteral(t.Name)}, {on.IndexOf(t.Moves)}, {on.IndexOf(t.Against)}, {Use(block[t.At].Id)})"))).AppendLine(",")
             .Append(indent).Append("    ").Append(Several(ties.Where(t => t.Off is not null).Select(t => $"({on.IndexOf(t.Moves)}, {on.IndexOf(t.Against)}, {StringLiteral(t.Off!)})"))).AppendLine(");");
            for (var k = 0; k < on.Count; k++)
            {
                _heldAt[block[on[k]].Id] = $"{places}[{k}].Place";
            }
        }

        // Where joints put each Part being written.
        private readonly Dictionary<NodeId, string> _heldAt = [];

        private readonly IReadOnlyDictionary<NodeId, Value>? _results;

        // What each Part being written is called in its assembly, and the colour that gives it.
        private readonly Dictionary<NodeId, (string Name, string Colour)> _inAssembly = [];

        private bool? _billed;

        // And, for one that places an assembly, the colours the shapes in that have here, where they aren't their own.
        private readonly Dictionary<NodeId, IReadOnlyList<string>> _innerColours = [];

        // Whether two parts place one shape: the same node, or two that are written alike all the way up, which the graph gives one result.
        private bool PlacesTheSame(Node a, Node b) => Alike(a.Arguments.GetValueOrDefault("shape"), b.Arguments.GetValueOrDefault("shape"));

        private bool Alike(Argument? a, Argument? b)
        {
            if (a is null || b is null)
            {
                return a is null && b is null;
            }

            if (Literals.Same(a, b))
            {
                return true;
            }

            return Reached(a) is { } one && Reached(b) is { } other && (one == other ||
                _graph.Find(one)?.Node is { Blocks.Count: 0 } x && _graph.Find(other)?.Node is { Blocks.Count: 0 } y && x.Operation == y.Operation && x.Arguments.Count == y.Arguments.Count &&
                x.Arguments.All(p => Alike(p.Value, y.Arguments.GetValueOrDefault(p.Key))));
        }

        // Whether the program makes an assembly at all: only then may a value it can't type before it runs be one.
        private bool MakesAssemblies => _graph.EveryNode().Any(n => n.Operation == Operations.Flow.Assembly);

        // The names of the inputs of the function being written (none in Build's), which a made-up name mustn't take.
        private IReadOnlySet<string> _inputNames = new HashSet<string>(StringComparer.Ordinal);

        // A name the export makes up for a line of its own (Instance's), taken by no node and no input of the method it is
        // in: numbered from 2 where it would be. Kept from later nodes too where asked; a function's thisCall isn't, so each
        // function's reads the same.
        private string Fresh(string stem, bool keep)
        {
            var name = stem;
            for (var n = 2; _taken.Contains(name) || _inputNames.Contains(name); n++)
            {
                name = stem + n.ToString(CultureInfo.InvariantCulture);
            }

            if (keep)
            {
                _taken.Add(name);
            }

            return name;
        }

        // The notes on the selections of the statement about to be written, each a comment above it.
        private void Notes(StringBuilder s, string indent)
        {
            foreach (var note in _notes.Distinct(StringComparer.Ordinal))
            {
                s.Append(indent).Append("// ").AppendLine(note);
            }

            _notes.Clear();
        }

        /// <summary>Whether a call of a function runs as an instance of its own in the code: its body checks selections.</summary>
        private bool Leading(string function) => Leads([]) | _leading!.Contains(function);

        // A call's or a loop's name as Swarf names its instance (Ways.Named).
        private string InstanceName(NodeId id) => _graph.Find(id)?.Node.Name ?? Apart.Label(_graph, id);

        // The line that opens a loop's pass as an instance of its own (C14), where its blocks check selections.
        private string PassLine(Node loop, string pass, string inner) =>
            Leads([.. loop.Blocks.SelectMany(b => b.Nodes)])
                ? $"{inner}using var {Fresh(Identifier($"{InstanceName(loop.Id)} pass", "pass"), keep: true)} = Instance.Pass({StringLiteral(loop.Id.Value)}, {StringLiteral(InstanceName(loop.Id))}, {pass});{Environment.NewLine}"
                : "";

        private static IReadOnlyDictionary<NodeId, (string?, Shape)> With(IReadOnlyDictionary<NodeId, (string? Expression, Shape Shape)> map, NodeId key, (string?, Shape) value) =>
            new Dictionary<NodeId, (string?, Shape)>(map) { [key] = value };

        private static IReadOnlyDictionary<NodeId, string> WithLoop(IReadOnlyDictionary<NodeId, string> map, NodeId key, string value) =>
            new Dictionary<NodeId, string>(map) { [key] = value };

        private static string PassName(Context context) => context.Loops.Count switch { 0 => "i", 1 => "j", 2 => "k", var n => $"i{n}" };

        // A branch's result as the variable it is given to is typed: cast where the exporter can't tell its kind (a function's
        // own recursive call, typed object as it is written before the function's result is known) and the other branch
        // tells the variable's, so C# takes it as the graph does (the review's N3).
        private static string Assigned((string Expression, Shape Shape) branch, Shape to) =>
            branch.Shape.Kind == ValueKind.Any && !branch.Shape.IsSelection && to.Kind != ValueKind.Any && TypeOf(to) is var type && type != "object"
                ? $"({type}){branch.Expression}"
                : branch.Expression;

        private static Shape Unify(Shape a, Shape b, string where) =>
            a.Kind == b.Kind ? a : b.Kind == ValueKind.Any ? a : a.Kind == ValueKind.Any ? b
                : throw new ExportException(ExportException.Unwritten, $"{where}: its branches give different kinds of result ({a.Kind} and {b.Kind}).");

        private static string CaseLiteral(Value value) => value switch
        {
            NumberValue n => Results.CSharp(n.Number),
            TextValue t => StringLiteral(t.Text),
            ChoiceValue c => StringLiteral(c.Choice),
            BooleanValue b => b.Boolean ? "true" : "false",
            _ => throw new ExportException(ExportException.Unwritten, $"A switch can't switch on {value.Worded}."),
        };

        private static string CaseKeyLiteral(string key) =>
            double.TryParse(key, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? Results.CSharp(n) : StringLiteral(key);

        // ----- Expressions

        private string Expression(Operation operation, IReadOnlyDictionary<string, Argument> arguments, Context context, IReadOnlyList<Node> nodes, int index, string where,
                                  out ValueKind makes)
        {
            // What it makes, as the operation states it (Operation.Gives): where that follows an input, the kind that input's
            // C# was given, read below; else its fixed Output.
            makes = operation.Output;
            if (arguments.Keys.FirstOrDefault(k => operation.Parameter(k) is null) is { } unknown)
            {
                throw new ExportException("swarf.unknown-parameter", $"{where}: {operation.DisplayName} has no parameter \"{unknown}\".");
            }

            // No rule chosen yet (D7 of docs/format-4.md): the graph's node gives the selector's shape unchanged, and so
            // does its statement.
            if (Unchosen(operation, arguments) is var (_, unchosen, carries))
            {
                // The selection's own shape, or the shape the node carries on (an Extrude or a Thicken of faces joined to
                // its target), as the evaluator gives it.
                var of = carries
                    ? Shaped(Argument(operation, operation.Base(arguments)!, arguments, context, nodes, index, where), where)
                    : Shaped(Value(unchosen.Of, false, context, nodes, index, where), where);
                makes = ValueKind.Part;
                if (of.Shape.Kind is ValueKind.Assembly or ValueKind.Placed)
                {
                    return NoSelecting(of.Shape.Kind, unchosen.Selects == Selection.Selects.Edges ? "edges" : "faces", "Part");
                }

                return of.Shape.Kind == ValueKind.Part ? of.Expression
                    : of.Shape.Kind == ValueKind.Surface || of.Shape.Kind == ValueKind.Any && MakesSurfaces
                        ? NoSurface(of.Expression, of.Shape.Kind, unchosen.Selects == Selection.Selects.Edges ? ValueKind.Edges : ValueKind.Faces)
                    : $"(Part){Wrapped(of.Expression)}";
            }

            // A choice taken from a Choice node or an input (D15): what the node does depends on its value, which the C#
            // knows only as it runs, so each case is written as the node with that choice written in, in a switch.
            if (operation.Id != BuiltIn.ChoiceNode &&
                operation.Parameters.FirstOrDefault(p => p.Kind == ValueKind.Choice && arguments.GetValueOrDefault(p.Name) is { } a and not Graphs.Literal) is { } driven)
            {
                return Switch(operation, driven, arguments, context, nodes, index, where, out makes);
            }

            var expressions = new Dictionary<string, string>(StringComparer.Ordinal);
            var literals = new Dictionary<string, Value>(StringComparer.Ordinal);
            var shapes = new Dictionary<string, string>(StringComparer.Ordinal);
            var kinds = new Dictionary<string, ValueKind>(StringComparer.Ordinal);
            var picked = new List<string>(); // the sketches its selections are of, or the shapes that may be one
            foreach (var parameter in operation.Parameters.Where(p => operation.Uses(p, arguments)))
            {
                var written = arguments.GetValueOrDefault(parameter.Name) ?? parameter.DefaultArgument;
                if (written is null && parameter.Optional)
                {
                    // Left out, and the operation does without, as the evaluator runs it (an STL's unit not given): its
                    // export writes it as not given.
                    continue;
                }

                var argument = written ?? throw new ExportException("swarf.missing-argument", $"{where}: {operation.DisplayName} needs {parameter.DisplayName}.");
                if (argument is Literal literal)
                {
                    // A row of the document's table (a Hole's size, D18) goes with its key: its figures are written as numbers.
                    literals[parameter.Name] = parameter.Table is { } table && literal.Value is ChoiceValue key && parameter.Option(key.Choice) is null
                        ? key with
                        {
                            Row = _graph.Row(table, key.Choice) ?? throw new ExportException("swarf.no-row", 
                                $"{where}: {parameter.DisplayName} is {key.Choice}, which isn't a row of the document's {table.Name}."),
                        }
                        : literal.Value;
                }

                var (given, used) = Given(operation, parameter, arguments, context, nodes, index, where);
                expressions[parameter.Name] = argument is Literal ? used.Expression : CheckedWhereItRuns(operation, parameter, used);
                kinds[parameter.Name] = used.Shape.Kind;
                if (parameter.Name == operation.OutputFollows)
                {
                    var follows = used.Shape.Kind;
                    makes = operation.Gives(arguments, _ => follows);
                }

                if (given.Shape is { IsSelection: true, OfKind: not ValueKind.Part } && (given.Shape.Carried ? $"{given.Expression}.Of" : given.Shape.Of) is { } pickedOf)
                {
                    picked.Add(pickedOf);
                }

                // The solid an operation's base selection is of (D4): Kerf's Fillet takes the solid and its edges; and a
                // selection only a solid's will do (the face an Extrude goes up to), which Kerf takes with its solid.
                if ((operation.Chain.Base == parameter.Name || parameter.OfSolid) && given.Shape.IsSelection)
                {
                    shapes[parameter.Name] = SolidOf(given, where);
                }
                else if (operation.Id == "sketch.full-round" && given.Shape.IsSelection)
                {
                    // Kerf's full round takes the sketch and its edge; a solid's edge is refused by the code, as by the node.
                    shapes[parameter.Name] = given.Shape switch
                    {
                        { Carried: true } => $"{given.Expression}.Of",
                        { Of: { } made, OfKind: ValueKind.Any } => $"(ModelShape){Wrapped(made)}", // an object, as far as C# can tell
                        { Of: { } made } => made,
                        _ => throw new ExportException(ExportException.Unwritten, $"{where}: Swarf can't tell which sketch this edge is of."),
                    };
                }
                else if ((parameter.WithShape || operation.Takes.Contains(parameter.Name)) && given.Shape.IsSelection)
                {
                    // What a curve's start, or its meetings, are remembered of: a solid or a sketch, whichever it is.
                    shapes[parameter.Name] = given.Shape.Carried ? $"{Wrapped(given.Expression)}.Of"
                        // Of a kind the code alone can tell, the shape's C# is an object.
                        : given.Shape is { Of: { } made, OfKind: ValueKind.Any } ? $"(ModelShape){Wrapped(made)}"
                        : given.Shape.Of ?? throw new ExportException(ExportException.Unwritten, $"{where}: Swarf can't tell which shape this selection is of.");
                }
            }

            // The planes of the sketches it is given, where the export follows them (a Plane of a sketch's, an Axis of a sketch's).
            var frames = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var parameter in operation.Parameters.Where(p => p.Kind == ValueKind.Sketch))
            {
                if (FrameNode(arguments.GetValueOrDefault(parameter.Name)) is { } framed && _frames.TryGetValue(framed, out var plane))
                {
                    frames[parameter.Name] = plane;
                }
            }

            // A frame of no part, or of two: refused as the node is.
            if ((AssemblyShapes.FrameProblem(_graph, operation, nodes[index]) ?? AssemblyShapes.JointProblem(_graph, operation, nodes[index])) is { } unheld)
            {
                throw new ExportException(unheld.Code, $"{where}: {unheld.Carrying.Message}");
            }

            // A placement against a part made from the part placed: refused as the node is (Parameter.Apart).
            if (Graphs.Apart.Refusal(_graph, operation, arguments) is { } apart)
            {
                throw new ExportException(apart.Code, $"{where}: {apart.Carrying.Message}");
            }

            string Asked(string name)
            {
                WantsPlanes = true;
                return $"SketchPlanes.Of({expressions[name]})";
            }

            var checks = operation.Takes.Count > 0 && nodes[index] is { Taken: { } taken } own && own.Operation == operation.Id ? Taking(taken, operation.Id == Flow.JointFrame, context, where) : null;
            var export = operation.Export(new ExportInputs(expressions, literals, shapes, kinds) { InAssembly = _inAssembly.TryGetValue(nodes[index].Id, out var called) ? called : null, HeldAt = _heldAt.GetValueOrDefault(nodes[index].Id), InnerColours = _innerColours.GetValueOrDefault(nodes[index].Id), MayBeAssembly = operation.Id == Flow.Part && kinds.GetValueOrDefault("shape") == ValueKind.Any && MakesAssemblies, InPart = operation.Id == Flow.JointFrame ? AssemblyShapes.FramePart(_graph, nodes[index])?.Name : null, ZeroPicked = operation.Id == Flow.JointFrame ? AssemblyShapes.FrameZero(nodes[index]) : null, Length = _graph.Settings.Length, Remembers = checks, PlaneKept = Asked, LeftOut = name => Leaves && arguments.GetValueOrDefault(name) is not (null or Graphs.ArgumentList or Graphs.Literal) ? $"Lists.LeftOut({expressions[name]})" : null }.WithFrames(frames));

            // A frame on a part inside an assembly is in that assembly's place, which is what a joint moves.
            if (operation.Id == Flow.JointFrame && AssemblyShapes.FramePart(_graph, nodes[index]) is { Inside.Count: > 0 } inside && nodes.ToList().FindIndex(n => n.Id == inside.Node) is >= 0 and var holds)
            {
                var whole = Shaped(Value(nodes[holds].Arguments["shape"], false, context, nodes, holds, where), where).Expression;
                export = $"InnerParts.On({whole}, {export}, {string.Join(", ", inside.Inside.Select(StringLiteral))})";
            }

            // A sketch made of one whose points are named takes with it which names were dropped on the way, as the node's value
            // does, for a loft to say. Only in a graph with names and a loft: the rest read as they did.
            if (makes == ValueKind.Sketch && Named)
            {
                var given = operation.Parameters.Where(p => kinds.GetValueOrDefault(p.Name) is ValueKind.Sketch or ValueKind.List && arguments.GetValueOrDefault(p.Name) is not (null or Graphs.Literal))
                                                .Select(p => expressions[p.Name]).Concat(picked).Distinct().ToList();
                return given.Count == 0 ? export : $"PointNames.Kept({StringLiteral(nodes[index].Name ?? $"the {operation.DisplayName}")}, {export}, {string.Join(", ", given)})";
            }

            return export;
        }

        // The check of what a node's rule takes against what the node remembers (Node.Taken), as a selection's is written: given
        // what it took, as C#. One record of it, however many times the node is written (once for each case of a driven choice).
        private Func<string, string> Taking(Selector taken, bool frame, Context context, string where)
        {
            var inBlock = context.Inputs is not null || context.Loops.Count > 0;
            if (!inBlock && taken.Expect is null)
            {
                return took => frame ? $"Instance.NoPlacesRemembered({StringLiteral(Expectation.FrameKind)})" : "Instance.NoPlacesRemembered(kind, among is not null)";
            }

            if (!_takings.TryGetValue(taken, out var number))
            {
                Remembered.Add(inBlock ? ($"{where}: what it took", null, taken) : ($"{where}: what it took", taken.Expect, null));
                _takings[taken] = number = Remembered.Count;
                if (frame)
                {
                    Frames.Add(taken);
                }
            }

            return took => frame ? $"{(inBlock ? "Instance.CheckedFrame" : "FrameMemory.Checked")}({took}, Remembered.Selection{number})"
                : $"{(inBlock ? "Instance" : "Selections.Expectation")}.CheckedPlaces({took}, Remembered.Selection{number})";
        }

        private readonly Dictionary<Selector, int> _takings = new(ReferenceEqualityComparer.Instance);

        /// <summary>Which of what is remembered are Joint frames', written as those are.</summary>
        public HashSet<Selector> Frames { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// A number an operation takes that the code works out as it runs (a parameter of Build, an expression, a function's
        /// input), checked where it is used by the node's own rule (Parameter.Check: its least, its most, a finite number),
        /// one short call: <c>new Box(Checks.Number(length, "Length", moreThan: 0, unit: " mm"), …)</c>. A literal needs no
        /// call: the export has checked it, as the graph has. Numbers that only make numbers (an expression, a vector, a
        /// value node) and a function's inputs pass on as they are, and are checked where an operation takes them; a
        /// pattern's count is checked as a count (Checks.PatternCount).
        /// </summary>
        // A bound as a maker writes it: 0, not 0.0.
        private static string Bound(double x) => Results.CSharp(x) is var c && c.EndsWith(".0", StringComparison.Ordinal) ? c[..^2] : c;

        private static string CheckedWhereItRuns(Operation operation, Parameter parameter, (string Expression, Shape Shape) used)
        {
            if (parameter.Kind != ValueKind.Number || used.Shape.Kind is not (ValueKind.Number or ValueKind.Any) || parameter.Name == "count" && operation.Id.StartsWith("op.pattern", StringComparison.Ordinal) ||
                operation.Id.StartsWith(Function.Prefix, StringComparison.Ordinal) || operation.Id.Split('.')[0] is "math" or "value" or "list" or "flow" or "geometry" or "constraint")
            {
                return used.Expression;
            }

            var bounds = new StringBuilder();
            if (parameter.Minimum is { } least)
            {
                bounds.Append(parameter.MinimumExclusive ? ", moreThan: " : ", atLeast: ").Append(Bound(least));
            }

            if (parameter.Maximum is { } most)
            {
                bounds.Append(", atMost: ").Append(Bound(most));
            }

            if (bounds.Length > 0 && Parameter.Unit(parameter.Dimension ?? Dimension.None) is { Length: > 0 } unit)
            {
                bounds.Append(", unit: ").Append(Results.String(unit));
            }

            return $"Checks.Number({used.Expression}, {Results.String(parameter.DisplayName)}{bounds})";
        }

        /// <summary>
        /// A node whose choice is driven (D15), as a switch over the choice's value: each case the node with that option
        /// written in, and anything else thrown, as the node's error would be. The cases are the Choice node's own options,
        /// where it comes from one, else every option the parameter has (and every row of the document's table it reads).
        /// </summary>
        private string Switch(Operation operation, Parameter driven, IReadOnlyDictionary<string, Argument> arguments, Context context, IReadOnlyList<Node> nodes,
                              int index, string where, out ValueKind makes)
        {
            var argument = arguments[driven.Name];
            var choice = Value(argument, false, context, nodes, index, where);
            makes = operation.Output;
            if (Mismatched(choice.Shape, driven) is { } wrong)
            {
                return $"Refused.Throw<{TypeOf(operation.Output)}>(\"{MismatchCode(choice.Shape)}\", {StringLiteral(wrong)})";
            }

            IReadOnlyList<string> cases = argument is NodeReference r && _graph.Find(r.Node)?.Node is { Operation: BuiltIn.ChoiceNode } chooser &&
                                          chooser.Arguments.GetValueOrDefault("value") is Literal { Value: ChoiceValue { Of: { } of } }
                ? of
                : [.. driven.Choices?.Select(o => o.Key) ?? [], .. driven.Table is { } table ? _graph.Table(table)?.Rows.Select(row => row.Key) ?? [] : []];
            makes = operation.Output;
            var arms = new List<string>();
            foreach (var key in cases)
            {
                var one = arguments.ToDictionary(a => a.Key, a => a.Key == driven.Name ? new Literal(new ChoiceValue(key)) : a.Value, StringComparer.Ordinal);
                try
                {
                    arms.Add($"{Results.String(key)} => {Expression(operation, one, context, nodes, index, $"{where} (when {driven.DisplayName} is {key})", out var made)}");
                    makes = made;
                }
                catch (ExportException missing) when (missing.Code == BuiltIn.NoRow)
                {
                    // A case that would read a row the document hasn't (a Hole driven to Threaded, its thread's row not copied
                    // in): the node's error where that case comes, as in the graph, never the whole program refused.
                    arms.Add($"{Results.String(key)} => Refused.Throw<{TypeOf(operation.Output)}>(\"{BuiltIn.NoRow}\", {StringLiteral(missing.Message)})");
                }
            }

            // Anything else is the node's error, in the graph's words where they are its options' (Parameter.Check).
            var must = driven.Choices is not null && driven.Table is null ? driven.ChoiceNames() : string.Join(", ", cases);
            // The words are the document's (a Choice node's options, a table's keys), so they are a literal, never code.
            arms.Add($"_ => throw new Refused(\"swarf.wrong-argument\", {StringLiteral($"{driven.DisplayName} must be {must}; it is \"")} + {choice.Expression} + \"\\\".\")");
            return $"({choice.Expression} switch {{ {string.Join(", ", arms)} }})";
        }

        private (string Expression, Shape Shape) Argument(Operation operation, Parameter parameter, IReadOnlyDictionary<string, Argument> arguments,
                                                          Context context, IReadOnlyList<Node> nodes, int index, string where) =>
            Given(operation, parameter, arguments, context, nodes, index, where).Used;

        /// <summary>An argument as it is given, and as the operation's C# uses it: a group as its shape; a selection as
        /// its edges or faces, or carried with its shape into a function or a list; a face or an edge as the plane or
        /// the axis it stands for.</summary>
        private ((string Expression, Shape Shape) Given, (string Expression, Shape Shape) Used) Given(
            Operation operation, Parameter parameter, IReadOnlyDictionary<string, Argument> arguments, Context context, IReadOnlyList<Node> nodes, int index, string where)
        {
            var argument = arguments.GetValueOrDefault(parameter.Name) ??
                           parameter.DefaultArgument ?? throw new ExportException("swarf.missing-argument", $"{where}: {operation.DisplayName} needs {parameter.DisplayName}.");

            // One of the sketch's own axes (D10; a Revolve's by default): worked out where the code runs from the plane of the
            // sketch it is given, as the graph works it out, so the code gives the same axis at any values.
            if (argument is SketchFrame { IsAxis: true } frame && parameter.SketchAxesOf is { } of && operation.Parameter(of) is { } sketchParameter)
            {
                var plane = FrameOf(arguments.GetValueOrDefault(of) ?? sketchParameter.DefaultArgument, sketchParameter, where, frame);
                var axis = ($"SketchAxis({plane}, vertical: {(frame.Part == SketchFrame.VerticalName ? "true" : "false")})", new Shape(ValueKind.Axis));
                return (axis, axis);
            }

            var value = Value(argument, operation.Id == "value.is-error", context, nodes, index, where);
            var function = operation.Id.StartsWith(Function.Prefix, StringComparison.Ordinal);

            // A choice written in, given to a function's input, is the text of its key: only an operation's own C# turns a
            // bare key into what it stands for (Axis.Z).
            if (function && argument is Graphs.Literal { Value: ChoiceValue chosen })
            {
                var text = (Results.String(chosen.Choice), new Shape(ValueKind.Choice));
                return (text, text);
            }

            // An assembly, or one of its placed parts, where neither goes: the graph's refusal, thrown here. One that only the
            // running code can tell is looked at then, before anything reads it as a surface or a solid.
            if (NoAssembly(value.Shape, parameter) is var (assemblyCode, said))
            {
                var wanted = function ? InputShape(parameter.Kind) : new Shape(parameter.Kind);
                var refused = ($"Refused.Throw<{TypeOf(wanted)}>(\"{assemblyCode}\", {StringLiteral(said)}, {StringLiteral(parameter.Instead?.Invoke(value.Shape.Kind) ?? Parameter.InsteadOfAssembly)})", wanted);
                return (refused, refused);
            }

            if (!parameter.TakesAssembly && value.Shape.Kind is ValueKind.Any or ValueKind.List && argument is not Graphs.Literal && MakesAssemblies &&
                (MakesSurfaces || value.Shape.Kind == ValueKind.Any || Mismatched(value.Shape, parameter) is null))
            {
                value = ($"Assemblies.None({value.Expression}, {StringLiteral(parameter.DisplayName)})", value.Shape);
            }

            // A value of a kind the parameter doesn't take is the node's error in the graph (Parameter.Check), so the code
            // throws it there, with the graph's code and words, rather than not compiling or building something else.
            if ((Mismatched(value.Shape, parameter) ?? OtherDimension(argument, parameter)) is { } wrong)
            {
                // A function takes a selection carried with its shape, so what is thrown in its place is typed so.
                var wanted = function ? InputShape(parameter.Kind) : new Shape(parameter.Kind);
                // A list that may have a surface in it is refused for that first, as in the graph, once the code can tell.
                var refused = (value.Shape.Kind == ValueKind.List && MakesSurfaces
                    ? $"Surfaces.{(parameter.TakesSurface ? "NotListed" : "Unfit")}<{TypeOf(wanted)}>({value.Expression}, {StringLiteral(parameter.DisplayName)}, {StringLiteral(wrong)})"
                    : value.Shape.Kind == ValueKind.List && MakesAssemblies && !parameter.TakesAssembly
                    ? $"Assemblies.Unfit<{TypeOf(wanted)}>({value.Expression}, {StringLiteral(parameter.DisplayName)}, {StringLiteral(wrong)})"
                    : $"Refused.Throw<{TypeOf(wanted)}>(\"{MismatchCode(value.Shape)}\", {StringLiteral(wrong)})", wanted);
                return (refused, refused);
            }

            // What may turn out to be a surface, or a list with one in it, where none is taken: told as the code runs, and refused
            // with the graph's code before the operation reads it as anything else.
            if (parameter.TakesSurface && !parameter.TakesLists && value.Shape.Kind == ValueKind.Any && MakesSurfaces)
            {
                value = ($"Surfaces.One({value.Expression}, {StringLiteral(parameter.DisplayName)})", value.Shape);
            }

            if (!parameter.TakesSurface && value.Shape.Kind is ValueKind.Any or ValueKind.List && MakesSurfaces)
            {
                value = ($"Surfaces.None({value.Expression}, {StringLiteral(parameter.DisplayName)})", value.Shape);
            }

            // A group goes where a shape goes as its shape, as in the graph.
            if (value.Shape.Kind == ValueKind.Group && parameter.Kind is not (ValueKind.Group or ValueKind.Any) && !parameter.AlsoAccepts.Contains(ValueKind.Group))
            {
                var made = value.Shape.Made ?? throw new ExportException(ExportException.Unwritten, value.Shape.Unreached ?? $"{where}: {parameter.DisplayName} takes a group with nothing in it that makes a shape.");
                // Its shape may be of a kind the input doesn't take, as a surface is for a Cut: the graph's refusal, thrown here.
                if (made.Shape.Kind == ValueKind.Surface && Mismatched(made.Shape, parameter) is { } unfit)
                {
                    var refused = ($"Refused.Throw<{TypeOf(parameter.Kind)}>(\"{MismatchCode(made.Shape)}\", {StringLiteral(unfit)})", new Shape(parameter.Kind));
                    return (refused, refused);
                }

                return (made, made);
            }

            // A value the exporter can't type (the result of a function written further down, an item of a mixed list),
            // given where an operation takes edges or faces, is a selection carried with its shape: every selection that
            // reaches such a place unfollowed was carried there (D4).
            if (value.Shape.Kind == ValueKind.Any && Chain.IsSelection(parameter.Kind) && !function && !parameter.AlsoAccepts.Contains(ValueKind.Surface))
            {
                var carried = new Shape(parameter.Kind) { Carried = true };
                value = ($"(({TypeOf(carried)}){Wrapped(value.Expression)})", carried);
            }

            // A mesh where a solid goes, where the input takes one so, is the solid it bounds (C28), by the node's own code
            // and words (MeshSolids): each mesh in a list too, and, where the program reads a mesh at all, a value it can't
            // type before it runs (a function's input, inside its body), taken by what it is.
            if (parameter.MeshAsSolid && !function)
            {
                var (node, op) = (StringLiteral(MeshNode(argument, nodes)), StringLiteral(operation.DisplayName));
                if (value.Shape.Kind == ValueKind.Mesh)
                {
                    var solid = ($"MeshAsSolid({value.Expression}, {node}, {op})", new Shape(ValueKind.Part));
                    return (value, solid);
                }

                var meshes = _graph.EveryNode().Any(n => n.Operation == BuiltIn.ImportMeshId);
                if (value.Shape.Kind == ValueKind.List && meshes)
                {
                    return (value, ($"SolidsOf({value.Expression}, {node}, {op})", value.Shape));
                }

                if (value.Shape.Kind == ValueKind.Any && meshes && !value.Shape.IsSelection)
                {
                    var taken = ($"SolidIfMesh({value.Expression}, {node}, {op})", value.Shape);
                    return (value, Typed(taken, parameter));
                }
            }

            if (!value.Shape.IsSelection)
            {
                return (value, Typed(value, parameter));
            }

            // A selection given to a function, or put where anything goes (a list's item, what a branch works on), keeps
            // its shape with it (D4). "Is error" reads the node itself, not its value.
            if (function && Chain.IsSelection(parameter.Kind) || parameter.Kind == ValueKind.Any && operation.Id != "value.is-error")
            {
                return (value, Carry(value, where));
            }

            // A face where a plane goes is its frame, an edge or a round face where an axis goes its axis (D10), by the
            // same rule as the graph's, written into the class (Planes.ExportedCode). With no way said an axis is refused, as the
            // graph refuses it: Axis of an edge and Axis of a face say one (KeptWays).
            var items = Items(value);
            return (value, (parameter.Kind, value.Shape.Kind) switch
            {
                // Where the faces may be cut along as they are, the operation's own C# tells one flat face from the rest.
                (ValueKind.Plane, ValueKind.Faces) when parameter.TakesFaces => (items, value.Shape),
                (ValueKind.Plane, ValueKind.Faces) => ($"FaceFrame({items})", new Shape(ValueKind.Plane)),
                (ValueKind.Axis, ValueKind.Edges) => ($"EdgeAxis({items}, null)", new Shape(ValueKind.Axis)),
                (ValueKind.Axis, ValueKind.Faces) => ($"FaceAxis({items}, null)", new Shape(ValueKind.Axis)),
                _ => (items, value.Shape),
            });
        }

        // A mesh's node as the graph names it where it takes the mesh as its solid ("\"bracket\"", "node 3"), or "" where
        // it isn't a node of this block (an inline call, a function's input).
        private static string MeshNode(Argument argument, IReadOnlyList<Node> nodes)
        {
            if (argument is not NodeReference reference)
            {
                return "";
            }

            for (var i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Id == reference.Node)
                {
                    return nodes[i].Name is { } name ? $"\"{name}\"" : $"node {i + 1}";
                }
            }

            return "";
        }

        /// <summary>
        /// A value the exporter couldn't type (an object: an item of a mixed list, a function's result written further
        /// down), given where a parameter takes one kind, cast to that kind's C# type; where it takes a solid or a sketch, to
        /// what both are (<c>ModelShape</c>). So the code is typed where it compiles, and a value of another kind is a cast
        /// that fails where it runs, never a member bound by its run's own type. Where the parameter takes anything, it stays
        /// an object, which the operation's C# takes as one.
        /// </summary>
        private (string Expression, Shape Shape) Typed((string Expression, Shape Shape) value, Parameter parameter)
        {
            if (value.Shape.Kind != ValueKind.Any || parameter.Kind == ValueKind.Any)
            {
                return value;
            }

            if (parameter.AlsoAccepts.Count == 0)
            {
                return ($"(({TypeOf(parameter.Kind)}){Wrapped(value.Expression)})", new Shape(parameter.Kind));
            }

            // Where a surface goes besides a solid, one only the running code can tell is either; but never where none is made.
            if (parameter.Kind == ValueKind.Part && parameter.AlsoAccepts is [ValueKind.Surface] && !MakesSurfaces)
            {
                return ($"(({TypeOf(ValueKind.Part)}){Wrapped(value.Expression)})", new Shape(ValueKind.Part));
            }

            return parameter.Kind == ValueKind.Part && parameter.AlsoAccepts.All(k => k is ValueKind.Sketch or ValueKind.Mesh or ValueKind.Surface or ValueKind.Assembly)
                ? ($"((ModelShape){Wrapped(value.Expression)})", value.Shape)
                : value;
        }

        /// <summary>
        /// Why a value of a kind the exporter knows can't be given to a parameter, in the words of the graph's own check
        /// (<see cref="Parameter.Check"/>): a kind it doesn't take, but for what the graph turns into what it takes (a group
        /// into its shape, a face into a plane, an edge or a round face into an axis); null where it can be, or where the
        /// kind isn't known before the code runs.
        /// </summary>
        private static string? Mismatched(Shape given, Parameter parameter)
        {
            var kind = given.Kind;
            if (kind is ValueKind.Any or ValueKind.Error || parameter.Kind == ValueKind.Any || parameter.AcceptsErrors ||
                kind == parameter.Kind || parameter.AlsoAccepts.Contains(kind) || kind == ValueKind.Group || parameter.MeshAsSolid && kind == ValueKind.Mesh ||
                parameter.Kind is ValueKind.Plane or ValueKind.Axis && given.IsSelection)
            {
                return null;
            }

            return kind == ValueKind.Surface ? $"{parameter.DisplayName} can't take a surface: a surface has no thickness and encloses nothing. {Parameter.InsteadOfSurface}"
                : $"{parameter.DisplayName} needs {parameter.Wanted}, not {Parameter.Describe(kind)}.";
        }

        // Why an assembly or a placed part can't go in an input, by the graph's code and in its words; null where it can, or it is neither.
        private static (string Code, string Said)? NoAssembly(Shape given, Parameter parameter) => given switch
        {
            { Kind: ValueKind.Placed } when !parameter.TakesPlaced => (Parameter.PlacedNotTaken, parameter.NoPlaced("a part of an assembly")),
            { Kind: ValueKind.Joint } when !parameter.TakesPlaced => (Parameter.JointNotTaken, parameter.NoJoint("a joint")),
            { Kind: ValueKind.JointFrame } when !parameter.TakesPlaced && parameter.Kind != ValueKind.JointFrame => (Parameter.FrameNotTaken, parameter.NoFrame("a joint's frame")),
            { Kind: ValueKind.Assembly } when !parameter.TakesAssembly => (Parameter.AssemblyNotTaken, parameter.NoAssembly("an assembly")),
            { Kind: ValueKind.Group, Made.Shape.Kind: ValueKind.Assembly } when !parameter.TakesAssembly => (Parameter.AssemblyNotTaken, parameter.NoAssembly("a group with an assembly in it")),
            _ => null,
        };

        // What is thrown where edges or faces are selected of an assembly, or of a placed part.
        private static string NoSelecting(ValueKind of, string what, string type) =>
            $"Refused.Throw<{type}>(\"{(of == ValueKind.Placed ? Parameter.PlacedNotTaken : Parameter.AssemblyNotTaken)}\", " +
            $"\"The {what} are selected of a solid or a sketch, not of {(of == ValueKind.Placed ? "a part of an assembly" : "an assembly")}.\", " +
            "\"Select them of the shape the part places, and every part of that shape has them.\")";

        // Whether the program makes a surface at all: only then may a value it can't type before it runs be one.
        private bool MakesSurfaces => _graph.EveryNode().Any(n => n.Operation is BuiltIn.SurfaceLoftId or BuiltIn.PatchId);

        // A surface where none is taken has a code of its own, in the graph and here.
        private static string MismatchCode(Shape given) => given.Kind == ValueKind.Surface ? Parameter.SurfaceNotTaken : "swarf.wrong-argument";

        /// <summary>
        /// Why a number of another dimension can't be given to a parameter (a length driven into a taper), in the words of
        /// the graph's own check: C#'s numbers are bare doubles, so 6 mm would otherwise be built as 6°. Null where it can
        /// be, or where the dimension isn't known before the code runs (a function's input, a loop's variable).
        /// </summary>
        private string? OtherDimension(Argument argument, Parameter parameter) =>
            parameter.Kind == ValueKind.Number && parameter.Dimension is { } needs && DimensionOf(argument) is { } has && has != needs
                ? $"{parameter.DisplayName} needs {Parameter.Describe(needs)}, not {Parameter.Describe(has)}."
                : null;

        // A number's dimension, by the rules the evaluator works one out by: what is written, a Number node's kind, or a sum
        // of those. Null where it isn't known, or where the sum itself is the graph's error (a length added to an angle).
        private Dimension? DimensionOf(Argument? argument)
        {
            switch (argument)
            {
                case Literal { Value: NumberValue n }:
                    return n.Dimension;
                case NodeReference r when _graph.Find(r.Node)?.Node is { Operation: "value.number" } number:
                    var kind = number.Arguments.GetValueOrDefault("kind") switch
                    {
                        null => (Dimension?)Dimension.Length, // its default
                        Literal { Value: ChoiceValue c } => BuiltIn.KindOfNumber(c.Choice),
                        _ => null,
                    };
                    return number.Arguments.TryGetValue("value", out var holds) && DimensionOf(holds) is { } held && held != kind ? null : kind;
                case Call c:
                    var (a, b) = (DimensionOf(c.Arguments.GetValueOrDefault("a")), DimensionOf(c.Arguments.GetValueOrDefault("b")));
                    return c.Operation switch
                    {
                        "math.negate" or "math.abs" => a,
                        "math.add" or "math.subtract" or "math.min" or "math.max" => a == b ? a : null,
                        "math.multiply" => a == Dimension.None ? b : b == Dimension.None ? a : null,
                        "math.divide" => b == Dimension.None ? a : a == b && a is not null ? Dimension.None : null,
                        "math.round" or "math.floor" or "math.ceil" => a == Dimension.Length ? null : a,
                        "math.sqrt" or "math.sin" or "math.cos" or "math.tan" or "math.pi" => Dimension.None,
                        "math.asin" or "math.acos" or "math.atan" or "math.atan2" => Dimension.Angle,
                        _ => null,
                    };
                default:
                    return null;
            }
        }

        // A shape as Kerf's ModelShape: cast where the exporter can't type it (an item of a mixed list).
        private static string AsShape((string Expression, Shape Shape) value) =>
            value.Shape.Kind is ValueKind.Part or ValueKind.Sketch ? value.Expression : $"((ModelShape){Wrapped(value.Expression)})";

        // The node a reference reaches, a path through groups and lists followed (HandingOn.Resolve); null for anything else.
        private NodeId? Reached(Argument argument) =>
            argument is NodeReference or PathReference && HandingOn.Resolve(_graph, argument) is { Left.Count: 0 } reached ? reached.Target : null;

        /// <summary>A value used as a shape: a group as its shape (Flow.ShapeOf), as in the graph.</summary>
        private static (string Expression, Shape Shape) Shaped((string Expression, Shape Shape) value, string where) =>
            value.Shape.Kind == ValueKind.Group
                ? value.Shape.Made ?? throw new ExportException(ExportException.Unwritten, value.Shape.Unreached ?? $"{where}: it selects of a group with nothing in it that makes a shape.")
                : value;

        /// <summary>An expression that a member can be taken of: a name or a member as it is, anything else in brackets.</summary>
        private static string Wrapped(string expression) =>
            expression.All(c => char.IsLetterOrDigit(c) || c is '_' or '.' or '@') ? expression : $"({expression})";

        // An argument as C#, and what it is. "Is error" reads an attempt's Failed, not its Value (raw).
        private (string Expression, Shape Shape) Value(Argument argument, bool raw, Context context, IReadOnlyList<Node> nodes, int index, string where)
        {
            switch (argument)
            {
                case Literal l:
                    return (Literal(l, where), new Shape(l.Value.Kind));
                case NodeReference r:
                    return Reference(r.Node, context, nodes, index, where, raw);
                case LoopVariable v:
                    return context.Loops.TryGetValue(v.Loop, out var pass)
                        ? ($"(double){pass}", new Shape(ValueKind.Number))
                        : throw new ExportException("swarf.not-in-loop", $"{where}: takes a loop's variable outside its loop.");
                case Input i:
                    return context.Inputs?.TryGetValue(i.Name, out var input) == true
                        ? input
                        : throw new ExportException("swarf.not-in-function", $"{where}: takes the input \"{i.Name}\" outside a function that has it.");
                case SketchFrame { IsAxis: true } axis:
                    throw new ExportException("swarf.sketch-axis", $"{where}: takes {axis.Words}, which only an axis of an operation that takes a sketch can.");
                case SketchFrame:
                    throw new ExportException("swarf.sketch-origin", $"{where}: takes a sketch's origin, which only its constraints hold things to.");
                case PathReference p:
                {
                    // A path by place through a list that leaves out an item off with nothing (D2, "Suppress"): the list
                    // written is the list as a whole use takes it, without that item, so its places aren't the graph's.
                    // The path reaches the node it reaches in the graph, by the rule the evaluator walks (HandingOn.Resolve),
                    // and that node's own statement is written in place: so the item reached is the graph's.
                    if (ThroughAList(p) && HandingOn.Resolve(_graph, p) is { Left.Count: 0 } reached && _shapes.ContainsKey(reached.Target))
                    {
                        return (Use(reached.Target), ShapeOf(reached.Target));
                    }

                    // A part or a number of an assembly, by its name: its own statement, written in place.
                    if (HandingOn.Resolve(_graph, p) is { Left.Count: 0 } within && _graph.Find(within.Target)?.Owners is { Count: > 0 } owners &&
                        owners[^1].Owner.Operation == Operations.Flow.Assembly && _shapes.ContainsKey(within.Target))
                    {
                        return (Use(within.Target), ShapeOf(within.Target));
                    }

                    // A path that reaches a group (an item of a list, a member of a group) is that group, written in place,
                    // with its shape: so it goes where a shape goes as its shape, as in the graph, where a list's item type
                    // alone would leave it a dictionary.
                    if (HandingOn.Resolve(_graph, p) is { Left.Count: 0 } group && ShapeOf(group.Target) is { Kind: ValueKind.Group } groupShape)
                    {
                        return (Use(group.Target), groupShape);
                    }

                    var (expression, shape) = Value(p.Root, false, context, nodes, index, where);
                    // A sketch's named values (a dimension, a line's end) are the graph's from its solve, put on its plane
                    // (D11); Kerf's sketch has no such members, so code reaching into one would fail where it runs.
                    // Refused here, saying so, rather than written to fail.
                    if (shape.Kind == ValueKind.Sketch && p.Steps.Count > 0)
                    {
                        throw new ExportException(ExportException.Unwritten, $"{where}: it takes one of a sketch's named values ({string.Concat(p.Steps.Select(st => st.ToString()))}), which the C# export doesn't write yet.");
                    }

                    var at = "";
                    foreach (var step in p.Steps)
                    {
                        // A name the group is known not to hold (a reference image is never a member: it hands nothing on) is
                        // refused where the code runs, with the graph's code and words, never a dictionary's own exception.
                        if (step is NameStep missing && shape is { Kind: ValueKind.Group, Named: { } members } && !members.ContainsKey(missing.Name))
                        {
                            var has = members.Count == 0 ? "none" : string.Join(", ", members.Keys.Order(StringComparer.Ordinal));
                            var words = $"There is nothing named \"{missing.Name}\"{(at.Length > 0 ? $" in {at}" : "")}; it has {has}.";
                            return ($"Refused.Throw<object>(\"swarf.no-property\", {StringLiteral(words)})", Shape.Unknown);
                        }

                        // Inside an assembly the code has no such statement of (one a function gives): a part goes nowhere, so
                        // whatever takes it refuses it; a number isn't in Kerf's assembly.
                        if (shape.Kind == ValueKind.Assembly)
                        {
                            var inside = step is NameStep called ? shape.Named?.GetValueOrDefault(called.Name) : null;
                            return inside switch
                            {
                                null => ($"Refused.Throw<object>(\"swarf.no-property\", {StringLiteral($"There is nothing named \"{(step as NameStep)?.Name ?? step.ToString()}\" in the assembly.")})", Shape.Unknown),
                                { Kind: ValueKind.Placed } => ($"Refused.Throw<ModelShape>(\"{Parameter.PlacedNotTaken}\", \"A part goes only in its assembly.\")", inside),
                                { Kind: ValueKind.JointFrame } => ($"Refused.Throw<Frame3D>(\"{Parameter.FrameNotTaken}\", \"A joint's frame goes only in its part's assembly.\")", inside),
                                { Kind: ValueKind.Joint } => ($"Refused.Throw<Placement>(\"{Parameter.JointNotTaken}\", \"A joint goes only in its parts' assembly.\")", inside),
                                _ => throw new ExportException(ExportException.Unwritten, $"{where}: it takes a number written inside an assembly that a function gives ({step.ToString()!.TrimStart('.')}), which the exported code can't reach. Put the number before the assembly."),
                            };
                        }

                        at += step;
                        // Each step an indexer, typed truly, never bound only where the code runs (dynamic): a step by name
                        // is into a group, by place into a list, as the graph's steps are, so a container the exporter
                        // can't type (an item of a mixed list, a function's result) is cast to the one its step takes; the
                        // item is cast to its C# type where the exporter knows it, else is an object, which what takes it
                        // casts to what it takes (Given).
                        var (key, next, into) = step switch
                        {
                            NameStep name => (StringLiteral(name.Name), shape.Named?.GetValueOrDefault(name.Name) ?? Shape.Unknown, ValueKind.Group),
                            IndexStep item => (item.Position.ToString(CultureInfo.InvariantCulture), shape.Item ?? Shape.Unknown, ValueKind.List),
                            _ => throw new ExportException(ExportException.Unwritten, $"{where}: a path step of an unknown kind."),
                        };
                        var container = shape.Kind == into ? expression : $"(({TypeOf(into)}){expression})";
                        expression = next.Kind == ValueKind.Any && !next.IsSelection ? $"{container}[{key}]" : $"(({TypeOf(next)}){container}[{key}])";
                        shape = next;
                    }

                    return (expression, shape);
                }

                case ArgumentList list:
                {
                    // Written in item by item (a polyline's points): the list a loop would build, of the same items.
                    var items = list.Items.Select((item, k) => Value(item, false, context, nodes, index, $"{where}, item {k + 1}")).ToList();
                    var kinds = items.Select(i => i.Shape).Distinct().ToList();
                    return ($"ImmutableList.Create<object>({string.Join(", ", items.Select(i => i.Expression))})", new Shape(ValueKind.List, Item: kinds.Count == 1 ? kinds[0] : Shape.Unknown));
                }

                case Call c:
                {
                    var op = _registry.Find(c.Operation) ?? throw new ExportException("swarf.unknown-operation", $"{where}: there is no operation \"{c.Operation}\".");
                    var expression = Expression(op, c.Arguments, context, nodes, index, where, out var makes);
                    return (expression, new Shape(makes));
                }

                case Selector selector:
                {
                    // Kerf's own call after the shape's C# (C9; D4): plate.Edges().ParallelTo(Axis.Z). The shape is kept
                    // beside it, so an operation that takes the selection can write the solid Kerf's call needs.
                    var what = selector.Selects == Selects.Edges ? "edges" : "faces";
                    // Of a part, in a Joint frame: of the shape it places, as that is drawn (Parameter.OfPart).
                    var (drawn, drawnAt) = (selector.Of, index);
                    IReadOnlyList<string> inside = [];
                    if (nodes[index].Operation == Flow.JointFrame && AssemblyShapes.PartOf(selector.Of) is var (held, way) && nodes.ToList().FindIndex(n => n.Id == held && n.Operation == Flow.Part) is >= 0 and var partAt &&
                        nodes[partAt].Arguments.GetValueOrDefault("shape") is { } places)
                    {
                        (drawn, drawnAt, inside) = (places, partAt, way);
                    }

                    var of = Shaped(Value(drawn, false, context, nodes, drawnAt, where), where);
                    if (inside.Count > 0)
                    {
                        // Of a part in the assembly it places: that one's shape, kept with the assembly.
                        of = ($"InnerParts.Of({of.Expression}, {string.Join(", ", inside.Select(StringLiteral))})", new Shape(ValueKind.Part));
                        drawn = AssemblyShapes.Through(_graph, (PathReference)selector.Of) is { } parts && parts.Count == inside.Count ? parts[^1].Arguments.GetValueOrDefault("shape") ?? drawn : drawn;
                    }

                    if (selector.Steps is not { } steps)
                    {
                        throw new ExportException("swarf.missing-argument", $"{where}: no {what} are chosen yet: pick them, or choose a rule, before exporting.");
                    }

                    // What a node made is Kerf's record of it, asked of the Part the code makes (Select.Last): exported
                    // only where it means what the graph means by it (F14). The graph refuses the rest, and so does this,
                    // rather than write code that selects what some earlier operation made.
                    foreach (var made in steps.Steps.OfType<MadeByStep>())
                    {
                        if (!Literals.Same(made.Node, selector.Of) &&
                            !(Reached(made.Node) is { } maker && Reached(drawn) is { } of2 && ShapeNode(maker) == ShapeNode(of2)))
                        {
                            throw new ExportException("swarf.made-by-elsewhere", $"{where}: it selects what one node made of another, later shape, and Swarf can't yet follow " +
                                                      $"what a node made through the steps after it, in the graph or in C#.");
                        }

                        if (SwarfSteps.Reached(made.Node, id => _graph.Find(id)?.Node) is { } node &&
                            (node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal) || Operation(node) is not { } op ||
                             Flow.HasBlocks(op) && op.Id != Flow.Sketch || op.Id is "op.move" or "op.rotate"))
                        {
                            throw new ExportException("swarf.made-by-unrecorded", $"{where}: it selects what {node.Name ?? "a node"} made, which makes nothing of its own that Kerf records " +
                                                      "(it moves what it is given, or its result is made by the nodes inside it).");
                        }

                        // A list of tools is folded in one at a time, so Kerf's record is of the last item's alone, as in
                        // the graph, which refuses it; so does this.
                        if (SwarfSteps.Reached(made.Node, id => _graph.Find(id)?.Node) is { Operation: "op.cut" or "op.join" or "op.intersect" } boolean &&
                            boolean.Arguments.GetValueOrDefault("tool") is NodeReference tool && _graph.Find(tool.Node)?.Node.Operation == Flow.List)
                        {
                            throw new ExportException("swarf.made-by-unrecorded", $"{where}: it selects what {boolean.Name ?? "a node"} made, whose tool is a list, taken one item at a time, " +
                                                      "and Kerf's record is of the last item's alone.");
                        }
                    }

                    var known = of.Shape.Kind is ValueKind.Part or ValueKind.Sketch;
                    // An assembly's edges and faces aren't selected, in the graph or here, nor a placed part's.
                    if (of.Shape.Kind is ValueKind.Assembly or ValueKind.Placed)
                    {
                        of = (NoSelecting(of.Shape.Kind, what, "ModelShape"), Shape.Unknown);
                    }
                    else if (of.Shape.Kind == ValueKind.Any && MakesAssemblies)
                    {
                        of = ($"Assemblies.Selectable({of.Expression}, {StringLiteral(what)})", of.Shape);
                    }

                    // A surface's edges and faces aren't selected, in the graph or here; one that may come out of an if or a list
                    // is told when the code runs.
                    var shape = known ? Wrapped(of.Expression)
                        : of.Shape.Kind == ValueKind.Surface || of.Shape.Kind == ValueKind.Any && MakesSurfaces
                            ? $"Surfaces.Selectable({of.Expression}, {StringLiteral(what)})"
                        : $"((ModelShape){Wrapped(of.Expression)})";
                    // What a step takes that isn't written in is the argument's own C#: which group (a loop's pass, a
                    // number's name), read by a helper that counts as the graph does, from the end when negative; an axis
                    // from a node (D5, D10); an "of" step's faces, their own selector; a point; how many.
                    string Taken(Argument argument)
                    {
                        var name = steps.Steps.SelectMany(step => step.Arguments).FirstOrDefault(a => ReferenceEquals(a.Value, argument)).Key;
                        var taken = Value(argument, false, context, nodes, index, where);
                        var written = taken.Expression;
                        // An edge or a face given for a step's axis is its axis: either way along it for ParallelTo, as parallel
                        // has no way round; refused, as the graph refuses it, where the step goes along it.
                        if (name is not ("take" or "faces" or "point" or "count" or "node") && taken.Shape.IsSelection && taken.Shape.Kind is ValueKind.Edges or ValueKind.Faces)
                        {
                            var either = steps.Steps.Any(step => step is ParallelStep p && ReferenceEquals(p.To, argument));
                            written = $"{(taken.Shape.Kind == ValueKind.Edges ? "EdgeAxis" : "FaceAxis")}({Items(taken)}, {(either ? "KeptWays.Either" : "null")})";
                        }

                        // A maker reached by a path (a list's item by its number) is the node it reaches, written in place,
                        // typed, as the graph judges it by that node.
                        if (name == "node" && argument is PathReference && Reached(argument) is { } item && _shapes.ContainsKey(item))
                        {
                            written = Use(item);
                        }

                        // A maker reached by a path is judged by the node it reaches, as in the graph; a function's input
                        // by the shape given, which the code can check only for a record.
                        if (name == "node" && (SwarfSteps.Reached(argument, id => _graph.Find(id)?.Node) is { } made ? made : null) is var reached &&
                            (reached is not null || argument is Input))
                        {
                            // The node that made them, checked when the code runs as the graph checks it (F14): a record
                            // there, and not merely the one of the shape it was given (a pattern of one by a count set
                            // elsewhere), else it throws, saying so, rather than select what another operation made.
                            var given = reached is not null && Operation(reached)?.Base(reached.Arguments) is { } basis && reached.Arguments.GetValueOrDefault(basis.Name) is { } input
                                ? input switch
                                {
                                    NodeReference or PathReference => AsShape(Shaped(Value(input, false, context, nodes, index, where), where)),
                                    Selector { Of: var shapeOf } => AsShape(Shaped(Value(shapeOf, false, context, nodes, index, where), where)),
                                    _ => null,
                                }
                                : null;
                            var label = (SwarfSteps.Called(argument, id => _graph.Find(id)?.Node) ?? (reached is null ? null : Operation(reached)?.DisplayName) ?? "the node");
                            return $"Maker({written}, {given ?? "null"}, {StringLiteral(label)})";
                        }

                        return name == "take" ? $"GroupPlace({written})" : written;
                    }
                    var selected = steps.CSharp(shape, selector.Selects, Taken);
                    // What it selected when made, compared with what it selects as the program runs, element by element, by
                    // the app's own code (Expectation, D6), keeping the node's warning where it differs. Outside every loop
                    // and function, against its expect; inside one, against its case for the call or pass the code is in
                    // (C14), which Instance keeps as the program runs, by the very ways Swarf keys them. One that remembers
                    // nothing warns as Swarf does, and says so beside its statement.
                    var inBlock = context.Inputs is not null || context.Loops.Count > 0;
                    if (!inBlock && selector.Expect is { } expect)
                    {
                        Remembered.Add((where, expect, null));
                        // The shape as written once for the selector: its own C#, cast to ModelShape where its kind isn't known.
                        selected = $"Selections.Expectation.Checked({selected}, {shape}, Remembered.Selection{Remembered.Count}, \"{what}\"{(AxisSources.Has(_graph, selector) ? ", axis: true" : "")})";
                    }
                    else if (!inBlock)
                    {
                        _notes.Add($"Swarf remembers nothing for what this selects, so it can't check it: where it selects anything, it warns {BuiltIn.NotRemembered}, as Swarf does.");
                        selected = $"Instance.NothingRemembered({selected}, \"{what}\")";
                    }
                    else
                    {
                        Remembered.Add((where, null, selector));
                        if (Ran(selector.Cases).Count == 0)
                        {
                            _notes.Add($"Swarf remembers nothing for what this selects in any call or pass, so it can't check it: where it selects anything, each warns {BuiltIn.NotRemembered}, as Swarf does.");
                        }

                        selected = $"Instance.Checked({selected}, {shape}, Remembered.Selection{Remembered.Count})";
                    }

                    return (selected, new Shape(selector.Gives) { Of = of.Expression, OfKind = known ? of.Shape.Kind : ValueKind.Any });
                }

                case Missing m:
                    // What it used was deleted (D2): there is nothing to write, and a default would be a guess.
                    throw new ExportException("swarf.missing-input", $"{where}: {m.Deleted} {m.Gone}, and nothing was given in its place (it was {InWords.AsTyped(m.Was)}).");
                default:
                    throw new ExportException(ExportException.Unwritten, $"{where}: an argument of an unknown kind.");
            }
        }

        private (string, Shape) Reference(NodeId id, Context context, IReadOnlyList<Node> nodes, int index, string where, bool raw)
        {
            if (_graph.Find(id) is null)
            {
                // A file may hold one (C13): said as what it is, not as a node in the wrong place.
                throw new ExportException("swarf.missing-node", $"{where}: refers to a node that isn't in the graph.");
            }

            if (context.Owners.TryGetValue(id, out var owner))
            {
                // A node this one is inside: a loop's running variable, or an if's or a switch's From.
                return owner.Expression is { } works
                    ? (works, owner.Shape)
                    : throw new ExportException("swarf.own-block", $"{where}: refers to the node it is inside, which gives it nothing to work on: an if or a switch with no From, or a group or a list.");
            }

            for (var i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Id == id)
                {
                    return i < index ? (raw ? _ids[id] : Use(id), ShapeOf(id)) : throw new ExportException("swarf.node-below", $"{where}: refers to a node that isn't above it.");
                }
            }

            // A node above an enclosing block: already written, and visible in C# as in the graph (C7).
            return _shapes.ContainsKey(id)
                ? (raw ? _ids[id] : Use(id), ShapeOf(id))
                : throw new ExportException("swarf.node-below", $"{where}: refers to a node that isn't above it.");
        }
    }

    // A function input's default, which refers to nothing (D9), so it is worked out here and written as its value.
    private static string Default(FunctionInput input, string function) =>
        input.Default is Literal l ? Literal(l, function)
        : input.DefaultValue is { } value and not ErrorValue ? Literal(value, function)
        : throw new ExportException(ExportException.Unwritten, $"{function}: the default of the input \"{input.Name}\" can't be worked out{(input.DefaultValue is ErrorValue e ? $": {e.Carrying.Message}" : ".")}");

    // A literal argument: a number always in millimetres or degrees, as Kerf takes it (D8 of docs/format-4.md), with what
    // the maker typed in a comment where that was another unit, so the C# can be read against the graph: 25.4 /* 1 in */.
    private static string Literal(Literal literal, string where) =>
        literal is { Value: NumberValue, Unit: { } unit, Typed: { } typed }
            ? $"{Literal(literal.Value, where)} /* {Said(unit.Show(typed))} */"
            : Literal(literal.Value, where);

    // Choices are written bare, by key (the operation turns "z" into Axis.Z); the rest as C# literals.
    private static string Literal(Value value, string where) => value switch
    {
        NumberValue n => Results.CSharp(n.Number),
        BooleanValue b => b.Boolean ? "true" : "false",
        TextValue t => StringLiteral(t.Text),
        ChoiceValue c => c.Choice,
        VectorValue v => $"new Vector3D({Results.CSharp(v.X)}, {Results.CSharp(v.Y)}, {Results.CSharp(v.Z)})",
        // A standard plane or axis as Kerf names it (D10): the same normals, XZ's −Y among them.
        PlaneValue { Key: { } plane } => $"Frame3D.{plane}",
        AxisValue { Key: { } axis } => $"Axis3D.{axis}Axis",
        // A file brought in (D19): its content, read where the program runs or written in.
        FileValue file => BuiltIn.FileCode(file),
        _ => throw new ExportException(ExportException.Unwritten, $"{where}: a {value.Kind} can't be written as a literal."),
    };

    // A value's C# type: a selection carried with its shape is the tuple of the two (D4).
    private static string TypeOf(Shape shape) =>
        shape is { Carried: true, IsSelection: true } ? $"(ModelShape Of, {TypeOf(shape.Kind)} Items)" : TypeOf(shape.Kind);

    private static string TypeOf(ValueKind kind) => kind switch
    {
        ValueKind.Number => "double",
        ValueKind.Boolean => "bool",
        ValueKind.Text => "string",
        ValueKind.Choice => "string",
        ValueKind.Vector => "Vector3D",
        ValueKind.Part => "Part",
        ValueKind.Sketch => "Sketch",
        ValueKind.Curve => "ImmutableList<Curve>",
        ValueKind.Edges => "ShapeList<Edge>",
        ValueKind.Faces => "ShapeList<Face>",
        ValueKind.List => "ImmutableList<object>",
        ValueKind.Group => "ImmutableDictionary<string, object>",
        ValueKind.Plane => "Frame3D",
        ValueKind.Axis => "Axis3D",
        ValueKind.File => "byte[]",
        ValueKind.Mesh => "SwarfMesh",
        // A shape that is neither a solid nor a sketch, so no part of the program takes it for either.
        ValueKind.Surface => "Assembly",
        // Kerf's own too, of its parts; and one of those, which is a solid or a mesh where it stands (docs/assemblies.md).
        ValueKind.Assembly => "Assembly",
        ValueKind.Placed => "ModelShape",
        // Its CSV.
        ValueKind.Bill => "string",
        ValueKind.JointFrame => "Frame3D",
        // Where it puts the one part in the other's shape.
        ValueKind.Joint => "Placement",
        // A value the exporter can't type before it runs: an object, cast to what takes it (Given), never dynamic.
        _ => "object",
    };

    /// <summary>
    /// A name as a C# identifier: words joined in camel case (<c>top edges</c> → <c>topEdges</c>), or Pascal case for a
    /// type (<c>Top edges</c> → <c>TopEdges</c>); keywords escaped.
    /// </summary>
    public static string Identifier(string name, string fallback, bool pascal = false)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var c in name)
        {
            if (char.IsLetterOrDigit(c) || c == '_')
            {
                word.Append(c);
            }
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        if (words.Count == 0)
        {
            return fallback;
        }

        var first = pascal ? char.ToUpperInvariant(words[0][0]) : char.ToLowerInvariant(words[0][0]);
        var id = new StringBuilder(first + words[0][1..]);
        foreach (var w in words.Skip(1))
        {
            id.Append(char.ToUpperInvariant(w[0])).Append(w[1..]);
        }

        var s = id.ToString();
        if (char.IsDigit(s[0]))
        {
            s = "_" + s;
        }

        return Keywords.Contains(s) ? "@" + s : s;
    }

    // C#'s reserved keywords, and var (a node named "var" would read badly), which take an @ as identifiers.
    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
        "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
        "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
        "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override",
        "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof",
        "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint",
        "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while", "var",
    };

    /// <summary>Text as a C# string literal: the one way (<see cref="CodeText.Literal"/>).</summary>
    private static string StringLiteral(string text) => CodeText.Literal(text);

    /// <summary>Text from the document in a comment: the one way (<see cref="CodeText.Comment"/>).</summary>
    private static string Said(string text) => CodeText.Comment(text);
}
