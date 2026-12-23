using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    /// <summary>
    /// Sketch mode's tools in the palette, by the names a maker would type ("Sketch: Fillet", and other programs' words for
    /// each in <see cref="PaletteSynonyms"/>), so each is reachable from the keyboard as well as from the bar and its
    /// letter. Chosen outside sketch mode, the selected sketch (or the nearest above) is opened to draw in first; with no
    /// sketch to open, it says so.
    /// </summary>
    private IEnumerable<PaletteItem> SketchToolCommands()
    {
        // Each tool's keys are the key table's (its sketching rows), so a key the maker changes is the one the words name.
        foreach (var (tool, label) in ModelView.SketchTools)
        {
            var keys = _keys.Shown(SwarfKeys.Tool(tool), _labels);
            yield return new PaletteItem($"Sketch: {label}", "Sketch", Icons.PenLine, () => ChooseSketchTool(s => SketchCommands.Tool(s, tool)),
                Description: $"{ToolDescription(tool)}{(keys is null ? "" : $" In sketch mode, press {Ui.Keys(keys)}.")}", Command: SwarfKeys.Tool(tool));
        }

        // Pattern and offset (C20): from the bar and here; Pattern in a line has Shift+I, a row of the key table as any.
        foreach (var (tool, label, _) in ModelView.CopyingTools)
        {
            yield return new PaletteItem($"Sketch: {label}", "Sketch", Icons.PenLine, () => ChooseSketchTool(s => SketchCommands.Tool(s, tool)),
                Description: $"{ToolDescription(tool)} Select what to copy first.", Command: SwarfKeys.Tool(tool));
        }

        yield return new PaletteItem("Sketch: Mirror about the X axis", "Sketch", Icons.PenLine, () => ChooseSketchTool(s => SketchCommands.MirrorAboutAxis(s, horizontal: true)),
            Description: "Mirror what's selected in the sketch about the X axis, through the origin: a fixed construction line is drawn along it.", Command: "sketch.mirror-x");
        yield return new PaletteItem("Sketch: Mirror about the Y axis", "Sketch", Icons.PenLine, () => ChooseSketchTool(s => SketchCommands.MirrorAboutAxis(s, horizontal: false)),
            Description: "Mirror what's selected in the sketch about the Y axis, through the origin: a fixed construction line is drawn along it.", Command: "sketch.mirror-y");
        yield return new PaletteItem("Sketch: Polygon round its circle, or in it", "Sketch", Icons.PenLine,
            () => ChooseSketchTool(s => SketchCommands.Circumscribe(s, s.Sketching is { Circumscribed: false })),
            Description: "Whether the Polygon tool's sides touch its construction circle (sized across the flats, as a nut is) or its corners lie on it (across the corners).", Command: "sketch.polygon-circumscribed");
    }

    /// <summary>
    /// Deletes what's selected in sketch mode (Delete, a Mac's delete key, or the bar's Delete), as a delete in the graph
    /// is: where something else uses what goes (a Number a dimension takes, a named dimension another uses), asked first,
    /// with the same question and "Don't ask again"; else at once. With nothing to delete, the bar says so.
    /// </summary>
    internal Task SketchDeleteAsync() => SketchCommands.DeletionOf(Store.State, Store.Registry) is null
        ? Task.FromResult(Store.Dispatch(s => SketchCommands.Delete(s, Store.Registry)))
        : AskThenApplyAsync(s => SketchCommands.DeletionOf(s, Store.Registry), s => SketchCommands.Delete(s, Store.Registry));

    // A tool chosen from the palette: in sketch mode at once; else in the sketch selected, or the nearest above it, opened
    // to draw in first; with none, said.
    private void ChooseSketchTool(Func<AppState, AppState> choose)
    {
        if (Store.State.Sketching is null)
        {
            if (SketchCommands.SketchFor(Store.State) is not { } node)
            {
                ShowMessage("Select a sketch to draw in first (or add one: Sketch, from the palette), then choose the tool.", error: false, warning: true);
                return;
            }

            Store.Dispatch(s => SketchCommands.Enter(s, node));
        }

        Store.Dispatch(choose);
    }

    private static string ToolDescription(SketchTool tool) => tool switch
    {
        SketchTool.Select => "Select lines, arcs, circles and points to constrain, dimension, mirror or delete.",
        SketchTool.Line => "Draw lines, each starting where the last ended.",
        SketchTool.Rectangle => "Draw a rectangle from one corner to the opposite one.",
        SketchTool.CentreRectangle => "Draw a rectangle from its centre to a corner, held symmetric about its centre.",
        SketchTool.Circle => "Draw a circle from its centre.",
        SketchTool.Arc => "Draw an arc from its centre, its start, then its end.",
        SketchTool.ThreePointArc => "Draw an arc from its start to its end, through a third point.",
        SketchTool.TangentArc => "Draw an arc carrying on smoothly from the end of a line or an arc.",
        SketchTool.Point => "Draw a point: where a hole goes.",
        SketchTool.Ellipse => "Draw an ellipse from its centre, the end of one axis, then how far the other reaches, its axes construction lines.",
        SketchTool.Spline => "Draw a smooth curve steered by the control points you click; Enter or a double-click finishes it, a click on the first point closes it.",
        SketchTool.Polygon => "Draw a regular polygon of any number of sides, from its centre, held regular by equal sides and a construction circle.",
        SketchTool.Slot => "Draw a slot from the centres of its ends.",
        SketchTool.RoundedRectangle => "Draw a rectangle with rounded corners.",
        SketchTool.Fillet => "Round a corner where two lines meet with an arc tangent to both, of a radius you type or drag.",
        SketchTool.Mirror => "Mirror what's selected about a line, the copies held symmetric to the originals.",
        SketchTool.Trim => "Take away the piece of a line, arc or circle you click, up to where it crosses others.",
        SketchTool.PatternLine => "Copy what's selected in a line as a pattern whose count stays a value to change: the copies follow what they copy, and can be held to and dimensioned from.",
        SketchTool.PatternCircle => "Copy what's selected round a point as a pattern whose count stays a value to change, all the way round: a ring of holes.",
        SketchTool.Offset => "Offset a chain of lines and arcs (or a circle) to one side, held by its distance, which you can change later: a wall from a profile.",
        SketchTool.ModelEdge => "Make an edge of the model, shown behind the sketch, a model edge: held where the model puts it, for the sketch to be held to and dimensioned from, and followed when the model changes.",
        _ => "Carry a line or an arc on to the next thing it meets, joined there.",
    };
}
