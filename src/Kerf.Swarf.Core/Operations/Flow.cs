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
    public const string If = "flow.if", Switch = "flow.switch", Repeat = "flow.repeat", While = "flow.while", Until = "flow.until";

    /// <summary>
    /// The parameter an if, a switch and the loops have (D3 of docs/format-4.md): what the node works on. It is what an
    /// empty branch gives and what a loop's first pass starts with; inside the node's blocks, a reference to the node
    /// itself means it (in a loop, the running result, which starts as it). Groups and lists have none: their nodes
    /// refer to the nodes outside directly.
    /// </summary>
    public const string From = "from";

    /// <summary>Whether a node's blocks work on something it is given: an if, a switch or a loop, which take
    /// <see cref="From"/>.</summary>
    public static bool TakesFrom(string operation) => operation is If or Switch or Repeat or While or Until;

    /// <summary>Structures (C8): a group is a block of nodes, the named ones used by name; a list, a block whose nodes
    /// are its items. Run like flow, as blocks.</summary>
    public const string StructureCategory = "Structure", Group = "value.group", List = "value.list";

    /// <summary>
    /// A group's shape (C8; owner, 18 November 2026): its last node that makes a shape, as an If's result is the last
    /// node of its branch. Decided from the nodes, not their results, so the evaluator, the view and the C# export
    /// agree, and a failed shape is the group's failure rather than an earlier shape shown quietly in its place. A node
    /// makes a shape unless it gives a number, a yes or no, text, a choice, a vector, or a selection; a group or a list
    /// does if a node in it does; a function's call does. Null when none does (a group of inputs).
    /// </summary>
    public static Node? ShapeOf(Node group, Func<string, Operation?> operation) => ShapeOf(group, operation, _ => false);

    /// <summary>A group's shape, as <see cref="ShapeOf(Node, Func{string, Operation?})"/>, passing over the nodes that
    /// are off (D2, "Suppress"), as a delete would take them away.</summary>
    public static Node? ShapeOf(Node group, Func<string, Operation?> operation, Func<NodeId, bool> off)
    {
        var nodes = group.Block(BlocksOf(Group)[0])?.Nodes ?? [];
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            if (MakesShape(nodes[i], operation) && !off(nodes[i].Id))
            {
                return nodes[i];
            }
        }

        return null;
    }

    private static bool MakesShape(Node node, Func<string, Operation?> operation) => node.Operation switch
    {
        Group => ShapeOf(node, operation) is not null,
        List => (node.Block(BlocksOf(List)[0])?.Nodes ?? []).Any(n => MakesShape(n, operation)),
        // A call of one of the graph's functions counts (they're made for shapes), so every caller agrees without
        // looking at the graph's functions.
        var id when id.StartsWith(Function.Prefix, StringComparison.Ordinal) => true,
        // What it makes, as its operation states it (Operation.Makes): a Move or a Join makes a shape whatever it is given.
        _ => operation(node.Operation)?.Makes.Any(kind => kind is not (ValueKind.Number or ValueKind.Boolean or ValueKind.Text or ValueKind.Choice
            or ValueKind.Vector or ValueKind.Edges or ValueKind.Faces or ValueKind.Error or ValueKind.Group or ValueKind.Plane or ValueKind.Axis or ValueKind.Picture or ValueKind.JointFrame or ValueKind.Joint)) ?? true,
    };

    /// <summary>A sketch (C20; docs/sketch-nodes.md): one block of its geometry, constraints and dimensions, and any
    /// numbers they use. Run like a structure: its numbers, then the solve.</summary>
    public const string Sketch = "sketch.drawn";

    /// <summary>An assembly (step 16 of docs/kerf-features.md): one block of its Parts, and any numbers they use. A
    /// <see cref="Part"/> goes nowhere else.</summary>
    public const string Assembly = "asm.assembly", Part = "asm.part";

    /// <summary>A frame taken from a part, for a joint to hold it by (step 17): in an assembly with its part, and nowhere else.</summary>
    public const string JointFrame = "asm.frame";

    /// <summary>A joint between two parts, by a frame on each: in their assembly, and nowhere else.</summary>
    public const string Joint = "asm.joint";

    /// <summary>Whether an operation is run as blocks by the evaluator, and written as statements by the exporter.</summary>
    public static bool HasBlocks(Operation operation) => operation.Category is Category or StructureCategory || operation.Id is Sketch or Assembly;

    /// <summary>Whether a node's block keeps names of its own (C7, scoped names): a group's named nodes, a sketch's
    /// dimensions, an assembly's parts.</summary>
    public static bool ScopesNames(string operation) => operation is Group or Sketch or Assembly;

    /// <summary>
    /// Why a node of an operation can't go in a block of <paramref name="owner"/>'s (null for the graph itself, or a function's
    /// body), as an assembly has it, or null where it can: an assembly holds Parts, their Joint frames, Joints and Numbers and nothing else, and
    /// the first three go only in an assembly. The one rule, which the file check, every move and paste, and the palette ask.
    /// </summary>
    public static string? Misplaced(Operation operation, string? owner) =>
        operation.Id is Part or JointFrame or Joint ? owner == Assembly ? null : $"{operation.DisplayName} ({operation.Id}) goes only in an assembly"
        : owner != Assembly || operation.Id == "value.number" ? null
        : operation.Id == Assembly ? "an assembly isn't made inside another: put it before this one, and give it to a part"
        : $"an assembly holds only parts, their joints and frames, and numbers: put the {operation.DisplayName} ({operation.Id}) before the assembly, and give its result to a part";

    /// <summary>A switch's case blocks are named "case " and the value; the rest go to "default".</summary>
    public const string CasePrefix = "case ", Default = "default";

    /// <summary>The result of every node in a branch not taken.</summary>
    public static ErrorValue NotTaken { get; } = new("swarf.not-taken", "Not taken: the other branch was.");

    /// <summary>The blocks a flow node always has, in order (a switch adds a block per case).</summary>
    public static IReadOnlyList<string> BlocksOf(string operation) => operation switch
    {
        If => ["then", "else"],
        Switch => [Default],
        Repeat => ["body"],
        While => ["condition", "body"],
        Until => ["body", "condition"],
        Group => ["nodes"],
        Sketch => [Sketching.SketchNodes.Nodes],
        Assembly => ["nodes"],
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
        yield return Op(If, "If", "split", "Runs its \"then\" nodes if the condition is true, else its \"else\" nodes; its result is the last node of the branch taken (an empty branch gives what the if is given, its From).",
                        new Parameter("condition", "Condition", ValueKind.Boolean)
                        {
                            Default = new BooleanValue(true), Condition = true,
                            Documentation = "True runs the \"then\" nodes, false the \"else\" nodes: yes, no, or an expression such as width > 30 and holes < 5.",
                        });
        yield return Op(Switch, "Switch", "list-tree", "Runs the nodes of the case matching the value, or of \"default\"; its result is the last node of the case run (an empty case gives what the switch is given, its From).",
                        new Parameter("value", "Value", ValueKind.Any)
                        {
                            RefusesAssemblies = true,
                            Documentation = "The value matched against each case's; when none matches, \"default\" runs.",
                        });
        // A loop's passes chain, each on the last's result (C8).
        yield return Op(Repeat, "Repeat", "repeat", "Runs its nodes a number of times, the first pass working on what the loop is given, its From, and each later pass on the last pass's result. Its variable counts the passes from 0.",
                        new Parameter("count", "Count", ValueKind.Number)
                        {
                            Dimension = Dimension.None, Default = new NumberValue(3, Dimension.None), Minimum = 0,
                            Documentation = "How many times the nodes run; 0 runs them not at all.",
                        });
        yield return Op(While, "While", "refresh-cw", "Tests its condition nodes on the running result, and runs its nodes while it is true, up to a limit of passes.",
                        Limit());
        yield return Op(Until, "Until", "refresh-ccw", "Runs its nodes on the running result, then tests its condition nodes, and stops when it is true, up to a limit of passes.",
                        Limit());
        yield return Structure(Group, "Group", "braces",
            "A block of nodes, the named ones used elsewhere with a dot: bracket.width. Its shape is its last node that makes one, " +
            "so a part built in a group is used by the group's name, as any node's result is. Groups nest as deep as you like.",
            ValueKind.Group);
        yield return Structure(List, "List", "list",
            "A block of nodes, each an item, used elsewhere by position from 0: holes[4]. A loop can push onto a list as its running result.",
            ValueKind.List);
    }

    private static Operation Structure(string id, string name, string icon, string documentation, ValueKind output, params Parameter[] parameters) => new()
    {
        Id = id, DisplayName = name, Category = StructureCategory, Icon = icon, NameStem = name.ToLowerInvariant(), Documentation = documentation,
        Parameters = parameters,
        Output = output,
        // A group or a list works on nothing it is given: its nodes refer to the nodes outside directly (D3).
        Chain = Chain.None,
        Evaluate = _ => throw new InvalidOperationException($"{name} is run by the evaluator, as a block."),
        Export = _ => throw new InvalidOperationException($"{name} is exported as statements, not an expression."),
    };

    private static Parameter Limit() =>
        new("limit", "Limit", ValueKind.Number)
        {
            Dimension = Dimension.None, Default = new NumberValue(1000, Dimension.None), Minimum = 1,
            Documentation = "The most passes it makes. Reaching it is an error, so a loop that would never end says so.",
        };

    // What the node works on (D3). Any value, an error too: a branch that doesn't use it runs all the same and one that
    // does says it didn't run, which is how "is error" lets an if try something else. It is the node's lead, so a new
    // one is given the node before it. It comes after the node's own parameter, which the evaluator reads first.
    private static Parameter FromParameter(string id) => new(From, "From", ValueKind.Any)
    {
        Optional = true, AcceptsErrors = true,
        Documentation = id is If or Switch
            ? "What it works on: an empty branch gives this, and inside its branches a reference to this node means it."
            : "What the first pass works on; each later pass works on the result of the pass before. Inside the loop, a reference to this node means that running result.",
    };

    private static Operation Op(string id, string name, string icon, string documentation, Parameter parameter) => new()
    {
        Id = id, DisplayName = name, Category = Category, Icon = icon, NameStem = name.ToLowerInvariant(), Documentation = documentation,
        Parameters = [parameter, FromParameter(id)],
        Output = ValueKind.Any,
        // From is what it works on and what its result carries on (D1, D3): a step added above it takes From's place.
        Chain = Chain.Leads(From, carriesOn: From),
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
        Parameters = [.. function.Inputs.Select(i => new Parameter(i.Name, i.Name, i.Kind) { Dimension = i.Dimension, Default = i.DefaultValue })],
        Output = ValueKind.Any,
        // The first input is the lead, as a built-in's solid is: a new call is given the node before it, and fits into a
        // chain. Where it is a shape, the call carries it on (D1); a number or a vector is a value, never carried on.
        Chain = function.Inputs.Count == 0 ? Chain.None
            : Chain.Leads(function.Inputs[0].Name, carriesOn: Chain.IsShape(function.Inputs[0].Kind) ? function.Inputs[0].Name : null),
        Evaluate = _ => throw new InvalidOperationException($"{function.Name} is run by the evaluator."),
        Export = _ => throw new InvalidOperationException($"{function.Name} is exported as a C# method."),
    };

    private static string Stem(string name)
    {
        var letters = new string([.. name.Where(char.IsLetterOrDigit)]).ToLower(CultureInfo.InvariantCulture);
        return letters.Length == 0 || char.IsDigit(letters[0]) ? "result" : letters;
    }
}
