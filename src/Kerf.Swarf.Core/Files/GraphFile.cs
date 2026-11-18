using System.Text;
using System.Text.Json;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Files;

/// <summary>A <c>.swarf</c> file that can't be read, saying where and why.</summary>
public sealed class GraphFileException(string message) : Exception(message);

/// <summary>
/// The <c>.swarf</c> file (C13): JSON, UTF-8, readable and friendly to version control. It holds the format's version,
/// the nodes with their ids, operation ids and versions, literals with their units, and references by id. Results are
/// never saved; they are recalculated. Written and read by hand (no reflection), so it trims safely in the browser.
/// Version 3 is the first to call them graphs and nodes; a file of an earlier version, made by Swarf 0.1, is refused,
/// saying so (owner, 17 November 2026: a clean break rather than the old names for good, C13).
/// </summary>
public static class GraphFile
{
    public const string Format = "swarf";

    /// <summary>The version this Swarf writes and reads: 3, graphs of nodes. 1 and 2 were Swarf 0.1's sheets of rows.</summary>
    public const int Version = 3;

    private static readonly JsonWriterOptions WriterOptions = new() { Indented = true };

    // ----- Writing

    public static string Write(Graph graph, Registry? registry = null)
    {
        using var stream = new MemoryStream();
        Write(graph, stream, registry);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static void Write(Graph graph, Stream stream, Registry? registry = null)
    {
        registry ??= Registry.Default;
        using var w = new Utf8JsonWriter(stream, WriterOptions);
        w.WriteStartObject();
        w.WriteString("format", Format);
        w.WriteNumber("version", Version);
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
                        WriteLiteral(w, value);
                    }

                    w.WriteEndObject();
                }

                w.WriteEndArray();
                WriteNodes(w, "nodes", f.Body, registry);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        w.WriteEndObject();
    }

    private static void WriteNodes(Utf8JsonWriter w, string property, IEnumerable<Node> nodes, Registry registry)
    {
        w.WriteStartArray(property);
        foreach (var node in nodes)
        {
            w.WriteStartObject();
            w.WriteString("id", node.Id.Value);
            if (node.Name is not null)
            {
                w.WriteString("name", node.Name);
            }

            if (node.IsParameter)
            {
                w.WriteBoolean("parameter", true);
            }

            if (node.ByAssistant)
            {
                w.WriteBoolean("assistant", true); // optional: an older Swarf ignores it (C21)
            }

            w.WriteString("operation", node.Operation);
            w.WriteNumber("version", node.Version);
            WriteArguments(w, node.Operation, node.Arguments, registry);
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

        w.WriteEndArray();
    }

    // Arguments in the parameters' order where the operation is known, else by name, so files diff well.
    private static void WriteArguments(Utf8JsonWriter w, string operation, ISchematiqDictionary<string, Argument> arguments, Registry registry)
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

    private static void WriteArgument(Utf8JsonWriter w, Argument argument, Registry registry)
    {
        switch (argument)
        {
            case Above:
                w.WriteStringValue("above");
                break;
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
            case PathReference path:
                // {"path": {"root": …, "steps": ["holes", 4, "radius"]}}: names are properties, numbers indices.
                w.WriteStartObject();
                w.WriteStartObject("path");
                w.WritePropertyName("root");
                WriteArgument(w, path.Root, registry);
                w.WriteStartArray("steps");
                foreach (var step in path.Steps)
                {
                    if (step is PropertyStep p)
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
                w.WriteNumber("version", c.Version);
                WriteArguments(w, c.Operation, c.Arguments, registry);
                w.WriteEndObject();
                break;
            case Literal l:
                WriteLiteral(w, l.Value);
                break;
            default:
                throw new InvalidOperationException($"An argument of an unknown kind: {argument.GetType().Name}.");
        }
    }

    private static void WriteLiteral(Utf8JsonWriter w, Value value)
    {
        w.WriteStartObject();
        switch (value)
        {
            case NumberValue n:
                w.WriteNumber("number", n.Number);
                w.WriteString("unit", Unit(n.Dimension));
                break;
            case BooleanValue b:
                w.WriteBoolean("boolean", b.Boolean);
                break;
            case TextValue t:
                w.WriteString("text", t.Text);
                break;
            case ChoiceValue c:
                w.WriteString("choice", c.Choice);
                break;
            case VectorValue v:
                w.WriteStartArray("vector");
                w.WriteNumberValue(v.X);
                w.WriteNumberValue(v.Y);
                w.WriteNumberValue(v.Z);
                w.WriteEndArray();
                w.WriteString("unit", "mm");
                break;
            default:
                // Shapes, selections and errors are results, which are recalculated, never saved (C13).
                throw new InvalidOperationException($"A {value.Kind} can't be written as a literal; only results hold them.");
        }

        w.WriteEndObject();
    }

    private static string Unit(Dimension d) => d switch
    {
        Dimension.Length => "mm",
        Dimension.Angle => "deg",
        _ => "",
    };

    // ----- Reading

    public static Graph Read(string json) => Read(Encoding.UTF8.GetBytes(json));

    public static Graph Read(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Read(buffer.ToArray());
    }

    public static Graph Read(ReadOnlyMemory<byte> utf8)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(utf8);
        }
        catch (JsonException e)
        {
            throw new GraphFileException($"Not a Swarf file: it isn't valid JSON ({e.Message}).");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || String(root, "format", "the file") != Format)
            {
                throw new GraphFileException("Not a Swarf file: \"format\" isn't \"swarf\".");
            }

            var version = Int(root, "version", "the file");
            return version switch
            {
                Version => Read(root),
                1 or 2 => throw new GraphFileException(
                    $"This file was made by Swarf 0.1 (format version {version}), which Swarf 0.2 can't open: 0.2 changed the file format, as sheets became graphs and rows became nodes. Open it in Swarf 0.1 to see it."),
                > Version => throw new GraphFileException($"This file is format version {version}, newer than this Swarf reads ({Version}). Update Swarf to open it."),
                _ => throw new GraphFileException($"Unknown format version {version}."),
            };
        }
    }

    private static Graph Read(JsonElement root)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var nodes = ReadNodes(Property(root, "nodes", "the file", JsonValueKind.Array), "node ", ids);
        var functions = new List<Function>();
        if (root.TryGetProperty("functions", out var fs))
        {
            var n = 0;
            foreach (var f in fs.EnumerateArray())
            {
                n++;
                var where = $"function {n}";
                var inputs = new List<FunctionInput>();
                foreach (var input in Property(f, "inputs", where, JsonValueKind.Array).EnumerateArray())
                {
                    var name = String(input, "name", where);
                    var kindText = String(input, "kind", where);
                    if (!Enum.TryParse<ValueKind>(kindText, ignoreCase: true, out var kind))
                    {
                        throw new GraphFileException($"{where}, input \"{name}\": unknown kind \"{kindText}\".");
                    }

                    var dimension = input.TryGetProperty("unit", out var unit) ? ParseUnit(unit.GetString() ?? "", where) : (Dimension?)null;
                    var value = input.TryGetProperty("default", out var d) && ReadArgument(d, $"{where}, input \"{name}\"") is Literal l ? l.Value : null;
                    inputs.Add(new FunctionInput(name, kind, dimension, value));
                }

                var id = String(f, "id", where);
                if (!id.StartsWith(Function.Prefix, StringComparison.Ordinal))
                {
                    throw new GraphFileException($"{where}: its id \"{id}\" doesn't start with \"{Function.Prefix}\".");
                }

                functions.Add(new Function(id, String(f, "name", where), inputs.ToSchematiqList(),
                                           ReadNodes(Property(f, "nodes", where, JsonValueKind.Array), $"{where}, node ", ids)));
            }
        }

        return new Graph(nodes) { Functions = functions.ToSchematiqList() };
    }

    private static ISchematiqList<Node> ReadNodes(JsonElement array, string where, HashSet<string> ids)
    {
        var nodes = new List<Node>();
        var n = 0;
        foreach (var r in array.EnumerateArray())
        {
            n++;
            var here = $"{where}{n}";
            var id = String(r, "id", here);
            if (!ids.Add(id))
            {
                throw new GraphFileException($"{here}: the id \"{id}\" is used by an earlier node too.");
            }

            var name = r.TryGetProperty("name", out var nm) ? nm.GetString() : null;
            var blocks = new List<Block>();
            if (r.TryGetProperty("blocks", out var bs))
            {
                foreach (var b in bs.EnumerateArray())
                {
                    var blockName = String(b, "name", here);
                    blocks.Add(new Block(blockName, ReadNodes(Property(b, "nodes", here, JsonValueKind.Array), $"{here}, {blockName} node ", ids)));
                }
            }

            var operation = String(r, "operation", here);
            var arguments = ReadArguments(r, here);
            if (operation == Operations.Flow.Object)
            {
                // A group's Shows setting, saved by 0.2's early builds, is gone (C8; owner, 18 November 2026): it only
                // chose what the view showed, never a value, so dropping it changes no result.
                arguments = arguments.Remove("shows");
            }

            var node = new Node(new NodeId(id), name, operation, Int(r, "version", here), arguments)
            {
                Blocks = blocks.ToSchematiqList(),
                IsParameter = r.TryGetProperty("parameter", out var p) && p.ValueKind == JsonValueKind.True,
                ByAssistant = r.TryGetProperty("assistant", out var by) && by.ValueKind == JsonValueKind.True,
            };
            try
            {
                nodes.Add(node);
            }
            catch (GraphFileException e)
            {
                throw new GraphFileException($"{here}: {e.Message}");
            }
        }

        return nodes.ToSchematiqList();
    }

    private static ISchematiqDictionary<string, Argument> ReadArguments(JsonElement owner, string where)
    {
        var arguments = new List<(string, Argument)>();
        foreach (var p in Property(owner, "arguments", where, JsonValueKind.Object).EnumerateObject())
        {
            arguments.Add((p.Name, ReadArgument(p.Value, $"{where}, argument \"{p.Name}\"")));
        }

        return Node.Args([.. arguments]);
    }

    private static Argument ReadArgument(JsonElement e, string where)
    {
        if (e.ValueKind == JsonValueKind.String && e.GetString() == "above")
        {
            return Above.Instance;
        }

        if (e.ValueKind != JsonValueKind.Object)
        {
            throw new GraphFileException($"{where}: expected \"above\" or an object.");
        }

        if (e.TryGetProperty("path", out var path))
        {
            var steps = new List<PathStep>();
            foreach (var step in Property(path, "steps", where, JsonValueKind.Array).EnumerateArray())
            {
                steps.Add(step.ValueKind switch
                {
                    JsonValueKind.String => new PropertyStep(step.GetString()!),
                    JsonValueKind.Number when step.TryGetInt32(out var i) && i >= 0 => new IndexStep(i),
                    _ => throw new GraphFileException($"{where}: a path's step is a property's name or an index from 0."),
                });
            }

            var root = path.TryGetProperty("root", out var r) ? ReadArgument(r, $"{where}, the path's root") : throw new GraphFileException($"{where}: a path needs a root.");
            return new PathReference(root, steps.ToSchematiqList());
        }

        if (e.TryGetProperty("loop", out var loop))
        {
            return new LoopVariable(new NodeId(loop.GetString() ?? throw new GraphFileException($"{where}: \"loop\" must be text.")));
        }

        if (e.TryGetProperty("input", out var input))
        {
            return new Input(input.GetString() ?? throw new GraphFileException($"{where}: \"input\" must be text."));
        }

        if (e.TryGetProperty("node", out var node))
        {
            return new NodeReference(new NodeId(node.GetString() ?? throw new GraphFileException($"{where}: \"node\" must be text.")));
        }

        if (e.TryGetProperty("call", out var call))
        {
            return new Call(call.GetString() ?? throw new GraphFileException($"{where}: \"call\" must be text."),
                            Int(e, "version", where), ReadArguments(e, where));
        }

        if (e.TryGetProperty("number", out var number))
        {
            return new Literal(new NumberValue(Number(number, where), ParseUnit(String(e, "unit", where), where)));
        }

        if (e.TryGetProperty("boolean", out var boolean))
        {
            return new Literal(new BooleanValue(boolean.ValueKind == JsonValueKind.True));
        }

        if (e.TryGetProperty("text", out var text))
        {
            return new Literal(new TextValue(text.GetString() ?? ""));
        }

        if (e.TryGetProperty("choice", out var choice))
        {
            return new Literal(new ChoiceValue(choice.GetString() ?? throw new GraphFileException($"{where}: \"choice\" must be text.")));
        }

        if (e.TryGetProperty("vector", out var vector))
        {
            var xyz = vector.ValueKind == JsonValueKind.Array ? vector.EnumerateArray().Select(c => Number(c, where)).ToArray() : [];
            if (xyz.Length != 3 || String(e, "unit", where) != "mm")
            {
                throw new GraphFileException($"{where}: a vector is three numbers in mm.");
            }

            return new Literal(new VectorValue(xyz[0], xyz[1], xyz[2]));
        }

        throw new GraphFileException($"{where}: not an argument Swarf knows.");
    }

    private static Dimension ParseUnit(string unit, string where) => unit switch
    {
        "mm" => Dimension.Length,
        "deg" => Dimension.Angle,
        "" => Dimension.None,
        _ => throw new GraphFileException($"{where}: unknown unit \"{unit}\"."),
    };

    private static JsonElement Property(JsonElement e, string name, string where, JsonValueKind kind) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == kind ? p : throw new GraphFileException($"{where}: \"{name}\" is missing or not {kind.ToString().ToLowerInvariant()}.");

    private static string String(JsonElement e, string name, string where) => Property(e, name, where, JsonValueKind.String).GetString()!;

    private static int Int(JsonElement e, string name, string where) =>
        Property(e, name, where, JsonValueKind.Number).TryGetInt32(out var i) ? i : throw new GraphFileException($"{where}: \"{name}\" must be a whole number.");

    private static double Number(JsonElement e, string where) =>
        e.ValueKind == JsonValueKind.Number ? e.GetDouble() : throw new GraphFileException($"{where}: expected a number.");
}
