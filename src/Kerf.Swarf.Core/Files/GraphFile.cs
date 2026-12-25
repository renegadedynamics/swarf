using System.Text;
using System.Text.Json;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Files;

/// <summary>A <c>.swarf</c> file that can't be read, saying where and why.</summary>
public sealed class GraphFileException(string message) : Exception(InWords.Plain(message)) // in millimetres: a file refused has no document to say it in
{
    /// <summary>Whether it is a limit of the file's, not a fault: what is nested more deeply than a file holds
    /// (<see cref="GraphFile.MaxDepth"/>). A maker can build it; the edit that would is refused, saying what to do.</summary>
    public bool IsLimit { get; init; }
}

/// <summary>
/// The <c>.swarf</c> file (C13): JSON, UTF-8, readable and friendly to version control. It holds the format's version,
/// the document's settings, the nodes with their ids, operation ids and arguments, literals with their units, and
/// references by id. Results are never saved; they are recalculated. Written and read by hand (no reflection), so it
/// trims safely in the browser.
/// <para>
/// Format 4 (docs/format-4.md, D16) is read strictly: a field, an operation, a parameter, a choice's key, a block or a
/// setting this Swarf doesn't know is an error naming it and where it is, never skipped, since a file read with a part
/// left out would be a different model shown as if it were the same. Older formats are refused, saying so: none is
/// converted (owner, 19 November 2026).
/// </para>
/// </summary>
public static partial class GraphFile
{
    public const string Format = "swarf";

    /// <summary>The format this Swarf writes and reads.</summary>
    public const int Version = 4;

    /// <summary>
    /// While format 4's changes are being made (docs/format-4.md), each pull request that changes the file raises this,
    /// and a file of any other draft is refused: it was saved by another version, 0.12.0 perhaps, whose file may mean
    /// something else. The last of those pull requests removes it.
    /// </summary>
    public const int Draft = 41;

    /// <summary>
    /// How deep a file's JSON may nest, written and read alike: expressions' calls, selectors and blocks inside each
    /// other, together. A guard: the reader, the checks and the evaluator walk a graph by recursion, and a file nested
    /// without end (made by hand, or hostile) would overflow the stack and end the app with no word said. Blocks meet
    /// their own, lower limit first (<see cref="Evaluator.MaxBlocks"/>), so it is expressions that meet this. Counted by
    /// the walk that writes a file (<see cref="Depths"/>), so the check every edit passes, the writer and the reader agree.
    /// </summary>
    public const int MaxDepth = 256;

    // The writer's own limit is JSON's default: the walk refuses anything past MaxDepth before the writer would.
    // Indented, and with each character as itself but those JSON must escape (quotes, backslashes, control characters), so
    // an SVG kept in a document reads as SVG (<svg …>, not \u003Csvg …>) and a name with an apostrophe as it is typed. A
    // .swarf file is never put inside HTML, which is all the default escaping guards against.
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonDocumentOptions ReaderOptions = new() { MaxDepth = MaxDepth };

    // ----- Checking

    /// <summary>
    /// Why the graph's file couldn't be saved or would be refused on opening, or null if neither: for an edit to be
    /// checked before it is made, so that no edit, the app's or an assistant's, can leave a graph that can't be saved and
    /// opened again. It is what reading checks (<see cref="GraphCheck"/>), and the depths, counted by the walk that writes
    /// the file (<see cref="Depths"/>): nested deeper than a file holds, or blocks deeper than the evaluator runs. A save
    /// writes the file and reads it back as well, as the last line of defence.
    /// </summary>
    public static string? Fault(Graph graph, Registry? registry = null) => Problem(graph, registry)?.Message;

    /// <summary>The same as <see cref="Fault"/>, as the exception that says it: whether it is a limit
    /// (<see cref="GraphFileException.IsLimit"/>) that a maker can reach, not a fault in Swarf.</summary>
    public static GraphFileException? Problem(Graph graph, Registry? registry = null)
    {
        registry ??= Registry.Default;
        if (TooDeepIn(graph, registry) is { } deep)
        {
            return deep;
        }

        try
        {
            GraphCheck.Check(graph, registry);
            return null;
        }
        catch (GraphFileException e)
        {
            return e;
        }
    }

    /// <summary>Whether the graph is within the depths a file holds and the evaluator runs (<see cref="Depths"/>): what a
    /// fill must keep it to, as an edit must.</summary>
    public static bool Fits(Graph graph, Registry? registry = null) => TooDeepIn(graph, registry ?? Registry.Default) is null;

    // ----- Writing

    /// <summary>The graph as its file's text. No byte-order mark is ever written, here or to a stream: a .swarf file is
    /// plain UTF-8, and the same bytes on every platform.</summary>
    public static string Write(Graph graph, Registry? registry = null)
    {
        using var stream = new MemoryStream();
        Write(graph, stream, registry);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Writes the graph, having checked it as reading would (<see cref="GraphCheck"/>): a graph whose file would be
    /// refused on opening isn't written at all, and the save fails saying which node and why. That should never
    /// happen; it is here so that a fault in Swarf can never cost a maker their file.
    /// </summary>
    public static void Write(Graph graph, Stream stream, Registry? registry = null)
    {
        registry ??= Registry.Default;
        try
        {
            GraphCheck.Check(graph, registry);
        }
        catch (GraphFileException e)
        {
            throw new GraphFileException(
                $"The graph wasn't saved, as Swarf would refuse the file on opening it: {e.Message} This is a fault in Swarf; please report it. ({Values.FaultCodes.UnsaveableGraph})");
        }

        // Written whole first, so a graph nested too deeply to save leaves the stream as it was, never half a file; then
        // read back by the reader that opens files, so that Swarf never saves one it would refuse. Either refusal writes
        // nothing; the second would be a fault in Swarf, said as one.
        var bytes = Unchecked(graph, registry);
        try
        {
            ReadChecked(bytes, registry);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            throw new GraphFileException(
                $"The graph wasn't saved, as Swarf couldn't open again what it would write: {e.Message} This is a fault in Swarf; please report it. ({Values.FaultCodes.UnsaveableGraph})");
        }

        stream.Write(bytes.Span);
    }

    // The graph's file, unchecked but for its depths: nested deeper than a file holds is refused, naming where.
    private static ReadOnlyMemory<byte> Unchecked(Graph graph, Registry registry)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, WriterOptions))
        {
            try
            {
                WriteGraph(new Sink(json), graph, registry);
            }
            catch (TooDeep deep)
            {
                throw TooDeepToSave(deep);
            }
        }

        return stream.GetBuffer().AsMemory(0, (int)stream.Length);
    }

    private static void WriteGraph(Sink w, Graph graph, Registry registry)
    {
        w.WriteStartObject();
        w.WriteString("format", Format);
        w.WriteNumber("version", Version);
        w.WriteNumber("draft", Draft);
        // Written out in full, so a file says what its lengths are shown in (D8, D16), and what its exports are made to
        // (D18): a later Swarf with other defaults then exports the same mesh.
        w.WriteStartObject("settings");
        w.WriteStartObject("units");
        w.WriteString("length", graph.Settings.Length.Key);
        w.WriteEndObject();
        w.WriteStartObject("export");
        w.WritePropertyName("tolerance");
        WriteLiteral(w, graph.Settings.Export.Tolerance);
        w.WritePropertyName("angle");
        WriteLiteral(w, graph.Settings.Export.Angle);
        w.WriteEndObject();
        // Which way up the part prints (draft 27), only where the maker has turned it: as drawn is what a file without it
        // means, by the format, not by a default of this Swarf's, so a document never turned is written as before.
        if (graph.Settings.Print.Face is { } face)
        {
            // The face on the bed, as any selector is written (D4 to D6): its rule and what it selected when chosen.
            w.WriteStartObject("print");
            w.WritePropertyName("face");
            WriteSelector(w, face, registry);
            w.WriteStartArray("seen");
            foreach (var n in graph.Settings.Print.Seen ?? [])
            {
                w.WriteNumberValue(n);
            }

            w.WriteEndArray();
            w.WriteBoolean("turn-exports", graph.Settings.Print.TurnExports);
            w.WriteEndObject();
        }

        w.WriteEndObject();
        if (graph.Tables.Count > 0)
        {
            // The rows the document uses (D18), only where it has any: a file with no holes says nothing of screws.
            w.WritePropertyName("tables");
            WriteTables(w, graph.Tables);
        }

        WriteNodes(w, "nodes", graph.Nodes, registry);
        if (graph.Functions.Count > 0)
        {
            w.WriteStartArray("functions");
            foreach (var f in graph.Functions)
            {
                w.WriteStartObject();
                w.WriteString("id", f.Id);
                w.WriteString("name", f.Name);
                w.WriteStartArray("inputs");
                foreach (var input in f.Inputs)
                {
                    w.WriteStartObject();
                    w.WriteString("name", input.Name);
                    w.WriteString("kind", input.Kind.ToString().ToLowerInvariant());
                    if (input.Dimension is { } d)
                    {
                        w.WriteString("unit", Unit(d));
                    }

                    if (input.Default is { } value)
                    {
                        w.WritePropertyName("default");
                        try
                        {
                            WriteArgument(w, value, registry);
                        }
                        catch (Exceeded e)
                        {
                            throw new TooDeep([$"{Places.Function(f.Name, graph.Functions.ToList().IndexOf(f) + 1)}, input \"{input.Name}\", its default"], e.Blocks, e.Limit);
                        }
                    }

                    w.WriteEndObject();
                }

                w.WriteEndArray();
                // A body is worked out one level in, its call's: so its blocks may go one fewer deep.
                w.BlockLimit = Evaluator.MaxBlocks - 1;
                try
                {
                    WriteNodes(w, "nodes", f.Body, registry);
                }
                catch (TooDeep inner)
                {
                    throw inner.In(Places.Function(f.Name, graph.Functions.ToList().IndexOf(f) + 1));
                }
                finally
                {
                    w.BlockLimit = Evaluator.MaxBlocks;
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        WriteShapes(w);
        w.WriteEndObject();
    }

    /// <summary>
    /// The shapes the selectors remember (draft 41), each once however many selectors are of it, in the order they are first needed:
    /// its box, the mean of its vertices and its places (<see cref="Selection.PartPlaces"/>), which say how the part was turned or moved
    /// since. A selector says which is its own by its number here, from 1. Left out where nothing is remembered of any.
    /// <code>{"centre": [0, 0, 5], "size": [30, 20, 10], "mean": [0, 0, 5], "marks": [{"kind": "corner", "outline": true, "at": [-15, -10, 0], "look": [1, 1, 1], "made": [1, 1, 1]}, …]}</code>
    /// </summary>
    private static void WriteShapes(Sink w)
    {
        if (w.Shapes.Count == 0)
        {
            return;
        }

        w.WriteStartArray("shapes");
        foreach (var shape in w.Shapes)
        {
            w.WriteStartObject();
            void Line(string name, double[] figures)
            {
                w.WritePropertyName(name);
                w.WriteRawValue(() => Numbers(figures), 1);
            }

            Line("centre", shape.Box.Centre);
            Line("size", shape.Box.Size);
            Line("mean", shape.Mean);
            w.WriteStartArray("marks");
            foreach (var m in shape.Part.Marks)
            {
                // Only what one of its kind has, and never a ring's run, which its axis and where it starts give.
                var figures = new List<string> { $"\"at\": {Numbers(m.At)}" };
                if (m.Kind is "ring" or "arc" or "ball")
                {
                    figures.Add($"\"size\": {Number(m.Size)}");
                }

                if (m.Kind is "corner" or "ring" or "arc")
                {
                    figures.Add($"\"look\": {Numbers(m.Look)}");
                }

                if (m.Kind is "corner" or "ring")
                {
                    figures.Add($"\"made\": {Numbers(m.Made)}");
                }

                w.WriteRawValue(() => $"\n{new string(' ', 2 * w.CurrentDepth)}{{\"kind\": \"{JsonEncodedText.Encode(m.Kind)}\", \"outline\": {(m.Outline ? "true" : "false")}, {string.Join(", ", figures)}}}", 2);
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    /// <summary>
    /// Tables (D18), as the document's <c>"tables"</c> and Swarf's own data file write them: each kind by its key, each
    /// row by its key, each figure a number with the unit it was written in, and where the row comes from.
    /// <code>{"screws": {"M3": {"clearance": {"number": 3.4, "unit": "mm"}, …, "source": "ISO 273 medium; …"}}}</code>
    /// </summary>
    private static void WriteTables(Sink w, IEnumerable<Table> tables)
    {
        w.WriteStartObject();
        foreach (var table in tables)
        {
            w.WriteStartObject(table.Kind.Key);
            foreach (var row in table.Rows)
            {
                w.WriteStartObject(row.Key);
                foreach (var column in table.Kind.Columns)
                {
                    w.WritePropertyName(column.Key);
                    WriteLiteral(w, row.Values[column.Key]);
                }

                w.WriteString("source", row.Source);
                w.WriteEndObject();
            }

            w.WriteEndObject();
        }

        w.WriteEndObject();
    }

    /// <summary>Tables as text, as a document writes them: for the maker's own rows, kept in the preferences (D18).</summary>
    public static string WriteTables(IReadOnlyList<Table> tables)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, WriterOptions))
        {
            WriteTables(new Sink(w) { Limited = false }, tables);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Tables written as a document writes them (the maker's own rows, from the preferences), or why they can't
    /// be read: checked as a document's are.</summary>
    public static IReadOnlyList<Table> ReadTables(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return Tables(document.RootElement, "the tables");
        }
        catch (JsonException e)
        {
            throw new GraphFileException($"The tables aren't valid JSON ({e.Message}).");
        }
    }

    /// <summary>Swarf's own tables, from the data file it ships (<c>Tables/tables.json</c>), read as a document's are.</summary>
    internal static IReadOnlyList<Table> ShippedTables()
    {
        using var stream = typeof(GraphFile).Assembly.GetManifestResourceStream("Kerf.Swarf.Core.Tables.tables.json")
                           ?? throw new InvalidOperationException("Swarf's own tables aren't in its assembly.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return ReadTables(reader.ReadToEnd());
    }

    private static void WriteNodes(Sink w, string property, IEnumerable<Node> nodes, Registry registry)
    {
        w.WriteStartArray(property);
        var position = 0;
        foreach (var node in nodes)
        {
            position++;
            try
            {
                WriteNode(w, node, registry);
            }
            catch (Exceeded e)
            {
                throw new TooDeep([Places.Node(node.Name, position)], e.Blocks, e.Limit);
            }
            catch (TooDeep inner)
            {
                throw inner.In(Places.Node(node.Name, position));
            }
        }

        w.WriteEndArray();
    }

    // One node: counted, where only counting, by what it counted to before if it has been (a node is immutable, so its
    // depths below where it starts are its own); and a node with blocks is a level of blocks to the evaluator.
    private static void WriteNode(Sink w, Node node, Registry registry)
    {
        if (w.Counting && w.Remember && Counts.TryGetValue(node, out var known))
        {
            w.Reach(w.Depth + known.Json, w.Blocks + known.Blocks);
            return;
        }

        var (depth, blocks, deepest, deepestBlocks) = (w.Depth, w.Blocks, w.Deepest, w.DeepestBlocks);
        (w.Deepest, w.DeepestBlocks) = (depth, blocks + (Evaluator.MaxBlocks - w.BlockLimit));
        var flow = registry.Find(node.Operation) is { } operation && Flow.HasBlocks(operation);
        if (flow)
        {
            w.IntoBlocks();
        }

        WriteNodeItself(w, node, registry);
        if (flow)
        {
            w.OutOfBlocks();
        }

        var counted = new Counted(w.Deepest - depth, w.DeepestBlocks - (blocks + (Evaluator.MaxBlocks - w.BlockLimit)));
        (w.Deepest, w.DeepestBlocks) = (Math.Max(deepest, w.Deepest), Math.Max(deepestBlocks, w.DeepestBlocks));
        if (w.Counting && w.Limited)
        {
            Counts.AddOrUpdate(node, counted);
        }
    }

    private static void WriteNodeItself(Sink w, Node node, Registry registry)
    {
        {
            w.WriteStartObject();
            w.WriteString("id", node.Id.Value);
            if (node.Name is not null)
            {
                w.WriteString("name", node.Name);
            }

            if (node.IsParameter)
            {
                // An object, not a flag, so what a customiser needs (a range, a step, a label) can be added to it (D16).
                w.WriteStartObject("parameter");
                w.WriteEndObject();
            }

            if (node.ByAssistant)
            {
                w.WriteBoolean("assistant", true);
            }

            // Left out when false, as "assistant" is: a file with nothing suppressed reads as it always did.
            if (node.Suppressed)
            {
                w.WriteBoolean("suppressed", true);
            }

            // Only a List's item kept as a copy says so, with what it is a copy of, by id (draft 34).
            if (node.CopyOf is { } of)
            {
                w.WriteString("copy", of.Value);
            }

            w.WriteString("operation", node.Operation);
            WriteVersion(w, node.Version);
            WriteArguments(w, node.Operation, node.Arguments, registry);
            // What its own rule took when it was made, always written for an operation that takes something (as a selector's
            // "expect" is), so that remembering nothing is said and never merely absent.
            if (node.Taken is not null || registry.Find(node.Operation) is { Takes.Count: > 0 })
            {
                w.WriteStartObject("taken");
                WriteMemory(w, node.Taken ?? Graphs.Selector.OfPlaces());
                w.WriteEndObject();
            }

            if (node.Blocks.Count > 0)
            {
                w.WriteStartArray("blocks");
                foreach (var block in node.Blocks)
                {
                    w.WriteStartObject();
                    w.WriteString("name", block.Name);
                    WriteNodes(w, "nodes", block.Nodes, registry);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
            }

            w.WriteEndObject();
        }
    }

    // Every operation is at version 1 in format 4, so a version is written only when one has risen (D16): a file
    // doesn't repeat what every node says.
    private static void WriteVersion(Sink w, int version)
    {
        if (version != 1)
        {
            w.WriteNumber("version", version);
        }
    }

    // Arguments in the parameters' order where the operation is known, else by name, so files diff well.
    private static void WriteArguments(Sink w, string operation, ISchematiqDictionary<string, Argument> arguments, Registry registry)
    {
        var order = registry.Find(operation)?.Parameters.Select(p => p.Name).ToList() ?? [];
        var names = arguments.Keys.OrderBy(n => order.IndexOf(n) is var i and >= 0 ? i : int.MaxValue).ThenBy(n => n, StringComparer.Ordinal);
        w.WriteStartObject("arguments");
        foreach (var name in names)
        {
            w.WritePropertyName(name);
            WriteArgument(w, arguments[name], registry);
        }

        w.WriteEndObject();
    }

    private static void WriteArgument(Sink w, Argument argument, Registry registry)
    {
        switch (argument)
        {
            case NodeReference r:
                w.WriteStartObject();
                w.WriteString("node", r.Node.Value);
                w.WriteEndObject();
                break;
            case LoopVariable v:
                w.WriteStartObject();
                w.WriteString("loop", v.Loop.Value);
                w.WriteEndObject();
                break;
            case Input input:
                w.WriteStartObject();
                w.WriteString("input", input.Name);
                w.WriteEndObject();
                break;
            case SketchFrame frame:
                // A sketch's own origin (D11), named from inside it, or its own axes, named by a node that takes it (D10):
                // no node's id, so no walk of references meets it.
                w.WriteStartObject();
                w.WriteString("sketch", frame.Part);
                w.WriteEndObject();
                break;
            case PathReference path:
                // {"path": {"root": …, "steps": ["holes", 4, "radius"]}}: names are named nodes, numbers indices.
                w.WriteStartObject();
                w.WriteStartObject("path");
                w.WritePropertyName("root");
                WriteArgument(w, path.Root, registry);
                w.WriteStartArray("steps");
                foreach (var step in path.Steps)
                {
                    if (step is NameStep p)
                    {
                        w.WriteStringValue(p.Name);
                    }
                    else
                    {
                        w.WriteNumberValue(((IndexStep)step).Position);
                    }
                }

                w.WriteEndArray();
                w.WriteEndObject();
                w.WriteEndObject();
                break;
            case Call c:
                w.WriteStartObject();
                w.WriteString("call", c.Operation);
                WriteVersion(w, c.Version);
                WriteArguments(w, c.Operation, c.Arguments, registry);
                w.WriteEndObject();
                break;
            case Selector s:
                WriteSelector(w, s, registry);
                break;
            case ArgumentList list:
                // {"list": [{"node": …}, {"path": …}]}: several references in order, a pattern's or an offset's geometry (C20).
                w.WriteStartObject();
                w.WriteStartArray("list");
                foreach (var item in list.Items)
                {
                    WriteArgument(w, item, registry);
                }

                w.WriteEndArray();
                w.WriteEndObject();
                break;
            case Literal l:
                WriteLiteral(w, l);
                break;
            case Missing m:
                // {"missing": {"was": "plate.length", "deleted": "plate"}}: an input whose source was deleted (D2).
                w.WriteStartObject();
                w.WriteStartObject("missing");
                w.WriteString("was", m.Was);
                w.WriteString("deleted", m.Deleted);
                if (m.Gone != Missing.WasDeleted)
                {
                    // What became of it, where it wasn't a delete: "can't be seen where this was pasted" (F4).
                    w.WriteString("gone", m.Gone);
                }

                w.WriteEndObject();
                w.WriteEndObject();
                break;
            default:
                throw new InvalidOperationException($"An argument of an unknown kind: {argument.GetType().Name}.");
        }
    }

    /// <summary>
    /// A selector (D4 to D6 of docs/format-4.md): what it selects, the shape it selects of, its steps as data, and what
    /// it selected when made. All four are always written: a selector with no rule yet has <c>"steps": "unset"</c>, and
    /// one that remembers nothing <c>"expect": "unset"</c>, so neither is ever simply absent.
    /// <code>{"select": "edges", "of": {"node": "…"}, "steps": [{"step": "group", "along": {"axis": "Z"}, "take": {"number": -1}}],
    ///  "expect": {"count": 4, "types": ["line"], "shape": {"centre": [0, 0, 0], "size": [30, 20, 10], "mean": [0, 0, 0]},
    ///  "elements": [{"type": "line", "at": [0, -10, 5], "size": [30, 0, 0], "measure": 30, "facing": [[0, -1, 0], [0, 0, 1]]}, …]}}</code>
    /// </summary>
    private static void WriteSelector(Sink w, Selector selector, Registry registry)
    {
        w.WriteStartObject();
        w.WriteString("select", selector.Selects == Selection.Selects.Edges ? "edges" : "faces");
        w.WritePropertyName("of");
        WriteArgument(w, selector.Of, registry);
        if (selector.Steps is not { } steps)
        {
            w.WriteString("steps", Unset);
        }
        else
        {
            w.WriteStartArray("steps");
            if (steps.Numbers is { } numbers)
            {
                w.WriteStartObject();
                w.WriteString("step", "numbered");
                w.WriteStartArray("numbers");
                foreach (var n in numbers)
                {
                    w.WriteNumberValue(n);
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            foreach (var step in steps.Steps)
            {
                w.WriteStartObject();
                switch (step)
                {
                    case Selection.TypeStep type:
                        w.WriteString("step", "type");
                        w.WriteString("is", Selection.SelectorKeys.Of(type.Is));
                        break;
                    case Selection.ParallelStep parallel:
                        w.WriteString("step", "parallel");
                        w.WritePropertyName("to");
                        WriteArgument(w, parallel.To, registry);
                        break;
                    case Selection.GroupStep group:
                        w.WriteString("step", "group");
                        if (group.Along is { } along)
                        {
                            w.WritePropertyName("along");
                            WriteArgument(w, along, registry);
                        }
                        else
                        {
                            w.WriteString("by", Selection.SelectorKeys.Of(group.By!.Value));
                        }

                        w.WritePropertyName("take");
                        WriteArgument(w, group.Take, registry);
                        break;
                    case Selection.OfStep of:
                        // The edges round some faces (D5): the faces a selector of their own, and which loop by key.
                        w.WriteString("step", "of");
                        w.WritePropertyName("faces");
                        WriteArgument(w, of.Faces, registry);
                        w.WriteString("loop", Selection.OfStep.Key(of.Loop));
                        break;
                    case Selection.ChainStep:
                        w.WriteString("step", "chain");
                        break;
                    case Selection.NearStep near:
                        w.WriteString("step", "near");
                        w.WritePropertyName("point");
                        WriteArgument(w, near.Point, registry);
                        w.WritePropertyName("count");
                        WriteArgument(w, near.Count, registry);
                        break;
                    case Selection.MadeByStep made:
                        // What a node's operation made (D5, F14): the node by reference, as any argument is written.
                        w.WriteString("step", "made-by");
                        w.WritePropertyName("node");
                        WriteArgument(w, made.Node, registry);
                        break;
                    default:
                        throw new InvalidOperationException($"A selector's step of an unknown kind: {step.GetType().Name}.");
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        WriteMemory(w, selector);
        w.WriteEndObject();
    }

    // What a selector, or a node of its own rule, remembers: its fields into an object already begun.
    private static void WriteMemory(Sink w, Selector selector)
    {
        if (selector.Expect is not { } expect)
        {
            w.WriteString("expect", Unset);
        }
        else
        {
            w.WriteStartObject("expect");
            WriteExpectation(w, expect);
            w.WriteEndObject();
        }

        // Inside a loop's or a function's body, what it selected for each instance, by way (C14, 3 December 2026), in the
        // map's own order (a pass by its number), so the file is stable; left out where there is none.
        if (!selector.Cases.IsEmpty)
        {
            w.WriteStartObject("cases");
            foreach (var (way, entry) in selector.Cases.Entries)
            {
                w.WriteStartObject(way);
                WriteExpectation(w, entry.Expect);
                if (entry.AsMade)
                {
                    // Remembered as its instance was made, and not looked at since: said as "Not checked yet".
                    w.WriteBoolean("as-made", true);
                }

                w.WriteEndObject();
            }

            w.WriteEndObject();
        }
    }

    // What was said of a frame or a selection and isn't answered: text, or where a length is in it, its words and its lengths in turn (Doubted).
    private static void WriteDoubt(Sink w, string doubt)
    {
        var pieces = InWords.Pieces(doubt);
        if (pieces is [{ Millimetres: null } only])
        {
            w.WriteString("doubt", only.Text);
            return;
        }

        static string Text(string s) => $"\"{JsonEncodedText.Encode(s, System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"";
        w.WritePropertyName("doubt");
        w.WriteRawValue(() => $"[{string.Join(", ", pieces.Select(p => p.Millimetres is not { } mm ? Text(p.Text)
            : $"{{\"figure\": {Text(p.Text)}, \"mm\": {Number(mm)}, \"places\": {p.Places}{(p.Up is { } up ? $", \"round\": \"{(up ? "up" : "down")}\"" : "")}{(p.Alone == 0 ? "" : $", \"as\": {p.Alone}")}}}"))}]", 2);
    }

    // What a selector selected (D6), its fields into an object already begun: "expect", or a case's.
    private static void WriteExpectation(Sink w, Selection.Expectation expect)
    {
        w.WriteNumber("count", expect.Count);
        w.WriteStartArray("types");
        foreach (var type in expect.Types)
        {
            w.WriteStringValue(type);
        }

        w.WriteEndArray();
        // What was said of the selection and isn't answered yet, where something was.
        if (expect.Doubt is { } said)
        {
            WriteDoubt(w, said);
        }

        // Or that its part went through more than one change it wasn't compared after.
        if (expect.Missed)
        {
            w.WriteBoolean("missed", true);
        }

        // The shape (its box, and the mean of its vertices, which tells which quarter turn a turned part made), and
        // either each element or (beyond the most kept one by one) the box round them all (D6): each on a line of its
        // own, so 256 elements cost 256 lines.
        if (expect is { Part: { } part, Shape: { } of, Mean: { } itsMean })
        {
            // By its number among the document's shapes, where a selector's is written once for all of them (WriteShapes). Only counting
            // depths, its places aren't asked for: every edit counts, and few are ever saved.
            w.WriteNumber("shape", w.Counting ? 1 : w.Shape(of, itsMean, part));
        }
        else if (expect.Shape is { } shape)
        {
            w.WritePropertyName("shape");
            // {"centre": […], "size": […], "mean": […]}: two levels.
            w.WriteRawValue(() => expect.Mean is { } mean ? $"{Compact(shape)[..^1]}, \"mean\": {Numbers(mean)}}}" : Compact(shape), 2);
        }

        // What a Joint frame remembers (C34): itself, and its part's places, each on a line of its own.
        if (expect.Framed is { } held)
        {
            w.WriteStartObject("part-frame");
            void Line(string name, double[] figures)
            {
                w.WritePropertyName(name);
                w.WriteRawValue(() => Numbers(figures), 1);
            }

            Line("origin", held.Origin);
            Line("x", held.X);
            Line("z", held.Z);
            Line("of", held.Of);
            // Its first ways, where it has followed its part since; and what was said of it and isn't answered yet.
            if (held.FirstX is { } firstX)
            {
                Line("first-x", firstX);
            }

            if (held.FirstZ is { } firstZ)
            {
                Line("first-z", firstZ);
            }

            if (held.Doubt is { } doubt)
            {
                WriteDoubt(w, doubt);
            }

            w.WritePropertyName("shape");
            w.WriteRawValue(() => Compact(new Selection.Extent(held.Centre, held.Size)), 2);
            w.WriteStartArray("how");
            foreach (var how in held.How)
            {
                w.WriteStringValue(how);
            }

            w.WriteEndArray();
            w.WriteStartArray("marks");
            foreach (var m in held.Marks)
            {
                w.WriteRawValue(() => $"\n{new string(' ', 2 * w.CurrentDepth)}{{\"kind\": \"{JsonEncodedText.Encode(m.Kind)}\", \"outline\": {(m.Outline ? "true" : "false")}, \"picked\": {(m.Picked ? "true" : "false")}, " +
                                      $"\"at\": {Numbers(m.At)}, \"size\": {Number(m.Size)}, \"look\": {Numbers(m.Look)}, \"made\": {Numbers(m.Made)}, \"run\": {Numbers(m.Run)}}}", 2);
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        // What a node's own rule took (Node.Taken): its places, and which of them, each on a line of its own.
        if (expect.Places is { } places)
        {
            w.WriteStartArray("places");
            foreach (var p in places)
            {
                w.WriteRawValue(() => $"\n{new string(' ', 2 * w.CurrentDepth)}{Numbers(p)}", 1);
            }

            w.WriteEndArray();
            w.WriteNumber("chosen", expect.Chosen);
            // The curve's edges by number, where each begins, and where on them each place is: [which of them, what part of its length].
            w.WritePropertyName("run");
            w.WriteRawValue(() => $"[{string.Join(", ", expect.Run.Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)))}]", 1);
            w.WritePropertyName("corners");
            w.WriteRawValue(() => $"[{string.Join(", ", expect.Corners.Select(Numbers))}]", 2);
            w.WritePropertyName("on");
            w.WriteRawValue(() => $"[{string.Join(", ", expect.On.Select(o => Numbers([o.Edge, o.Part])))}]", 2);
            // Of several curves, each by the box round it (its least corner, its greatest) and its length; which was taken; and the point that chose it.
            if (expect.Among is { } among)
            {
                w.WriteStartArray("among");
                foreach (var b in among)
                {
                    w.WriteRawValue(() => $"\n{new string(' ', 2 * w.CurrentDepth)}{Numbers(b)}", 1);
                }

                w.WriteEndArray();
                w.WriteNumber("among-chosen", expect.AmongChosen);
                if (expect.AmongNear is { } near)
                {
                    w.WritePropertyName("among-near");
                    w.WriteRawValue(() => Numbers(near), 1);
                }
            }
        }

        if (expect.Elements is { } elements)
        {
            w.WriteStartArray("elements");
            foreach (var e in elements)
            {
                // A line of its own: JSON allows the white space before a value, which the indented writer doesn't add
                // before a raw one.
                // {"type": …, "at": […], …, "facing": [[…], …]}: three levels.
                w.WriteRawValue(() => $"\n{new string(' ', 2 * w.CurrentDepth)}{{\"type\": \"{JsonEncodedText.Encode(e.Type)}\", \"at\": {Numbers(e.At)}, \"size\": {Numbers(e.Size)}, " +
                                      $"\"measure\": {Number(e.Measure)}, \"facing\": [{string.Join(", ", e.Facing.Select(Numbers))}]{(e.Middle is { } middle ? $", \"middle\": {Numbers(middle)}" : "")}}}", 3);
            }

            w.WriteEndArray();
        }

        // Those there were like them that weren't selected (C14, draft 41): for each selected one that others are like, by its number from 0,
        // the place and the measure of each of those. None is said too, [].
        if (expect.Part is not null && expect.Elements is not null && !w.Counting)
        {
            w.WriteStartArray("others");
            foreach (var (like, at) in expect.Others?.Like ?? [])
            {
                w.WriteRawValue(() => $"\n{new string(' ', 2 * w.CurrentDepth)}{{\"like\": {like.ToString(System.Globalization.CultureInfo.InvariantCulture)}, \"at\": [{string.Join(", ", at.Select(Numbers))}]}}", 3);
            }

            w.WriteEndArray();
            if (expect.Others is { More: > 0 and var more })
            {
                w.WriteNumber("more-others", more);
            }
        }

        if (expect.Box is { } box)
        {
            w.WritePropertyName("box");
            w.WriteRawValue(() => Compact(box), 2);
        }

        if (expect is { FrameX: { } x, FrameNormal: { } normal })
        {
            // One flat face's frame (D10): both directions, so a face that flips and one that turns in its plane both warn.
            w.WriteStartObject("frame");
            WriteNumbers(w, "x", x);
            WriteNumbers(w, "normal", normal);
            w.WriteEndObject();
        }

        if (expect.Line is { } line)
        {
            // The line of one straight edge or round face (D10): which way an axis taken from it ran.
            w.WritePropertyName("line");
            w.WriteRawValue(() => Numbers(line), 2);
        }
    }

    /// <summary>What a selector's steps or expectation say when there are none yet: said, never left out.</summary>
    private const string Unset = "unset";

    // A box on one line, as JSON writes its numbers: {"centre": [0, 0, 5], "size": [30, 20, 10]}.
    private static string Compact(Selection.Extent box) => $"{{\"centre\": {Numbers(box.Centre)}, \"size\": {Numbers(box.Size)}}}";

    private static string Numbers(double[] xs) => "[" + string.Join(", ", xs.Select(Number)) + "]";

    private static string Number(double x) => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    private static void WriteNumbers(Sink w, string name, double[] numbers)
    {
        w.WriteStartArray(name);
        foreach (var x in numbers)
        {
            w.WriteNumberValue(x);
        }

        w.WriteEndArray();
    }

    private static void WriteLiteral(Sink w, Literal literal)
    {
        w.WriteStartObject();
        switch (literal.Value)
        {
            case NumberValue:
                // As typed, in the unit it was typed in (D8): {"number": 1, "unit": "in"}. A plain number has no unit.
                var (number, unit) = literal.Written;
                w.WriteNumber("number", number);
                if (unit is not null)
                {
                    w.WriteString("unit", unit.Key);
                }

                break;
            case BooleanValue b:
                w.WriteBoolean("boolean", b.Boolean);
                break;
            case TextValue t:
                w.WriteString("text", t.Text);
                break;
            case ChoiceValue c:
                // By its key, never the words shown, so rewording a label changes no file (D15); a Choice node's with the
                // options it offers, so what it drives can be checked against them.
                w.WriteString("choice", c.Choice);
                if (c.Of is { } of)
                {
                    w.WriteStartArray("of");
                    foreach (var option in of)
                    {
                        w.WriteStringValue(option);
                    }

                    w.WriteEndArray();
                }

                break;
            case PlaneValue { Key: { } plane }:
                // A standard plane, by its key (D10): any other plane is a result, or a call that makes one.
                w.WriteString("plane", plane);
                break;
            case AxisValue { Key: { } axis }:
                w.WriteString("axis", axis);
                break;
            case VectorValue v:
                // Only a sketch's point, where the maker drew, in millimetres on the sketch's plane (D9): GraphCheck has
                // refused any other vector written in, which is a value.vector call.
                w.WriteStartArray("point");
                w.WriteNumberValue(v.X);
                w.WriteNumberValue(v.Y);
                w.WriteEndArray();
                break;
            case ListValue { Items: var items } when items.All(i => i is VectorValue):
                // A spline's control points, where the maker drew them: each a sketch's point, [x, y], in order (C20).
                w.WriteStartArray("points");
                foreach (var p in items.Cast<VectorValue>())
                {
                    w.WriteStartArray();
                    w.WriteNumberValue(p.X);
                    w.WriteNumberValue(p.Y);
                    w.WriteEndArray();
                }

                w.WriteEndArray();
                break;
            case FileValue file:
                WriteFile(w, file);
                break;
            default:
                // Shapes, selections and errors are results, which are recalculated, never saved (C13).
                throw new InvalidOperationException($"A {literal.Value.Kind} can't be written as a literal; only results hold them.");
        }

        w.WriteEndObject();
    }

    /// <summary>
    /// A file brought in (D19 of docs/format-4.md, as built): its name, hash and size, and where it is, or its content:
    /// <code>{"file": {"name": "motor.step", "path": "parts/motor.step", "hash": "sha256:…", "size": 48213}}</code>
    /// <code>{"file": {"name": "logo.svg", "hash": "sha256:…", "size": 812, "text": ["&lt;svg …&gt;\n", "…"]}}</code>
    /// Text (UTF-8 with no control characters but tabs and line ends) is kept a line a string, each with its own line ending,
    /// so the document stays readable and a change to the file diffs line by line; anything else as base64, 76 characters
    /// a string. What was read from a path is never written: the path is what the document holds.
    /// </summary>
    private static void WriteFile(Sink w, FileValue file)
    {
        w.WriteStartObject("file");
        w.WriteString("name", file.Name);
        if (file.Path is { } path)
        {
            w.WriteString("path", path);
        }

        w.WriteString("hash", file.Hash);
        w.WriteNumber("size", file.Size);
        if (file.Embedded is { } bytes && !w.Counting)
        {
            // Only counting depth (every edit's check): the content is one level of strings, counted as the array alone.
            var text = Imports.ImportFiles.IsText(bytes.Span);
            w.WriteStartArray(text ? "text" : "base64");
            foreach (var line in text ? Imports.ImportFiles.Lines(bytes.Span) : Imports.ImportFiles.Base64Lines(bytes.Span))
            {
                w.WriteStringValue(line);
            }

            w.WriteEndArray();
        }
        else if (file.Embedded is not null)
        {
            w.WriteStartArray("text");
            w.WriteEndArray();
        }

        w.WriteEndObject();
    }

    // A function input's dimension, by its unit's key.
    private static string Unit(Dimension d) => d switch
    {
        Dimension.Length => "mm",
        Dimension.Angle => "deg",
        _ => "",
    };

    // ----- Reading

    /// <summary>The graph a file's text holds. Text read from a file that began with a byte-order mark still starts with
    /// it (U+FEFF), which is stepped over as it is in the bytes.</summary>
    public static Graph Read(string json, Registry? registry = null) => Read(Encoding.UTF8.GetBytes(json.StartsWith('\uFEFF') ? json[1..] : json), registry);

    public static Graph Read(Stream stream, Registry? registry = null)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Read(buffer.ToArray(), registry);
    }

    /// <summary>
    /// The graph a file holds, or a <see cref="GraphFileException"/> saying where and why it can't be read. Nothing else
    /// is thrown, whatever the bytes: the app catches that one exception wherever it opens a file, and anything the
    /// checks below missed is still a refusal, never a crash.
    /// </summary>
    public static Graph Read(ReadOnlyMemory<byte> utf8, Registry? registry = null)
    {
        try
        {
            return ReadChecked(utf8, registry ?? Registry.Default);
        }
        catch (GraphFileException)
        {
            throw;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            throw new GraphFileException($"This file couldn't be read: {e.Message}");
        }
    }

    // Whether JSON nests more deeply than a file may (MaxDepth): read token by token, which takes no stack however deep it
    // goes. JSON that is invalid before it gets so deep isn't.
    private static bool Deeper(ReadOnlySpan<byte> utf8)
    {
        var reader = new Utf8JsonReader(utf8, new JsonReaderOptions { MaxDepth = int.MaxValue });
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray && reader.CurrentDepth >= MaxDepth)
                {
                    return true;
                }
            }
        }
        catch (JsonException)
        {
        }

        return false;
    }

    // A UTF-8 byte-order mark, which some editors (Notepad, older Visual Studio) put at the start of a file they save.
    private static ReadOnlySpan<byte> ByteOrderMark => [0xEF, 0xBB, 0xBF];

    private static Graph ReadChecked(ReadOnlyMemory<byte> utf8, Registry registry)
    {
        // A file that begins with a byte-order mark is the same file: JSON's parser refuses the mark, so it is stepped
        // over here, once, for every way a file is opened. Swarf never writes one (Write, above).
        if (utf8.Span.StartsWith(ByteOrderMark))
        {
            utf8 = utf8[ByteOrderMark.Length..];
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(utf8, ReaderOptions);
        }
        catch (JsonException) when (Deeper(utf8.Span))
        {
            throw new GraphFileException(
                $"This file is nested more deeply than Swarf opens: expressions, selectors and blocks inside each other may go {MaxDepth} levels " +
                "into a Swarf file, and this one goes further.")
            {
                IsLimit = true,
            };
        }
        catch (JsonException e)
        {
            throw new GraphFileException($"Not a Swarf file: it isn't valid JSON ({e.Message}).");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.String ||
                format.GetString() != Format)
            {
                throw new GraphFileException("Not a Swarf file: \"format\" isn't \"swarf\".");
            }

            // The format's version and draft first: an older file's fields aren't this format's, and saying it's older is
            // the useful message.
            var version = Int(root, "version", "the file");
            switch (version)
            {
                case Version:
                    break;
                case >= 1 and < Version:
                    throw new GraphFileException(
                        $"This file is in format {version}, made by an earlier Swarf. This Swarf reads format {Version} only, and doesn't convert " +
                        "older files: open it in the Swarf that made it.");
                case > Version:
                    throw new GraphFileException($"This file is in format {version}, newer than this Swarf reads ({Version}). Update Swarf to open it.");
                default:
                    throw new GraphFileException($"Unknown format version {version}.");
            }

            if (!root.TryGetProperty("draft", out _))
            {
                throw new GraphFileException(
                    $"This file is in format {Version} as released, newer than this Swarf reads (draft {Draft}). Update Swarf to open it.");
            }

            var draft = Int(root, "draft", "the file");
            if (draft != Draft)
            {
                throw new GraphFileException(
                    $"This file was saved by another version of Swarf (format {Version}, draft {draft}); this one reads draft {Draft} only. " +
                    "Open it in the version that saved it.");
            }

            Fields(root, "the file", "format", "version", "draft", "settings", "tables", "nodes", "functions", "shapes");
            var graph = Shaped(root, () => Graph(root));
            // What the file says, checked as a graph: by the same checks every save makes (GraphCheck).
            GraphCheck.Check(graph, registry);
            return graph;
        }
    }

    // The document's shapes, by number from 1, while its nodes are read, and which of them a selector has asked for.
    [ThreadStatic]
    private static (Selection.Extent Box, double[] Mean, Selection.PartPlaces.Whole Part)[]? s_shapes;

    [ThreadStatic]
    private static HashSet<int>? s_asked;

    // What a file's nodes hold, read with its shapes to hand; one that nothing is of is refused, as anything written that isn't read is.
    private static Graph Shaped(JsonElement root, Func<Graph> read)
    {
        try
        {
            s_asked = [];
            s_shapes = root.TryGetProperty("shapes", out _) ? [.. Objects(root, "shapes", "the file", "shape").Select((e, i) => Shape(e, $"shape {i + 1}"))] : [];
            var graph = read();
            return Enumerable.Range(1, s_shapes.Length).FirstOrDefault(n => !s_asked.Contains(n)) is > 0 and var unasked
                ? throw new GraphFileException($"shape {unasked}: no selector is of it: \"shapes\" holds only those that selectors remember, so take it out (the others are then numbered anew, from 1).")
                : graph;
        }
        finally
        {
            (s_shapes, s_asked) = (null, null);
        }
    }

    private static (Selection.Extent Box, double[] Mean, Selection.PartPlaces.Whole Part) Shape(JsonElement e, string where)
    {
        var box = Extent(e, where, "mean", "marks");
        var marks = Property(e, "marks", where, JsonValueKind.Array).EnumerateArray().Select((m, i) =>
        {
            var at = $"{where}, mark {i + 1}";
            if (m.ValueKind != JsonValueKind.Object)
            {
                throw new GraphFileException($"{at}: a mark is an object: its kind, where it is, and how it looks.");
            }

            var kind = String(m, "kind", at);
            if (kind is not ("corner" or "ring" or "arc" or "ball" or "tip" or "bulge"))
            {
                throw new GraphFileException($"{at}: \"{kind}\" is no kind of mark: a corner, a ring, an arc, a ball, a tip or a bulge.");
            }

            var (sized, looks, made) = (kind is "ring" or "arc" or "ball", kind is "corner" or "ring" or "arc", kind is "corner" or "ring");
            Fields(m, at, ["kind", "outline", "at", .. sized ? new[] { "size" } : [], .. looks ? new[] { "look" } : [], .. made ? new[] { "made" } : []]);
            return Selection.PartPlaces.Whole.Mark(kind, m.TryGetProperty("outline", out var outline) && outline.ValueKind is JsonValueKind.True or JsonValueKind.False ? outline.GetBoolean()
                    : throw new GraphFileException($"{at}: \"outline\" is true or false."),
                Three(m, "at", at), sized ? Number(Property(m, "size", at, JsonValueKind.Number), at) : 0, looks ? Three(m, "look", at) : [0, 0, 0], made ? Three(m, "made", at) : [0, 0, 0]);
        }).ToArray();
        return (box, Three(e, "mean", where), new Selection.PartPlaces.Whole(marks));
    }

    /// <summary>The file's shape: each field where it should be, of the kind it should be, given once, and none other.
    /// What the fields mean (operations, parameters, choices) is <see cref="GraphCheck"/>'s.</summary>
    private static Graph Graph(JsonElement root)
    {
        // Never left to a default (D16, D18): a file without its settings would export as whatever this Swarf's defaults
        // are, which a later one may change.
        var read = root.TryGetProperty("settings", out var settings)
            ? Settings(settings)
            : throw new GraphFileException("the file: \"settings\" is missing: a document says its length unit and what its exports are made to.");
        var tables = root.TryGetProperty("tables", out var t) ? Tables(t, "the file's tables") : [];

        var functions = new List<Function>();
        if (root.TryGetProperty("functions", out _))
        {
            var n = 0;
            foreach (var f in Objects(root, "functions", "the file", "function"))
            {
                n++;
                var name = OptionalString(f, "name", Places.Function(null, n));
                var where = Places.Function(name, n);
                Fields(f, where, "id", "name", "inputs", "nodes");
                var id = String(f, "id", where);
                functions.Add(new Function(id, String(f, "name", where), Inputs(f, where), Nodes(f, where, $"{where}, ")));
            }
        }

        return new Graph(Nodes(root, "the file", "")) { Functions = functions.ToSchematiqList(), Settings = read, Tables = tables.ToSchematiqList() };
    }

    /// <summary>
    /// The document's settings (D16): its units (D8) and what its exports are made to (D18), both required. Each is read
    /// here, by name, and anything else is refused, so a file holding a setting this Swarf doesn't have never opens as if
    /// it hadn't.
    /// </summary>
    private static Settings Settings(JsonElement settings)
    {
        if (settings.ValueKind != JsonValueKind.Object)
        {
            throw new GraphFileException("the file: \"settings\" must be an object.");
        }

        Fields(settings, "settings", "units", "export", "print");
        // The document's length unit (D8): what a bare number typed into a length means, and what lengths are shown in.
        var units = Property(settings, "units", "settings", JsonValueKind.Object);
        Fields(units, "settings, units", "length");
        var key = String(units, "length", "settings, units");
        var length = Values.NumberUnit.DocumentLengths.FirstOrDefault(u => u.Key == key) ?? throw new GraphFileException(
            $"settings, units: a document's length unit is {string.Join(" or ", Values.NumberUnit.DocumentLengths.Select(u => u.Key))}, not \"{key}\".");

        // What an export is made to (D18): a tolerance and an angle, each a number with its unit.
        var export = Property(settings, "export", "settings", JsonValueKind.Object);
        Fields(export, "settings, export", "tolerance", "angle");
        Literal Setting(string name)
        {
            var here = $"settings, export, \"{name}\"";
            var value = Argument(Property(export, name, "settings, export", JsonValueKind.Object), here);
            return value is Literal literal && ExportSettings.Unreadable(name, literal) is null
                ? literal
                : throw new GraphFileException($"{here}: {(value is Literal l ? ExportSettings.Unreadable(name, l) : "it is a number written in, with its unit")}.");
        }

        // Which way up the part prints (draft 27): absent, as drawn. Both fields are required where it is given.
        var print = PrintSettings.AsDrawn;
        if (settings.TryGetProperty("print", out var given))
        {
            if (given.ValueKind != JsonValueKind.Object)
            {
                throw new GraphFileException("settings, print: it must be an object.");
            }

            Fields(given, "settings, print", "face", "seen", "turn-exports");
            var face = Selector(Property(given, "face", "settings, print", JsonValueKind.Object), "settings, print, the face on the bed");
            if (face.Selects != Selection.Selects.Faces || face.Of is not NodeReference)
            {
                throw new GraphFileException("settings, print, the face on the bed: it is a selector of faces of a node.");
            }

            if (!given.TryGetProperty("turn-exports", out var turn) || turn.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                throw new GraphFileException("settings, print: \"turn-exports\" is missing, or isn't true or false.");
            }

            var seen = Property(given, "seen", "settings, print", JsonValueKind.Array).EnumerateArray().Select(x => Number(x, "settings, print, seen")).ToArray();
            if (seen.Length != 7)
            {
                throw new GraphFileException("settings, print: \"seen\" is seven numbers, the part as seen from the face when chosen.");
            }

            print = new PrintSettings { Face = face, Seen = seen, TurnExports = turn.GetBoolean() };
        }

        return new Settings(length) { Export = new ExportSettings(Setting("tolerance"), Setting("angle")), Print = print };
    }

    /// <summary>
    /// Tables (D18): kinds Swarf knows, each row with a key a maker can choose by, every column of its kind as a number of
    /// the column's kind, more than nothing, and where it comes from. Anything else is refused, naming it.
    /// </summary>
    private static List<Table> Tables(JsonElement e, string where)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw new GraphFileException($"{where}: tables are an object, each kind by its key, such as \"screws\".");
        }

        var tables = new List<Table>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in e.EnumerateObject())
        {
            if (!seen.Add(t.Name))
            {
                throw new GraphFileException($"{where}: the table \"{t.Name}\" is given twice.");
            }

            var kind = TableKind.Find(t.Name) ?? throw new GraphFileException(
                $"{where}: unknown table \"{t.Name}\" (Swarf's tables are {string.Join(", ", TableKind.All.Select(k => k.Key))}).");
            if (t.Value.ValueKind != JsonValueKind.Object)
            {
                throw new GraphFileException($"{where}, \"{t.Name}\": a table is an object, each row by its key.");
            }

            var rows = new List<TableRow>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var r in t.Value.EnumerateObject())
            {
                var here = $"{where}, \"{t.Name}\", row \"{r.Name}\"";
                if (TableKind.KeyProblem(r.Name) is { } problem)
                {
                    throw new GraphFileException($"{where}, \"{t.Name}\": {problem}.");
                }

                if (!keys.Add(r.Name))
                {
                    throw new GraphFileException($"{here}: given twice.");
                }

                if (r.Value.ValueKind != JsonValueKind.Object)
                {
                    throw new GraphFileException($"{here}: a row is an object, each column by its key, and its \"source\".");
                }

                Fields(r.Value, here, [.. kind.Columns.Select(c => c.Key), "source"]);
                var values = new Dictionary<string, Literal>(StringComparer.Ordinal);
                foreach (var column in kind.Columns)
                {
                    var at = $"{here}, \"{column.Key}\"";
                    var value = Argument(Property(r.Value, column.Key, here, JsonValueKind.Object), at);
                    if (value is not Literal { Value: NumberValue n } literal || n.Dimension != column.Dimension || !(n.Number > 0))
                    {
                        throw new GraphFileException($"{at}: it is {Parameter.Describe(column.Dimension)} more than nothing, written in with its unit.");
                    }

                    if (column.Dimension == Dimension.Angle && n.Number >= 180)
                    {
                        throw new GraphFileException($"{at}: an angle less than 180°.");
                    }

                    values[column.Key] = literal;
                }

                rows.Add(new TableRow(r.Name, values, String(r.Value, "source", here)));
            }

            tables.Add(new Table(kind, rows.ToSchematiqList()));
        }

        return [.. tables.OrderBy(t => TableKind.All.ToList().IndexOf(t.Kind))];
    }

    private static ISchematiqList<FunctionInput> Inputs(JsonElement f, string where)
    {
        var inputs = new List<FunctionInput>();
        var n = 0;
        foreach (var input in Objects(f, "inputs", where, "input"))
        {
            n++;
            var name = OptionalString(input, "name", $"{where}, input {n}") ?? throw new GraphFileException($"{where}, input {n}: \"name\" is missing.");
            var here = $"{where}, input \"{name}\"";
            Fields(input, here, "name", "kind", "unit", "default");
            var kindText = String(input, "kind", here);
            if (!Enum.TryParse<ValueKind>(kindText, ignoreCase: true, out var kind) || kindText != kind.ToString().ToLowerInvariant())
            {
                throw new GraphFileException($"{here}: unknown kind \"{kindText}\".");
            }

            var dimension = input.TryGetProperty("unit", out _) ? ParseDimension(String(input, "unit", here), here) : (Dimension?)null;
            Argument? value = null;
            if (input.TryGetProperty("default", out var d))
            {
                // Any argument that refers to nothing outside itself (D9): a number, an expression of numbers, a vector.
                value = Argument(d, $"{here}, its default") is var given && Literals.RefersToNothing(given)
                    ? given
                    : throw new GraphFileException(
                        $"{here}: a default must be written in (a number, an expression of numbers, a vector), not taken from a node, an input or a loop.");
            }

            inputs.Add(new FunctionInput(name, kind, dimension, value));
        }

        return inputs.ToSchematiqList();
    }

    /// <summary>The nodes in an object's "nodes", each named by <paramref name="prefix"/> and its own name or place.</summary>
    private static ISchematiqList<Node> Nodes(JsonElement owner, string where, string prefix)
    {
        var nodes = new List<Node>();
        var n = 0;
        foreach (var r in Objects(owner, "nodes", where, "node"))
        {
            n++;
            var here = prefix + Places.Node(OptionalString(r, "name", prefix + Places.Node(null, n)), n);
            Fields(r, here, "id", "name", "parameter", "assistant", "suppressed", "copy", "operation", "version", "arguments", "taken", "blocks");
            var id = String(r, "id", here);
            var name = OptionalString(r, "name", here);
            var parameter = false;
            if (r.TryGetProperty("parameter", out var p))
            {
                // An object, so a customiser's range or label can be added later; nothing is in it yet.
                if (p.ValueKind != JsonValueKind.Object)
                {
                    throw new GraphFileException($"{here}: \"parameter\" must be an object, {{}}.");
                }

                Fields(p, $"{here}, its parameter");
                parameter = true;
            }

            var byAssistant = r.TryGetProperty("assistant", out _) && Boolean(r, "assistant", here);
            var suppressed = r.TryGetProperty("suppressed", out _) && Boolean(r, "suppressed", here);
            // What it is a copy of, by id: a node that has gone is read as it is, and the mark then lapses (PartAgain).
            var copy = OptionalString(r, "copy", here) is { } of
                ? !string.IsNullOrWhiteSpace(of) ? new NodeId(of) : throw new GraphFileException($"{here}: \"copy\" must name the node it is a copy of, by its id; it names none.")
                : (NodeId?)null;
            var operation = String(r, "operation", here);
            var version = r.TryGetProperty("version", out _) ? Int(r, "version", here) : 1;
            var arguments = Arguments(r, here);
            var blocks = new List<Block>();
            if (r.TryGetProperty("blocks", out _))
            {
                var b = 0;
                foreach (var block in Objects(r, "blocks", here, "block"))
                {
                    b++;
                    var blockName = OptionalString(block, "name", $"{here}, block {b}") ?? throw new GraphFileException($"{here}, block {b}: \"name\" is missing.");
                    var blockWhere = Places.Block(here, blockName);
                    Fields(block, blockWhere, "name", "nodes");
                    blocks.Add(new Block(blockName, Nodes(block, blockWhere, $"{blockWhere}, ")));
                }
            }

            nodes.Add(new Node(new NodeId(id), name, operation, version, arguments)
            {
                Blocks = blocks.ToSchematiqList(), IsParameter = parameter, ByAssistant = byAssistant, Suppressed = suppressed, CopyOf = copy,
                Taken = Taken(r, operation, here),
            });
        }

        return nodes.ToSchematiqList();
    }

    // What a node remembers of its own rule: {"expect": …, "cases": …}, as a selector's. An operation that takes something and
    // has none is read as remembering nothing, which is owed and said, never as one with nothing to remember.
    private static Selector? Taken(JsonElement node, string operation, string where)
    {
        if (!node.TryGetProperty("taken", out _))
        {
            return Registry.Default.Find(operation) is { Takes.Count: > 0 } ? Graphs.Selector.OfPlaces() : null;
        }

        var (e, here) = (Property(node, "taken", where, JsonValueKind.Object), $"{where}, what it took");
        Fields(e, here, "expect", "cases");
        var (expect, cases) = Memory(e, here);
        return Graphs.Selector.OfPlaces(expect, cases);
    }

    private static ISchematiqDictionary<string, Argument> Arguments(JsonElement owner, string where)
    {
        var arguments = new List<(string, Argument)>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in Property(owner, "arguments", where, JsonValueKind.Object).EnumerateObject())
        {
            var here = Places.Argument(where, a.Name);
            if (!names.Add(a.Name))
            {
                throw new GraphFileException($"{here}: given twice.");
            }

            arguments.Add((a.Name, Argument(a.Value, here)));
        }

        return Node.Args([.. arguments]);
    }

    /// <summary>One argument, of the kind its one telling field names, with no other fields. Every argument is an
    /// object: "above", which drafts 1 and 2 of format 4 held for "the node above", is refused as anything unknown is,
    /// since an input is now a reference to a node by its id (D1 of docs/format-4.md).</summary>
    private static Argument Argument(JsonElement e, string where)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw new GraphFileException($"{where}: not an argument Swarf knows ({e.GetRawText()}): an argument is an object, such as {{\"node\": \"…\"}} for another node's result.");
        }

        if (e.TryGetProperty("path", out var path))
        {
            Fields(e, where, "path");
            if (path.ValueKind != JsonValueKind.Object)
            {
                throw new GraphFileException($"{where}: \"path\" must be an object.");
            }

            Fields(path, $"{where}, its path", "root", "steps");
            var steps = new List<PathStep>();
            foreach (var step in Property(path, "steps", $"{where}, its path", JsonValueKind.Array).EnumerateArray())
            {
                steps.Add(step.ValueKind switch
                {
                    JsonValueKind.String => new NameStep(step.GetString()!),
                    JsonValueKind.Number when step.TryGetInt32(out var i) && i >= 0 => new IndexStep(i),
                    _ => throw new GraphFileException($"{where}: a path's step is a name or an index from 0."),
                });
            }

            var root = path.TryGetProperty("root", out var r)
                ? Argument(r, $"{where}, the path's root")
                : throw new GraphFileException($"{where}: a path needs a root.");
            return new PathReference(root, steps.ToSchematiqList());
        }

        if (e.TryGetProperty("list", out var many))
        {
            // Several references in order (C20): a pattern's or an offset's geometry. What each may be is the check's.
            Fields(e, where, "list");
            if (many.ValueKind != JsonValueKind.Array)
            {
                throw new GraphFileException($"{where}: \"list\" must be an array of arguments.");
            }

            var items = new List<Argument>();
            var k = 0;
            foreach (var item in many.EnumerateArray())
            {
                items.Add(Argument(item, $"{where}, item {k++}"));
            }

            return new ArgumentList(items.ToSchematiqList());
        }

        if (e.TryGetProperty("loop", out _))
        {
            Fields(e, where, "loop");
            return new LoopVariable(new NodeId(String(e, "loop", where)));
        }

        if (e.TryGetProperty("input", out _))
        {
            Fields(e, where, "input");
            return new Input(String(e, "input", where));
        }

        if (e.TryGetProperty("sketch", out _))
        {
            // A part of the sketch's own frame (D11, D10): its origin, its vertical (its plane's Y) or its horizontal (X).
            // Where each may go is the check's (GraphCheck): the origin in a sketch's geometry, constraints and
            // dimensions, the axes in an axis of an operation that takes a sketch.
            Fields(e, where, "sketch");
            var part = String(e, "sketch", where);
            return part switch
            {
                SketchFrame.OriginName => SketchFrame.Origin,
                SketchFrame.VerticalName => SketchFrame.Vertical,
                SketchFrame.HorizontalName => SketchFrame.Horizontal,
                _ => throw new GraphFileException($"{where}: \"sketch\" names a part of the sketch's own frame: \"{SketchFrame.OriginName}\", " +
                                                  $"\"{SketchFrame.VerticalName}\" (its vertical) or \"{SketchFrame.HorizontalName}\" (its horizontal), not \"{part}\"."),
            };
        }

        if (e.TryGetProperty("node", out _))
        {
            Fields(e, where, "node");
            return new NodeReference(new NodeId(String(e, "node", where)));
        }

        if (e.TryGetProperty("missing", out var missing))
        {
            // An input whose source was deleted (D2 of docs/format-4.md): what it was, and what was deleted.
            Fields(e, where, "missing");
            if (missing.ValueKind != JsonValueKind.Object)
            {
                throw new GraphFileException($"{where}: \"missing\" must be an object, saying what the input was and what was deleted.");
            }

            Fields(missing, $"{where}, its missing input", "was", "deleted", "gone");
            var gone = Missing.WasDeleted;
            if (missing.TryGetProperty("gone", out var g))
            {
                // Read as strictly as the rest of the file: only what the writer writes. It leaves "was deleted" out, so
                // written, "gone" can only be the one other thing that becomes of a source.
                if (g.ValueKind != JsonValueKind.String || g.GetString() != Missing.NotWherePasted)
                {
                    throw new GraphFileException($"{where}, its missing input: \"gone\" must be \"{Missing.NotWherePasted}\", or left out where it was deleted, not {g.GetRawText()}.");
                }

                gone = Missing.NotWherePasted;
            }

            return new Missing(String(missing, "was", $"{where}, its missing input"), String(missing, "deleted", $"{where}, its missing input"), gone);
        }

        if (e.TryGetProperty("call", out _))
        {
            Fields(e, where, "call", "version", "arguments");
            var version = e.TryGetProperty("version", out _) ? Int(e, "version", where) : 1;
            return new Call(String(e, "call", where), version, Arguments(e, where));
        }

        if (e.TryGetProperty("select", out _))
        {
            return Selector(e, where);
        }

        if (e.TryGetProperty("number", out var number))
        {
            // As typed, with its unit (D8); a number with no unit is a plain one: a count, a factor.
            Fields(e, where, "number", "unit");
            var unit = e.TryGetProperty("unit", out _) ? ParseUnit(String(e, "unit", where), where) : null;
            return Literal.Number(Number(number, where), unit);
        }

        if (e.TryGetProperty("file", out var file))
        {
            Fields(e, where, "file");
            return new Literal(ReadFile(file, $"{where}, its file"));
        }

        if (e.TryGetProperty("boolean", out _))
        {
            Fields(e, where, "boolean");
            return new Literal(new BooleanValue(Boolean(e, "boolean", where)));
        }

        if (e.TryGetProperty("text", out _))
        {
            Fields(e, where, "text");
            return new Literal(new TextValue(String(e, "text", where)));
        }

        if (e.TryGetProperty("choice", out _))
        {
            // A choice by its key (D15); a Choice node's with the options it offers, "of", which GraphCheck holds to that node.
            Fields(e, where, "choice", "of");
            var choice = new ChoiceValue(String(e, "choice", where));
            if (e.TryGetProperty("of", out var of))
            {
                choice = choice with
                {
                    Of = of.ValueKind == JsonValueKind.Array
                        ? [.. of.EnumerateArray().Select(o => o.ValueKind == JsonValueKind.String ? o.GetString()! : throw new GraphFileException($"{where}: an option is text, its key."))]
                        : throw new GraphFileException($"{where}: \"of\" is a list of the options' keys."),
                };
            }

            return new Literal(choice);
        }

        if (e.TryGetProperty("plane", out _))
        {
            // A standard plane, by its key (D10 of docs/format-4.md); any other is made by a call, plane.offset or plane.of-face.
            Fields(e, where, "plane");
            var key = String(e, "plane", where);
            return new Literal(PlaneValue.Named(key) ?? throw new GraphFileException(
                $"{where}: \"{key}\" isn't a standard plane (XY, XZ or YZ); any other plane is made by a call, such as plane.offset."));
        }

        if (e.TryGetProperty("axis", out _))
        {
            Fields(e, where, "axis");
            var key = String(e, "axis", where);
            return new Literal(AxisValue.Named(key) ?? throw new GraphFileException(
                $"{where}: \"{key}\" isn't a standard axis (X, Y or Z); any other axis is made by a call, such as axis.through."));
        }

        if (e.TryGetProperty("point", out var point))
        {
            // A sketch's point, where the maker drew: two numbers in millimetres on the sketch's plane (D9).
            Fields(e, where, "point");
            var xy = point.ValueKind == JsonValueKind.Array ? point.EnumerateArray().Select(c => Number(c, where)).ToArray() : [];
            return xy.Length == 2
                ? new Literal(new VectorValue(xy[0], xy[1], 0))
                : throw new GraphFileException($"{where}: a point is two numbers, [x, y], in millimetres on the sketch's plane.");
        }

        if (e.TryGetProperty("points", out var points))
        {
            // A spline's control points, where the maker drew them: each a sketch's point, [x, y] (C20).
            Fields(e, where, "points");
            if (points.ValueKind != JsonValueKind.Array)
            {
                throw new GraphFileException($"{where}: \"points\" is a list of points, each [x, y], in millimetres on the sketch's plane.");
            }

            var list = new List<Value>();
            foreach (var each in points.EnumerateArray())
            {
                var xy = each.ValueKind == JsonValueKind.Array ? each.EnumerateArray().Select(c => Number(c, where)).ToArray() : [];
                list.Add(xy.Length == 2
                    ? new VectorValue(xy[0], xy[1], 0)
                    : throw new GraphFileException($"{where}: each of \"points\" is two numbers, [x, y], in millimetres on the sketch's plane."));
            }

            return new Literal(new ListValue(list.ToSchematiqList()));
        }

        if (e.TryGetProperty("vector", out _))
        {
            // Format 4 has no vector written in as one value (D9): each of its three numbers is an argument of its own.
            throw new GraphFileException($"{where}: a vector is written as three numbers, an inline \"value.vector\" call, not as \"vector\".");
        }

        var fields = string.Join(", ", e.EnumerateObject().Select(f => $"\"{f.Name}\""));
        throw new GraphFileException($"{where}: not an argument Swarf knows{(fields.Length > 0 ? $" (it has {fields})" : "")}.");
    }

    /// <summary>
    /// A selector (D4 to D6): its four fields, all required. One with no <c>"expect"</c> is refused: a selector is never
    /// stored without what it selected when made, or the word that it has none (<c>"unset"</c>), and the same for its
    /// steps. A step this Swarf doesn't know is refused by name, as anything unknown is.
    /// </summary>
    private static Selector Selector(JsonElement e, string where)
    {
        Fields(e, where, "select", "of", "steps", "expect", "cases");
        var selects = String(e, "select", where) switch
        {
            "edges" => Selection.Selects.Edges,
            "faces" => Selection.Selects.Faces,
            var other => throw new GraphFileException($"{where}: a selector selects \"edges\" or \"faces\", not \"{other}\"."),
        };
        var of = e.TryGetProperty("of", out var shape)
            ? Argument(shape, $"{where}, the selector's shape")
            : throw new GraphFileException($"{where}: a selector needs \"of\", the shape it selects of.");

        if (!e.TryGetProperty("steps", out var stepsElement))
        {
            throw new GraphFileException($"{where}: a selector needs \"steps\": a list of steps, or \"unset\" where no rule is chosen yet.");
        }

        Selection.SelectorSteps? steps;
        if (stepsElement.ValueKind == JsonValueKind.String && stepsElement.GetString() == Unset)
        {
            steps = null;
        }
        else if (stepsElement.ValueKind == JsonValueKind.Array)
        {
            steps = Steps(stepsElement, where);
        }
        else
        {
            throw new GraphFileException($"{where}: a selector's \"steps\" is a list of steps, or \"unset\" where no rule is chosen yet.");
        }

        var (expect, cases) = Memory(e, where);
        return new Selector(selects, of, steps, expect, cases);
    }

    // What a selector, or a node of its own rule, remembers: "expect", always there, and "cases" inside a body.
    private static (Selection.Expectation? Expect, Selection.CaseMap Cases) Memory(JsonElement e, string where)
    {
        if (!e.TryGetProperty("expect", out var expectElement))
        {
            throw new GraphFileException(
                $"{where}: a selector needs \"expect\", what it selected when it was made, or \"unset\" where that isn't recorded: it is never left out.");
        }

        Selection.Expectation? expect;
        if (expectElement.ValueKind == JsonValueKind.String && expectElement.GetString() == Unset)
        {
            expect = null;
        }
        else if (expectElement.ValueKind == JsonValueKind.Object)
        {
            expect = Expect(expectElement, $"{where}, what it selected when made");
        }
        else
        {
            throw new GraphFileException($"{where}: a selector's \"expect\" is an object (what it selected when made), or \"unset\".");
        }

        // Inside a loop's or a function's body, what it selected for each instance, by way (C14, 3 December 2026). Whether
        // each way leads where the selector is written is the graph's check (GraphCheck), once the whole graph is read.
        var cases = Selection.CaseMap.Empty;
        if (e.TryGetProperty("cases", out var casesElement))
        {
            if (casesElement.ValueKind != JsonValueKind.Object)
            {
                throw new GraphFileException($"{where}: a selector's \"cases\" is an object: what it selected for each pass and call, by way.");
            }

            var entries = new List<KeyValuePair<string, Selection.CaseEntry>>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in casesElement.EnumerateObject())
            {
                var at = $"{where}, what it selected for \"{entry.Name}\"";
                if (!seen.Add(entry.Name))
                {
                    throw new GraphFileException($"{at}: the way is given twice.");
                }

                if (entry.Value.ValueKind != JsonValueKind.Object)
                {
                    throw new GraphFileException($"{at}: each case is an object, what it selected there; an instance with none is left out, never \"unset\".");
                }

                var asMade = entry.Value.TryGetProperty("as-made", out var made) &&
                             (made.ValueKind == JsonValueKind.True ? true : throw new GraphFileException($"{at}: \"as-made\" is true, or left out."));
                entries.Add(new(entry.Name, new Selection.CaseEntry(Expect(entry.Value, at, aCase: true), asMade)));
            }

            if (entries.Count == 0)
            {
                throw new GraphFileException($"{where}: \"cases\" is empty: it is left out where there are none.");
            }

            cases = Selection.CaseMap.Of(entries);
        }

        return (expect, cases);
    }

    private static Selection.SelectorSteps Steps(JsonElement list, string where)
    {
        var steps = new List<Selection.SelectorStep>();
        int[]? numbers = null;
        var n = 0;
        foreach (var step in list.EnumerateArray())
        {
            n++;
            var here = $"{where}, step {n}";
            if (step.ValueKind != JsonValueKind.Object)
            {
                throw new GraphFileException($"{here}: a step is an object, such as {{\"step\": \"type\", \"is\": \"line\"}}.");
            }

            var kind = String(step, "step", here);
            if (numbers is not null || kind == "numbered" && steps.Count > 0)
            {
                throw new GraphFileException($"{where}: a \"numbered\" step stands alone: it is the selector's only step.");
            }

            switch (kind)
            {
                case "type":
                    Fields(step, here, "step", "is");
                    var type = String(step, "is", here);
                    steps.Add(new Selection.TypeStep(Selection.SelectorKeys.Type(type) ?? throw new GraphFileException(
                        $"{here}: \"{type}\" isn't a geometry type ({Selection.SelectorKeys.Types}).")));
                    break;
                case "parallel":
                    Fields(step, here, "step", "to");
                    steps.Add(new Selection.ParallelStep(Argument(Property(step, "to", here, JsonValueKind.Object), $"{here}, its axis")));
                    break;
                case "group":
                    Fields(step, here, "step", "along", "by", "take");
                    // Which group is an argument, written as arguments are anywhere (D5), so it can be a loop's pass.
                    if (!step.TryGetProperty("take", out var taken) || taken.ValueKind != JsonValueKind.Object)
                    {
                        throw new GraphFileException($"{here}: a group step needs \"take\", which group, written as an argument: {{\"number\": -1}} is the last.");
                    }

                    var take = Argument(taken, $"{here}, its place");
                    var (along, by) = (step.TryGetProperty("along", out var a), step.TryGetProperty("by", out _));
                    if (along == by)
                    {
                        throw new GraphFileException($"{here}: a group is taken \"along\" an axis or \"by\" a measure: one of them, not {(along ? "both" : "neither")}.");
                    }

                    if (along)
                    {
                        steps.Add(Selection.GroupStep.AlongAxis(Argument(a, $"{here}, its axis"), take));
                    }
                    else
                    {
                        var measure = String(step, "by", here);
                        steps.Add(Selection.GroupStep.ByMeasure(Selection.SelectorKeys.Measure(measure) ?? throw new GraphFileException(
                            $"{here}: \"{measure}\" isn't a measure ({Selection.SelectorKeys.Measures})."), take));
                    }

                    break;
                case "of":
                {
                    Fields(step, here, "step", "faces", "loop");
                    if (!step.TryGetProperty("faces", out var faces) || faces.ValueKind != JsonValueKind.Object)
                    {
                        throw new GraphFileException($"{here}: an \"of\" step needs \"faces\", a selector of the faces whose edges it takes.");
                    }

                    var loop = String(step, "loop", here);
                    steps.Add(new Selection.OfStep(Argument(faces, $"{here}, its faces"), Selection.OfStep.LoopOf(loop) ?? throw new GraphFileException(
                        $"{here}: \"{loop}\" isn't a loop of a face's edges (all, outer, holes).")));
                    break;
                }

                case "chain":
                    Fields(step, here, "step");
                    steps.Add(new Selection.ChainStep());
                    break;
                case "near":
                {
                    Fields(step, here, "step", "point", "count");
                    var point = Property(step, "point", here, JsonValueKind.Object);
                    var count = Property(step, "count", here, JsonValueKind.Object);
                    steps.Add(new Selection.NearStep(Argument(point, $"{here}, its point"), Argument(count, $"{here}, its count")));
                    break;
                }

                case "made-by":
                    Fields(step, here, "step", "node");
                    steps.Add(new Selection.MadeByStep(Argument(Property(step, "node", here, JsonValueKind.Object), $"{here}, its node")));
                    break;
                case "numbered":
                    Fields(step, here, "step", "numbers");
                    numbers = [.. Property(step, "numbers", here, JsonValueKind.Array).EnumerateArray().Select(x =>
                        x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out var i) && i >= 0
                            ? i
                            : throw new GraphFileException($"{here}: a number is an edge's or a face's place in the solid, a whole number from 0."))];
                    if (numbers.Length == 0)
                    {
                        throw new GraphFileException($"{here}: a \"numbered\" step needs at least one number.");
                    }

                    break;
                default:
                    throw new GraphFileException($"{here}: unknown step \"{kind}\".");
            }
        }

        return numbers is not null ? Selection.SelectorSteps.Numbered(numbers) : Selection.SelectorSteps.Of(steps);
    }

    private static Selection.Expectation Expect(JsonElement e, string where, bool aCase = false)
    {
        if (aCase)
        {
            Fields(e, where, "count", "types", "shape", "elements", "box", "frame", "line", "places", "chosen", "run", "corners", "on", "among", "among-chosen", "among-near", "part-frame", "others", "more-others", "doubt", "missed", "as-made");
        }
        else
        {
            Fields(e, where, "count", "types", "shape", "elements", "box", "frame", "line", "places", "chosen", "run", "corners", "on", "among", "among-chosen", "among-near", "part-frame", "others", "more-others", "doubt", "missed");
        }

        var types = Property(e, "types", where, JsonValueKind.Array).EnumerateArray()
            .Select(t => t.ValueKind == JsonValueKind.String ? t.GetString()! : throw new GraphFileException($"{where}: a type is a geometry type's name.")).ToArray();
        if (types is [Selection.Expectation.FrameKind] || e.TryGetProperty("part-frame", out _))
        {
            return types is [Selection.Expectation.FrameKind] ? Frame(e, where) : throw new GraphFileException($"{where}: \"part-frame\" is what a Joint frame remembers, whose type is \"frame\".");
        }

        // Each element, or (for more than the most kept one by one) the box round them all: one or the other, never both
        // and never neither (D6).
        if (e.TryGetProperty("places", out _))
        {
            if (new[] { "elements", "box", "frame", "line", "others", "more-others", "doubt", "missed" }.FirstOrDefault(name => e.TryGetProperty(name, out _)) is { } also)
            {
                throw new GraphFileException($"{where}: it holds \"places\" and \"{also}\" both: places are what a node's own rule took, the rest what a selector selected.");
            }

            var box = Property(e, "shape", where, JsonValueKind.Object);
            var several = e.TryGetProperty("among", out _);
            if (!several && new[] { "among-chosen", "among-near" }.FirstOrDefault(name => e.TryGetProperty(name, out _)) is { } without)
            {
                throw new GraphFileException($"{where}: \"{without}\" says more of \"among\", the curves one was taken of, and there is none.");
            }

            return new Selection.Expectation(Int(e, "count", where), types)
            {
                Among = !several ? null : [.. Property(e, "among", where, JsonValueKind.Array).EnumerateArray().Select(b => b.ValueKind == JsonValueKind.Array && b.GetArrayLength() == 7
                    ? b.EnumerateArray().Select(c => Number(c, where)).ToArray()
                    : throw new GraphFileException($"{where}: \"among\" is a list of curves, each seven numbers: the least corner of the box round it, the greatest, and its length."))],
                AmongChosen = several ? Int(e, "among-chosen", where) : 0,
                AmongNear = e.TryGetProperty("among-near", out _) ? Three(e, "among-near", where) : null,
                Shape = Extent(box, $"{where}, its shape", "mean"),
                Mean = Three(box, "mean", $"{where}, its shape"),
                Places = [.. Property(e, "places", where, JsonValueKind.Array).EnumerateArray().Select(p => p.ValueKind == JsonValueKind.Array && p.GetArrayLength() == 3
                    ? p.EnumerateArray().Select(c => Number(c, where)).ToArray()
                    : throw new GraphFileException($"{where}: \"places\" is a list of places, each three numbers: [[x, y, z], …]."))],
                Chosen = Int(e, "chosen", where),
                Run = [.. Property(e, "run", where, JsonValueKind.Array).EnumerateArray().Select(n => n.ValueKind == JsonValueKind.Number && n.TryGetInt32(out var whole)
                    ? whole : throw new GraphFileException($"{where}: \"run\" is a list of whole numbers: the curve's edges by number, in order."))],
                Corners = [.. Property(e, "corners", where, JsonValueKind.Array).EnumerateArray().Select(p => p.ValueKind == JsonValueKind.Array
                    ? p.EnumerateArray().Select(c => Number(c, where)).ToArray()
                    : throw new GraphFileException($"{where}: \"corners\" is a list of places, each three numbers: [[x, y, z], …]."))],
                On = [.. Property(e, "on", where, JsonValueKind.Array).EnumerateArray().Select(p => p.ValueKind == JsonValueKind.Array && p.GetArrayLength() == 2 &&
                                                                                                p[0].ValueKind == JsonValueKind.Number && p[0].TryGetInt32(out var edge)
                    ? (edge, Number(p[1], where))
                    : throw new GraphFileException($"{where}: \"on\" is a list of pairs: which of \"run\" a place is on, from 0, and what part of its length along it."))],
            };
        }

        if (new[] { "chosen", "run", "corners", "on", "among", "among-chosen", "among-near" }.FirstOrDefault(name => e.TryGetProperty(name, out _)) is { } alone)
        {
            throw new GraphFileException($"{where}: \"{alone}\" says more of the \"places\" a node took, and it has none.");
        }

        var (hasElements, hasBox) = (e.TryGetProperty("elements", out _), e.TryGetProperty("box", out _));
        if (hasElements == hasBox)
        {
            throw new GraphFileException(hasElements
                ? $"{where}: it holds \"elements\" and \"box\" both: each element it selected, or, beyond {Selection.Expectation.MostElements}, the box round them all, never both."
                : $"{where}: \"elements\" is missing: what it selected is remembered element by element (or, beyond {Selection.Expectation.MostElements}, by \"box\").");
        }

        // Its shape, by its number among the document's: every selector of one says the same of it.
        var number = Int(e, "shape", where);
        if (s_shapes is not { } shapes || number < 1 || number > shapes.Length)
        {
            throw new GraphFileException($"{where}: its shape is one of the document's \"shapes\", by its number from 1, and there is no {number}.");
        }

        s_asked?.Add(number);
        if (!hasElements && new[] { "others", "more-others" }.FirstOrDefault(name => e.TryGetProperty(name, out _)) is { } of)
        {
            throw new GraphFileException($"{where}: \"{of}\" is of elements remembered one by one, and it holds the box round them all.");
        }

        var expect = new Selection.Expectation(Int(e, "count", where), types)
        {
            Shape = shapes[number - 1].Box,
            Mean = shapes[number - 1].Mean,
            Part = shapes[number - 1].Part,
            Others = hasElements ? Others(e, where) : null,
            Elements = hasElements ? Elements(e, where) : null,
            Box = hasBox ? Extent(Property(e, "box", where, JsonValueKind.Object), $"{where}, its box") : null,
            Line = e.TryGetProperty("line", out _) ? Three(e, "line", where) : null,
            Doubt = e.TryGetProperty("doubt", out var doubt) ? Doubted(doubt, $"{where}, its \"doubt\"") : null,
            Missed = e.TryGetProperty("missed", out var missed) && (missed.ValueKind == JsonValueKind.True ? true : throw new GraphFileException($"{where}: \"missed\" is true, or left out.")),
        };
        if (!e.TryGetProperty("frame", out var frame))
        {
            return expect;
        }

        if (frame.ValueKind != JsonValueKind.Object)
        {
            throw new GraphFileException($"{where}: \"frame\" must be an object, with the frame's x and normal.");
        }

        Fields(frame, $"{where}, its frame", "x", "normal");
        return expect with { FrameX = Three(frame, "x", $"{where}, its frame"), FrameNormal = Three(frame, "normal", $"{where}, its frame") };
    }

    // What a Joint frame remembers (C34), whole: where it was and which way it pointed, how it was set, and its part's own places.
    private static Selection.Expectation Frame(JsonElement e, string where)
    {
        if (e.EnumerateObject().Select(p => p.Name).FirstOrDefault(name => name is not ("count" or "types" or "part-frame" or "as-made")) is { } other)
        {
            throw new GraphFileException($"{where}: \"{other}\" is of a selection or a curve, and this is a frame.");
        }

        var (held, here) = (Property(e, "part-frame", where, JsonValueKind.Object), $"{where}, its frame");
        Fields(held, here, "origin", "x", "z", "of", "first-x", "first-z", "doubt", "shape", "how", "marks");
        var box = Extent(Property(held, "shape", here, JsonValueKind.Object), $"{here}, its shape");
        string Text(JsonElement of, string at) => of.ValueKind == JsonValueKind.String ? of.GetString()! : throw new GraphFileException($"{at}: it must be text.");
        bool Yes(JsonElement of, string name, string at) => of.TryGetProperty(name, out var said) && said.ValueKind is JsonValueKind.True or JsonValueKind.False ? said.GetBoolean()
            : throw new GraphFileException($"{at}: \"{name}\" is true or false.");
        return Selection.Expectation.OfFrame(new Selection.FrameMemory.Held(Three(held, "origin", here), Three(held, "x", here), Three(held, "z", here), Three(held, "of", here), box.Centre, box.Size,
            [.. Property(held, "how", here, JsonValueKind.Array).EnumerateArray().Select(h => Text(h, $"{here}, how it was set"))],
            [.. Property(held, "marks", here, JsonValueKind.Array).EnumerateArray().Select((m, i) =>
            {
                var at = $"{here}, mark {i + 1}";
                Fields(m, at, "kind", "outline", "picked", "at", "size", "look", "made", "run");
                return new Selection.FrameMemory.Mark(Text(Property(m, "kind", at, JsonValueKind.String), at), Yes(m, "outline", at), Yes(m, "picked", at), Three(m, "at", at),
                    Number(Property(m, "size", at, JsonValueKind.Number), at), Three(m, "look", at), Three(m, "made", at), Three(m, "run", at));
            })])
        {
            FirstX = held.TryGetProperty("first-x", out _) ? Three(held, "first-x", here) : null, FirstZ = held.TryGetProperty("first-z", out _) ? Three(held, "first-z", here) : null,
            Doubt = held.TryGetProperty("doubt", out var doubt) ? Doubted(doubt, $"{here}, its \"doubt\"") : null,
        }) with { Count = Int(e, "count", where) };
    }

    // What was said of a frame or a selection and isn't answered: text, or where a length is in it, a list of its words and its lengths, each as it
    // reads in millimetres (figure) and as it is (mm), so it is said in the unit the document has when it is shown.
    private static string Doubted(JsonElement e, string where)
    {
        if (e.ValueKind == JsonValueKind.String)
        {
            return InWords.Joined([new(e.GetString()!)]) ?? throw new GraphFileException($"{where}: it holds a character no text has.");
        }

        if (e.ValueKind != JsonValueKind.Array)
        {
            throw new GraphFileException($"{where}: it is text, or a list of text and lengths.");
        }

        var pieces = e.EnumerateArray().Select((p, i) =>
        {
            var here = $"{where}, piece {i + 1}";
            if (p.ValueKind == JsonValueKind.String)
            {
                return new InWords.Piece(p.GetString()!);
            }

            if (p.ValueKind != JsonValueKind.Object)
            {
                throw new GraphFileException($"{here}: it is text, or a length: its figure and its mm.");
            }

            Fields(p, here, "figure", "mm", "places", "round", "as");
            bool? up = !p.TryGetProperty("round", out _) ? null : String(p, "round", here) switch
            {
                "up" => true,
                "down" => false,
                _ => throw new GraphFileException($"{here}: \"round\" is up or down."),
            };
            return new InWords.Piece(String(p, "figure", here), Number(Property(p, "mm", here, JsonValueKind.Number), here), Int(p, "places", here), up, p.TryGetProperty("as", out _) ? Int(p, "as", here) : 0);
        }).ToList();
        return InWords.Joined(pieces) ?? throw new GraphFileException($"{where}: it holds a length that can't be read.");
    }

    // Those there were like the elements selected that weren't: always there, [] for none, as it is what says one selected now was never chosen.
    private static Selection.Unchosen Others(JsonElement e, string where)
    {
        if (!e.TryGetProperty("others", out _))
        {
            throw new GraphFileException($"{where}: \"others\" is missing: which others there were like what it selected, or [] where there were none.");
        }

        var like = Property(e, "others", where, JsonValueKind.Array).EnumerateArray().Select((x, i) =>
        {
            var here = $"{where}, others {i + 1}";
            if (x.ValueKind != JsonValueKind.Object)
            {
                throw new GraphFileException($"{here}: it says which selected element they are like, and where each is.");
            }

            Fields(x, here, "like", "at");
            var at = Property(x, "at", here, JsonValueKind.Array).EnumerateArray().Select(p => p.ValueKind == JsonValueKind.Array && p.GetArrayLength() == 4 ? p.EnumerateArray().Select(c => Number(c, here)).ToArray()
                : throw new GraphFileException($"{here}: \"at\" is a list of others, each four numbers: its place, and its length or area: [[x, y, z, measure], …].")).ToArray();
            return (Int(x, "like", here), (IReadOnlyList<double[]>)at);
        }).ToArray();
        var more = e.TryGetProperty("more-others", out _) ? Int(e, "more-others", where) is > 0 and var n ? n
            : throw new GraphFileException($"{where}: \"more-others\" is how many more there were than are held, 1 or more, or left out.") : 0;
        return new Selection.Unchosen(like, more);
    }

    // What a selector selected, element by element (D6): each element whole, its type, a point on it, its size, its length
    // or area, and which ways it faces.
    private static Selection.Element[] Elements(JsonElement e, string where)
    {
        var n = 0;
        return [.. Property(e, "elements", where, JsonValueKind.Array).EnumerateArray().Select(x =>
        {
            n++;
            var here = $"{where}, element {n}";
            if (x.ValueKind != JsonValueKind.Object)
            {
                throw new GraphFileException($"{here}: an element is an object, with its type, a point on it (at), its size, its measure and its facing.");
            }

            Fields(x, here, "type", "at", "size", "measure", "facing", "middle");
            var facing = Property(x, "facing", here, JsonValueKind.Array).EnumerateArray()
                .Select(n => n.ValueKind == JsonValueKind.Array && n.GetArrayLength() == 3 ? n.EnumerateArray().Select(c => Number(c, here)).ToArray()
                    : throw new GraphFileException($"{here}: \"facing\" is a list of directions, each three numbers: [[x, y, z], …].")).ToArray();
            return new Selection.Element(String(x, "type", here), Three(x, "at", here), Three(x, "size", here), Number(Property(x, "measure", here, JsonValueKind.Number), here), facing)
            {
                Middle = x.TryGetProperty("middle", out _) ? Three(x, "middle", here) : null,
            };
        })];
    }

    // A box an expectation holds (D6): its centre and its size, in millimetres.
    private static Selection.Extent Extent(JsonElement e, string where, params string[] also)
    {
        Fields(e, where, ["centre", "size", .. also]);
        return new Selection.Extent(Three(e, "centre", where), Three(e, "size", where));
    }

    private static double[] Three(JsonElement owner, string name, string where)
    {
        var numbers = Property(owner, name, where, JsonValueKind.Array).EnumerateArray().Select(x => Number(x, where)).ToArray();
        return numbers.Length == 3 ? numbers : throw new GraphFileException($"{where}: \"{name}\" is three numbers, [x, y, z].");
    }

    /// <summary>
    /// Refuses any field but these, and any field given twice, naming it and where it is: nothing in a file is skipped
    /// quietly (D16), and JSON's parser would keep the last of two, unseen.
    /// </summary>
    private static void Fields(JsonElement e, string where, params string[] fields)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in e.EnumerateObject())
        {
            if (!fields.Contains(p.Name, StringComparer.Ordinal))
            {
                throw new GraphFileException(where == "settings" ? $"settings: unknown setting \"{p.Name}\"." : $"{where}: unknown field \"{p.Name}\".");
            }

            if (!seen.Add(p.Name))
            {
                throw new GraphFileException($"{where}: the field \"{p.Name}\" is given twice.");
            }
        }
    }

    /// <summary>The objects in an array field, refusing anything else in it: "functions", "inputs", "nodes", "blocks".</summary>
    private static IEnumerable<JsonElement> Objects(JsonElement owner, string name, string where, string what)
    {
        var n = 0;
        foreach (var e in Property(owner, name, where, JsonValueKind.Array).EnumerateArray())
        {
            n++;
            yield return e.ValueKind == JsonValueKind.Object ? e : throw new GraphFileException($"{where}: {what} {n} in \"{name}\" must be an object.");
        }
    }

    /// <summary>
    /// A file brought in (D19; <see cref="WriteFile"/>): by path, or with its content as text lines or base64 lines,
    /// exactly one. Its content is checked against its size and hash, so a document whose content was edited by hand (or
    /// cut short) is refused, saying so, never imported as something other than it says.
    /// </summary>
    private static FileValue ReadFile(JsonElement e, string where)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw new GraphFileException($"{where}: \"file\" must be an object: its name, hash and size, and its path or its content.");
        }

        Fields(e, where, "name", "path", "hash", "size", "text", "base64");
        var name = String(e, "name", where);
        if (name.Length == 0 || name.Contains('/') || name.Contains('\\'))
        {
            throw new GraphFileException($"{where}: a file's \"name\" is its own name, with no folder (\"motor.step\"), not \"{name}\".");
        }

        var hash = String(e, "hash", where);
        if (!Imports.ImportFiles.IsHash(hash))
        {
            throw new GraphFileException($"{where}: \"hash\" is \"sha256:\" and 64 lower-case hexadecimal digits, not \"{hash}\".");
        }

        var size = Property(e, "size", where, JsonValueKind.Number).TryGetInt64(out var s) && s >= 0
            ? s : throw new GraphFileException($"{where}: \"size\" is the file's size in bytes, a whole number.");
        var forms = new[] { "path", "text", "base64" }.Where(f => e.TryGetProperty(f, out _)).ToList();
        if (forms.Count != 1)
        {
            throw new GraphFileException($"{where}: a file is kept by its \"path\", or holds its content as \"text\" or \"base64\": exactly one of the three, not {(forms.Count == 0 ? "none" : string.Join(" and ", forms))}.");
        }

        if (forms[0] == "path")
        {
            var path = String(e, "path", where);
            return path.Length == 0 || path.Contains('\0')
                ? throw new GraphFileException($"{where}: \"path\" is where the file is, relative to the document or from the root.")
                : new FileValue(name, hash, size) { Path = path };
        }

        // No larger than a document keeps (D19): a file holding more is refused, however it came to.
        if (size > Imports.ImportFiles.MaxEmbedded)
        {
            throw new GraphFileException($"{where}: {name} is {FileValue.Bytes(size)}, larger than the {FileValue.Bytes(Imports.ImportFiles.MaxEmbedded)} a document keeps in itself. Keep it by path beside the document instead.");
        }

        // Its text's length, counted as it is read, refused past what its largest content could take before anything more is
        // decoded: a document whose content is longer than it may be is refused whatever its size says.
        var most = forms[0] == "text" ? Imports.ImportFiles.MaxEmbedded : (Imports.ImportFiles.MaxEmbedded * 4 / 3) + 4;
        var lines = new List<string>();
        long length = 0;
        foreach (var l in Property(e, forms[0], where, JsonValueKind.Array).EnumerateArray())
        {
            if (l.ValueKind != JsonValueKind.String)
            {
                throw new GraphFileException($"{where}: \"{forms[0]}\" is a list of strings.");
            }

            var line = l.GetString()!;
            length += line.Length;
            if (length > most)
            {
                throw new GraphFileException($"{where}: {name} holds more than the {FileValue.Bytes(Imports.ImportFiles.MaxEmbedded)} a document keeps in itself. Keep it by path beside the document instead.");
            }

            lines.Add(line);
        }

        byte[] bytes;
        if (forms[0] == "text")
        {
            bytes = new UTF8Encoding(false).GetBytes(string.Concat(lines));
        }
        else
        {
            try
            {
                bytes = Convert.FromBase64String(string.Concat(lines));
            }
            catch (FormatException)
            {
                throw new GraphFileException($"{where}: \"base64\" isn't base64.");
            }
        }

        if (bytes.LongLength != size)
        {
            throw new GraphFileException($"{where}: the content of {name} is {bytes.LongLength} bytes, where the document says {size}: it has been changed by hand, or cut short. " +
                                         "Import the file again.");
        }

        if (Imports.ImportFiles.Hash(bytes) != hash)
        {
            throw new GraphFileException($"{where}: the content of {name} is the size it says, but its hash isn't the one it says: it has been changed by hand. Import the file again.");
        }

        return new FileValue(name, hash, size) { Embedded = bytes };
    }

    private static NumberUnit ParseUnit(string unit, string where) =>
        Values.NumberUnit.Find(unit) ?? throw new GraphFileException(
            $"{where}: unknown unit \"{unit}\" (a number's unit is {string.Join(", ", Values.NumberUnit.All.Select(u => u.Key))}, or none for a plain number).");

    // A function input's dimension: what its numbers measure.
    private static Dimension ParseDimension(string unit, string where) => unit switch
    {
        "mm" => Dimension.Length,
        "deg" => Dimension.Angle,
        "" => Dimension.None,
        _ => throw new GraphFileException($"{where}: unknown unit \"{unit}\" (an input's numbers are in mm, deg, or \"\" for plain numbers)."),
    };

    private static JsonElement Property(JsonElement e, string name, string where, JsonValueKind kind)
    {
        if (!e.TryGetProperty(name, out var p))
        {
            throw new GraphFileException($"{where}: \"{name}\" is missing.");
        }

        return p.ValueKind == kind ? p : throw new GraphFileException($"{where}: \"{name}\" must be {Describe(kind)}.");
    }

    private static string Describe(JsonValueKind kind) => kind switch
    {
        JsonValueKind.Array => "a list (an array)",
        JsonValueKind.Object => "an object",
        JsonValueKind.String => "text",
        JsonValueKind.Number => "a number",
        _ => kind.ToString().ToLowerInvariant(),
    };

    private static string String(JsonElement e, string name, string where) => Property(e, name, where, JsonValueKind.String).GetString()!;

    // A name read before the rest of its object is checked, to name the place; the wrong kind is still refused.
    private static string? OptionalString(JsonElement e, string name, string where) =>
        e.TryGetProperty(name, out _) ? String(e, name, where) : null;

    private static bool Boolean(JsonElement e, string name, string where) =>
        e.TryGetProperty(name, out var p) && p.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? p.ValueKind == JsonValueKind.True
            : throw new GraphFileException($"{where}: \"{name}\" must be true or false.");

    private static int Int(JsonElement e, string name, string where) =>
        Property(e, name, where, JsonValueKind.Number).TryGetInt32(out var i) ? i : throw new GraphFileException($"{where}: \"{name}\" must be a whole number.");

    // JSON's numbers can be larger than any a double holds (1e999); such a number is refused, never read as infinity.
    private static double Number(JsonElement e, string where) =>
        e.ValueKind != JsonValueKind.Number ? throw new GraphFileException($"{where}: expected a number.")
        : e.TryGetDouble(out var x) && double.IsFinite(x) ? x
        : throw new GraphFileException($"{where}: the number {e.GetRawText()} is too large to hold.");
}
