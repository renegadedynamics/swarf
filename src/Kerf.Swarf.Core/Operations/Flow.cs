using System.Globalization;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Control flow (C8): if/else, switch, and for, while and until loops. Each is a node with blocks of nodes; the evaluator
/// runs them (they have no <see cref="Operation.Evaluate"/> of their own), and the C# exporter writes each as the
/// matching C# statement.
/// </summary>
public static class Flow
{
    public const string Category = "Flow";
    public const string If = "flow.if", Switch = "flow.switch", For = "flow.for", While = "flow.while", Until = "flow.until";

    /// <summary>Structures (C8): an object is a block whose named nodes are its properties; a list, a block whose nodes
    /// are its items. Run like flow, as blocks.</summary>
    public const string StructureCategory = "Structure", Object = "value.object", List = "value.list";

    /// <summary>
    /// A group's shape (C8; owner, 18 November 2026): its last node that makes a shape, as an If's result is the last
    /// node of its branch. Decided from the nodes, not their results, so the evaluator, the view and the C# export
    /// agree, and a failed shape is the group's failure rather than an earlier shape shown quietly in its place. A node
    /// makes a shape unless it gives a number, a yes or no, text, a choice, an offset, or a selection; a group or a list
    /// does if a node in it does; a function's call does. Null when none does (a group of inputs).
    /// </summary>
    public static Node? ShapeOf(Node group, Func<string, Operation?> operation)
    {
        var nodes = group.Block(BlocksOf(Object)[0])?.Nodes ?? [];
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            if (MakesShape(nodes[i], operation))
            {
                return nodes[i];
            }
        }

        return null;
    }

    private static bool MakesShape(Node node, Func<string, Operation?> operation) => node.Operation switch
    {
        Object => ShapeOf(node, operation) is not null,
        List => (node.Block(BlocksOf(List)[0])?.Nodes ?? []).Any(n => MakesShape(n, operation)),
        // A call of one of the graph's functions counts (they're made for shapes), so every caller agrees without
        // looking at the graph's functions.
        var id when id.StartsWith(Function.Prefix, StringComparison.Ordinal) => true,
        _ => operation(node.Operation)?.Output is not (ValueKind.Number or ValueKind.Boolean or ValueKind.Text or ValueKind.Choice
            or ValueKind.Vector or ValueKind.Edges or ValueKind.Faces or ValueKind.Error or ValueKind.Object),
    };

    /// <summary>A sketch (C20; docs/sketch-nodes.md): one block of its geometry, constraints and dimensions, and any
    /// numbers they use. Run like a structure: its numbers, then the solve.</summary>
    public const string ConstrainedSketch = "sketch.constrained";

    /// <summary>Whether an operation is run as blocks by the evaluator, and written as statements by the exporter.</summary>
    public static bool HasBlocks(Operation operation) => operation.Category is Category or StructureCategory || operation.Id == ConstrainedSketch;

    /// <summary>Whether a node's block keeps names of its own (C7, scoped names): an object's properties, a sketch's
    /// dimensions.</summary>
    public static bool ScopesNames(string operation) => operation is Object or ConstrainedSketch;

    /// <summary>A switch's case blocks are named "case " and the value; the rest go to "default".</summary>
    public const string CasePrefix = "case ", Default = "default";

    /// <summary>The result of every node in a branch not taken.</summary>
    public static ErrorValue NotTaken { get; } = new("swarf.not-taken", "Not taken: the other branch was.");

    /// <summary>The blocks a flow node always has, in order (a switch adds a block per case).</summary>
    public static IReadOnlyList<string> BlocksOf(string operation) => operation switch
    {
        If => ["then", "else"],
        Switch => [Default],
        For => ["body"],
        While => ["condition", "body"],
        Until => ["body", "condition"],
        Object => ["nodes"],
        ConstrainedSketch => [Sketching.SketchNodes.Nodes],
        List => ["items"],
        _ => [],
    };

    /// <summary>How a value names its case: a number as Swarf writes it, text and choices as they are.</summary>
    public static string CaseKey(Value value) => value switch
    {
        NumberValue n => NumberValue.Format(n.Number),
        TextValue t => t.Text,
        ChoiceValue c => c.Choice,
        BooleanValue b => b.Boolean ? "true" : "false",
        _ => value.Summary,
    };

    public static IEnumerable<Operation> All()
    {
        yield return Op(If, "If", "split", "Runs its \"then\" nodes if the condition is true, else its \"else\" nodes; its result is the last node of the branch taken (an empty branch passes the node above through).",
                        new Parameter("condition", "Condition", ValueKind.Boolean)
                        {
                            Default = new BooleanValue(true), Condition = true,
                            Documentation = "True runs the \"then\" nodes, false the \"else\" nodes: yes, no, or an expression such as width > 30 and holes < 5.",
                        });
        yield return Op(Switch, "Switch", "list-tree", "Runs the nodes of the case matching the value, or of \"default\"; its result is the last node of the case run.",
                        new Parameter("value", "Value", ValueKind.Any)
                        {
                            Documentation = "The value matched against each case's; when none matches, \"default\" runs.",
                        });
        yield return Op(For, "Repeat", "repeat", "Runs its nodes a number of times, each pass working on the last pass's result (C8). Its variable counts the passes from 0.",
                        new Parameter("count", "Count", ValueKind.Number)
                        {
                            Dimension = Dimension.None, Default = new NumberValue(3, Dimension.None), Minimum = 0,
                            Documentation = "How many times the nodes run; 0 runs them not at all.",
                        });
        yield return Op(While, "While", "refresh-cw", "Tests its condition nodes on the running result, and runs its nodes while it is true, up to a limit of passes.",
                        Limit());
        yield return Op(Until, "Until", "refresh-ccw", "Runs its nodes on the running result, then tests its condition nodes, and stops when it is true, up to a limit of passes.",
                        Limit());
        // Shown as a Group (owner, 17 November 2026, C8): the id stays value.object, so files from 0.1 open.
        yield return Structure(Object, "Group", "braces",
            "A block of nodes, the named ones used elsewhere with a dot: bracket.width. Its shape is its last node that makes one, " +
            "so a part built in a group is used by the group's name, or as the node above the next. Groups nest as deep as you like.",
            ValueKind.Object);
        yield return Structure(List, "List", "list",
            "A block of nodes, each an item, used elsewhere by position from 0: holes[4]. A loop can push onto a list as its running result.",
            ValueKind.List);
    }

    private static Operation Structure(string id, string name, string icon, string documentation, ValueKind output, params Parameter[] parameters) => new()
    {
        Id = id, DisplayName = name, Category = StructureCategory, Icon = icon, NameStem = name.ToLowerInvariant(), Documentation = documentation,
        Parameters = parameters,
        Output = output,
        Evaluate = _ => throw new InvalidOperationException($"{name} is run by the evaluator, as a block."),
        Export = _ => throw new InvalidOperationException($"{name} is exported as statements, not an expression."),
    };

    private static Parameter Limit() =>
        new("limit", "Limit", ValueKind.Number)
        {
            Dimension = Dimension.None, Default = new NumberValue(1000, Dimension.None), Minimum = 1,
            Documentation = "The most passes it makes. Reaching it is an error, so a loop that would never end says so.",
        };

    private static Operation Op(string id, string name, string icon, string documentation, Parameter parameter) => new()
    {
        Id = id, DisplayName = name, Category = Category, Icon = icon, NameStem = name.ToLowerInvariant(), Documentation = documentation,
        Parameters = [parameter],
        Output = ValueKind.Any,
        Evaluate = _ => throw new InvalidOperationException($"{name} is run by the evaluator, as a block."),
        Export = _ => throw new InvalidOperationException($"{name} is exported as a C# statement, not an expression."),
    };
}

/// <summary>The graph's own functions (C8) as operations, so the toolbox, the inspector and the evaluator treat a call
/// like any other node. The evaluator runs the body; the exporter writes a method.</summary>
public static class Functions
{
    public const string Category = "Functions";

    public static Operation AsOperation(Function function) => new()
    {
        Id = function.Id, DisplayName = function.Name, Category = Category, Icon = "square-function",
        NameStem = Stem(function.Name),
        Documentation = $"The graph's function \"{function.Name}\".",
        // The first input takes the node above, as a built-in's solid does, so a call fits into a chain.
        Parameters = [.. function.Inputs.Select((i, n) => new Parameter(i.Name, i.Name, i.Kind) { Dimension = i.Dimension, Default = i.Default, TakesAbove = n == 0 })],
        Output = ValueKind.Any,
        Evaluate = _ => throw new InvalidOperationException($"{function.Name} is run by the evaluator."),
        Export = _ => throw new InvalidOperationException($"{function.Name} is exported as a C# method."),
    };

    private static string Stem(string name)
    {
        var letters = new string([.. name.Where(char.IsLetterOrDigit)]).ToLower(CultureInfo.InvariantCulture);
        return letters.Length == 0 || char.IsDigit(letters[0]) ? "result" : letters;
    }
}
