using System.Runtime.CompilerServices;
using System.Text.Json;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.Core.Files;

public static partial class GraphFile
{
    /// <summary>
    /// How deeply a graph's file nests, and how deeply its blocks do: counted by the walk that writes the file, made
    /// with nothing written (<see cref="Sink"/>), raw parts counted by the depth each is made with. What a save would
    /// write, to the level: a test holds the count to the written JSON's for every kept file and many made ones.
    /// </summary>
    /// <returns>The JSON's depth (the most containers open at once), and the most blocks inside each other, in the graph
    /// or in a function's body (where its call is one more, so a body's count is one more than its own).</returns>
    public static (int Json, int Blocks) Depths(Graph graph, Registry? registry = null)
    {
        var sink = new Sink(null) { Limited = false };
        WriteGraph(sink, graph, registry ?? Registry.Default);
        return (sink.Deepest, sink.DeepestBlocks);
    }

    // The graph nested more deeply than a file holds, or than the evaluator runs blocks, as the refusal that says where;
    // null if it isn't. Counted, nothing written: a node counted once is known by what it is (nodes are immutable), so
    // an edit counts again only the nodes it made and the path to them. Where it is too deep, counted again node by node,
    // to name the innermost.
    /// <summary>
    /// For a graph put in whole (a file opened), not an edit: where it already nests more deeply than Swarf works out or
    /// a file holds, said as what is; null if it doesn't.
    /// </summary>
    public static string? AlreadyTooDeep(Graph graph, Registry? registry = null) => TooDeepIn(graph, registry ?? Registry.Default, already: true)?.Message;

    private static GraphFileException? TooDeepIn(Graph graph, Registry registry, bool already = false)
    {
        try
        {
            WriteGraph(new Sink(null), graph, registry);
            return null;
        }
        catch (TooDeep)
        {
            try
            {
                WriteGraph(new Sink(null) { Remember = false }, graph, registry);
            }
            catch (TooDeep deep)
            {
                return TooDeepToSave(deep, already);
            }

            return new GraphFileException($"This graph's depth was counted two ways that disagree. This is a fault in Swarf; please report it. ({Values.FaultCodes.UnsaveableGraph})");
        }
    }

    // Too deep where a walk was: the nodes it was in, outermost first, and whether it is its blocks or its file.
    private sealed class TooDeep(IReadOnlyList<string> where, bool blocks, int limit) : Exception
    {
        public IReadOnlyList<string> Where { get; } = where;
        public bool Blocks { get; } = blocks;
        public int Limit { get; } = limit;

        public TooDeep In(string place) => new([place, .. Where], Blocks, Limit);
    }

    // Too deep at a level of the walk, before a node is named.
    private sealed class Exceeded(bool blocks, int limit) : Exception
    {
        public bool Blocks { get; } = blocks;
        public int Limit { get; } = limit;
    }

    // What is too deep: of an edit, what it would do; of a graph opened, what it does.
    private static GraphFileException TooDeepToSave(TooDeep deep, bool already = false)
    {
        // The outermost node, and where inside it: never every level between, which would run to pages.
        var where = deep.Where.Count == 1 ? deep.Where[0] : $"{deep.Where[0]}, at {deep.Where[^1]} inside it";
        return new GraphFileException(deep.Blocks
            ? $"{where}: {(already ? "it puts" : "this would put")} blocks (groups, lists, loops, ifs, switches and sketches) more than {deep.Limit} inside each other, and Swarf " +
              $"works them out at most {deep.Limit} deep{(deep.Limit < Evaluator.MaxBlocks ? " in a function's body, as its call is one more" : "")}. " +
              "Take something out of the blocks round it."
            : $"{where}: {(already ? "it is" : "this would be")} nested too deeply for a file to hold: expressions, selectors and blocks inside each other may go {MaxDepth} " +
              "levels into a Swarf file, and this goes further. Work part of a long expression out in a Number node of its own and use that, or take " +
              "something out of a group or a loop.")
        {
            IsLimit = true,
        };
    }

    // What a node counted to, from the level it starts at: how much deeper its file goes, and how many blocks deeper.
    private sealed record Counted(int Json, int Blocks);

    private static readonly ConditionalWeakTable<Node, Counted> Counts = [];

    /// <summary>
    /// Where the file is written: JSON (<see cref="Utf8JsonWriter"/>), or, with none, only counted. Either way the depth
    /// is counted, and too deep is refused, by the same walk: what is written is what was counted.
    /// </summary>
    private sealed class Sink(Utf8JsonWriter? json)
    {
        public bool Counting => json is null;

        /// <summary>Whether the limits hold (a count for its own sake, as the tests make, has none).</summary>
        public bool Limited { get; init; } = true;

        /// <summary>Whether a node counted before is taken as counted (while only counting).</summary>
        public bool Remember { get; init; } = true;

        public int Depth { get; private set; }
        public int Deepest { get; set; }
        public int Blocks { get; set; }
        public int DeepestBlocks { get; set; }

        /// <summary>The most blocks inside each other here: in a function's body, one fewer.</summary>
        public int BlockLimit { get; set; } = Evaluator.MaxBlocks;

        // The shapes selectors remember (draft 41), each once, by what is written of it.
        private readonly Dictionary<string, int> _numbers = new(StringComparer.Ordinal);

        /// <summary>The shapes asked for so far, in the order they were.</summary>
        public List<(Selection.Extent Box, double[] Mean, Selection.PartPlaces.Whole Part)> Shapes { get; } = [];

        /// <summary>A shape's number, from 1: the same for every selector that remembers the same of it.</summary>
        public int Shape(Selection.Extent box, double[] mean, Selection.PartPlaces.Whole part)
        {
            // By all that is written of it, and not by the object: two selectors read from a file, or made at different times, may each have one.
            var key = string.Join("|", part.Marks.Select(m => $"{m.Kind}{(m.Outline ? "+" : "")}{Numbers([.. m.At, m.Size, .. m.Look, .. m.Made])}").Prepend(Numbers([.. box.Centre, .. box.Size, .. mean])));
            if (!_numbers.TryGetValue(key, out var number))
            {
                Shapes.Add((box, mean, part));
                _numbers[key] = number = Shapes.Count;
            }

            return number;
        }

        public int CurrentDepth => json?.CurrentDepth ?? Depth;

        private void Open()
        {
            Depth++;
            Reach(Depth, Blocks);
        }

        /// <summary>That the walk reaches these depths: its file's, and its blocks'.</summary>
        public void Reach(int depth, int blocks)
        {
            if (Limited && depth > MaxDepth)
            {
                throw new Exceeded(false, MaxDepth);
            }

            if (Limited && blocks > BlockLimit)
            {
                throw new Exceeded(true, BlockLimit);
            }

            Deepest = Math.Max(Deepest, depth);
            DeepestBlocks = Math.Max(DeepestBlocks, blocks + (Evaluator.MaxBlocks - BlockLimit));
        }

        /// <summary>Into a node with blocks (a flow node), which the evaluator counts as one level of its blocks.</summary>
        public void IntoBlocks()
        {
            Blocks++;
            Reach(Depth, Blocks);
        }

        public void OutOfBlocks() => Blocks--;

        public void WriteStartObject()
        {
            Open();
            json?.WriteStartObject();
        }

        public void WriteStartObject(string name)
        {
            Open();
            json?.WriteStartObject(name);
        }

        public void WriteStartArray(string name)
        {
            Open();
            json?.WriteStartArray(name);
        }

        public void WriteStartArray()
        {
            Open();
            json?.WriteStartArray();
        }

        public void WriteEndObject()
        {
            Depth--;
            json?.WriteEndObject();
        }

        public void WriteEndArray()
        {
            Depth--;
            json?.WriteEndArray();
        }

        public void WritePropertyName(string name) => json?.WritePropertyName(name);

        public void WriteString(string name, string? value) => json?.WriteString(name, value);

        public void WriteStringValue(string? value) => json?.WriteStringValue(value);

        public void WriteBoolean(string name, bool value) => json?.WriteBoolean(name, value);

        public void WriteNumber(string name, int value) => json?.WriteNumber(name, value);

        public void WriteNumber(string name, long value) => json?.WriteNumber(name, value);

        public void WriteNumber(string name, double value) => json?.WriteNumber(name, value);

        public void WriteNumber(string name, decimal value) => json?.WriteNumber(name, value);

        public void WriteNumberValue(int value) => json?.WriteNumberValue(value);

        public void WriteNumberValue(double value) => json?.WriteNumberValue(value);

        public void WriteNumberValue(decimal value) => json?.WriteNumberValue(value);

        /// <summary>A value written as it is, whose own depth (the containers inside it) is known where it is made; made
        /// only where it is written.</summary>
        public void WriteRawValue(Func<string> text, int depth)
        {
            Reach(Depth + depth, Blocks);
            json?.WriteRawValue(text());
        }
    }
}
