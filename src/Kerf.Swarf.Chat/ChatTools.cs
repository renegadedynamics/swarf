using System.Text.Json;
using System.Text.Json.Nodes;
using Anthropic.Models.Beta.Messages;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Chat;

/// <summary>What a tool gave: its text, a picture if it drew one, and whether it failed.</summary>
public sealed record ToolOutcome(string Text, byte[]? Picture = null, bool IsError = false)
{
    /// <summary>Its words, a length no one wrote in the document's unit read in millimetres (<see cref="InWords.Shown"/>).</summary>
    public string Text { get; init; } = InWords.Shown(Text);
}

/// <summary>
/// The assistant tools (C21) as Claude's tools in the panel, on the graph open in Swarf: the same tools MCP serves, with
/// no file to give, as the panel always works on the open graph.
/// </summary>
public static class ChatTools
{
    private sealed record Spec(string Name, string Description, (string Name, string Type, string Description, bool Required)[] Parameters);

    private static readonly Spec[] Specs =
    [
        new("show", "The whole graph: every node with its place, name, operation and result, then the functions, then the errors and warnings.", []),
        new("operations", "The operations there are, by category, with each parameter's kind, unit, default and choices. Give words to search.",
            [("words", "string", "Words to search for in names, ids and categories; leave out for all.", false)]),
        new("describe", "One node in full: its parameters and what each is given, its result in detail, and the nodes it can refer to.",
            [("node", "string", "The node: its name, or its place (3, 6.body.2, hole:1).", true)]),
        new("how_sure", McpTools.HowSureWords, [("node", "string", "The node: its name, or its place.", true)]),
        new("check", "Every error and warning, with each node's place, each failure once at its root with what waits on it, and the graph's result.", []),
        new("print_check", McpTools.PrintCheckWords,
            [("face", "string", "The face of the model (its end, as the view shows it) to put on the bed first (an edit), by number from 0, or as-drawn; leave out to keep it.", false),
             ("turn_exports", "string", "yes or no: whether STL, 3MF, glTF, STEP and BREP exports turn the part the way up it prints; leave out to keep it.", false)]),
        new("fit_check", McpTools.FitCheckWords,
            [("bodies", "string", "The bodies to check, by name or number from 1, comma between: two or more, the pairs among them; one, it with every other. Leave out for every pair.", false),
             ("gap", "string", "The least gap for this check only, such as 0.3 mm; leave out for the maker's (0.2 mm to start).", false)]),
        new("add", "Adds a node: an operation (an id such as part.box, a name such as Box, or a function's name) with arguments as text. After a node, into a block (6.body) or a function's body (hole:), or at the end. A parameter you leave out is filled in: the lead with the nearest node above that gives what it takes (a Number is stepped over, and so is a selector node, except by a node that takes a selection: a Fillet added after an Edges node takes that node as its edges); a Join, Cut or Intersect takes that as its tool, and as its target the nearest solid above the tool that the tool wasn't made from. A node that carries a shape on (a Fillet, a Move, a Cut, an Extrude that joins) takes that shape's place for every node below it in its block: the reply lists each input that now uses the new node, so set back any you meant to keep. It also says when nothing uses the new node, when it leaves an earlier step with nothing using it (a Fillet of an earlier solid passes over every step since: \"Nothing uses drilled now: rounded works on plate, the step before it\"), and when it changes what an if, a loop, a group, a list or a function gives.",
            [("operation", "string", "The operation: an id (part.box), a name (Box) or a function's name.", true),
             ("arguments", "object", "Arguments by parameter name, as text: {\"length\": \"40 mm\", \"edges\": \"edges(@plate: .GroupBy(Axis.Z).Last())\"}.", false),
             ("after", "string", "Add it after this node (name or place).", false),
             ("into", "string", "Add it at the end of this block (6.body) or function body (hole:).", false),
             ("name", "string", "A name for the node, for other nodes to refer to.", false)]),
        new("set", "Sets some of a node's arguments, as text; \"default\" takes the parameter's default. A selector given another shape or other steps is another selector: the reply says what it selects, and it remembers that. One set again as it is printed is the selector it was, and keeps what it remembers: to accept a selection that has changed, use `remember`.",
            [("node", "string", "The node: its name, or its place.", true), ("arguments", "object", "Arguments by parameter name, as text.", true)]),
        new("remember", "Remembers anew what a node's selector selects now: the one way to accept a selection that has changed (swarf.selection-changed), once you have looked and it is right. Use it at the node that says swarf.selection-changed or swarf.selection-cases-full: a node that says swarf.made-from-changed-selection or swarf.made-from-unchecked-selection is made from that one, and is cleared by remembering there, never by remembering its own selectors. Inside a loop or a function each pass and call remembers its own: name the case (a call or a loop by name, every pass or call through it; \"defaults\"; or a way as check prints it), or give a call's or a loop's own node to remember every instance under it; that also clears swarf.selection-not-checked, the note on what was remembered as a call or pass was made. The reply says what changed: \"remembered anew: 5 edges where it remembered 4\". Setting a selector again as printed never does this.",
            [("node", "string", "The node: its name, or its place.", true),
             ("parameter", "string", "The input whose selector to remember (edges, openings, plane); leave out for every selector the node holds.", false),
             ("case", "string", "Inside a loop or a function, which pass or call: a call or a loop by name (every instance through it), \"defaults\", or a way as check prints it.", false)]),
        new("name", "Names a node, or clears its name.",
            [("node", "string", "The node: its name, or its place.", true), ("name", "string", "The new name; leave out to clear it.", false)]),
        new("delete", "Deletes a node, with its blocks. A node that used it is handed what it worked on (its base: a deleted Fillet's solid, a deleted Cut's target), where it has one and the kind fits; every other input that used it is left missing and says what it needs. The reply lists every input changed and every input left missing, what an if, a loop, a group, a list or a function now gives if that changed, and what nothing uses any more. Nothing is asked.", [("node", "string", "The node: its name, or its place. Several in one block: their names or places, separated by commas.", true)]),
        new("duplicate", "Duplicates a node, with its blocks: a copy directly below it, with new ids. References inside the copy point inside the copy (a loop's body to its own loop and variable, a sketch's constraints to its own geometry); references to nodes outside are kept. A named node's copy takes the next free number (holes2). Nothing uses the copy until you set an input to it.", [("node", "string", "The node: its name, or its place. Several in one block: their names or places, separated by commas.", true)]),
        new("move", "Moves a node up or down in its block, in (into the block shown above it) or out (after its block's owner). It never changes an input: what the node uses comes up with it, what uses it goes down with it, and the reply says \"No input changed\" and lists what moved with it. A move that would leave a node using something it can't see is refused, saying why. A move that changes what a block gives (an if's branch, a loop's body or a function: its last node; a list's items; a group's shape) says so. To change what a node uses, set its input.",
            [("node", "string", "The node: its name, or its place. Several in one block: their names or places, separated by commas.", true), ("how", "string", "up, down, in or out.", true)]),
        new("settings", "The document's settings: its length unit, and what STL, 3MF and glTF exports of it are made to, a tolerance (how far a facet may stand off the true surface, a length, reported in the document's unit; 0.01 mm to start, 0.05 mm for a large model) and an angle between facets along a curve (15° to start). Give a tolerance or an angle to change them: an edit the maker can undo. Every export, the maker's or yours, is made to these.",
            [("tolerance", "string", "A tolerance, a length with its unit (0.01 mm); leave out to keep it.", false), ("angle", "string", "An angle (15°); leave out to keep it.", false)]),
        new("table", "One of the document's tables: screws by default (M3, #8-32: clearance, tap, counterbore, counterbore-depth, countersink, countersink-angle), threads (M5, M5x0.5, 1/4-20: major, pitch), inserts (M3: diameter, depth, wall) or nuts (M3: flats, thickness, thin, clearance); every row it holds, each figure with its unit and where it comes from, and the sizes Swarf's table has that it hasn't. A Hole (and a Thread) reads its size from the document's row only; giving it a size copies Swarf's row in. Give a size and figures to set the document's row: an existing row changed (every hole of that size follows), Swarf's copied in and changed, or a new size with every figure and its source.",
            [("size", "string", "A size, the row's key (M3, 1/4-20); leave out to list the table.", false),
             ("figures", "object", "Figures by column, each with its unit: {\"clearance\": \"3.5 mm\"}.", false),
             ("source", "string", "Where the figures come from, for a new size or to say so anew.", false),
             ("mine", "string", "keep: keep the document's row of the size as the maker's own, offered to later documents in place of Swarf's; forget: forget one of the maker's own (documents that hold it keep it).", false),
             ("table", "string", "Which table: screws (the default), threads, inserts or nuts.", false)]),
        new("parameter", "Makes a top-level Number or Choice node one of the graph's parameters, or not.",
            [("node", "string", "The node.", true), ("on", "boolean", "true to make it a parameter, false to stop.", true)]),
        new("suppress", "Suppresses a node (on true), or switches it back on (on false): the model is worked out without it, as a delete would leave it, and every value it has is kept. What used it is handed what it worked on (a fillet's solid, a cut's target); what a delete would leave with nothing (what uses a suppressed box or sketch) is off with it. Only a whole step of the model can be, never a sketch's own lines.",
            [("node", "string", "The node. Several in one block: their names or places, separated by commas.", true), ("on", "boolean", "true to suppress it, false to switch it back on.", true)]),
        new("edit_in_place", "Answers swarf.part-again, a List's item that works on an earlier item's part, so the model has the part twice: the item takes the part's place and name in the List, which then holds it once, as changed; the part as first given moves out just before the List. One step.",
            [("node", "string", "The item warned of.", true)]),
        new("keep_as_copy", "Answers swarf.part-again the other way: the item is meant to stand beside the part it works on, so it is kept as a copy (on true) and not warned of; on false stops keeping it so. Changes nothing the model makes.",
            [("node", "string", "The item warned of.", true), ("on", "boolean", "true to keep it as a copy, false to stop.", true)]),
        new("add_case", "Adds a case to a switch node, before its default.",
            [("node", "string", "The switch node.", true), ("key", "string", "The case's value.", true)]),
        new("new_function", "Makes a function with inputs written name:kind=default (kinds: solid, sketch, length, angle, number, vector, yes-or-no, text, list, group, surface). Add its nodes with into \"name:\".",
            [("name", "string", "The function's name.", true), ("inputs", "array", "Its inputs, as [\"shape:solid\", \"radius:length=3\"].", false)]),
        new("picture", "A picture of a node's result, or of the graph's result: look at it to check your work. A selector node shows its faces marked.",
            [("node", "string", "The node (name or place); leave out for the graph's result.", false), ("view", "string", "iso, top, front or right.", false)]),
        new("selection", "What the maker has selected and picked in Swarf's view, with selectors that pick exactly those faces or edges.", []),
        new("sketch", "A sketch in full: its state (fully constrained, or what's free, or what conflicts), every entity where the solve put it, every constraint and dimension with its id, the numbers in it and its drawing. Check this after building a sketch: it's done when fully constrained.",
            [("node", "string", "The sketch node: its name, or its place.", true)]),
        new("sketch_add", "Adds lines to a sketch's drawing, one entity, constraint or dimension a line (line top (0, 8) (50, 8); coincident top.end right.end; horizontal top; length top = 50 mm). Checked before they're kept.",
            [("node", "string", "The sketch node.", true), ("lines", "string", "The lines to add, one a line.", true)]),
        new("sketch_remove", "Removes an entity (with the constraints and dimensions that refer to it), or one constraint or dimension, from a sketch, by its id (`sketch` lists them). What used anything removed (a path from outside, outline.top.length) is left missing, saying it was deleted, and the reply lists it: set it to something else.",
            [("node", "string", "The sketch node.", true), ("id", "string", "The entity's, constraint's or dimension's id.", true)]),
        new("sketch_dimension", "Adds a named dimension, one of the sketch's sizes: what it measures, its name, and its value (40 mm, 30°, or a number it can see, @inputs.width). Other dimensions use it by name; nodes after the sketch reach it as sketch.name.",
            [("node", "string", "The sketch node.", true),
             ("dimension", "string", "What it measures, without a value: length bottom, distance a.end b.start, radius hole, angle a b.", true),
             ("name", "string", "The dimension's name, such as width.", true),
             ("value", "string", "Its value, as text: 40 mm, 30°, @inputs.width.", true)]),
    ];

    /// <summary>The tools' definitions for the API.</summary>
    public static IReadOnlyList<BetaTool> Definitions { get; } = [.. Specs.Select(Definition)];

    private static BetaTool Definition(Spec spec)
    {
        var properties = new Dictionary<string, JsonElement>();
        foreach (var (name, type, description, _) in spec.Parameters)
        {
            var schema = new JsonObject { ["type"] = type, ["description"] = description };
            switch (type)
            {
                case "object":
                    schema["additionalProperties"] = new JsonObject { ["type"] = "string" };
                    break;
                case "array":
                    schema["items"] = new JsonObject { ["type"] = "string" };
                    break;
            }

            properties[name] = JsonSerializer.SerializeToElement(schema, ChatJson.Default.JsonObject);
        }

        return new BetaTool
        {
            Name = spec.Name,
            Description = spec.Description,
            InputSchema = new() { Properties = properties, Required = [.. spec.Parameters.Where(p => p.Required).Select(p => p.Name)] },
        };
    }

    /// <summary>Runs one of Claude's tool calls on the open graph. A mistake comes back as a failed outcome in the tools'
    /// own words, for Claude to read and correct; so does Swarf failing, saying what failed.</summary>
    public static async Task<ToolOutcome> Run(IWorkspace workspace, string name, IReadOnlyDictionary<string, JsonElement> input, CancellationToken cancellationToken)
    {
        // What the store did unasked while the call ran (sketches given their snapshot, D11) is added to the reply.
        ToolOutcome? outcome = null;
        var text = await AssistantTools.Noting(workspace, async () => (outcome = await Running(workspace, name, input, cancellationToken).ConfigureAwait(false)).Text)
            .ConfigureAwait(false);
        return ReferenceEquals(text, outcome!.Text) ? outcome : outcome with { Text = text };
    }

    private static async Task<ToolOutcome> Running(IWorkspace workspace, string name, IReadOnlyDictionary<string, JsonElement> input, CancellationToken cancellationToken)
    {
        var tools = new AssistantTools(workspace);
        string? Text(string key) => input.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        string Need(string key) => Text(key) ?? throw new AssistException($"{name} needs {key}.");
        Dictionary<string, string>? Pairs(string key) => input.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.Object
            ? v.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText())
            : null;
        try
        {
            return name switch
            {
                "show" => new(await tools.Show(cancellationToken).ConfigureAwait(false)),
                "operations" => new(tools.Operations(Text("words"))),
                "describe" => new(await tools.Describe(Need("node"), cancellationToken).ConfigureAwait(false)),
                "check" => new(await tools.Check(cancellationToken).ConfigureAwait(false)),
                "print_check" => new(await tools.PrintCheck(Text("face"), Text("turn_exports"), cancellationToken).ConfigureAwait(false)),
                "how_sure" => new(await tools.HowSure(Need("node"), cancellationToken).ConfigureAwait(false)),
                "fit_check" => new(await tools.FitCheck(Text("bodies"), Text("gap"), cancellationToken).ConfigureAwait(false)),
                "add" => new(await tools.Add(Need("operation"), Pairs("arguments"), Text("after"), Text("into"), Text("name"), cancellationToken).ConfigureAwait(false)),
                "set" => new(await tools.Set(Need("node"), Pairs("arguments") ?? throw new AssistException("set needs arguments."), cancellationToken).ConfigureAwait(false)),
                "remember" => new(await tools.Remember(Need("node"), Text("parameter"), cancellationToken, Text("case")).ConfigureAwait(false)),
                "name" => new(await tools.Name(Need("node"), Text("name"), cancellationToken).ConfigureAwait(false)),
                "delete" => new(await tools.Delete(Need("node"), cancellationToken).ConfigureAwait(false)),
                "duplicate" => new(await tools.Duplicate(Need("node"), cancellationToken).ConfigureAwait(false)),
                "move" => new(await tools.Move(Need("node"), Need("how"), cancellationToken).ConfigureAwait(false)),
                "parameter" => new(await tools.MakeParameter(Need("node"), input.TryGetValue("on", out var on) && on.ValueKind == JsonValueKind.True, cancellationToken).ConfigureAwait(false)),
                "suppress" => new(await tools.Suppress(Need("node"), input.TryGetValue("on", out var off) && off.ValueKind == JsonValueKind.True, cancellationToken).ConfigureAwait(false)),
                "edit_in_place" => new(await tools.EditInPlace(Need("node"), cancellationToken).ConfigureAwait(false)),
                "keep_as_copy" => new(await tools.KeepAsCopy(Need("node"), input.TryGetValue("on", out var copy) && copy.ValueKind == JsonValueKind.True, cancellationToken).ConfigureAwait(false)),
                "settings" => new(tools.Settings(Text("tolerance"), Text("angle"))),
                "table" => new(tools.Table(Text("size"), Pairs("figures"), Text("source"), Text("mine"), Text("table"))),
                "add_case" => new(await tools.AddCase(Need("node"), Need("key"), cancellationToken).ConfigureAwait(false)),
                "new_function" => new(tools.NewFunction(Need("name"), input.TryGetValue("inputs", out var i) && i.ValueKind == JsonValueKind.Array ? [.. i.EnumerateArray().Select(x => x.GetString() ?? "")] : [])),
                "picture" => await Picture(tools, Text("node"), Text("view") ?? "iso", cancellationToken).ConfigureAwait(false),
                "selection" => new(McpTools.SelectionText(workspace)),
                "sketch" => new(await tools.Sketch(Need("node"), cancellationToken).ConfigureAwait(false)),
                "sketch_add" => new(await tools.SketchAdd(Need("node"), Need("lines"), cancellationToken).ConfigureAwait(false)),
                "sketch_remove" => new(await tools.SketchRemove(Need("node"), Need("id"), cancellationToken).ConfigureAwait(false)),
                "sketch_dimension" => new(await tools.SketchDimension(Need("node"), Need("dimension"), Need("name"), Need("value"), cancellationToken).ConfigureAwait(false)),
                _ => new($"There is no tool \"{name}\".", IsError: true),
            };
        }
        catch (AssistException e)
        {
            return new(e.Message, IsError: true);
        }
        catch (State.SwarfFaultException e)
        {
            // A fault in Swarf while the tool's command ran: its words say what the model was left as, with the detail.
            return new(e.Message, IsError: true);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new($"Swarf failed: {e.GetType().Name}: {e.Message}", IsError: true);
        }
    }

    private static async Task<ToolOutcome> Picture(AssistantTools tools, string? node, string view, CancellationToken cancellationToken)
    {
        // Smaller than the MCP tool's: the picture goes back to Claude with every turn of the conversation, so a modest
        // size keeps the conversation's cost down while still showing the shape clearly.
        var drawn = await tools.Picture(node, view, 640, 480, cancellationToken).ConfigureAwait(false);
        return new($"The picture of {(node is null ? "the graph's result" : $"node {node}")} from the {view} view.{(drawn.Note is { } note ? " " + note : "")}", drawn.Png);
    }
}
