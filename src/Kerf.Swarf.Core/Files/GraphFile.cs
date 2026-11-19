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
public static class GraphFile
{
    public const string Format = "swarf";

    /// <summary>The format this Swarf writes and reads.</summary>
    public const int Version = 4;

    /// <summary>
    /// While format 4's changes are being made (docs/format-4.md), each pull request that changes the file raises this,
    /// and a file of any other draft is refused: it was made by another development build, whose file may mean
    /// something else. The last of those pull requests removes it.
    /// </summary>
    public const int Draft = 1;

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
        w.WriteNumber("draft", Draft);
        // Written even while empty, so every file has the place later settings go (D16, D18).
        w.WriteStartObject("settings");
        w.WriteEndObject();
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
                // An object, not a flag, so what a customiser needs (a range, a step, a label) can be added to it (D16).
                w.WriteStartObject("parameter");
                w.WriteEndObject();
            }

            if (node.ByAssistant)
            {
                w.WriteBoolean("assistant", true);
            }

            w.WriteString("operation", node.Operation);
            WriteVersion(w, node.Version);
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

    // Every operation is at version 1 in format 4, so a version is written only when one has risen (D16): a file
    // doesn't repeat what every node says.
    private static void WriteVersion(Utf8JsonWriter w, int version)
    {
        if (version != 1)
        {
            w.WriteNumber("version", version);
        }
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
                WriteVersion(w, c.Version);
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
                // By its key, never the words shown, so rewording a label changes no file (D15).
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

    public static Graph Read(string json, Registry? registry = null) => Read(Encoding.UTF8.GetBytes(json), registry);

    public static Graph Read(Stream stream, Registry? registry = null)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Read(buffer.ToArray(), registry);
    }

    public static Graph Read(ReadOnlyMemory<byte> utf8, Registry? registry = null)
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
                    $"This file is in format {Version} as released, newer than this development build of Swarf reads (draft {Draft}). Update Swarf to open it.");
            }

            var draft = Int(root, "draft", "the file");
            if (draft != Draft)
            {
                throw new GraphFileException(
                    $"This file was made by a development build of Swarf (format {Version}, draft {draft}); this build reads draft {Draft} only. " +
                    "Open it in the build that made it.");
            }

            Only(root, "the file", "format", "version", "draft", "settings", "nodes", "functions");
            return new Reader(registry ?? Registry.Default).Graph(root);
        }
    }

    /// <summary>One file's reading: the operations it may use, the built-in ones and its own functions.</summary>
    private sealed class Reader(Registry registry)
    {
        private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Operation> _functions = new(StringComparer.Ordinal);

        public Graph Graph(JsonElement root)
        {
            if (root.TryGetProperty("settings", out var settings))
            {
                Settings(settings);
            }

            // The functions' inputs first, so a node anywhere can call any of them and be checked against its inputs.
            var headers = new List<(JsonElement Element, string Where, string Id, string Name, ISchematiqList<FunctionInput> Inputs)>();
            if (root.TryGetProperty("functions", out var fs))
            {
                var n = 0;
                foreach (var f in Array(fs, "\"functions\"", "the file"))
                {
                    n++;
                    var where = $"function {n}";
                    Only(f, where, "id", "name", "inputs", "nodes");
                    var id = String(f, "id", where);
                    if (!id.StartsWith(Function.Prefix, StringComparison.Ordinal))
                    {
                        throw new GraphFileException($"{where}: its id \"{id}\" doesn't start with \"{Function.Prefix}\".");
                    }

                    var inputs = Inputs(f, where);
                    var header = new Function(id, String(f, "name", where), inputs, SchematiqList.Empty<Node>());
                    if (!_functions.TryAdd(id, Functions.AsOperation(header)))
                    {
                        throw new GraphFileException($"{where}: the id \"{id}\" is used by an earlier function too.");
                    }

                    headers.Add((f, where, id, header.Name, inputs));
                }
            }

            var nodes = Nodes(Property(root, "nodes", "the file", JsonValueKind.Array), "node ");
            var functions = headers.Select(h => new Function(h.Id, h.Name, h.Inputs, Nodes(Property(h.Element, "nodes", h.Where, JsonValueKind.Array), $"{h.Where}, node ")));
            return new Graph(nodes) { Functions = functions.ToSchematiqList() };
        }

        /// <summary>
        /// The document's settings (D16): none yet. Each later setting is read here, by name, and anything else is
        /// refused, so a file holding a setting this Swarf doesn't have never opens as if it hadn't.
        /// </summary>
        private static void Settings(JsonElement settings)
        {
            if (settings.ValueKind != JsonValueKind.Object)
            {
                throw new GraphFileException("the file: \"settings\" must be an object.");
            }

            foreach (var setting in settings.EnumerateObject())
            {
                throw new GraphFileException($"settings: unknown setting \"{setting.Name}\".");
            }
        }

        private ISchematiqList<FunctionInput> Inputs(JsonElement f, string where)
        {
            var inputs = new List<FunctionInput>();
            foreach (var input in Property(f, "inputs", where, JsonValueKind.Array).EnumerateArray())
            {
                var name = String(input, "name", where);
                var here = $"{where}, input \"{name}\"";
                Only(input, here, "name", "kind", "unit", "default");
                var kindText = String(input, "kind", here);
                if (!Enum.TryParse<ValueKind>(kindText, ignoreCase: true, out var kind) || kindText != kind.ToString().ToLowerInvariant())
                {
                    throw new GraphFileException($"{here}: unknown kind \"{kindText}\".");
                }

                var dimension = input.TryGetProperty("unit", out _) ? ParseUnit(String(input, "unit", here), here) : (Dimension?)null;
                Value? value = null;
                if (input.TryGetProperty("default", out var d))
                {
                    value = Argument(d, $"{here}, its default", null) is Literal l
                        ? l.Value
                        : throw new GraphFileException($"{here}: a default must be a value written in, not taken from elsewhere.");
                }

                inputs.Add(new FunctionInput(name, kind, dimension, value));
            }

            return inputs.ToSchematiqList();
        }

        private ISchematiqList<Node> Nodes(JsonElement array, string where)
        {
            var nodes = new List<Node>();
            var n = 0;
            foreach (var r in array.EnumerateArray())
            {
                n++;
                var here = $"{where}{n}";
                if (r.ValueKind != JsonValueKind.Object)
                {
                    throw new GraphFileException($"{here}: a node must be an object.");
                }

                Only(r, here, "id", "name", "parameter", "assistant", "operation", "version", "arguments", "blocks");
                var id = String(r, "id", here);
                if (!_ids.Add(id))
                {
                    throw new GraphFileException($"{here}: the id \"{id}\" is used by an earlier node too.");
                }

                var name = r.TryGetProperty("name", out _) ? String(r, "name", here) : null;
                var parameter = false;
                if (r.TryGetProperty("parameter", out var p))
                {
                    // An object, so a customiser's range or label can be added later; nothing is in it yet.
                    if (p.ValueKind != JsonValueKind.Object)
                    {
                        throw new GraphFileException($"{here}: \"parameter\" must be an object, {{}}.");
                    }

                    Only(p, $"{here}, its parameter");
                    parameter = true;
                }

                var byAssistant = r.TryGetProperty("assistant", out _) && Boolean(r, "assistant", here);
                var (operation, version) = OperationOf(r, "operation", here);
                var arguments = Arguments(r, here, operation);
                var blocks = new List<Block>();
                if (r.TryGetProperty("blocks", out var bs))
                {
                    foreach (var b in Array(bs, "\"blocks\"", here))
                    {
                        Only(b, here + ", a block", "name", "nodes");
                        var blockName = String(b, "name", here);
                        var known = Flow.BlocksOf(operation.Id).Contains(blockName) ||
                                    operation.Id == Flow.Switch && blockName.StartsWith(Flow.CasePrefix, StringComparison.Ordinal);
                        if (!known)
                        {
                            throw new GraphFileException($"{here}: {operation.DisplayName} has no block \"{blockName}\".");
                        }

                        if (blocks.Any(x => x.Name == blockName))
                        {
                            throw new GraphFileException($"{here}: the block \"{blockName}\" is there twice.");
                        }

                        blocks.Add(new Block(blockName, Nodes(Property(b, "nodes", here, JsonValueKind.Array), $"{here}, {blockName} node ")));
                    }
                }

                nodes.Add(new Node(new NodeId(id), name, operation.Id, version, arguments)
                {
                    Blocks = blocks.ToSchematiqList(), IsParameter = parameter, ByAssistant = byAssistant,
                });
            }

            return nodes.ToSchematiqList();
        }

        /// <summary>The operation a node or a call names, which this Swarf must have, at the version it has: there are no
        /// conversions between versions until format 4 is released (D16).</summary>
        private (Operation Operation, int Version) OperationOf(JsonElement e, string property, string where)
        {
            var id = String(e, property, where);
            var operation = registry.Find(id) ?? _functions.GetValueOrDefault(id) ?? throw new GraphFileException($"{where}: unknown operation \"{id}\".");
            var version = e.TryGetProperty("version", out _) ? Int(e, "version", where) : 1;
            if (version != operation.Version)
            {
                throw new GraphFileException(
                    $"{where}: {operation.DisplayName} ({id}) is at version {version} in the file, but this Swarf has only version {operation.Version}.");
            }

            return (operation, version);
        }

        private ISchematiqDictionary<string, Argument> Arguments(JsonElement owner, string where, Operation operation)
        {
            var arguments = new List<(string, Argument)>();
            foreach (var a in Property(owner, "arguments", where, JsonValueKind.Object).EnumerateObject())
            {
                var here = $"{where}, argument \"{a.Name}\"";
                var parameter = operation.Parameter(a.Name) ??
                                throw new GraphFileException($"{here}: {operation.DisplayName} has no parameter \"{a.Name}\".");
                arguments.Add((a.Name, Argument(a.Value, here, parameter)));
            }

            return Node.Args([.. arguments]);
        }

        /// <summary>One argument, of the kind its one telling field names, with no other fields.</summary>
        private Argument Argument(JsonElement e, string where, Parameter? parameter)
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
                Only(e, where, "path");
                if (path.ValueKind != JsonValueKind.Object)
                {
                    throw new GraphFileException($"{where}: \"path\" must be an object.");
                }

                Only(path, $"{where}, its path", "root", "steps");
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

                var root = path.TryGetProperty("root", out var r)
                    ? Argument(r, $"{where}, the path's root", null)
                    : throw new GraphFileException($"{where}: a path needs a root.");
                return new PathReference(root, steps.ToSchematiqList());
            }

            if (e.TryGetProperty("loop", out _))
            {
                Only(e, where, "loop");
                return new LoopVariable(new NodeId(String(e, "loop", where)));
            }

            if (e.TryGetProperty("input", out _))
            {
                Only(e, where, "input");
                return new Input(String(e, "input", where));
            }

            if (e.TryGetProperty("node", out _))
            {
                Only(e, where, "node");
                return new NodeReference(new NodeId(String(e, "node", where)));
            }

            if (e.TryGetProperty("call", out _))
            {
                Only(e, where, "call", "version", "arguments");
                var (operation, version) = OperationOf(e, "call", where);
                return new Call(operation.Id, version, Arguments(e, where, operation));
            }

            if (e.TryGetProperty("number", out var number))
            {
                Only(e, where, "number", "unit");
                return new Literal(new NumberValue(Number(number, where), ParseUnit(String(e, "unit", where), where)));
            }

            if (e.TryGetProperty("boolean", out _))
            {
                Only(e, where, "boolean");
                return new Literal(new BooleanValue(Boolean(e, "boolean", where)));
            }

            if (e.TryGetProperty("text", out _))
            {
                Only(e, where, "text");
                return new Literal(new TextValue(String(e, "text", where)));
            }

            if (e.TryGetProperty("choice", out _))
            {
                Only(e, where, "choice");
                var key = String(e, "choice", where);
                if (parameter?.Choices is not null && parameter.Option(key) is null)
                {
                    throw new GraphFileException(
                        $"{where}: \"{key}\" isn't one of {parameter.DisplayName}'s choices ({string.Join(", ", parameter.Choices.Select(o => o.Key))}).");
                }

                return new Literal(new ChoiceValue(key));
            }

            if (e.TryGetProperty("vector", out var vector))
            {
                Only(e, where, "vector", "unit");
                var xyz = vector.ValueKind == JsonValueKind.Array ? vector.EnumerateArray().Select(c => Number(c, where)).ToArray() : [];
                if (xyz.Length != 3 || String(e, "unit", where) != "mm")
                {
                    throw new GraphFileException($"{where}: a vector is three numbers in mm.");
                }

                return new Literal(new VectorValue(xyz[0], xyz[1], xyz[2]));
            }

            var fields = string.Join(", ", e.EnumerateObject().Select(f => $"\"{f.Name}\""));
            throw new GraphFileException($"{where}: not an argument Swarf knows{(fields.Length > 0 ? $" (it has {fields})" : "")}.");
        }
    }

    /// <summary>Refuses any field but these, naming it and where it is: nothing in a file is skipped quietly (D16).</summary>
    private static void Only(JsonElement e, string where, params string[] fields)
    {
        foreach (var p in e.EnumerateObject())
        {
            if (!fields.Contains(p.Name, StringComparer.Ordinal))
            {
                throw new GraphFileException($"{where}: unknown field \"{p.Name}\".");
            }
        }
    }

    private static Dimension ParseUnit(string unit, string where) => unit switch
    {
        "mm" => Dimension.Length,
        "deg" => Dimension.Angle,
        "" => Dimension.None,
        _ => throw new GraphFileException($"{where}: unknown unit \"{unit}\"."),
    };

    private static JsonElement.ArrayEnumerator Array(JsonElement e, string what, string where) =>
        e.ValueKind == JsonValueKind.Array ? e.EnumerateArray() : throw new GraphFileException($"{where}: {what} must be an array.");

    private static JsonElement Property(JsonElement e, string name, string where, JsonValueKind kind) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == kind ? p : throw new GraphFileException($"{where}: \"{name}\" is missing or not {kind.ToString().ToLowerInvariant()}.");

    private static string String(JsonElement e, string name, string where) => Property(e, name, where, JsonValueKind.String).GetString()!;

    private static bool Boolean(JsonElement e, string name, string where) =>
        e.TryGetProperty(name, out var p) && p.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? p.ValueKind == JsonValueKind.True
            : throw new GraphFileException($"{where}: \"{name}\" must be true or false.");

    private static int Int(JsonElement e, string name, string where) =>
        Property(e, name, where, JsonValueKind.Number).TryGetInt32(out var i) ? i : throw new GraphFileException($"{where}: \"{name}\" must be a whole number.");

    private static double Number(JsonElement e, string where) =>
        e.ValueKind == JsonValueKind.Number ? e.GetDouble() : throw new GraphFileException($"{where}: expected a number.");
}
