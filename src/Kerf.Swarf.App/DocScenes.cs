using Avalonia.Styling;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App;

/// <summary>
/// The user guide's screenshots (docs/user-guide.md: screenshots are made, not taken): each scene puts the app in a state
/// the guide shows, in the light theme. The browser build runs one when its address asks (?scene=window), and says when
/// it's ready; tools/web/guide-screens.mjs photographs it in headless Chrome, view and all.
/// </summary>
public static class DocScenes
{
    public const string Ready = "Swarf docs: ready";

    private static readonly Dictionary<string, Func<MainView, Task>> Scenes = new(StringComparer.Ordinal)
    {
        // Getting started: the window with an example open and a row selected.
        ["window"] = async v =>
        {
            await v.OpenExampleAsync();
            Select(v, "bracket");
        },
        // The welcome, as a first run shows it.
        ["welcome"] = v =>
        {
            v.ShowWelcome();
            return Task.CompletedTask;
        },
        // Tutorial 1, a bracket (Examples.Bracket): the sheet as it grows, row by row.
        ["bracket-plate"] = v => Example(v, Examples.Bracket(), rows: 1, select: 1),
        ["bracket-corners-picked"] = async v =>
        {
            await Example(v, Examples.Bracket(), rows: 1, select: 1);
            Pick(v, 1, SelectorOf.Edges, ".ParallelTo(Axis.Z)");
        },
        ["bracket-corners"] = v => Example(v, Examples.Bracket(), rows: 2, select: 2),
        ["bracket-boss"] = v => Example(v, Examples.Bracket(), rows: 5, select: 5),
        ["bracket-bore"] = v => Example(v, Examples.Bracket(), rows: 7, select: 7),
        ["bracket-rounded"] = v => Example(v, Examples.Bracket(), rows: 8, select: 8),
        ["bracket-finished"] = v => Example(v, Examples.Bracket(), rows: 11, select: 11),

        // Tutorial 2, a link from a sketch (Examples.SketchedLink).
        ["link-outline"] = v => Example(v, Examples.SketchedLink(), rows: 4, select: 4),
        ["link-profile"] = v => Example(v, Examples.SketchedLink(), rows: 7, select: 7),
        ["link-extruded"] = v => Example(v, Examples.SketchedLink(), rows: 8, select: 8),
        ["link-finished"] = v => Example(v, Examples.SketchedLink(), rows: 12, select: 12),

        // Tutorial 3, a constrained sketch (Examples.ConstrainedLink): sketch mode, what's free, the finished link.
        ["sketch-mode"] = async v =>
        {
            await Example(v, Examples.ConstrainedLink(), rows: 2, select: 2);
            v.Store.Dispatch(s => SketchCommands.Enter(s, s.Sheet.Rows[1].Id));
        },
        ["sketch-free"] = async v =>
        {
            // The slot without its equal radii: the right arc's size is free, drawn blue.
            var sheet = Examples.ConstrainedLink();
            var outline = sheet.Rows[1];
            var drawing = ((Literal)outline.Arguments["drawing"]).Value is TextValue t ? t.Text : "";
            var unfinished = string.Join('\n', drawing.Split('\n').Where(line => line.Trim() != "equal left right"));
            sheet = sheet with { Rows = sheet.Rows.SetItem(1, outline.WithArgument("drawing", new Literal(new TextValue(unfinished)))) };
            await Example(v, sheet, rows: 2, select: 2);
            v.Store.Dispatch(s => SketchCommands.Enter(s, s.Sheet.Rows[1].Id));
        },
        ["constrained-link"] = v => Example(v, Examples.ConstrainedLink(), rows: 3, select: 3),

        // Tutorial 4, make it parametric (Examples.Spacer).
        ["spacer"] = v => Example(v, Examples.Spacer(), rows: 6, select: 6),
        ["spacer-longer"] = async v =>
        {
            await Example(v, Examples.Spacer(), rows: 6, select: 6);
            var length = v.Store.State.Sheet.Rows[0].Block("properties")!.Rows.Single(r => r.Name == "length");
            v.Store.Dispatch(s => Commands.SetArgument(s, length.Id, "value", new Literal(new NumberValue(100, Dimension.Length))));
        },

        // Tutorial 5, patterns and programs (Examples.HolePlate).
        ["hole-plate"] = v => Example(v, Examples.HolePlate(), rows: 6, select: 6),

        // The palette, searching.
        ["palette"] = async v =>
        {
            await v.OpenExampleAsync();
            v.ShowPalette("fillet");
        },
    };

    public static IReadOnlyCollection<string> Names => Scenes.Keys;

    /// <summary>Runs a scene, waits until the sheet is evaluated and the view shows it, and says so on the console.</summary>
    public static async Task Run(MainView view, string name)
    {
        if (!Scenes.TryGetValue(name, out var scene))
        {
            Console.WriteLine($"Swarf docs: no scene \"{name}\"; there are {string.Join(", ", Scenes.Keys)}.");
            return;
        }

        MainView.SetTheme(ThemeVariant.Light);
        try
        {
            await scene(view);
            await Settled(view);
            // The whole model in view, as F does: a change can leave the camera where the old model was.
            if (view.Store.State.Sketching is null)
            {
                view.Model.FitAll();
                await Settled(view);
            }
        }
        catch (Exception e)
        {
            // Loud: the screenshot tool stops on this rather than waiting, and says why.
            Console.WriteLine($"Swarf docs: failed {name}: {e.Message}");
            return;
        }

        Console.WriteLine($"{Ready} {name}");
    }

    /// <summary>Until the sheet is evaluated and the view shows it, a few times over, as each can start the other.</summary>
    private static async Task Settled(MainView view)
    {
        for (var i = 0; i < 3; i++)
        {
            await Task.WhenAll(view.Store.Idle, view.Model.Shown);
            await Task.Delay(200);
        }
    }

    /// <summary>An example's first rows (each refers only to rows before it), opened as a maker would have them, with one
    /// selected (by its place, from 1) so the view and the inspector show it.</summary>
    private static async Task Example(MainView view, Sheet example, int rows, int select)
    {
        var sheet = example with { Rows = [.. example.Rows.Take(rows)] };
        await view.OpenExampleAsync(sheet, "Example");
        var row = view.Store.State.Sheet.Rows[select - 1];
        view.Store.Dispatch(s => Commands.Select(s, row.Id));
        await Settled(view);
    }

    /// <summary>Picks a row's edges or faces in the view by a selector, as clicking them does: the picks panel shows
    /// what's picked and what can be done with it.</summary>
    private static void Pick(MainView view, int place, SelectorOf of, string steps)
    {
        var row = view.Store.State.Sheet.Rows[place - 1];
        if (view.Store.State.ResultOf(row.Id) is not PartValue { Part: var part })
        {
            throw new InvalidOperationException($"Row {place} has no solid to pick on.");
        }

        var selector = SelectorSteps.Parse(steps);
        var numbers = of == SelectorOf.Edges
            ? part.Edges().Select((e, i) => (Picked: selector.Edges(part).Any(x => x.IsSame(e)), i)).Where(x => x.Picked).Select(x => x.i)
            : part.Faces().Select((f, i) => (Picked: selector.Faces(part).Any(x => x.IsSame(f)), i)).Where(x => x.Picked).Select(x => x.i);
        var kind = of == SelectorOf.Edges ? ElementKind.Edge : ElementKind.Face;
        view.Store.Dispatch(s => Commands.Pick(s, numbers.Select(n => new ElementRef(row.Id.Value, kind, n)).ToHashSet()));
    }

    /// <summary>Selects the row of a name, as clicking it in the sheet does.</summary>
    private static void Select(MainView view, string name)
    {
        var row = view.Store.State.Sheet.Rows.FirstOrDefault(r => r.Name == name)
                  ?? throw new InvalidOperationException($"No row named {name} for the scene.");
        view.Store.Dispatch(s => Commands.Select(s, row.Id));
    }
}
