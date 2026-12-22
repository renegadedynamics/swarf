using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Kerf.Swarf.App;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Docs;

/// <summary>
/// Writes the user guide's generated pages (docs/user-guide.md: one source for each fact): a page for every operation
/// from its own documentation, the keyboard shortcuts from the palette, the command line's usage, and the assistants'
/// tools from the MCP server's list. The app runs headless, as in the UI tests, so the palette is the app's own.
///
///   dotnet run --project tools/Kerf.Swarf.Docs -- reference site/src/content/docs/reference
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        if (args is not ["reference", var folder, var sidebar])
        {
            Console.Error.WriteLine("usage: Kerf.Swarf.Docs reference <docs folder> <sidebar .json>");
            return 2;
        }

        AppBuilder.Configure<SwarfApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = true }).SetupWithoutStarting();
        int written;
        try
        {
            written = Reference.Write(folder, sidebar);
        }
        catch (KeysOutOfStepException e)
        {
            // A key in the code that the keys page hasn't, or the reverse: said plainly, failing the guide's build.
            Console.Error.WriteLine(e.Message);
            return 1;
        }

        // The documentation scenes' names, for tools/web/guide-screens.mjs to photograph, beside the sidebar.
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(sidebar))!, "scenes.json"), JsonSerializer.Serialize(DocScenes.Names));
        Console.WriteLine($"Wrote {written} reference pages to {Path.GetFullPath(folder)}.");
        return 0;
    }
}

/// <summary>The reference pages.</summary>
public static class Reference
{
    /// <summary>Writes the pages, and the reference's part of the sidebar (the categories by name, collapsed: Starlight
    /// would name automatic groups after their folders).</summary>
    public static int Write(string folder, string sidebarFile)
    {
        var count = 0;
        var operations = Path.Combine(folder, "operations");
        if (Directory.Exists(operations))
        {
            Directory.Delete(operations, recursive: true); // so a renamed operation leaves no old page behind
        }

        var registry = Registry.Default;
        // What expressions are made of isn't a node of its own: the guide explains expressions in a page of their own.
        var categories = registry.All.Where(op => op.Category != BuiltIn.ExpressionCategory).GroupBy(op => op.Category).ToList();

        // The pictures go with the site's assets, so Astro sizes and caches them: src/assets/generated/operations.
        var pictures = Path.GetFullPath(Path.Combine(folder, "..", "..", "..", "assets", "generated", "operations"));
        if (Directory.Exists(pictures))
        {
            Directory.Delete(pictures, recursive: true);
        }

        Directory.CreateDirectory(pictures);
        var drawn = OperationPictures.Draw(registry).GetAwaiter().GetResult();
        foreach (var (id, png) in drawn)
        {
            File.WriteAllBytes(Path.Combine(pictures, Guide.Slug(id) + ".png"), png);
        }

        foreach (var category in categories)
        {
            var directory = Path.Combine(operations, Guide.Slug(category.Key));
            Directory.CreateDirectory(directory);
            foreach (var op in category)
            {
                var picture = drawn.ContainsKey(op.Id)
                    ? Path.GetRelativePath(directory, Path.Combine(pictures, Guide.Slug(op.Id) + ".png")).Replace('\\', '/')
                    : null;
                File.WriteAllText(Path.Combine(directory, Guide.Slug(op.Id) + ".md"), OperationPage(op, picture));
                count++;
            }
        }

        File.WriteAllText(Path.Combine(operations, "index.md"), OperationsIndex(categories.Select(c => (c.Key, c.ToList())).ToList()));
        File.WriteAllText(Path.Combine(folder, "shortcuts.md"), Shortcuts());
        // The key sets' pages and the navigation presets', from the same tables the app uses (KeyGuide).
        var keySets = Path.Combine(folder, "key-sets");
        if (Directory.Exists(keySets))
        {
            Directory.Delete(keySets, recursive: true); // so a set taken away leaves no old page behind
        }

        Directory.CreateDirectory(keySets);
        var title = Titles();
        var sets = KeySets.All.Where(k => !k.IsSwarfsOwn).ToList();
        foreach (var (set, n) in sets.Select((k, n) => (k, n)))
        {
            File.WriteAllText(Path.Combine(keySets, KeyGuide.Slug(set) + ".md"),
                Front($"Keys as in {set.Program}", $"The keys that differ from Swarf's own when Keys as in {set.Program} is chosen.", order: n + 1) +
                KeyGuide.SetPage(set, title));
            count++;
        }

        File.WriteAllText(Path.Combine(folder, "navigation.md"),
            Front("Navigation and the mouse", "How the mouse moves the view, as in another program, and every mouse action by keys.", order: 3) +
            KeyGuide.NavigationPage(title));
        File.WriteAllText(Path.Combine(folder, "command-line.md"), CommandLine());
        File.WriteAllText(Path.Combine(folder, "assistant-tools.md"), AssistantTools());
        var sidebar = new object[]
        {
            new
            {
                label = "Operations",
                items = categories.Select(c => (object)new
                {
                    label = c.Key,
                    collapsed = true,
                    items = new[] { new { autogenerate = new { directory = $"reference/operations/{Guide.Slug(c.Key)}" } } },
                }).Prepend("reference/operations").ToArray(),
            },
            "reference/shortcuts",
            new { label = "Key sets", collapsed = true, items = sets.Select(k => (object)$"reference/key-sets/{KeyGuide.Slug(k)}").ToArray() },
            "reference/navigation", "reference/command-line", "reference/assistant-tools",
        };
        File.WriteAllText(sidebarFile, JsonSerializer.Serialize(sidebar, new JsonSerializerOptions { WriteIndented = true }));
        return count + 5;
    }

    /// <summary>The repository's folder: the nearest above the working folder (site/, as npm runs this) that holds
    /// Swarf.slnx.</summary>
    private static string Repository()
    {
        for (var folder = new DirectoryInfo(Directory.GetCurrentDirectory()); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Swarf.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("Swarf.slnx isn't in the working folder or any above it: run this from the repository.");
    }

    private const string Generated = "<!-- Generated by tools/Kerf.Swarf.Docs from Swarf's code: edit the code, not this page. -->";

    private static string Front(string title, string description, int? order = null, string? label = null)
    {
        var text = new StringBuilder("---\n");
        text.Append($"title: {Yaml(title)}\n");
        text.Append($"description: {Yaml(description)}\n");
        if (order is not null || label is not null)
        {
            text.Append("sidebar:\n");
            if (order is { } o)
            {
                text.Append(CultureInfo.InvariantCulture, $"  order: {o}\n");
            }

            if (label is not null)
            {
                text.Append($"  label: {Yaml(label)}\n");
            }
        }

        text.Append("---\n\n").Append(Generated).Append("\n\n");
        return text.ToString();
    }

    private static string Yaml(string text) => JsonSerializer.Serialize(text); // a JSON string is a YAML string

    /// <summary>Text for Markdown: the characters it would read as markup escaped.</summary>
    private static string Md(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("*", "\\*", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace("|", "\\|", StringComparison.Ordinal);

    private static string FirstSentence(string text)
    {
        var end = text.IndexOf(". ", StringComparison.Ordinal);
        return end < 0 ? text : text[..(end + 1)];
    }

    private static string OperationsIndex(IReadOnlyList<(string Category, List<Operation> Operations)> categories)
    {
        var text = new StringBuilder(Front("Operations", "Every operation in Swarf, by category, as the palette lists them.", order: 1));
        text.Append("Every operation Swarf has, as the palette (Ctrl+K) lists them. Each page says what it makes, each parameter ")
            .Append("with its unit, default and range, and the C# it exports.\n");
        foreach (var (category, operations) in categories)
        {
            text.Append($"\n## {category}\n\n");
            foreach (var op in operations)
            {
                text.Append($"- [{Md(op.DisplayName)}](/swarf/{Guide.OperationPage(op)}): {Md(FirstSentence(op.Documentation))}\n");
            }
        }

        return text.ToString();
    }

    private static string OperationPage(Operation op, string? picture)
    {
        var text = new StringBuilder(Front(op.DisplayName, FirstSentence(op.Documentation)));
        text.Append(Md(op.Documentation)).Append("\n\n");
        if (picture is not null)
        {
            var after = op.Parameters.Any(p => p.Lead) ? ", after a 30 × 20 × 10 mm box, a rectangle or a line" : "";
            var caption = OperationPictures.Caption(op.Id) is { } own ? Md(own) : $"{Md(op.DisplayName)}, as a new node makes it with its defaults{after}";
            text.Append($"![{caption}.]({picture})\n\n");
        }

        text.Append($"**Makes:** {Makes(op)}. **In the palette:** {Md(op.DisplayName)}, under {Md(op.Category)}. ")
            .Append($"**Its id**, for the command line and the assistants: `{op.Id}`.\n");
        if (op.Parameters.Count > 0)
        {
            text.Append("\n## Parameters\n\n| Parameter | Takes | Default | Description |\n| --- | --- | --- | --- |\n");
            foreach (var p in op.Parameters)
            {
                text.Append($"| {Md(p.DisplayName)} (`{p.Name}`) | {Md(Takes(p))} | {Md(Default(op, p))} | {Md(p.Documentation)}{Md(When(op, p))} |\n");
            }
        }

        if (Exported(op) is { } code)
        {
            text.Append("\n## In C#\n\nExporting a graph as C# (the palette's **Export as C#…**) writes this node as Kerf's call, with ")
                .Append("the parameters' values in place of their names:\n\n```csharp\n").Append(code).Append("\n```\n");
            if (op.Chain.Base is { } @base && Chain.IsSelection(op.Parameter(@base)!.Kind))
            {
                // Kerf's call takes the solid and its edges; the node takes only the selection, which knows its solid (D4).
                text.Append($"\n`{SolidOfSelection}` is the solid the {Md(op.Parameter(@base)!.DisplayName.ToLowerInvariant())} are selected of: the selector's **Of**.\n");
            }
        }

        return text.ToString();
    }

    private static string Takes(Parameter p)
    {
        var kind = p.Kind == ValueKind.Number && p.Dimension is { } d ? Parameter.Describe(d) : string.Join(" or ", p.AlsoAccepts.Prepend(p.Kind).Select(Parameter.Describe));
        if (p.Choices is { Count: > 0 } choices)
        {
            // The name a maker reads, and the key the file keeps (D15 of docs/format-4.md).
            kind += ": " + string.Join(", ", choices.Select(o => $"{o.Name} (`{o.Key}`)"));
        }

        var range = new List<string>();
        if (p.Minimum is { } min)
        {
            range.Add($"{(p.MinimumExclusive ? "more than" : "at least")} {NumberValue.Format(min)}");
        }

        if (p.Maximum is { } max)
        {
            range.Add($"at most {NumberValue.Format(max)}");
        }

        return range.Count == 0 ? kind : $"{kind}, {string.Join(" and ", range)}";
    }

    /// <summary>What a new node starts with: as Commands.AddNode fills it in (D2 of docs/format-4.md). Its lead is a
    /// reference to the node before it, or the nearest above that gives what it takes; for edges and faces, a selector of
    /// that node with no rule chosen (D7), and the rules the inspector offers; and a Join's, a Cut's or an Intersect's
    /// target, the nearest solid above its tool that the tool wasn't made from.</summary>
    private static string Default(Operation op, Parameter p)
    {
        var what = p.Kind == ValueKind.Edges ? "edges" : "faces";
        // A fillet's edges, a shell's openings (D4): the solid is the selector's, so a sketch above is stepped over.
        var of = op.Chain.Base == p.Name ? "the nearest solid above it" : "the nearest solid or sketch above it";
        var offered = p.Suggestions is [var first, ..] ? $"; the {Selectors.Describe(first, p.Kind == ValueKind.Edges ? Core.Selection.Selects.Edges : Core.Selection.Selects.Faces)} are offered first" : "";
        return p switch
        {
            { Item: { } item, Default: ListValue list } => string.Join(", ", list.Items.Select(item.Shown)),
            { Default: { } value } => p.Shown(value),
            { Optional: true, NotGiven: { } said } => said,
            // One of the sketch's own axes (D10): a Revolve's Axis, which follows its sketch onto any plane.
            { DefaultFrame: { } frame } => $"{frame.Words} (its plane's {(frame.Part == Core.Graphs.SketchFrame.VerticalName ? "Y" : "X")}, through its origin)",
            // An Edges or a Faces node holds its own selector, never another node's selection.
            _ when BuiltIn.IsSelectorNode(op.Id) && Chain.IsSelection(p.Kind) => $"a selector of {of}, with no {what} chosen yet",
            { Lead: true } when Chain.IsSelection(p.Kind) =>
                $"the selection the node before it gives, if it gives {what}; else a selector of {of}, with no {what} chosen yet (pick them, or choose a rule{offered})",
            { Lead: true } => "the node before it (the nearest above that fits)",
            _ when Commands.Swappable(op) is var (_, target) && target == p.Name =>
                p.AlsoAccepts.Contains(ValueKind.Sketch) ? "the nearest solid or sketch above the tool, of its kind, that the tool wasn't made from" : $"the nearest {(p.Kind == ValueKind.Sketch ? "sketch" : "solid")} above the tool that the tool wasn't made from",
            // A sketch's model edge (F11b): of the solid the sketch is drawn on, never a node in the sketch.
            _ when op.Id == Core.Sketching.ModelEdges.Operation && p.Name != Core.Sketching.ModelEdges.Of =>
                "none: written by Swarf with the drawing, where the edge then is",
            _ when op.Id == Core.Sketching.ModelEdges.Operation =>
                "a selector of the solid the sketch is drawn on (or the nearest solid above the sketch), with no edge chosen yet: pick one with Model edge, N",
            // A selection another choice reveals (the face an Extrude goes up to): left for the maker, of any solid.
            { Kind: ValueKind.Edges or ValueKind.Faces, OnlyWhen: not null } =>
                $"none: choose A selector, of the nearest solid above it, and pick the {(p.Kind == ValueKind.Edges ? "edge" : "face")} in the view",
            { Kind: ValueKind.Edges or ValueKind.Faces } => $"a selector of the node before it, with no {what} chosen yet{offered}",
            { OnlyWhen: not null } when p == op.FilledTarget => "found for you",
            _ => "none: give one",
        };
    }

    private static string When(Operation op, Parameter p) =>
        p.OnlyWhen is { } when ? $" Only when {op.Describe(when)}." : "";

    // What the C# sample calls the solid a selection is of, where Kerf's call takes it beside the selection.
    private const string SolidOfSelection = "solid";

    /// <summary>What an operation makes, in words: its fixed kind, or, where that follows an input (D12), what it makes of
    /// each kind it takes: "a solid or a sketch, as its Target is".</summary>
    private static string Makes(Operation op) =>
        op.OutputFollows is { } follows && op.Parameter(follows) is { } input
            ? $"{string.Join(" or ", op.Makes.Select(Parameter.Describe))}, as its {Md(input.DisplayName)} is"
            : Parameter.Describe(op.Output);

    /// <summary>The operation's C# with its parameters' names for values, or null where it's written as statements.</summary>
    private static string? Exported(Operation op)
    {
        // An Edges or a Faces node is its selector's C#: Kerf's call on the shape it selects of, then its steps.
        if (BuiltIn.IsSelectorNode(op.Id))
        {
            return $"shape.{(op.Output == ValueKind.Edges ? "Edges" : "Faces")}()";
        }

        try
        {
            var names = op.Parameters.ToDictionary(p => p.Name, p => p.Name);
            var literals = op.Parameters.Where(p => p.Default is not null).ToDictionary(p => p.Name, p => p.Default!);
            // An operation whose base is a selection is written with the solid the selection is of (D4).
            var shapes = op.Parameters.Where(p => Chain.IsSelection(p.Kind)).ToDictionary(p => p.Name, _ => SolidOfSelection);
            // A sketch's plane, as the export carries it (Plane of a sketch, Axis of a sketch), by the sketch's name.
            var frames = op.Parameters.Where(p => p.Kind == ValueKind.Sketch).ToDictionary(p => p.Name, p => $"{p.Name}Plane");
            return op.Export(new ExportInputs(names, literals, shapes).WithFrames(frames));
        }
        catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException or NotSupportedException or Kerf.Swarf.Core.Export.ExportException)
        {
            return null;
        }
    }

    private static string Shortcuts()
    {
        // Every key, by where it works (Keys.cs): the palette's commands from the palette, the rest by hand, both checked
        // against the code, so a key added to Swarf and not to the page fails the guide's build.
        var text = new StringBuilder(Front("Keyboard shortcuts", "Every key in Swarf, by where it works, on Windows, Linux and a Mac.", order: 2));
        IReadOnlyList<PaletteItem> commands = [];
        Dispatcher.UIThread.Invoke(() => commands = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), null).PaletteCommands());
        text.Append(Keys.Page(commands, Path.Combine(Repository(), "src")));
        return text.ToString();
    }

    // A command's title, as the palette and the window have it: a key set naming one Swarf can't title fails the guide.
    private static Func<string, string> Titles()
    {
        IReadOnlyList<PaletteItem> commands = [];
        Dispatcher.UIThread.Invoke(() => commands = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), null).KeyCommands());
        var titles = commands.Where(c => c.CommandId is not null).GroupBy(c => c.CommandId!).ToDictionary(g => g.Key, g => g.First().Title, StringComparer.Ordinal);
        return id => titles.TryGetValue(id, out var t) || MainView.SketchModeTitles.TryGetValue(id, out t) ? t : throw new KeysOutOfStepException($"The guide's key pages name {id}, which no palette entry or window command has.");
    }

    private static string CommandLine()
    {
        var text = new StringBuilder(Front("The command line", "The swarf command: build and edit graphs from a terminal, or for Claude Code.", order: 3));
        text.Append("`swarf` builds and edits `.swarf` graphs from a terminal: for Claude Code ([Swarf with Claude Code](/swarf/claude/claude-code/)), ")
            .Append("or for a maker who likes one. It ships with Swarf; each release also has it on its own for Windows, macOS and Linux. ")
            .Append("Each command opens the file, does one thing, prints what it did, and saves it if it changed; a mistake changes nothing ")
            .Append("and says why.\n\n```text\n").Append(Kerf.Swarf.Cli.Program.Usage.TrimEnd()).Append("\n```\n");
        return text.ToString();
    }

    private static string AssistantTools()
    {
        var text = new StringBuilder(Front("The assistants' tools", "What Claude can do in Swarf: the tools of the chat panel, MCP and the command line.", order: 4));
        text.Append("Claude works on a graph through these tools, whether in Swarf's chat panel, in Claude Desktop or Claude Code over ")
            .Append("MCP (`swarf mcp`), or through the command line. Each edit is one undo step, and marked as the assistant's until you ")
            .Append("look it over.\n");
        var options = McpTools.Options(() => null, dataFolder: null); // only their descriptions are read
        foreach (var tool in options.ToolCollection!.OrderBy(t => t.ProtocolTool.Name, StringComparer.Ordinal))
        {
            var t = tool.ProtocolTool;
            text.Append($"\n## `{t.Name}`\n\n{Md(t.Description ?? "")}\n");
            if (t.InputSchema.TryGetProperty("properties", out var properties) && properties.EnumerateObject().Any())
            {
                text.Append('\n');
                foreach (var p in properties.EnumerateObject())
                {
                    var description = p.Value.TryGetProperty("description", out var d) ? d.GetString() : null;
                    text.Append($"- `{p.Name}`{(description is null ? "" : ": " + Md(description))}\n");
                }
            }
        }

        return text.ToString();
    }
}
