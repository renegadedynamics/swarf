using System.IO.Pipes;
using System.Text;
using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using ModelContextProtocol.Server;

namespace Kerf.Swarf.Cli;

/// <summary>
/// The <c>swarf</c> command line (C21): each command opens a .swarf file, runs one assistant tool, prints what the tool
/// says, and saves the file if it changed. A mistake changes nothing, goes to standard error, and exits with 1, so an
/// assistant always knows; how-sure exits with codes of its own for what it finds (<see cref="FoundWrong"/>). Nodes the commands add or change are marked as the assistant's until the maker looks them over
/// in Swarf.
/// </summary>
public static class Program
{
    public const string Usage = """
        swarf: build and edit Swarf graphs (.swarf) from the command line, for Claude Code or a maker at a terminal.

        Reading
          swarf show FILE                      every node, with its place, name, operation and result
          swarf describe FILE NODE              one node in full: parameters, result, what it can refer to
          swarf how-sure FILE NODE              whether its figures are exact, proved or measured, after a close check
                                               that can take as long as the shape took to make; exits with 2
                                               if the check finds it wrong, 3 if it gives no answer (it
                                               failed, or was given up after two minutes)
          swarf ops [WORDS...]                 the operations there are, with their parameters
          swarf check FILE                     every error and warning (code, what to try, where, Kerf's
                                               words, what waits on it), and the graph's result
          swarf print-check FILE [face=N|as-drawn] [turn-exports=yes|no]
                                               will it print: the bed's fit, overhangs and thin walls, against your
                                               printer's figures; face= first puts that face of the result on the bed
          swarf fit-check FILE [bodies=NAME,NAME] [gap=0.2mm]
                                               check fit: which bodies overlap (by how much), touch, or come closer than
                                               the least gap you want between parts (0.2 mm unless your preferences say)

        Editing (each is one undo step in Swarf, and marked as the assistant's)
          swarf new FILE                       an empty graph
          swarf add FILE OPERATION [PARAM=VALUE...] [--after NODE | --into BLOCK] [--name NAME]
          swarf set FILE NODE PARAM=VALUE...
          swarf import FILE SOURCE [--embed yes|no] [--after NODE] [--name NAME] [--units mm|cm|m|in] (--unit too)
                                                STEP, FreeCAD or BREP as solids, STL, 3MF or glTF as a mesh (with
                                                its health), SVG or DXF as a sketch, PNG or JPEG as
                                                a reference image to draw over;
                                                kept in the document up to 2 MB, by its path beside it beyond;
                                                an STL says no unit: without --units it is read as mm, with a warning
          swarf remember FILE NODE [PARAM]      accept what its selector selects now: "remembered anew: 5 edges where it remembered 4"
          swarf name FILE NODE [NAME]
          swarf delete FILE NODE                its users are handed what it worked on, or left missing: the reply says each
          swarf duplicate FILE NODE             a copy below it; nothing uses the copy until an input is set to it
          swarf move FILE NODE up|down|in|out
          swarf parameter FILE NODE on|off
          swarf suppress FILE NODE on|off       on: the model is worked out without it, every value kept; off: back on
          swarf edit-in-place FILE NODE         a List's item that is an earlier item's part again (swarf.part-again) takes
                                                its place: the List holds the part once, as changed
          swarf keep-as-copy FILE NODE on|off   on: that item is meant as another one, kept as a copy and not warned of
          swarf settings FILE [tolerance=0.01mm] [angle=15deg]   the document's units and what its exports are made to
          swarf table FILE [SIZE [COLUMN=VALUE...]] [source=TEXT] [mine=keep|forget]
                                                the document's screw table, or one row of it set; mine= keeps it as your own row, or forgets yours
          swarf case FILE NODE KEY              a case for a switch
          swarf function FILE NAME [INPUT:KIND=DEFAULT...]

        Sketches (a sketch.drawn node; its drawing one entity, constraint or dimension a line)
          swarf sketch FILE NODE                its state, entities where solved, constraints and dimensions, drawing
          swarf sketch-add FILE NODE "LINE"...  lines added to its drawing, such as "horizontal top"
          swarf sketch-remove FILE NODE ID      an entity (with what refers to it), constraint or dimension
          swarf sketch-dimension FILE NODE "length bottom" NAME VALUE   a named dimension: one of the sketch's sizes

        For Claude Desktop, Claude Code and other MCP clients
          swarf mcp                            an MCP server: the graph open in Swarf if it's running, else .swarf files

        Seeing and exporting
          swarf render FILE [NODE] [--view iso|top|front|right] [--size 800x600] --out PICTURE.png
          swarf export FILE csharp|stl|3mf|gltf|step|brep|svg|dxf|csv [--node NODE] [--face N] [--proof say|require] --out PATH
                                                a mesh to the document's tolerance, each body of a 3MF or a glTF named by
                                                its node (gltf: a .glb); step and brep: the exact shape;
                                                svg and dxf: a sketch, or a flat face of the node's result by number

        A document's files kept by path are read from inside its folder; add --read-outside yes to read those it keeps elsewhere.
        An option a command doesn't take is refused, naming those it does.
        Nodes are named by their name, or their place: 3, 6.body.2, hole:1. Blocks are 6.body; a function's body is hole:.
        Values: 40 mm, 1.5 in, 90°, inputs.length - 2 * wall, (10, 0, 5), [(0, 0, 0), @corner], yes, Z, "text", above, @name, @design.plate.length, @parent.name, pass(@loop), input(radius),
        edges(@plate: .GroupBy(Axis.Z).Last()), faces(above: .Where(GeomType.Plane)), default.
        A number keeps the unit written (mm, cm, m, in, ft, °); a bare length is in the document's unit. No decimal commas.
        """;

    public static async Task<int> Main(string[] args)
    {
        if (args is ["mcp", ..])
        {
            // Standard output carries MCP's messages: nothing else may be written there.
            await Mcp(DataFolder.ForThisUser()).ConfigureAwait(false);
            return 0;
        }

        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            // A length no one wrote in the document's unit reads in millimetres, with it, never as what carries it.
            var (said, exit) = await RunToEnd(args, DataFolder.ForThisUser()).ConfigureAwait(false);
            Console.WriteLine(InWords.Shown(said));
            return exit;
        }
        catch (Exception e) when (e is AssistException or GraphFileException or ShapeExportException or ExportException or FileNotFoundException or UsageException
                                       or State.SwarfFaultException)
        {
            // A fault in Swarf's own code says it's Swarf's, that the file wasn't written, and the detail.
            // Kerf's words, where Kerf couldn't write a file, after Swarf's (D17).
            await Console.Error.WriteLineAsync(InWords.Shown(e is ShapeExportException { Detail: { } detail } ? $"{e.Message}\nKerf: {detail}" : e.Message)).ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>
    /// <c>swarf mcp</c> (C21): if Swarf is running, passes MCP's messages between standard input and output and
    /// Swarf's pipe, so the assistant works on the open graph, live; if not, serves the same tools itself, on files, and
    /// passes those that need the open graph to Swarf once it's found (<see cref="LaterSwarf"/>).
    /// </summary>
    /// <param name="dataFolder">Swarf's data folder (<see cref="DataFolder"/>), whose preferences hold the maker's own rows.</param>
    public static async Task Mcp(string dataFolder)
    {
        await using var pipe = new NamedPipeClientStream(".", AssistHost.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        bool connected;
        try
        {
            await pipe.ConnectAsync(500).ConfigureAwait(false);
            connected = true;
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            connected = false;
        }

        if (connected)
        {
            await using var input = Console.OpenStandardInput();
            await using var output = Console.OpenStandardOutput();
            // Whichever side closes first ends it: the assistant's app, or Swarf (closed, or the maker disconnected it).
            await Task.WhenAny(input.CopyToAsync(pipe), pipe.CopyToAsync(output)).ConfigureAwait(false);
            return;
        }

        // Missed, or not open yet: a longer wait here would be paid by every assistant with Swarf closed, so each call that
        // needs the open graph looks for it instead.
        await using var later = new LaterSwarf(AssistHost.PipeName);
        await using var server = McpServer.Create(new StdioServerTransport("swarf"), later.Join(McpTools.Options(() => null, dataFolder)));
        await server.RunAsync().ConfigureAwait(false);
    }

    /// <summary>Runs one command and gives what it says. Throws, saying why, when it can't.</summary>
    /// <param name="args">The command and its arguments.</param>
    /// <param name="dataFolder">Swarf's data folder (<see cref="DataFolder"/>), whose preferences hold the maker's own
    /// table rows: read for a file's edits, and written by <c>table … mine=</c>. Main gives this user's; a test, one of
    /// its own.</param>
    public static async Task<string> Run(string[] args, string dataFolder) => (await RunToEnd(args, dataFolder).ConfigureAwait(false)).Said;

    /// <summary>The exit code of <c>swarf how-sure</c> where the close check finds something wrong, so a script needn't read the words.</summary>
    public const int FoundWrong = 2;

    /// <summary>Its exit code where the check gives no answer: it failed, or was given up.</summary>
    public const int NoAnswer = 3;

    /// <summary><see cref="Run"/>, with the exit code it ends with: 0 but for what a command found (1 is a command that couldn't be done).</summary>
    public static async Task<(string Said, int Exit)> RunToEnd(string[] args, string dataFolder)
    {
        var exit = 0;
        var text = await Running(args, dataFolder, code => exit = code).ConfigureAwait(false);
        return (text, exit);
    }

    private static async Task<string> Running(string[] args, string dataFolder, Action<int> exits)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            return Usage;
        }

        var command = args[0].ToLowerInvariant();
        var (positional, options) = Split(args.Skip(1));
        Known(command, options);
        if (command == "ops")
        {
            return new AssistantTools(new FileWorkspace(Graph.Empty)).Operations(string.Join(' ', positional));
        }

        if (positional.Count == 0)
        {
            throw new UsageException($"swarf {command} needs a file.\n\n{Usage}");
        }

        var path = Path.GetFullPath(positional[0]);
        var rest = positional.Skip(1).ToList();
        if (command == "new")
        {
            if (File.Exists(path))
            {
                throw new UsageException($"{path} already exists; swarf new won't overwrite it.");
            }

            await GraphFiles.Save(path, Graph.Empty).ConfigureAwait(false);
            return $"Made an empty graph, {path}.";
        }

        // Saved if the command edited it; a command that only reads never writes the file, and says what it left (D6). A
        // fault in Swarf is thrown before anything is saved, saying the file wasn't written.
        // A document's files outside its folder are read only where the caller says so (C28).
        var outside = options.Remove("read-outside", out var allow) && (allow.ToLowerInvariant() is "yes" or "true" ? true
            : allow.ToLowerInvariant() is "no" or "false" ? false
            : throw new UsageException($"--read-outside is yes or no, not \"{allow}\"."));
        var (said, note) = await GraphFiles.Work(path, workspace => Command(command, new AssistantTools(workspace), workspace, rest, options, exits), dataFolder,
                                                 readOutside: outside).ConfigureAwait(false);
        return note is null ? said.TrimEnd() : $"{said.TrimEnd()}\n{note}";
    }

    /// <summary>Each command's options (with --NAME VALUE), and --read-outside, which every command that opens a document
    /// takes. A command not here takes none.</summary>
    private static readonly Dictionary<string, string[]> Options = new(StringComparer.Ordinal)
    {
        ["add"] = ["after", "into", "name"],
        ["import"] = ["embed", "after", "name", "units", "unit"],
        ["render"] = ["out", "size", "view"],
        ["export"] = ["out", "face", "node", "proof"],
    };

    /// <summary>
    /// Refuses an option the command doesn't take, naming it and those it does: one ignored would do the command as
    /// though it weren't given, with nothing said (<c>--unit in</c> read an STL in millimetres). Import's <c>--unit</c>
    /// is another name for <c>--units</c>. A command Swarf doesn't have is left to say so itself.
    /// </summary>
    private static void Known(string command, Dictionary<string, string> options)
    {
        if (command is not ("ops" or "new") && !CommandNames.Contains(command))
        {
            return;
        }

        var known = Options.GetValueOrDefault(command, []).Concat(command is "ops" or "new" ? [] : ["read-outside"]).ToList();
        if (options.Keys.FirstOrDefault(k => !known.Contains(k, StringComparer.OrdinalIgnoreCase)) is { } unknown)
        {
            throw new UsageException($"swarf {command} has no option --{unknown}; " +
                                     (known.Count == 0 ? "it takes none." : $"its options are {string.Join(", ", known.Where(k => k != "unit").Select(k => "--" + k))}.") +
                                     " Nothing was done.");
        }

        if (options.Remove("unit", out var unit))
        {
            if (options.ContainsKey("units"))
            {
                throw new UsageException("Give --units once: --unit is another name for it. Nothing was imported.");
            }

            options["units"] = unit;
        }
    }

    /// <summary>Whether a command takes an option (without its dashes); null for a command Swarf doesn't have. For the
    /// test that runs every documented example's options through this check.</summary>
    public static bool? Takes(string command, string option) =>
        command is not ("ops" or "new") && !CommandNames.Contains(command) ? null
        : Options.GetValueOrDefault(command, []).Contains(option, StringComparer.OrdinalIgnoreCase) || (option == "read-outside" && command is not ("ops" or "new"));

    /// <summary>The commands that open a document.</summary>
    private static readonly HashSet<string> CommandNames = new(StringComparer.Ordinal)
    {
        "show", "describe", "how-sure", "check", "print-check", "fit-check", "add", "set", "import", "remember", "name", "delete", "duplicate", "move", "parameter",
        "suppress", "edit-in-place", "keep-as-copy", "settings", "table", "case", "function", "sketch", "sketch-add", "sketch-remove", "sketch-dimension",
        "render", "export",
    };

    private static async Task<string> Command(string command, AssistantTools tools, FileWorkspace workspace, List<string> rest, Dictionary<string, string> options, Action<int> exits) =>
        command switch
        {
            "show" => await tools.Show().ConfigureAwait(false),
            "describe" => await tools.Describe(Need(rest, 0, "a node")).ConfigureAwait(false),
            "check" => await tools.Check().ConfigureAwait(false),
            "how-sure" => await HowSure(tools, Need(rest, 0, "a node"), exits).ConfigureAwait(false),
            "print-check" => await tools.PrintCheck(Pairs(rest).GetValueOrDefault("face"), Pairs(rest).GetValueOrDefault("turn-exports")).ConfigureAwait(false),
            "fit-check" => await tools.FitCheck(Pairs(rest).GetValueOrDefault("bodies"), Pairs(rest).GetValueOrDefault("gap")).ConfigureAwait(false),
            "add" => await tools.Add(Need(rest, 0, "an operation"), Pairs(rest.Skip(1)), options.GetValueOrDefault("after"), options.GetValueOrDefault("into"),
                                     options.GetValueOrDefault("name")).ConfigureAwait(false),
            "set" => await tools.Set(Need(rest, 0, "a node"), Pairs(rest.Skip(1))).ConfigureAwait(false),
            "import" => await tools.Import(Need(rest, 0, "a file to import"), Embed(options.GetValueOrDefault("embed")), options.GetValueOrDefault("after"),
                                           options.GetValueOrDefault("name"), options.GetValueOrDefault("units")).ConfigureAwait(false),
            "remember" => await tools.Remember(Need(rest, 0, "a node"), rest.Count > 1 ? rest[1] : null).ConfigureAwait(false),
            "name" => await tools.Name(Need(rest, 0, "a node"), rest.Count > 1 ? string.Join(' ', rest.Skip(1)) : null).ConfigureAwait(false),
            "delete" => await tools.Delete(Need(rest, 0, "a node")).ConfigureAwait(false),
            "duplicate" => await tools.Duplicate(Need(rest, 0, "a node")).ConfigureAwait(false),
            "move" => await tools.Move(Need(rest, 0, "a node"), Need(rest, 1, "up, down, in or out")).ConfigureAwait(false),
            "parameter" => await tools.MakeParameter(Need(rest, 0, "a node"), OnOff(Need(rest, 1, "on or off"))).ConfigureAwait(false),
            "suppress" => await tools.Suppress(Need(rest, 0, "a node"), OnOff(Need(rest, 1, "on or off"))).ConfigureAwait(false),
            "edit-in-place" => await tools.EditInPlace(Need(rest, 0, "a node")).ConfigureAwait(false),
            "keep-as-copy" => await tools.KeepAsCopy(Need(rest, 0, "a node"), OnOff(Need(rest, 1, "on or off"))).ConfigureAwait(false),
            "settings" => tools.Settings(Pairs(rest).GetValueOrDefault("tolerance"), Pairs(rest).GetValueOrDefault("angle")),
            "table" => tools.Table(rest.Count > 0 && !rest[0].StartsWith("table=", StringComparison.Ordinal) ? rest[0] : null,
                                   rest.Count > 1 ? Pairs(rest.Skip(1).Where(r => !r.StartsWith("source=", StringComparison.Ordinal) && !r.StartsWith("mine=", StringComparison.Ordinal) && !r.StartsWith("table=", StringComparison.Ordinal))) : null,
                                   rest.FirstOrDefault(r => r.StartsWith("source=", StringComparison.Ordinal))?["source=".Length..],
                                   rest.FirstOrDefault(r => r.StartsWith("mine=", StringComparison.Ordinal))?["mine=".Length..],
                                   rest.FirstOrDefault(r => r.StartsWith("table=", StringComparison.Ordinal))?["table=".Length..]),
            "case" => await tools.AddCase(Need(rest, 0, "a node"), Need(rest, 1, "a case's value")).ConfigureAwait(false),
            "function" => tools.NewFunction(Need(rest, 0, "a name"), rest.Skip(1)),
            "sketch" => await tools.Sketch(Need(rest, 0, "a node")).ConfigureAwait(false),
            "sketch-add" => await tools.SketchAdd(Need(rest, 0, "a node"), string.Join('\n', rest.Skip(1))).ConfigureAwait(false),
            "sketch-remove" => await tools.SketchRemove(Need(rest, 0, "a node"), Need(rest, 1, "an id")).ConfigureAwait(false),
            "sketch-dimension" => await tools.SketchDimension(Need(rest, 0, "a node"), Need(rest, 1, "what it measures, such as \"length bottom\""),
                                                              Need(rest, 2, "a name"), Need(rest, 3, "a value")).ConfigureAwait(false),
            "render" => await Render(tools, rest, options).ConfigureAwait(false),
            "export" => await Export(tools, workspace, Need(rest, 0, "a format: csharp, stl, 3mf, gltf, step, brep, svg, dxf or csv"), options).ConfigureAwait(false),
            _ => throw new UsageException($"There is no command \"{command}\".\n\n{Usage}"),
        };

    // On or off, as a command's last word: a word it doesn't know is refused, never taken for off.
    private static bool OnOff(string word) => word.ToLowerInvariant() switch
    {
        "on" or "yes" or "true" => true,
        "off" or "no" or "false" => false,
        _ => throw new UsageException($"Say on or off, not \"{word}\"."),
    };

    private static async Task<string> HowSure(AssistantTools tools, string node, Action<int> exits)
    {
        var (said, came) = await tools.SureOf(node).ConfigureAwait(false);
        exits(came switch { CheckedAs.Wrong => FoundWrong, CheckedAs.NotFinished => NoAnswer, _ => 0 });
        return said;
    }

    private static async Task<string> Render(AssistantTools tools, List<string> rest, Dictionary<string, string> options)
    {
        var output = options.GetValueOrDefault("out") ?? throw new UsageException("swarf render needs --out PICTURE.png.");
        var (width, height) = (800, 600);
        if (options.GetValueOrDefault("size") is { } size)
        {
            var parts = size.ToLowerInvariant().Split('x');
            if (parts.Length != 2 || !int.TryParse(parts[0], out width) || !int.TryParse(parts[1], out height) || width is < 16 or > 4096 || height is < 16 or > 4096)
            {
                throw new UsageException($"--size is WIDTHxHEIGHT, from 16 to 4096, such as 800x600; not \"{size}\".");
            }
        }

        var node = rest.Count > 0 ? rest[0] : null;
        var drawn = await tools.Picture(node, options.GetValueOrDefault("view") ?? "iso", width, height).ConfigureAwait(false);
        var full = Path.GetFullPath(output);
        await File.WriteAllBytesAsync(full, drawn.Png).ConfigureAwait(false);
        return $"Drew {(node is null ? "the graph's result" : $"node {node}")} from the {options.GetValueOrDefault("view") ?? "iso"} view into {full}.{(drawn.Note is { } note ? " " + note : "")}";
    }

    private static async Task<string> Export(AssistantTools tools, FileWorkspace workspace, string format, Dictionary<string, string> options)
    {
        var output = Path.GetFullPath(options.GetValueOrDefault("out") ?? throw new UsageException("swarf export needs --out PATH: where to write the file. Nothing was written. (swarf.export-no-out)"));
        if (format.ToLowerInvariant() is "csharp" or "c#" or "cs")
        {
            await workspace.Settle().ConfigureAwait(false);
            var stem = Path.GetFileNameWithoutExtension(output);
            string code;
            try
            {
                code = Suppressing.CSharp(workspace.State, CSharpExport.Identifier(stem, "Model", pascal: true), workspace.Registry);
            }
            catch (ExportException e)
            {
                throw new ExportException(e.Code, e.In(workspace.State.Graph.Settings.Length)); // its lengths in the document's unit
            }

            await File.WriteAllTextAsync(output, code).ConfigureAwait(false);
            return $"Wrote the graph as C# to {output}." + (Suppressing.Said(workspace.State.Graph) is { } off ? $"\nWARNING {off} ({HandingOn.SuppressedCode})" : "") +
                   (Core.Operations.BuiltIn.FilesNamed(workspace.State.Graph) is { } files ? $"\nWARNING {files} (swarf.export-reads-files)" : "") +
                   (Suppressing.Uncoloured(workspace.State) is { } colours ? $"\nWARNING {colours} (swarf.export-not-worked-out)" : "");
        }

        if (AssistantTools.Format(format) is null)
        {
            throw new UsageException($"Export as csharp, stl, 3mf, gltf, step, brep, svg, dxf or csv; not \"{format}\". Nothing was written. (swarf.export-unknown-format)");
        }

        int? face = null;
        if (options.GetValueOrDefault("face") is { } f)
        {
            face = int.TryParse(f, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n)
                ? n : throw new UsageException($"--face takes a face's number, counted from 0 (0, 1, 2…), not \"{f}\". Nothing was written. (swarf.export-no-such-face)");
        }

        // The assistants' own export: the same rules, the same bytes, the same notes.
        return await tools.Export(format, output, options.GetValueOrDefault("node"), face, proof: options.GetValueOrDefault("proof")).ConfigureAwait(false);
    }

    private static bool? Embed(string? given) => given?.ToLowerInvariant() switch
    {
        null => null,
        "yes" or "true" => true,
        "no" or "false" => false,
        _ => throw new UsageException($"--embed is yes (keep the file in the document) or no (keep it by its path), not \"{given}\". Nothing was imported."),
    };

    private static string Need(List<string> args, int index, string what) =>
        index < args.Count ? args[index] : throw new UsageException($"This command needs {what}.\n\n{Usage}");

    private static Dictionary<string, string> Pairs(IEnumerable<string> args)
    {
        var pairs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var arg in args)
        {
            var equals = arg.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0)
            {
                throw new UsageException($"\"{arg}\" isn't PARAM=VALUE, such as radius=\"6 mm\".");
            }

            pairs[arg[..equals].Trim()] = arg[(equals + 1)..];
        }

        return pairs;
    }

    private static (List<string> Positional, Dictionary<string, string> Options) Split(IEnumerable<string> args)
    {
        var positional = new List<string>();
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var e = args.GetEnumerator();
        while (e.MoveNext())
        {
            if (e.Current.StartsWith("--", StringComparison.Ordinal))
            {
                var name = e.Current[2..];
                options[name] = e.MoveNext() ? e.Current : throw new UsageException($"--{name} needs a value.");
            }
            else
            {
                positional.Add(e.Current);
            }
        }

        return (positional, options);
    }
}

/// <summary>The command line was used wrongly; the message says how to use it.</summary>
public sealed class UsageException(string message) : Exception(message);
