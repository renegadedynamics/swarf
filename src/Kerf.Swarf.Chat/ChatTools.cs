using System.Text.Json;
using System.Text.Json.Nodes;
using Anthropic.Models.Beta.Messages;
using Kerf.Swarf.Assist;

namespace Kerf.Swarf.Chat;

/// <summary>What a tool gave: its text, a picture if it drew one, and whether it failed.</summary>
public sealed record ToolOutcome(string Text, byte[]? Picture = null, bool IsError = false);

/// <summary>
/// The assistant tools (C21) as Claude's tools in the panel, on the sheet open in Swarf: the same tools MCP serves, with
/// no file to give, as the panel always works on the open sheet.
/// </summary>
public static class ChatTools
{
    private sealed record Spec(string Name, string Description, (string Name, string Type, string Description, bool Required)[] Parameters);

    private static readonly Spec[] Specs =
    [
        new("show", "The whole sheet: every row with its place, name, operation and result, then the functions, then the errors and warnings.", []),
        new("operations", "The operations there are, by category, with each parameter's kind, unit, default and choices. Give words to search.",
            [("words", "string", "Words to search for in names, ids and categories; leave out for all.", false)]),
        new("describe", "One row in full: its parameters and what each is given, its result in detail, and the rows it can refer to.",
            [("row", "string", "The row: its name, or its place (3, 6.body.2, hole:1).", true)]),
        new("check", "Every error and warning, with each row's place, and the sheet's result.", []),
        new("add", "Adds a row: an operation (an id such as part.box, a name such as Box, or a function's name) with arguments as text. After a row, into a block (6.body) or a function's body (hole:), or at the end.",
            [("operation", "string", "The operation: an id (part.box), a name (Box) or a function's name.", true),
             ("arguments", "object", "Arguments by parameter name, as text: {\"length\": \"40 mm\", \"edges\": \"edges(.GroupBy(Axis.Z).Last())\"}.", false),
             ("after", "string", "Add it after this row (name or place).", false),
             ("into", "string", "Add it at the end of this block (6.body) or function body (hole:).", false),
             ("name", "string", "A name for the row, for other rows to refer to.", false)]),
        new("set", "Sets some of a row's arguments, as text; \"default\" takes the parameter's default.",
            [("row", "string", "The row: its name, or its place.", true), ("arguments", "object", "Arguments by parameter name, as text.", true)]),
        new("name", "Names a row, or clears its name.",
            [("row", "string", "The row: its name, or its place.", true), ("name", "string", "The new name; leave out to clear it.", false)]),
        new("delete", "Deletes a row, with its blocks.", [("row", "string", "The row: its name, or its place.", true)]),
        new("move", "Moves a row up or down in its block, in (into the block shown above it) or out (after its block's owner).",
            [("row", "string", "The row: its name, or its place.", true), ("how", "string", "up, down, in or out.", true)]),
        new("parameter", "Makes a top-level number row one of the sheet's parameters, or not.",
            [("row", "string", "The row.", true), ("on", "boolean", "true to make it a parameter, false to stop.", true)]),
        new("add_case", "Adds a case to a switch row, before its default.",
            [("row", "string", "The switch row.", true), ("key", "string", "The case's value.", true)]),
        new("new_function", "Makes a function with inputs written name:kind=default (kinds: solid, sketch, length, angle, number, offset, yes-or-no, text, list, object). Add its rows with into \"name:\".",
            [("name", "string", "The function's name.", true), ("inputs", "array", "Its inputs, as [\"shape:solid\", \"radius:length=3\"].", false)]),
        new("picture", "A picture of a row's result, or of the sheet's result: look at it to check your work. A selector row shows its faces marked.",
            [("row", "string", "The row (name or place); leave out for the sheet's result.", false), ("view", "string", "iso, top, front or right.", false)]),
        new("selection", "What the maker has selected and picked in Swarf's view, with selectors that pick exactly those faces or edges.", []),
        new("sketch", "A constrained sketch in full: its state (fully constrained, or what's free, or what conflicts), every entity where the solve put it, every constraint and dimension with its id, its dimension rows and its drawing. Check this after building a sketch: it's done when fully constrained.",
            [("row", "string", "The constrained sketch row: its name, or its place.", true)]),
        new("sketch_add", "Adds lines to a constrained sketch's drawing, one entity, constraint or dimension a line (line top (0, 8) (50, 8); coincident top.end right.end; horizontal top; length top = 50 mm). Checked before they're kept.",
            [("row", "string", "The constrained sketch row.", true), ("lines", "string", "The lines to add, one a line.", true)]),
        new("sketch_remove", "Removes an entity (with the constraints and dimensions that refer to it), or one constraint or dimension, from a constrained sketch, by its id (`sketch` lists them).",
            [("row", "string", "The constrained sketch row.", true), ("id", "string", "The entity's, constraint's or dimension's id.", true)]),
        new("sketch_dimension", "Adds a dimension driven by a row under the sketch: a dimension row with a name and a value (40 mm, 30°, @inputs.width), and the drawing's line that uses it.",
            [("row", "string", "The constrained sketch row.", true),
             ("dimension", "string", "What it measures, without a value: length bottom, distance a.end b.start, radius hole, angle a b.", true),
             ("name", "string", "The dimension row's name, such as width.", true),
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

    /// <summary>Runs one of Claude's tool calls on the open sheet. A mistake comes back as a failed outcome in the tools'
    /// own words, for Claude to read and correct; so does Swarf failing, saying what failed.</summary>
    public static async Task<ToolOutcome> Run(IWorkspace workspace, string name, IReadOnlyDictionary<string, JsonElement> input, CancellationToken cancellationToken)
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
                "describe" => new(await tools.Describe(Need("row"), cancellationToken).ConfigureAwait(false)),
                "check" => new(await tools.Check(cancellationToken).ConfigureAwait(false)),
                "add" => new(await tools.Add(Need("operation"), Pairs("arguments"), Text("after"), Text("into"), Text("name"), cancellationToken).ConfigureAwait(false)),
                "set" => new(await tools.Set(Need("row"), Pairs("arguments") ?? throw new AssistException("set needs arguments."), cancellationToken).ConfigureAwait(false)),
                "name" => new(await tools.Name(Need("row"), Text("name"), cancellationToken).ConfigureAwait(false)),
                "delete" => new(await tools.Delete(Need("row"), cancellationToken).ConfigureAwait(false)),
                "move" => new(await tools.Move(Need("row"), Need("how"), cancellationToken).ConfigureAwait(false)),
                "parameter" => new(await tools.MakeParameter(Need("row"), input.TryGetValue("on", out var on) && on.ValueKind == JsonValueKind.True, cancellationToken).ConfigureAwait(false)),
                "add_case" => new(await tools.AddCase(Need("row"), Need("key"), cancellationToken).ConfigureAwait(false)),
                "new_function" => new(tools.NewFunction(Need("name"), input.TryGetValue("inputs", out var i) && i.ValueKind == JsonValueKind.Array ? [.. i.EnumerateArray().Select(x => x.GetString() ?? "")] : [])),
                "picture" => await Picture(tools, Text("row"), Text("view") ?? "iso", cancellationToken).ConfigureAwait(false),
                "selection" => new(McpTools.SelectionText(workspace)),
                "sketch" => new(await tools.Sketch(Need("row"), cancellationToken).ConfigureAwait(false)),
                "sketch_add" => new(await tools.SketchAdd(Need("row"), Need("lines"), cancellationToken).ConfigureAwait(false)),
                "sketch_remove" => new(await tools.SketchRemove(Need("row"), Need("id"), cancellationToken).ConfigureAwait(false)),
                "sketch_dimension" => new(await tools.SketchDimension(Need("row"), Need("dimension"), Need("name"), Need("value"), cancellationToken).ConfigureAwait(false)),
                _ => new($"There is no tool \"{name}\".", IsError: true),
            };
        }
        catch (AssistException e)
        {
            return new(e.Message, IsError: true);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new($"Swarf failed: {e.GetType().Name}: {e.Message}", IsError: true);
        }
    }

    private static async Task<ToolOutcome> Picture(AssistantTools tools, string? row, string view, CancellationToken cancellationToken)
    {
        // Smaller than the MCP tool's: the picture goes back to Claude with every turn of the conversation, so a modest
        // size keeps the conversation's cost down while still showing the shape clearly.
        var png = await tools.Picture(row, view, 640, 480, cancellationToken).ConfigureAwait(false);
        return new($"The picture of {(row is null ? "the sheet's result" : $"row {row}")} from the {view} view.", png);
    }
}
