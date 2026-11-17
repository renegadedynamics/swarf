using System.ComponentModel;
using System.Globalization;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Kerf.Swarf.Assist;

/// <summary>
/// The assistant tools as an MCP server (C21): served by the desktop app over a local pipe, working live on the sheet the
/// maker has open, or by <c>swarf mcp</c> on files when Swarf isn't running. Every tool takes an optional <c>file</c>;
/// without one it works on the open sheet. Failures come back as error results with the tools' own words.
/// </summary>
public static class McpTools
{
    public const string Instructions = """
        Swarf is a CAD app for makers. A design is a sheet: rows, each one operation (a box, a fillet, a cut, a sketch, a
        loop) with its arguments and its result. These tools read and edit the sheet open in Swarf (or a .swarf file,
        given as `file`), through Swarf's own commands: each edit is one undo step for the maker, and the rows you add
        or change are marked as yours until the maker looks them over.

        Habit: `show` the sheet; `operations` for what there is and each parameter (don't guess names); add or change a
        few rows; `picture` to look at the result, and `describe` to check sizes; `check` at the end. An ERROR or
        WARNING is never noise: fix its cause.

        Rows run top to bottom, and most operations take the row above as their shape. Rows are named by name or place:
        3, 6.body.2, hole:1. Values are text, as the sheet shows them: 40 mm, 90°, (10, 0, 5), yes, Z, "text", above,
        @plate (a row by name or place), @design.plate.length, pass(@loop), input(radius),
        edges(.GroupBy(Axis.Z).Last()), faces(@block: .Where(GeomType.Plane)), default. Write the unit for Number rows
        (value=100 mm). Selectors use Kerf's steps (.GroupBy(Axis.Z).Last() for the top, .ParallelTo(Axis.Z) for vertical
        edges); `selection` gives selectors for what the maker has picked in Swarf's view.

        Real objects: find their true sizes before modelling. A maker's datasheet or dimensioned drawing (often a PDF,
        which you can read, drawings and all) beats a description; use the maker's own pictures or drawings when they give
        them. A photo shows proportions, not sizes: scale it from one size you know. Say which sizes came from a drawing
        or datasheet, which from a description, and which you estimated.

        Constrained sketches (sketch.constrained): use one for a profile whose sizes and relations matter, so the maker can
        change it by its dimensions (a slot, a bracket's outline, a plate with tabs). Its drawing is text, one item a line,
        in millimetres on XY. Entities: line ID (x, y) (x, y); circle ID (x, y) RADIUS; arc ID (centre) (start) (end),
        counter-clockwise; point ID (x, y); add construction at the end for a helper that isn't part of the faces. An
        entity's points are ID.start, ID.end, ID.center. Constraints: coincident A B; horizontal L or vertical L (or two
        points); parallel, perpendicular, collinear, equal, tangent, concentric (two each); on POINT CURVE; midpoint POINT
        LINE; symmetric A B about L; fix POINT. Dimensions: length L, distance A B, hdistance A B, vdistance A B, radius
        C, diameter C, angle L1 L2, sweep ARC, each = 40 mm, or driven by a dimension row with `sketch_dimension` (its
        value can be @inputs.width). Add the row with its drawing given whole (arguments drawing = the lines; a new row
        otherwise starts as a 40 × 20 rectangle), drawn roughly at the right sizes with ends joined by coincident; then
        constrain and dimension until `sketch` says "Fully constrained", fixing one point. A conflict names the constraints
        that can't all hold: remove one with `sketch_remove`. Its result is the regions its curves enclose: extrude it, or
        place it first (sketch.place, sketch.on-face).

        Keep the sheet tidy, so the maker can follow what uses what:
        - More than two numbers the maker sets go in a group named inputs: add value.object, which the maker sees as a
          Group (name inputs), then a value.number row for each into its properties block (into 1.properties, if it is
          row 1), named for what it is. Use them as @inputs.width. Values worked out from them go in a second group after
          it, named derived (@derived.inner_length). One or two of either can stay as plain rows at the top.
        - A design of several independent parts: build each in a group named for the part (base, lid), its rows in
          the group's properties, and put them together at the end, outside the groups, so the last row is the whole
          design. Before the parts, the inputs and derived groups.
        - Names belong to their group: each part can have its own body, and the finished lid is @lid.body. Inside a
          group, @body is that group's own; outside, a name inside a group is reached only through the group
          (@lid.body), and a row to change is addressed the same way (lid.body). A row uses only rows above it, in its
          block or the blocks around it.
        """;

    /// <summary>The server's options: its name and version, the instructions, and every tool.</summary>
    /// <param name="live">The sheet open in Swarf, or null when Swarf isn't running (then every tool needs a file).</param>
    public static McpServerOptions Options(Func<IWorkspace?> live)
    {
        var tools = new McpServerPrimitiveCollection<McpServerTool>();
        void Add(string name, string description, Delegate run) =>
            tools.Add(McpServerTool.Create(run, new McpServerToolCreateOptions { Name = name, Description = description }));

        Add("show", "The whole sheet: every row with its place, name, operation and result, then the functions, then the errors and warnings.",
            ([Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.Show()));
        Add("operations", "The operations there are, by category, with each parameter's kind, unit, default and choices. Give words to search.",
            ([Description("Words to search for in names, ids and categories; leave out for all.")] string? words = null) =>
                Text(new AssistantTools(new FileWorkspace(Core.Sheets.Sheet.Empty)).Operations(words)));
        Add("describe", "One row in full: its parameters and what each is given, its result in detail, and the rows it can refer to.",
            ([Description("The row: its name, or its place (3, 6.body.2, hole:1).")] string row,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.Describe(row)));
        Add("check", "Every error and warning, with each row's place, and the sheet's result.",
            ([Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.Check()));
        Add("add", "Adds a row: an operation (an id such as part.box, a name such as Box, or a function's name) with arguments as text. After a row, into a block (6.body) or a function's body (hole:), or at the end.",
            ([Description("The operation: an id (part.box), a name (Box) or a function's name.")] string operation,
             [Description("Arguments by parameter name, as text: {\"length\": \"40 mm\", \"edges\": \"edges(.GroupBy(Axis.Z).Last())\"}.")] Dictionary<string, string>? arguments = null,
             [Description("Add it after this row (name or place).")] string? after = null,
             [Description("Add it at the end of this block (6.body) or function body (hole:).")] string? into = null,
             [Description("A name for the row, for other rows to refer to.")] string? name = null,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.Add(operation, arguments, after, into, name)));
        Add("set", "Sets some of a row's arguments, as text; \"default\" takes the parameter's default.",
            ([Description("The row: its name, or its place.")] string row,
             [Description("Arguments by parameter name, as text.")] Dictionary<string, string> arguments,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.Set(row, arguments)));
        Add("name", "Names a row, or clears its name.",
            ([Description("The row: its name, or its place.")] string row,
             [Description("The new name; leave out to clear it.")] string? name = null,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.Name(row, name)));
        Add("sketch", "A constrained sketch in full: its state (fully constrained, or what's free, or what conflicts), every entity where the solve put it, every constraint and dimension with its id, its dimension rows and its drawing. Check this after building a sketch: it's done when fully constrained.",
            ([Description("The constrained sketch row: its name, or its place.")] string row,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.Sketch(row)));
        Add("sketch_add", "Adds lines to a constrained sketch's drawing, one entity, constraint or dimension a line (line top (0, 8) (50, 8); coincident top.end right.end; horizontal top; length top = 50 mm). Checked before they're kept.",
            ([Description("The constrained sketch row.")] string row,
             [Description("The lines to add, one a line.")] string lines,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.SketchAdd(row, lines)));
        Add("sketch_remove", "Removes an entity (with the constraints and dimensions that refer to it), or one constraint or dimension, from a constrained sketch, by its id (`sketch` lists them).",
            ([Description("The constrained sketch row.")] string row,
             [Description("The entity's, constraint's or dimension's id.")] string id,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.SketchRemove(row, id)));
        Add("sketch_dimension", "Adds a dimension driven by a row under the sketch: a dimension row with a name and a value (40 mm, 30°, @inputs.width), and the drawing's line that uses it.",
            ([Description("The constrained sketch row.")] string row,
             [Description("What it measures, without a value: length bottom, distance a.end b.start, radius hole, angle a b.")] string dimension,
             [Description("The dimension row's name, such as width.")] string name,
             [Description("Its value, as text: 40 mm, 30°, @inputs.width.")] string value,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.SketchDimension(row, dimension, name, value)));
        Add("delete", "Deletes a row, with its blocks.",
            ([Description("The row: its name, or its place.")] string row,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.Delete(row)));
        Add("move", "Moves a row up or down in its block, in (into the block shown above it) or out (after its block's owner).",
            ([Description("The row: its name, or its place.")] string row,
             [Description("up, down, in or out.")] string how,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.Move(row, how)));
        Add("parameter", "Makes a top-level number row one of the sheet's parameters, or not.",
            ([Description("The row: its name, or its place.")] string row,
             [Description("true to make it a parameter, false to stop.")] bool on,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.MakeParameter(row, on)));
        Add("add_case", "Adds a case to a switch row, before its default.",
            ([Description("The switch row.")] string row,
             [Description("The case's value.")] string key,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => t.AddCase(row, key)));
        Add("new_function", "Makes a function with inputs written name:kind=default (kinds: solid, sketch, length, angle, number, offset, yes-or-no, text, list, group). Add its rows with into \"name:\".",
            ([Description("The function's name.")] string name,
             [Description("Its inputs, as [\"shape:solid\", \"radius:length=3\"].")] string[]? inputs = null,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Run(live, file, t => Task.FromResult(t.NewFunction(name, inputs ?? []))));
        Add("new_sheet", "Makes an empty .swarf file.",
            ([Description("The new file's path.")] string file) => NewSheet(file));
        Add("picture", "A picture (PNG) of a row's result, or of the sheet's result: look at it to check your work. A selector row shows its faces marked.",
            ([Description("The row (name or place); leave out for the sheet's result.")] string? row = null,
             [Description("iso, top, front or right.")] string? view = null,
             [Description("A .swarf file; leave out for the sheet open in Swarf.")] string? file = null) =>
                Picture(live, file, row, view ?? "iso"));
        Add("selection", "What the maker has selected and picked in Swarf's view (the open sheet only), with selectors that pick exactly those faces or edges.",
            () => Selection(live));

        return new McpServerOptions
        {
            ServerInfo = new Implementation { Name = "swarf", Version = typeof(McpTools).Assembly.GetName().Version?.ToString(3) ?? "0" },
            ServerInstructions = Instructions,
            ToolCollection = tools,
        };
    }

    private static async Task<CallToolResult> Run(Func<IWorkspace?> live, string? file, Func<AssistantTools, Task<string>> work)
    {
        try
        {
            if (file is null)
            {
                var workspace = live() ?? throw new AssistException("Swarf isn't open, so there's no open sheet: give a .swarf file as `file` (new_sheet makes one).");
                return Text(await work(new AssistantTools(workspace)).ConfigureAwait(false));
            }

            var files = new FileWorkspace(await SheetFiles.Load(file).ConfigureAwait(false), Path.GetFileName(file));
            var before = files.State.Sheet;
            var said = await work(new AssistantTools(files)).ConfigureAwait(false);
            if (!ReferenceEquals(before, files.State.Sheet))
            {
                await SheetFiles.Save(file, files.State.Sheet).ConfigureAwait(false);
            }

            return Text(said);
        }
        catch (Exception e) when (e is AssistException or FileNotFoundException or Core.Files.SheetFileException)
        {
            return Error(e.Message);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Not a mistake in the request but Swarf failing: loud, with what failed, never a bare "an error occurred".
            return Error($"Swarf failed: {e.GetType().Name}: {e.Message}");
        }
    }

    private static async Task<CallToolResult> NewSheet(string file)
    {
        if (File.Exists(file))
        {
            return Error($"{Path.GetFullPath(file)} already exists; new_sheet won't overwrite it.");
        }

        await SheetFiles.Save(file, Core.Sheets.Sheet.Empty).ConfigureAwait(false);
        return Text($"Made an empty sheet, {Path.GetFullPath(file)}.");
    }

    private static async Task<CallToolResult> Picture(Func<IWorkspace?> live, string? file, string? row, string view)
    {
        try
        {
            var workspace = file is null
                ? live() ?? throw new AssistException("Swarf isn't open, so there's no open sheet: give a .swarf file as `file`.")
                : new FileWorkspace(await SheetFiles.Load(file).ConfigureAwait(false), Path.GetFileName(file));
            var png = await new AssistantTools(workspace).Picture(row, view, 800, 600).ConfigureAwait(false);
            return new CallToolResult { Content = [ImageContentBlock.FromBytes(png, "image/png")] };
        }
        catch (Exception e) when (e is AssistException or FileNotFoundException or Core.Files.SheetFileException)
        {
            return Error(e.Message);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Not a mistake in the request but Swarf failing: loud, with what failed, never a bare "an error occurred".
            return Error($"Swarf failed: {e.GetType().Name}: {e.Message}");
        }
    }

    private static CallToolResult Selection(Func<IWorkspace?> live) =>
        live() is { } workspace ? Text(SelectionText(workspace)) : Error("Swarf isn't open, so nothing is selected.");

    /// <summary>What the maker has selected and picked, with selectors that pick exactly the picks: for MCP and the panel.</summary>
    public static string SelectionText(IWorkspace workspace)
    {
        var s = workspace.State;
        var lines = new List<string>
        {
            s.SelectedRow is { } row ? $"Selected: row {Addresses.Of(s.Sheet, row.Id)}{(row.Name is { } n ? $" ({n})" : "")}." : "No row is selected.",
        };
        if (s.Picked.Count == 0)
        {
            lines.Add("Nothing is picked in the view.");
            return string.Join('\n', lines);
        }

        var items = s.Picked.Select(p => p.Item).Distinct().ToList();
        var kinds = s.Picked.Select(p => p.Kind).Distinct().ToList();
        var numbers = s.Picked.Select(p => p.Index).Order().ToArray();
        var source = items.Count == 1 && s.Sheet.Find(new RowId(items[0])) is not null ? new RowId(items[0]) : (RowId?)null;
        var where = source is { } id ? $"row {Addresses.Of(s.Sheet, id)}" : "more than one row";
        lines.Add($"Picked: {kinds[0].ToString().ToLowerInvariant()}{(numbers.Length == 1 ? "" : "s")} {string.Join(", ", numbers.Select(x => x.ToString(CultureInfo.InvariantCulture)))} of {where}.");
        if (source is { } from && kinds is [ElementKind.Edge] or [ElementKind.Face] && Shown.ShapeOf(s.ResultOf(from)) is Kerf.Modeling.Part or Kerf.Modeling.Sketch)
        {
            var of = kinds[0] == ElementKind.Edge ? SelectorOf.Edges : SelectorOf.Faces;
            var shape = Shown.ShapeOf(s.ResultOf(from))!;
            var found = SelectorSearch.Suggest(shape, of, numbers, count: 3);
            var word = of == SelectorOf.Edges ? "edges" : "faces";
            lines.Add(found.Count == 0
                ? $"No selector picks exactly these; by number (which Swarf warns about): {word}(@{Addresses.Of(s.Sheet, from)}: .Numbered({string.Join(", ", numbers)}))."
                : $"Selectors for exactly these: {string.Join("; ", found.Select(f => $"{word}(@{Addresses.Of(s.Sheet, from)}: {f})"))}.");
        }

        return string.Join('\n', lines);
    }

    private static CallToolResult Text(string text) => new() { Content = [new TextContentBlock { Text = text }] };

    private static CallToolResult Error(string text) => new() { Content = [new TextContentBlock { Text = text }], IsError = true };
}
