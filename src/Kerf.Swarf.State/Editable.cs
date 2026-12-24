using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using static System.FormattableString;

namespace Kerf.Swarf.State;

/// <summary>
/// <b>Make editable</b> (C28, proposed 23 November 2026): an imported drawing turned into an ordinary sketch of Swarf's own
/// geometry, in its place, one undo step, so that what used the drawing uses the sketch and the model is the same
/// (<see cref="EditableDrawing"/>, which makes it and checks it). It no longer follows its file, and says so; the file goes
/// with the node where it was kept in the document, and the maker is told whether anything else still keeps it.
/// <para>
/// The work (reading the file, making the sketch, solving it and comparing it with the drawing) is bounded but may take a
/// second on a large drawing, so the app does it off the UI thread (<see cref="Work"/>) and gives the store only the answer
/// (<see cref="Apply"/>), which is refused where the node has changed meanwhile: the store never waits on it.
/// </para>
/// </summary>
public static class Editable
{
    /// <summary>The command's words, everywhere it is offered: the palette, the node's menu and the inspector.</summary>
    public const string Command = "Make editable";

    /// <summary>What the command does, as its help says it.</summary>
    public const string Description =
        "Turns the selected imported drawing (SVG or DXF) into a sketch of its own lines, arcs, circles, ellipses and splines, where it is, to change in " +
        "sketch mode: move a hole, widen a slot. Each curve stays exactly the file's, its ends joined where they meet, and a hole stays a hole. It no longer follows its file.";

    /// <summary>
    /// Why the selected node can't be made editable now, in the maker's words, or null where it can: one imported drawing,
    /// switched on, its file read and its sketch worked out, outside sketch mode.
    /// </summary>
    public static string? Unavailable(AppState s)
    {
        if (s.Sketching is not null)
        {
            return "Finish or leave the sketch first.";
        }

        if (s.SelectedNode is not { } node)
        {
            return "Nothing is selected to make editable: select an imported drawing (an SVG or a DXF) first.";
        }

        var name = Telling.Name(s.Graph, node.Id);
        if (s.Selection.Several)
        {
            return "Several nodes are selected: Make editable turns one imported drawing at a time into a sketch. Select one.";
        }

        if (node.Operation != BuiltIn.ImportDrawingId)
        {
            return $"{name} isn't an imported drawing: Make editable turns an SVG or a DXF brought in with Import… into a sketch.";
        }

        if (node.Suppressed)
        {
            return $"{name} is suppressed: switch it back on first, so its file is read.";
        }

        if (Importing.FileOf(node) is not { Content: not null })
        {
            return $"{name}'s file hasn't been read, so its curves aren't known: its node says why.";
        }

        return s.ResultOf(node.Id) switch
        {
            null => $"{name} is being worked out: make it editable once it is shown.",
            ErrorValue => $"{name} has no sketch to make editable: its node says why.",
            _ => null,
        };
    }

    /// <summary>The work, for any thread: the drawing as the node has it now, made a sketch, or why not. Stops when asked.
    /// What Kerf throws on the way is Swarf's fault, said so, never its words.</summary>
    public static (EditableDrawing.Made? Made, ErrorValue? Refused) Work(Node node, CancellationToken cancellationToken = default)
    {
        try
        {
            return EditableDrawing.Of(node, cancellationToken);
        }
        catch (Exception e) when (Core.KerfFaults.Catches(e, asWas: e is ArgumentException or InvalidOperationException or ArithmeticException, out var threw))
        {
            // A bug in Kerf is said as Kerf's (C10); Kerf refusing what Swarf asked of it is Swarf's fault, as Swarf made
            // what it asked from the drawing.
            if (threw == Core.KerfThrew.Bug)
            {
                return (null, ErrorValue.Of(Core.KerfFaults.Of(e, "the drawing made editable", asked: true)));
            }

            return (null, new ErrorValue(Core.Values.FaultCodes.EditableFailed,
                "The drawing couldn't be made editable: Kerf failed on the way. This is a fault in Swarf, not in the file; please report it.")
            {
                Try = "Keep it fixed to its file, and draw over it in a sketch of your own.",
            });
        }
    }

    /// <summary>
    /// The answer of <see cref="Work"/> on <paramref name="worked"/> given to the store: the sketch in the node's place, one
    /// edit, saying what it became and what it no longer is; or the refusal, in the maker's words with its code. Refused,
    /// changing nothing, where the node is no longer as it was worked on (changed, undone, deleted meanwhile).
    /// </summary>
    public static AppState Apply(AppState s, Node worked, (EditableDrawing.Made? Made, ErrorValue? Refused) answer)
    {
        if (s.Graph.Find(worked.Id)?.Node is not { } now || !(ReferenceEquals(now, worked) || Equals(now, worked)))
        {
            return s with { Refusal = $"{Telling.Name(s.Graph, worked.Id)} changed while it was being made editable, so nothing was changed: choose {Command} again. (swarf.editable-changed)" };
        }

        if (answer.Made is not { } made)
        {
            var refused = answer.Refused ?? new ErrorValue(Core.Values.FaultCodes.EditableFailed, "It couldn't be made editable, and Swarf can't say why: a fault in Swarf; please report it.");
            return s with { Refusal = $"{refused.Carrying.Message}{(refused.Carrying.Try is { } t ? " " + t : "")} ({refused.Code}){Warnings(refused.Warnings)}" };
        }

        var after = s.Graph.Replace(made.Sketch);
        return Commands.Edit(s, after, worked.Id, new Told { Said = Said(s.Graph, after, worked, made) });
    }

    /// <summary>The command whole, on this thread: for the command line, the assistants and the tests.</summary>
    public static AppState Make(AppState s, CancellationToken cancellationToken = default)
    {
        if (Unavailable(s) is { } why)
        {
            return s with { Refusal = why };
        }

        var node = s.SelectedNode!;
        return Apply(s, node, Work(node, cancellationToken));
    }

    // What the edit says, kept with it in the undo history: what the drawing became, what holds it, and that it no longer
    // follows its file, with what became of the file.
    private static string Said(Graph before, Graph after, Node import, EditableDrawing.Made made)
    {
        var name = Telling.Name(after, import.Id);
        var t = made.Tally;
        var file = Importing.FileOf(import)!;
        var held = new List<string>();
        if (t.Coincident > 0)
        {
            held.Add(Invariant($"its ends joined where the file's meet ({t.Coincident:N0} coincident)"));
        }

        if (t.Horizontal + t.Vertical > 0)
        {
            var lines = new List<string>();
            if (t.Horizontal > 0)
            {
                lines.Add(Invariant($"{t.Horizontal:N0} horizontal"));
            }

            if (t.Vertical > 0)
            {
                lines.Add(Invariant($"{t.Vertical:N0} vertical"));
            }

            held.Add($"the lines level or upright in the file held so ({string.Join(", ", lines)})");
        }

        var words = new List<string>
        {
            $"Made {name} editable: it is a sketch now, of {t.Words}{(held.Count > 0 ? ", with " + string.Join(" and ", held) : "")}; nothing else is held, so the rest is free to drag.",
        };

        words.Add(t.EveryClosedPath
            ? "Its Faces from is Every closed path, so a curve inside another is a hole, as in the drawing."
            : "Its Faces from is Every region, as its faces meet side by side: every area its curves enclose is a face, as in the drawing.");
        if (t.Shared > 0)
        {
            words.Add(Invariant($"{(t.Shared == 1 ? "A side" : $"{t.Shared:N0} sides")} the file draws twice, once for each face that has {(t.Shared == 1 ? "it" : "them")}, {(t.Shared == 1 ? "is" : "are")} drawn once, which both faces share."));
        }

        if (t.Outlined > 0)
        {
            words.Add(Invariant($"{(t.Outlined == 1 ? "A face" : $"{t.Outlined:N0} faces")} the drawing makes of shapes together (filled shapes united, ") +
                      $"outlines that cross, a shape kept by its fill rule) {(t.Outlined == 1 ? "is" : "are")} drawn by {(t.Outlined == 1 ? "its" : "their")} outline: the pieces of the file's curves that bound {(t.Outlined == 1 ? "it" : "them")}.");
        }

        if (t.NoFace > 0)
        {
            words.Add(Invariant($"{(t.NoFace == 1 ? "A closed path" : $"{t.NoFace:N0} closed paths")} of filled shapes that bound{(t.NoFace == 1 ? "s" : "")} no face {(t.NoFace == 1 ? "is" : "are")} left out."));
        }

        if (t.Construction > 0)
        {
            words.Add(Invariant($"{(t.Construction == 1 ? "An outline with no fill is a construction line" : $"{t.Construction:N0} outlines with no fill are construction lines")}, as in the drawing, ") +
                      "which a sketch leaves out of its result: an SVG or DXF export of it no longer draws them.");
        }

        if (made.LeftOut.Count > 0)
        {
            words.Add($"What the import left out of {file.Name} ({string.Join(", ", made.LeftOut.Select(k => Invariant($"{k.Value:N0} {k.Key}")))}) isn't in it either.");
        }

        // The file: kept in the document only by the nodes that name it, so it goes with this one unless another keeps it too.
        var others = ImportFiles.Files(after).Where(f => f.Node.Id != import.Id && Same(f.File, file)).Select(f => Telling.Name(after, f.Node.Id)).Distinct(StringComparer.Ordinal).ToList();
        var follows = $"It no longer follows {file.Name}";
        words.Add(file.IsEmbedded
            ? others.Count == 0
                ? $"{follows}, and {file.Name} is no longer kept in the document (undo brings both back)."
                : $"{follows}; {file.Name} stays in the document, as {string.Join(", ", others)} {(others.Count == 1 ? "keeps" : "keep")} it too."
            : others.Count == 0
                ? $"{follows}: the document no longer reads it from {file.Path}, and the file itself is left where it is."
                : $"{follows}; the document still reads it from {file.Path} for {string.Join(", ", others)}.");
        return string.Join(" ", words) + Warnings(made.Warnings);
    }

    // What Kerf warned of in the work (EditableDrawing gathers it, as this work is no node's), said after the rest, each with
    // its code, never dropped.
    private static string Warnings(IReadOnlyList<Notice> warnings) =>
        warnings.Count == 0 ? "" : " Kerf warned while making it: " + string.Join(" ", warnings.Select(w => $"{w.Carrying.Message}{(w.Carrying.Try is { } t ? " " + t : "")} ({w.Code})"));

    // Whether two nodes keep one file: the same content kept in the document, or the same path.
    private static bool Same(FileValue a, FileValue b) =>
        a.IsEmbedded && b.IsEmbedded ? a.Hash == b.Hash : !a.IsEmbedded && !b.IsEmbedded && string.Equals(a.Path, b.Path, StringComparison.Ordinal);
}
