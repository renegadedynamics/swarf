using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using InWords = Kerf.Swarf.Core.Values.InWords;
using ExportSettings = Kerf.Swarf.Core.Values.ExportSettings;
using PrintSettings = Kerf.Swarf.Core.Values.PrintSettings;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    // ----- The palette's contents: every operation, then the commands

    // The block the palette adds to, when opened from a block's add button; else after the selected node.
    private (Core.Graphs.NodeId Owner, string Block)? _into;

    private void Starter(string kind)
    {
        var into = _into;

        void Make(int sides)
        {
            // With a sketch open, it is drawn in that sketch (Commands.AddStarter); else, with one flat face picked, its
            // sketch is made on that face (D11 of docs/format-4.md); else it is a sketch of its own on XY.
            if (into is null && Store.State.Sketching is null && PicksPanel.Read(Store.State).Picks is { OneFlatFace: true } picks)
            {
                PicksPanel.StarterOn(Store, picks, kind, sides);
                return;
            }

            Store.Dispatch(s => Commands.AddStarter(s, Store.Registry, kind, sides, into));
        }

        if (kind != "Polygon")
        {
            Make(6);
            return;
        }

        int[] counts = [6, 3, 4, 5, 7, 8, 9, 10, 12];
        _palette.Choose([.. counts.Select(n => new PaletteItem($"{n} sides{(n switch { 3 => ", a triangle", 4 => ", a square", 6 => ", a hexagon", 8 => ", an octagon", _ => "" })}",
            "Polygon", Icons.PenLine, () => Make(n)))], "How many sides? 6 unless you choose…");
    }

    private void Add(string operation)
    {
        var into = _into;
        if (operation == Core.Operations.Flow.Sketch)
        {
            // A new sketch starts empty and opens in sketch mode (D11 of docs/format-4.md); with one face of a solid
            // picked, on that face.
            if (into is null && PicksPanel.Read(Store.State).Picks is { OneFlatFace: true } picks)
            {
                PicksPanel.SketchOn(Store, picks);
                return;
            }

            Store.Dispatch(s =>
            {
                var added = into is { } b ? Commands.AddInto(s, Store.Registry, operation, b.Owner, b.Block) : Commands.AddNode(s, Store.Registry, operation);
                return !ReferenceEquals(added.Graph, s.Graph) && added.Selected is { } id && added.Graph.Find(id)?.Node.Operation == Core.Operations.Flow.Sketch ? SketchCommands.Enter(added, id) : added;
            });
            return;
        }

        // A Hole with one flat face of a solid picked is Hole here, at the click on it (as a Sketch is drawn on it).
        if (operation == "op.hole" && into is null && PicksPanel.Read(Store.State).Picks is { OneFlatFace: true } holed &&
            PickActions.For(Store, holed, () => PicksPanel.Simplest(Store, holed), Model.ClickedAt(holed), HoleMade).FirstOrDefault(a => a.Id == "hole") is { } here)
        {
            here.Invoke(Say);
            return;
        }

        // A node that needs edges or faces chosen (a Fillet's, a Shell's: any selector with no rule yet) puts the view
        // straight into choosing them (D7 of docs/format-4.md), the picks made before it kept where they fit.
        Store.Dispatch(s => into is { } b ? Choose.Added(s, Commands.AddInto(s, Store.Registry, operation, b.Owner, b.Block), Store.Registry, Store.Search)
                                          : Commands.AddOn(s, Store.Registry, operation, Store.Search));
    }

    /// <summary>Opens the palette with a search typed (the guide's screenshots).</summary>
    internal void ShowPalette(string text) => _palette.Show(text);

    /// <summary>Everything the palette offers now, as it would list it: the guide's reference takes the shortcuts from here.</summary>
    public IReadOnlyList<PaletteItem> PaletteCommands() => PaletteItems();

    private IReadOnlyList<PaletteItem> PaletteItems()
    {
        var items = new List<PaletteItem>();
        var state = Store.State;
        // Where a node would go: the block the palette was opened for, else the selected node's. A sketch takes only its
        // own kinds of node and numbers, and its geometry and constraints go nowhere else (docs/sketch-nodes.md).
        var (owner, block) = _into is { } into ? (state.Graph.Find(into.Owner)?.Node, into.Block)
            : state.Selected is { } current && state.Graph.Find(current) is { Owners.Count: > 0 } here ? (here.Owners[^1].Owner, here.Owners[^1].Block)
            : (null, (string?)null);
        var sketch = owner?.Operation == Core.Operations.Flow.Sketch;
        foreach (var op in Store.Registry.Offered)
        {
            var fits = sketch ? Core.Sketching.SketchNodes.Allowed(op.Id) : !Core.Sketching.SketchNodes.InSketchOnly(op.Id);
            // An assembly takes parts and numbers, and a part nothing else. With one of its parts selected everything else is offered
            // too, as it goes just before the assembly (Commands.AddNode); not where the palette was opened for the assembly's own block.
            // A joint and its frames go in one too, or on its parts where they are picked.
            fits &= op.Id is Core.Operations.Flow.Part or Core.Operations.Flow.JointFrame or Core.Operations.Flow.Joint
                    ? Commands.AssemblyHere(state) is not null || owner?.Operation == Core.Operations.Flow.Assembly ||
                      op.Id != Core.Operations.Flow.Part && state.Picked.Any(p => PartPicks.PartAt(state, p.Item) is not null)
                : _into is null || Core.Operations.Flow.Misplaced(op, owner?.Operation) is null;
            if (fits)
            {
                items.Add(new PaletteItem(op.DisplayName, op.Category, op.Icon, () => Add(op.Id), Description: op.Documentation, Id: op.Id)
                {
                    Unavailable = OutsideTheSketch(state, op.Id),
                });
            }
        }

        // Starter sketches (docs/sketch-nodes.md, part 3): a sketch holding the shape, fully constrained, sized by name.
        // A polygon asks how many sides first. In sketch mode, the shape is drawn in the open sketch; with one flat face
        // picked, its sketch is on that face; each says which.
        var drawing = state.Sketching is { } open && state.Graph.Find(open.Node) is not null;
        if (!sketch || drawing)
        {
            var where = drawing ? "Drawn in the open sketch, centred on its origin" :
                PicksPanel.Read(state).Picks is { OneFlatFace: true } ? "A sketch on the picked face, centred on its origin" : "A sketch on XY, centred on the origin";
            foreach (var kind in Core.Sketching.Starters.Kinds)
            {
                var description = kind switch
                {
                    "Rectangle" => "a rectangle, sized by its width and height.",
                    "Circle" => "a circle, sized by its diameter.",
                    "Polygon" => "a regular polygon (you choose how many sides), sized by the radius to its corners.",
                    "Slot" => "a slot along X, sized by the distance between its ends' centres and their radius.",
                    "Trapezoid" => "a trapezoid, the same both sides, sized by its width, the width of its top and its height.",
                    _ => "a rectangle with rounded corners, sized by its width, height and corner radius.",
                };
                items.Add(new PaletteItem(kind, "Sketches", Icons.PenLine, () => Starter(kind), Description: $"{where}: {description}",
                                          Command: "starter." + kind.ToLowerInvariant().Replace(' ', '-')));
            }
        }

        // The graph's functions (C8): a call, and editing each. A function can't call itself.
        foreach (var f in state.Graph.Functions)
        {
            if (f.Id != state.Editing)
            {
                items.Add(new PaletteItem(f.Name, Core.Operations.Functions.Category, Icons.SquareFunction, () => Add(f.Id)) { Unavailable = OutsideTheSketch(state, f.Id) });
            }

            items.Add(new PaletteItem($"Edit the function {f.Name}", "Functions", Icons.Pencil, () => Store.Dispatch(s => Commands.EditFunction(s, f.Id))));
        }

        // The selected node's handles, typed at them in the view: what a drag does, from the keys (C26).
        items.AddRange(Model.HandleCommands());
        items.Add(new PaletteItem("New function", "Functions", Icons.SquareFunction, () => Store.Dispatch(s => Commands.NewFunction(s, "Function")), Command: "function.new"));
        if (state.Editing is not null)
        {
            items.Add(new PaletteItem("Back to the graph", "Functions", Icons.ArrowLeft, () => Store.Dispatch(s => Commands.EditFunction(s, null)), Command: "function.back"));
        }

        var selected = state.Selected;
        // Why a command on the selected node can't be done now: nothing is selected. One shape for every way in (the
        // palette, a menu, a key): the item says it, and each says the same.
        string? None(string what) => selected is null ? $"Nothing is selected to {what}: select a node first." : null;
        // What the command itself refuses for the selection now (a sketch's own line can't be suppressed, nodes not side
        // by side can't be duplicated together, a move past the top): asked, never restated, so the reason can't drift.
        string? Asked(Func<AppState, AppState> command) => command(state) is var after && !ReferenceEquals(after, state) &&
                                                           after.Refusal is { } refused && refused != state.Refusal ? refused : null;
        string? Moving(int by, MoveMode mode) => selected is { } id
            ? (Held(state, mode) is { } held ? Moves.Step(state, id, by, mode, held) : Unheld(state, mode)).Refused
            : None(mode == MoveMode.Splice ? "splice" : "move");
        string? Across(Func<AppState, Core.Graphs.NodeId, MoveMode, IReadOnlyList<Core.Graphs.NodeId>?, MoveOutcome> move, MoveMode mode) => selected is { } id
            ? (Held(state, mode) is { } held ? move(state, id, mode, held) : Unheld(state, mode)).Refused
            : None(mode == MoveMode.Splice ? "splice" : "move");
        items.AddRange(
        [
            new("Undo", "Edit", Icons.Undo2, () => Store.Dispatch(Commands.Undo), Command: "edit.undo"),
            new("Accept the assistant's changes", "Edit", Icons.Sparkles, () => Store.Dispatch(Commands.AcceptAll), Command: "edit.accept-assistant"),
            .. ChatCommands(),
            new("Redo", "Edit", Icons.Redo2, () => Store.Dispatch(Commands.Redo), Command: "edit.redo"),
            // In sketch mode Delete deletes what's selected in the sketch, never the node: the palette's entry is the key's.
            state.Sketching is null
                ? new("Delete the node", "Edit", Icons.Trash2, () => Ui.Observe(DeleteAsync()),
                    Description: "A node nothing uses goes at once. One that others use is asked about first: they are handed what it worked on, or their inputs are left missing. " +
                                 "With several selected, all of them, in one step and one question.", Command: "node.delete") { Asks = () => None("delete") ?? Asked(st => Commands.Delete(st, st.SelectedInOrder, Store.Registry)) }
                : new("Delete what's selected in the sketch", "Sketch", Icons.Trash2, () => Ui.Observe(SketchDeleteAsync()),
                    Description: "What's selected in the sketch (a point takes its line or curve, with what holds it), or the sketch's Number selected in the graph. Where something else uses it, you're asked first.", Command: "sketch.delete"),
            new("Duplicate the node", "Edit", Icons.Layers2, () => { if (selected is not null) Store.Dispatch(s => Commands.Duplicate(s, Store.Registry, s.SelectedInOrder)); },
                Description: "A copy directly below it, with its blocks. Nothing uses the copy until you give it to a node. With several selected, " +
                             "copies of them all together below the last, what they use of each other used among the copies.", Command: "node.duplicate") { Asks = () => None("duplicate") ?? Asked(st => Commands.Duplicate(st, Store.Registry, st.SelectedInOrder)) },
            // Naming the selected node in its row (F2, Enter where the node's keys act, a double-click on the name).
            new("Name the node", "Edit", Icons.Pencil, () => { if (Store.State.Selected is { } named) _graph.EditName(named); },
                Description: "Type a name for the selected node in its row: Enter keeps it, Esc puts it back. Other nodes use it by its id, so a rename changes nothing they use, and every path that names it is rewritten.", Command: "node.name")
            {
                Unavailable = None("name") ?? (state.Sketching is not null ? "In sketch mode a node is named in the graph after leaving the sketch: Finish first." : null),
            },
            // Suppress (D2 of docs/format-4.md): Ctrl+E switches the node selected either way; each entry here does what it says.
            new("Suppress the node", "Edit", Icons.ToggleLeft, () => Suppress(true),
                Description: "Switches it off without deleting it: the model is worked out as if it were deleted, every value it has kept. What used it is handed what it worked on; what needs it and has nothing else is off with it. " +
                             "With several selected, all of them; the key suppresses them all if any is on, and else switches them all back on.", Command: "node.suppress") { Asks = () => None("suppress") ?? Asked(st => Commands.Suppress(st, st.SelectedInOrder, true)) },
            new("Unsuppress the node", "Edit", Icons.ToggleRight, () => Suppress(false),
                Description: "Switches it back on: the model is worked out with it again, as it was, and what was off with it comes back. With several selected, all of them.", Command: "node.unsuppress")
            {
                Asks = () => selected is null ? "Nothing is selected to switch back on: select a suppressed node first." : Asked(st => Commands.Suppress(st, st.SelectedInOrder, false)),
            },
            // Each pass and call (C14, the code review's MUST 1): another pass of the loop the node is in shown, and every
            // instance under a loop or a call remembered, which, where any changed, is done from the inspector, after saying what.
            new("Show the pass after", "View", Icons.ArrowRight, () => Store.Dispatch(st => st.Selected is { } n ? Commands.ShowPass(st, n, +1) : st),
                Description: "Inside a loop, or on it: shows the loop's next pass, its results, selections and warnings, as if it were the last.", Command: "pass.next")
            {
                Unavailable = PassUnavailable(),
            },
            new("Show the pass before", "View", Icons.ArrowLeft, () => Store.Dispatch(st => st.Selected is { } n ? Commands.ShowPass(st, n, -1) : st),
                Description: "Inside a loop, or on it: shows the loop's pass before the one shown.", Command: "pass.previous")
            {
                Unavailable = PassUnavailable(),
            },
            new("Show each loop's last pass", "View", Icons.ArrowRight, () => Store.Dispatch(st => Commands.Show(st, null)),
                Description: "Shows every loop's last pass again, and each function previewed as chosen.", Command: "pass.last")
            {
                Unavailable = state.Showing is null ? "Each loop's last pass is shown already." : null,
            },
            new("Remember every pass or call", "Edit", Icons.Circle, () => Store.Dispatch(st => st.Selected is { } n ? Commands.RememberUnder(st, n).State : st),
                Description: "On a loop or a call: remembers what every pass, or the call's body, selects now, so each warns only if it changes again. " +
                             "Where any of them changed, it says which in the inspector first, and is done from there.", Command: "node.remember-all")
            {
                Unavailable = RememberAllUnavailable(),
            },
            // The key's own command (Ctrl+E): one binding of a toggle, which the two entries above are the states of, so a
            // key moved moves both (KeyTable.Follows).
            new(SuppressToggle, "Edit", Icons.ToggleLeft, ToggleSuppressed,
                Description: "Suppresses the selected node, or switches it back on if it's suppressed. With several selected, suppresses them all if any is on, and else switches them all back on.", Command: "node.suppress-toggle")
            {
                Asks = () => None("suppress") ?? Asked(st => Commands.Suppress(st, st.SelectedInOrder)),
            },
            // Group these and Ungroup (C15, proposed 23 November 2026): one undo step each, never changing the model.
            new(GroupTheseTitle, "Edit", Icons.Braces, () => Ui.Observe(GroupAsync()),
                Description: "Wraps the selected nodes, side by side, in a new group in their place, selected and open: one undo step. What used them reaches them in it " +
                             "(the group itself where it used its last shape, else a path such as group1.plate), so the model doesn't change.", Command: "node.group")
            {
                // Not worked out yet is no reason: the command works the graph out first (Grouping.RunAsync).
                Asks = () => None("group") ?? (Commands.PlanGroup(state, Store.Registry, state.SelectedInOrder) is { Waiting: false, Refused: var why } ? why : null),
            },
            new(UngroupTitle, "Edit", Icons.SquareDashed, () => Ui.Observe(UngroupAsync()),
                Description: "Lets the selected group's nodes out into its place and takes the group away: one undo step. What used the group as a shape uses its last shape; " +
                             "a path into it, the node it reached. Refused, saying why, where something uses the group as a whole.", Command: "node.ungroup")
            {
                Asks = () => Commands.PlanUngroup(state, Store.Registry).Refused,
            },
            new("Move the node up", "Edit", Icons.ArrowUp, () => Ui.Observe(MoveAsync(-1, MoveMode.Run)),
                Description: "With the whole run it is in, up past the nearest node they don't need, taking what they use along. What any node uses never changes. " +
                             "With several selected side by side, all of them, each with its run.", Command: "node.move-up") { Asks = () => Moving(-1, MoveMode.Run) },
            new("Move the node down", "Edit", Icons.ArrowDown, () => Ui.Observe(MoveAsync(1, MoveMode.Run)),
                Description: "With the whole run it is in, down past the nearest node that doesn't need them, pushing what uses them along. What any node uses never changes.", Command: "node.move-down") { Asks = () => Moving(1, MoveMode.Run) },
            new("Splice the node up", "Edit", Icons.ArrowUp, () => Ui.Observe(MoveAsync(-1, MoveMode.Splice)),
                Description: "The node alone, up one place, out of its run and chain and into the one there: what used it is handed what it worked on, it works on the node before its new place, and takes that node's place below. Asked first. " +
                             "One node only: with several selected, select one first.", Command: "node.splice-up") { Asks = () => Moving(-1, MoveMode.Splice) },
            new("Splice the node down", "Edit", Icons.ArrowDown, () => Ui.Observe(MoveAsync(1, MoveMode.Splice)),
                Description: "The node alone, down one place, out of its run and chain and into the one there, as splicing up does. Asked first.", Command: "node.splice-down") { Asks = () => Moving(1, MoveMode.Splice) },
            new("Move the node alone up", "Edit", Icons.ArrowUp, () => Ui.Observe(MoveAsync(-1, MoveMode.Carry)),
                Description: "Without its run, as it is: up past the nearest node it doesn't need, taking what it uses along. Nothing is re-linked, so its run may be left split; what any node uses never changes. " +
                             "With several selected side by side, those, without their runs.", Command: "node.move-alone-up") { Asks = () => Moving(-1, MoveMode.Carry) },
            new("Move the node alone down", "Edit", Icons.ArrowDown, () => Ui.Observe(MoveAsync(1, MoveMode.Carry)),
                Description: "Without its run, as it is: down past the nearest node that doesn't need it, pushing what uses it along. Nothing is re-linked; what any node uses never changes.", Command: "node.move-alone-down") { Asks = () => Moving(1, MoveMode.Carry) },
            new("Move the node alone into the block above", "Edit", Icons.ArrowRight, () => Ui.Observe(MoveAcrossAsync(Moves.In, MoveMode.Carry)),
                Description: "Without its run, as it is, into the last block of the node above it; references kept working.", Command: "node.move-alone-in") { Asks = () => Across(Moves.In, MoveMode.Carry) },
            new("Move the node alone out of its block", "Edit", Icons.ArrowLeft, () => Ui.Observe(MoveAcrossAsync(Moves.Out, MoveMode.Carry)),
                Description: "Without its run, as it is, out to just after the node holding it; references kept working.", Command: "node.move-alone-out") { Asks = () => Across(Moves.Out, MoveMode.Carry) },
            new("Ask again before surprises", "Edit", Icons.CircleHelp, AskAgain,
                Description: "Turns back on every question you chose not to be asked again, such as before splicing, or before deleting a node others use.", Command: "edit.ask-again"),
            new("Move the node into the block above", "Edit", Icons.ArrowRight, () => Ui.Observe(MoveAcrossAsync(Moves.In, MoveMode.Run)),
                Description: "With its run, into the last block of the node above the run, at its end, with what it uses; references kept working (group.node, list[2]).", Command: "node.move-in") { Asks = () => Across(Moves.In, MoveMode.Run) },
            new("Move the node out of its block", "Edit", Icons.ArrowLeft, () => Ui.Observe(MoveAcrossAsync(Moves.Out, MoveMode.Run)),
                Description: "With its run, out to just after the node holding it, with what uses it there; references kept working.", Command: "node.move-out") { Asks = () => Across(Moves.Out, MoveMode.Run) },
            new("Splice the node into the block above", "Edit", Icons.ArrowRight, () => Ui.Observe(MoveAcrossAsync(Moves.In, MoveMode.Splice)),
                Description: "Into the block above, spliced: what used it is handed what it worked on, so nothing outside needs to reach in. Asked first.", Command: "node.splice-in") { Asks = () => Across(Moves.In, MoveMode.Splice) },
            new("Splice the node out of its block", "Edit", Icons.ArrowLeft, () => Ui.Observe(MoveAcrossAsync(Moves.Out, MoveMode.Splice)),
                Description: "Out of its block, spliced into the chain after it. Asked first.", Command: "node.splice-out") { Asks = () => Across(Moves.Out, MoveMode.Splice) },
            .. ClipboardCommands(),
            new("New graph", "File", Icons.FilePlus, () => Ui.Observe(NewAsync()), Command: "file.new"),
            new("Open…", "File", Icons.FolderOpen, () => Ui.Observe(OpenAsync()), Command: "file.open"),
            .. RecentCommands(),
            new("Save", "File", Icons.Save, () => Ui.Observe(SaveAsync(false)), Command: "file.save"),
            new("Save as…", "File", Icons.Save, () => Ui.Observe(SaveAsync(true)), Command: "file.save-as"),
            // Imports (D19): the simple case is one action with nothing asked, or a file dropped on the window.
            new(ImportTitle, "File", Icons.FolderOpen, () => Ui.Observe(ImportAsync()),
                Description: "Brings a file in at true size: STEP or BREP as solids (a supplier's motor), STL, 3MF or glTF as a mesh with a report of its health (a part from a " +
                             "model site), SVG or DXF as a sketch to extrude (a logo, a laser file), a PNG or JPEG as a reference image to draw over. Or drop " +
                             "the file on the window. Kept in the document up to 2 MB, beside it by its path beyond.", Command: "file.import"),
            .. PictureCommands(),
            // Make editable (C28): an imported drawing turned into a sketch of its own geometry, worked out off the UI thread.
            new(Editable.Command, "Sketches", Icons.PenLine, () => Ui.Observe(MakeEditableAsync()), Description: Editable.Description, Command: "drawing.make-editable")
            {
                Unavailable = Editable.Unavailable(Store.State),
            },
            // The document's length unit (D8 of docs/format-4.md): a setting of the document, saved in it and undone as any edit.
            new("Lengths in millimetres", "File", Icons.SlidersHorizontal, () => Store.Dispatch(s => Commands.SetLengthUnit(s, Kerf.Swarf.Core.Values.NumberUnit.Millimetre)),
                Description: "The document's unit: a bare number typed into a length is in millimetres, and lengths are shown in them. " +
                             "Numbers already typed keep their units, so the model doesn't change.", Command: "file.lengths-mm"),
            new("Lengths in inches", "File", Icons.SlidersHorizontal, () => Store.Dispatch(s => Commands.SetLengthUnit(s, Kerf.Swarf.Core.Values.NumberUnit.Inch)),
                Description: "The document's unit: a bare number typed into a length is in inches, and lengths are shown in them. " +
                             "Numbers already typed keep their units, so the model doesn't change.", Command: "file.lengths-inches"),
            new("Export as C#…", "File", Icons.FileCode, () => Ui.Observe(ExportAsync()), Command: "export.csharp"),
            new("Export as STL… (for 3D printing)", "File", Icons.FileCode, () => Ui.Observe(ExportShapeAsync(ShapeFormat.Stl)), Command: "export.stl"),
            new("Export as 3MF… (for 3D printing)", "File", Icons.FileCode, () => Ui.Observe(ExportShapeAsync(ShapeFormat.ThreeMf)), Command: "export.3mf"),
            new("Export as glTF… (to show it: a web page, Blender)", "File", Icons.FileCode, () => Ui.Observe(ExportShapeAsync(ShapeFormat.Gltf)),
                Description: "A .glb file for a web page, a presentation or Blender: the same triangles as a 3MF's, each body with its name and a colour from the view's palette. " +
                             "glTF is in metres with Y up, and the file is written so, so it opens at true size and the right way up.", Command: "export.gltf"),
            new("Export as STEP… (for other CAD programs)", "File", Icons.FileCode, () => Ui.Observe(ExportShapeAsync(ShapeFormat.Step)), Command: "export.step"),
            new("Export as BREP… (for FreeCAD and Open CASCADE)", "File", Icons.FileCode, () => Ui.Observe(ExportShapeAsync(ShapeFormat.Brep)),
                Description: "The exact shape in Open CASCADE's own text format, which FreeCAD, build123d and CadQuery read. It holds no unit, no names and no colours: " +
                             "its numbers are millimetres. For any other CAD program, export as STEP.", Command: "export.brep"),
            new("Export with proof…", "File", Icons.FileCode, ExportWithProof,
                Description: "A STEP, a 3MF or an STL, once Kerf has checked the model closely: written only if it is proved, or written with what was found.", Command: "export.proof"),
            new("Export as SVG… (an outline at true size, for a laser)", "File", Icons.FileCode, () => Ui.Observe(ExportShapeAsync(ShapeFormat.Svg)),
                Description: "For a laser cutter, a vinyl cutter or a paper template: the selected sketch, or the one flat face picked, at true size in millimetres; lines, arcs and circles as they are, hairline strokes, construction left out.", Command: "export.svg"),
            new("Export as DXF… (an outline, for a laser or CAD)", "File", Icons.FileCode, () => Ui.Observe(ExportShapeAsync(ShapeFormat.Dxf)),
                Description: "For a laser cutter or another CAD program: the selected sketch, or the one flat face picked, in millimetres; lines, arcs, circles, ellipses and splines as entities, construction left out.", Command: "export.dxf"),
            new("Export as CSV… (a bill of materials, for a spreadsheet)", "File", Icons.FileText, () => Ui.Observe(ExportShapeAsync(ShapeFormat.Csv)),
                Description: "The selected Bill of materials, or the only one: each kind of part, how many, its volume and size in the document's unit, and which parts are of it. " +
                             "Add a Bill of materials of an assembly first.", Command: "export.csv"),
            .. ExportSettingCommands(),
            .. SlicerCommands(),
            .. PrintCommands(),
            new("Example: a bracket", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync()), Command: "example.bracket"),
            .. HeadCommands,
            new("Example: a link, sketched and extruded", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync(Examples.SketchedLink(), "Sketched link example")), Command: "example.sketched-link"),
            new("Example: a constrained sketch, a link", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync(Examples.ConstrainedLink(), "Constrained link example")), Command: "example.constrained-link"),
            new("Draw the selected sketch in the view", "Sketches", Icons.PenLine, () =>
            {
                if (SketchCommands.SketchFor(Store.State) is { } node)
                {
                    Store.Dispatch(s => SketchCommands.Enter(s, node));
                }
            }, Command: "sketch.draw")
            {
                Unavailable = SketchCommands.SketchFor(state) is null ? "Select a sketch, or a node in one, first: that's what is drawn in the view." : null,
            },
            .. SketchToolCommands(),
            .. SketchConstraintCommands(),
            new("Example: a plate of holes, made by a loop and a function", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync(Examples.HolePlate(), "Hole plate example")), Command: "example.hole-plate"),
            new("Example: a parametric spacer, its sizes in an inputs group", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync(Examples.Spacer(), "Spacer example")), Command: "example.spacer"),
            new("Example: a Gridfinity bin, its size in grid units", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync(Examples.GridfinityBin(), "Gridfinity bin example")), Command: "example.gridfinity-bin"),
            new("Example: a board mount with heat-set inserts", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync(Examples.InsertMount(), "Insert mount example")), Command: "example.insert-mount"),
            new("Example: a box with a lid that fits", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync(Examples.LiddedBox(), "Lidded box example")), Command: "example.lidded-box"),
            new("Example: a hinged box, put together as an assembly", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync(Examples.HingedBox(), "Hinged box example")), Command: "example.hinged-box"),
            new("Fit the model in the view", "View", Icons.Maximize, Model.FitAll, Command: "view.fit"),
            // The model's problems (the roadmap's "Legible failure"): the list under the view, stepping through it, and check.
            new("Check the model", "Check", Icons.Search, () => Ui.Observe(Model.Problems.CheckAsync()),
                Description: "What the assistants' check does, here: every error and warning, the root cause first with the nodes waiting on it, " +
                             "the graph's result, and any nodes an assistant changed that you haven't looked over.", Command: "check.model"),
            new("Problems, shown or hidden", "Check", Icons.CircleAlert, Model.Problems.Toggle,
                Description: "The list of every error and warning under the view, the root cause of each failure first. The count on the view's status line opens it too.", Command: "problems.toggle"),
            new("Next problem", "Check", Icons.ArrowDown, () => NextProblem(1),
                Description: "Selects the next problem's node and frames its places on the model; from a node waiting on a failure, the failure.", Command: "problems.next"),
            new("Previous problem", "Check", Icons.ArrowUp, () => NextProblem(-1),
                Description: "Selects the previous problem's node and frames its places on the model.", Command: "problems.previous"),
            new("Show the problem on the model", "Check", Icons.Maximize, Model.FrameProblem,
                Description: "Frames the view on the edges, faces or points the selected node's error or warning concerns.", Command: "problems.show"),
            new("Expand every node", "View", Icons.ChevronsUpDown, () => Store.Dispatch(Commands.ExpandAll),
                Description: "Shows every node's blocks: an if's branches, a loop's nodes, a group's or a list's.", Command: "view.expand-all"),
            new("Collapse every node", "View", Icons.ChevronsDownUp, () => Store.Dispatch(Commands.CollapseAll),
                Description: "Hides every node's blocks, as a graph opens. A collapsed node marks nodes inside that failed or are still being worked out.", Command: "view.collapse-all"),
            new("Expand the node", "View", Icons.ChevronDown, () => { if (selected is { } id) Store.Dispatch(s => Commands.Expand(s, id, true)); }, Command: "node.expand") { Unavailable = None("expand") },
            // As in a tree, and as its key always did: collapsed already, it goes up to the node holding it (C8).
            new("Collapse the node", "View", Icons.ChevronRight, () => Store.Dispatch(Commands.CollapseOrUp),
                Description: "Hides the selected node's blocks; if they're hidden, selects the node holding it.", Command: "node.collapse") { Unavailable = None("collapse") },
            new("Open the guide", "Help", Icons.BookOpen, () => Ui.Observe(HelpAsync()),
                Description: "The user guide: tutorials, how-to guides, and a page for every operation (the selected node's, if a node is selected).", Command: "help.guide"),
            new("Welcome", "Help", Icons.BookOpen, ShowWelcome, Description: "The welcome panel, with ways to begin.", Command: "help.welcome"),
            new("About Swarf", "Help", Icons.CircleHelp, ShowAbout, Description: "Swarf's version, Kerf's, the source and the licences.", Command: "help.about"),
            new(ReportTitle, "Help", Icons.CircleAlert, ReportAProblem,
                Description: "Makes a zip of your document, Swarf's fault log and the versions, shows you what it holds first, then opens a message to " +
                             "Swarf's maker in your mail program for you to attach it and send. Nothing is sent without you.", Command: "help.report"),
            new("Section across X", "View", Icons.Search, () => Model.Section(SectionAxis.X), Command: "view.section-x"),
            new("Section across Y", "View", Icons.Search, () => Model.Section(SectionAxis.Y), Command: "view.section-y"),
            new("Section across Z", "View", Icons.Search, () => Model.Section(SectionAxis.Z), Command: "view.section-z"),
            new("Section box", "View", Icons.Search, () => Model.SectionBox(),
                Description: "A box round the model, cutting away what's outside it; drag the handles on its faces.", Command: "view.section-box"),
            new("Section box round the picks", "View", Icons.Search, () =>
            {
                if (Store.State.Picked.Count == 0 || !Model.SectionBox(Store.State.Picked))
                {
                    ShowMessage("Pick some faces or edges first: the box goes round them.");
                }
            }, Description: "A section box round the picked faces and edges, a little larger, to look into one part of the model.", Command: "view.section-box-picks"),
            new("No section", "View", Icons.X, () => Model.Section(null), Command: "view.section-none"),
            .. Model.SurroundingsCommands(),
            new("Previous view", "View", Icons.Search, Model.Session.Back,
                Description: "Back to the view before the last orbit, pan, zoom or fit; the mouse's back button does the same.", Command: "view.back"),
            new("Next view", "View", Icons.Search, Model.Session.Forward,
                Description: "Forward again to a view gone back from.", Command: "view.forward"),
            new("Orthographic or perspective", "View", Icons.Search, () => Store.Dispatch(s => Commands.View(s, v => v with { Orthographic = !v.Orthographic })),
                Description: "Parallel lines stay parallel, as in a drawing; again for perspective.", Command: "view.orthographic"),
            new("Hidden edges dashed, or not", "View", Icons.Search, () => Store.Dispatch(s => Commands.View(s, v => v with { HiddenEdges = !v.HiddenEdges })), Command: "view.hidden-edges"),
            new("Peel the face under the cursor", "View", Icons.Search, Model.PeelHovered, Command: "view.peel"),
            new("Isolate the picked faces", "View", Icons.Search, Model.IsolatePicked, Command: "view.isolate"),
            new("Show all faces and shapes", "View", Icons.Search, () => Store.Dispatch(Commands.ShowAll),
                Description: "Shows the faces peeled away, the bodies hidden, and the shapes ghosted round a focused one.", Command: "view.show-all"),
            new(RestTitle, "View", Icons.Eye, Model.ToggleModelBehind,
                Description: "Behind the selected steps, the model as it finally is, Ghosted or Hidden: never picked or measured, so the steps stay " +
                             "what's looked at. In sketch mode, the model behind the sketch, which keeps a state of its own. Model in the view's bar does the same.",
                Command: "view.model-behind") { Asks = Model.RestUnavailable },
            new(GhostLookTitle, "View", Icons.Eye, Model.ShowGhostPanel,
                Description: "Ghost opacity, Keep colours and a Ghost tint, for the rest of the model and the model behind a sketch: this machine's preferences, " +
                             "never the file's.", Command: "view.ghost-look"),
            new(GhostColoursTitle, "View", Icons.Eye, () => Model.GhostLook = Model.GhostLook with { KeepColours = !Model.GhostLook.KeepColours },
                Description: "Each body's own colour, faded; again for ghosts drawn towards grey, so they read as not the thing worked on.", Command: "view.ghost-keep-colours"),
            new("Focus on the selected shape", "View", Icons.Search, Focus,
                Description: "One shape of a list or group solid and picked on, the others ghosted round it; again to show them all. " +
                             (_names.Of("view.focus") is { } focusKeys ? $"With a list shown, press {focusKeys} over the shape to focus on." : "With a list shown, point at the shape to focus on first."),
                Command: "view.focus"),
            // Measuring (the roadmap's "Measure and context"): what's picked is measured as it's picked; these keep it.
            new("Pin the measurement", "Measure", Icons.MoveRight, PinMeasurement,
                Description: "Keeps what the picks measure (a distance, an angle, a length) drawn in the view while you pick other things, " +
                             $"or with nothing picked the selected shape's size, up to {ViewMeasures.MostPinned}. Each is measured again when the model changes, " +
                             "and says so if what it measured is gone or could only be followed by its number. Not saved in the file.", Command: "measure.pin"),
            new("Clear the pinned measurements", "Measure", Icons.X, Model.Measures.Clear, Command: "measure.clear"),
            .. Model.Measures.Pinned.Select(p => new PaletteItem($"Unpin measurement {p.Number} ({(p.Measured.Problem is null ? p.Measured.Headline : p.State == PinState.Working ? "being measured" : "gone")})", "Measure",
                                                                 Icons.X, () => Model.Measures.Unpin(p.Number))),
            new("List everything under the cursor", "Select", Icons.Search, Model.Session.OpenStack, Command: "view.list-under"),
            // The keyboard pointer (pick by keys, C15): the mouse's pointer moved by keys, to pick, box and list by.
            new(Model.Session.KeyPointer ? "Put the keyboard pointer away" : "Pick with the keyboard: bring out the keyboard pointer", "Select", Icons.Search, Model.TogglePointer,
                Description: "A crosshair in the view that the arrows move: Enter clicks where it is (Shift+Enter adds), as the mouse's click does, " +
                             "and what's under it is named on the status line. A box starts from it, and the list of what's under it opens at it. " +
                             "Esc puts it away, and the arrows turn the view again.", Command: "view.pointer"),
            new("Box from the keyboard pointer", "Select", Icons.Search, Model.PointerBox,
                Description: "Its first corner where the keyboard pointer is; the arrows move the other. Enter takes what's wholly inside it (drawn left to right) " +
                             "or what it crosses (right to left), as a dragged box does; Shift+Enter adds, Ctrl+Enter toggles; Esc drops it.", Command: "view.pointer-box")
            {
                Unavailable = Model.PointerUnavailable,
            },
            // The list of faces, edges and vertices (pick by keys, piece C), a screen reader's way in to the model's elements.
            new(Model.Elements.IsVisible ? "Close the list of faces, edges and vertices" : "List the faces, edges and vertices", "Select", Icons.Search, Model.Elements.Toggle,
                Description: "Every face, edge and vertex of what the view shows, in measured words, as a list under the view: the arrows move along it, " +
                             "the one with the focus lit in the view; Enter picks it, Space adds it; Right opens a face's edges or an edge's faces. Esc closes it.",
                Command: "view.elements"),
            new("Jump the keyboard pointer to the next thing nearest", "Select", Icons.Search, Model.PointerJump,
                Description: "Each press goes to the next face, edge or vertex outward from where the pointer was, of what the selection filter allows and can be seen.",
                Command: "view.pointer-jump")
            {
                Unavailable = Model.PointerUnavailable,
            },
            new("Select similar", "Select", Icons.Search, () =>
            {
                if (PicksPanel.Read(Store.State).Picks is { } picks)
                {
                    PicksPanel.SelectSimilar(Store, picks);
                }
            }, Command: "select.similar"),
            new(SmoothRuns.Name, "Select", Icons.Route, () =>
            {
                if (Store.State.Choosing is not null)
                {
                    Store.Dispatch(s => SmoothRuns.Choosing(s, Store.Search));
                }
                else if (PicksPanel.Read(Store.State).Picks is { Of: Core.Selection.Selects.Edges } edges && PicksPanel.TakeSmoothRun(Store, edges) is { } said)
                {
                    Say(said);
                }
            }, Description: SmoothRuns.About, Command: "select.smooth-run")
            {
                Unavailable = state.Choosing is null && PicksPanel.Read(state).Picks is not { Of: Core.Selection.Selects.Edges } ? SmoothRuns.NothingPicked : null,
            },
            // Placing one part against another (the roadmap's phase 3): the pick's actions, so the palette, the panel and the
            // menu say the same, each always here, unavailable saying what to pick where the picks don't fit.
            .. PlacementCommands(state),
            new("Keys and navigation…", "View", Icons.SlidersHorizontal, ShowKeys,
                Description: "Change any command's key, and choose how the mouse and the touchpad move the view (as in another program you know). Kept on this computer, never in the document.", Command: "keys.page"),
            new("Light theme", "View", Icons.SunMoon, () => SetTheme(ThemeVariant.Light), Command: "view.theme-light"),
            new("Dark theme", "View", Icons.SunMoon, () => SetTheme(ThemeVariant.Dark), Command: "view.theme-dark"),
            new("Theme as the system's", "View", Icons.SunMoon, () => SetTheme(ThemeVariant.Default), Command: "view.theme-system"),
            new(ExplanationsTitle, "View", Icons.CircleHelp, () => SetLook(new(!_inspector.Look.Explained, _inspector.Look.Compact)),
                Description: "What each value means, in view under its name; or put away, and shown when you hover or press the name. Problems and warnings always show. Kept on this computer.",
                Command: "view.explanations"),
            new(CompactTitle, "View", Icons.SlidersHorizontal, () => SetLook(new(_inspector.Look.Explained, !_inspector.Look.Compact)),
                Description: "Smaller boxes, closer together, each beside its name, so more fits without scrolling; or with room for a finger. Kept on this computer.",
                Command: "view.compact-inspector"),
            .. ViewKeyCommands(state),
        ]);
        // Each with the key it has now: Swarf's own, or the maker's (KeyTable), so the palette, the menus, the tooltips and
        // the keys page show the same.
        return _keys.Apply([.. Remembering(items)], _labels);
    }

    // The graph's node keys that were off in sketch mode (the key switch's "when !sketching"), and what each does, as the
    // key's reason says it there. Only the key: the palette's and the menus' entries are as they were (C15's keys step 1).
    private static readonly Dictionary<string, string> OffInSketchMode = new(StringComparer.Ordinal)
    {
        ["node.duplicate"] = "duplicating", ["node.suppress"] = "suppressing", ["node.unsuppress"] = "switching back on",
        ["node.suppress-toggle"] = "suppressing", ["node.group"] = "grouping", ["node.ungroup"] = "ungrouping", ["node.copy"] = "copying",
        ["node.cut"] = "cutting", ["node.paste"] = "pasting",
    };

    /// <summary>The command's own name for Ctrl+E: suppress, or switch back on, whichever the selection needs.</summary>
    internal const string SuppressToggle = "Suppress or switch back on";

    /// <summary>The palette's names for wrapping the selection in a group and letting a group's nodes out.</summary>
    internal const string GroupTheseTitle = "Group these", UngroupTitle = "Ungroup";

    /// <summary>Why a node of <paramref name="operation"/> can't be added now: in sketch mode, anything but a sketch's own
    /// kinds of node, as it would go beside the sketch being drawn, the selection leaving it (C15, proposed: the base's
    /// palette added it there; a capital letter, now a key, would do it by accident).</summary>
    /// <summary>The placements of the picks (Put on that face, Make flush, Align axes) as palette commands: the pick's own
    /// actions where two faces on two parts are picked, or one face is; else each unavailable, saying what to pick.</summary>
    private IEnumerable<PaletteItem> PlacementCommands(AppState s)
    {
        var actions = PicksPanel.ReadPair(s) is { Pair: { } pair } ? PickActions.ForPair(Store, pair)
            : PicksPanel.Read(s).Picks is { Of: Core.Selection.Selects.Faces, Part: Kerf.Modeling.Part } picks ? PickActions.For(Store, picks, () => PicksPanel.Simplest(Store, picks))
            : [];
        const string pick = "Pick a face of the part to move, then Shift+click the face it goes against on the other part.";
        foreach (var (id, title, icon) in new[] { ("place-on", "Put on that face", Icons.Layers), ("place-flush", "Make flush", Icons.ScanLine), ("place-axes", "Align axes", Icons.CircleDot) })
        {
            var action = actions.FirstOrDefault(a => a.Id == id);
            // Titled from the picks where there is a pair ("Put lid on box"), so the palette says which part moves; found by
            // its id whatever the title, so its key and its place among the recently used stay put.
            yield return new PaletteItem(action is { Unavailable: null } ? action.Label : title, "Placing", icon, () => action?.Invoke(Say), Id: id,
                                         Command: "place." + id["place-".Length..])
            {
                Unavailable = action is null ? PicksPanel.ReadPair(s).Problem ?? pick : action.Unavailable,
                Description = id switch
                {
                    "place-on" => "The part picked first put on the face picked second, facing it, centre on centre (a lid on its box). It moves in the model; " +
                                  "Put on the bed is the way up a part prints.",
                    "place-flush" => "The part picked first moved along the second face's normal until the two faces are level, side by side.",
                    _ => "Two round faces' axes put in line, centre on centre: a peg in its hole.",
                },
            };
        }
    }

    internal static string? OutsideTheSketch(AppState s, string operation) =>
        s.Sketching is not null && !Core.Sketching.SketchNodes.Allowed(operation)
            ? "In sketch mode only the sketch's own geometry, constraints and numbers are added: finish or leave the sketch first (Finish, or Esc until out)."
            : null;

    /// <summary>
    /// In sketch mode, every constraint and dimension the solver supports (C20), each by its symbol and name, put on what's
    /// selected in the sketch: so each is reachable from the keyboard (the palette, then its name) as well as from the
    /// toolbar beside the selection. One that doesn't fit what's selected says what it needs, in the bar above the view.
    /// </summary>
    /// <summary>The titles of the commands the palette offers only in sketch mode (each constraint and dimension, D and Q's),
    /// from the one place the palette takes them, so the keys page and the guide can name them outside sketch mode.</summary>
    internal static IReadOnlyDictionary<string, string> SketchModeTitles { get; } =
        SketchCommands.Relations.ToDictionary(r => SwarfKeys.Relation(r.Id), r => $"{(r.IsDimension ? "Dimension" : "Constrain")}: {r.Name}", StringComparer.Ordinal)
            .Concat(new Dictionary<string, string>
            {
                ["sketch.dimension"] = "Sketch: Dimension what's selected",
                ["sketch.construction"] = "Sketch: Construction, or not",
                ["sketch.name"] = "Sketch: Name this point",
            }).ToDictionary(StringComparer.Ordinal);

    private IEnumerable<PaletteItem> SketchConstraintCommands()
    {
        if (Store.State.Sketching is null)
        {
            yield break;
        }

        foreach (var r in SketchCommands.Relations)
        {
            var id = r.Id;
            yield return new PaletteItem(SketchModeTitles[SwarfKeys.Relation(r.Id)], "Sketch", Icons.PenLine,
                () => Store.Dispatch(s => SketchCommands.Apply(s, Store.Registry, id)),
                // Its name, not its symbol: the palette's text is the app's typeface, which hasn't got ⊥ or ∥ (the view draws
                // those as lines).
                Description: $"{r.Name}, on {r.Needs} selected in the sketch.", Command: SwarfKeys.Relation(id));
        }

        // The common core's D and Q (C15): the dimension that fits what's selected, and construction, either way.
        var state = Store.State;
        yield return new PaletteItem(SketchModeTitles["sketch.dimension"], "Sketch", Icons.PenLine, () =>
            {
                // A guess among the dimensions that fit, so which one is said, with what else would.
                // Said only where it landed: a refusal (two points on top of each other, a parallel that can't be had) is the
                // bar's to say, never "added".
                if (SketchCommands.Dimensioning(Store.State) is { } chosen)
                {
                    Views.PickActions.Landing(Store, () => Store.Dispatch(s => SketchCommands.Apply(s, Store.Registry, chosen.Relation)), () => Model.ShowNote(chosen.Said));
                }
            },
            Description: "The size that fits what's selected: a line's length, a circle's diameter, an arc's radius, two points' or parallel lines' distance, two lines' angle; " +
                         "which one is said, with the others that would fit.", Command: "sketch.dimension")
        {
            Unavailable = SketchCommands.Dimensioning(state) is null
                ? "Nothing selected takes a dimension: select a line, a circle or an arc, two points, a point and a line, or two lines."
                : null,
        };
        // Construction for what's selected; with nothing selected, for what's drawn next (the bar's); never the bar's
        // quietly when what's selected can't be made construction.
        yield return new PaletteItem(SketchModeTitles["sketch.construction"], "Sketch", Icons.PenLine, () => Store.Dispatch(s =>
                s.Sketching is { Selected.Count: 0 } m ? SketchCommands.Construction(s, !m.Construction) : SketchCommands.Apply(s, Store.Registry, "construction")),
            Description: "What's selected made construction (a helper, not part of the faces), or made part of them again; with nothing selected, what's drawn next is " +
                         "construction, or not, as the bar's Construction.", Command: "sketch.construction")
        {
            Unavailable = SketchCommands.ConstructionWhyNot(state),
        };
        yield return new PaletteItem(SketchModeTitles["sketch.name"], "Sketch", Icons.PenLine, () => Store.Dispatch(s => SketchCommands.Apply(s, Store.Registry, SketchCommands.NameOffer)),
            Description: "A name on the selected point, for a loft to join it to the point of the same name on its next section (Join corners, At named points).", Command: "sketch.name")
        {
            Unavailable = SketchCommands.NameWhyNot(state),
        };
        yield return new PaletteItem("Change the dimension's value", "Sketch", Icons.Pencil, () => Store.Dispatch(s => SketchCommands.Apply(s, Store.Registry, "edit")),
            Description: "Type over the selected dimension's value, in its box where it's drawn (Enter, or double-click the value).", Command: "sketch.edit-dimension");
    }

    /// <summary>Steps to the next problem (F8) or the previous (Shift+F8), or says there are none.</summary>
    private void NextProblem(int by)
    {
        if (!Model.Problems.Step(by))
        {
            ShowMessage(Store.State.Evaluating ? "The model is still being worked out: no problems so far." : "There are no problems: every node worked.", error: false);
        }
    }

    /// <summary>Keeps the current measurement on screen (I), or says why it can't.</summary>
    private void PinMeasurement()
    {
        // M while choosing for a selector leaves choosing, keeping the rule shown, and pins nothing: the picks were the selector's, not a measurement. The view is then
        // the node's again, to measure.
        if (Store.State.Choosing is not null)
        {
            Store.Dispatch(Choose.Leave);
            return;
        }

        if (Model.PinMeasurement() is { } problem)
        {
            ShowMessage(problem);
        }
    }

    /// <summary>Focuses on a shape among others (Q), or says why it can't.</summary>
    private void Focus()
    {
        if (Model.Focus() is { } problem)
        {
            ShowMessage(problem);
        }
    }

    // ----- Keyboard

    /// <summary>
    /// Whether Backspace deletes the selected node, as Delete does: on a Mac, whose delete key arrives as Backspace (its
    /// Delete is fn+delete), so a Mac's list deletes with the key marked delete, as Mail's and Xcode's do. Elsewhere
    /// Backspace never deletes an item from a list (in Windows' Explorer it goes back), so it doesn't here. Tests set it,
    /// as the headless platform has a PC's keys.
    /// </summary>
    internal bool BackspaceDeletesNode { get; init; } = Ui.CommandIsCmd;

    // The window's keys, under the app's last line of defence (Ui.Run): a fault in what a key does is said, not left to
    // end the app.
    private void OnKey(object? sender, KeyEventArgs e) => Ui.Run(() => Keyed(e));

    /// <summary>
    /// A key pressed anywhere in the window, seen before the focused control sees it (C15, whose keys are whose). First
    /// the modal owners, in this order, each taking the key only if every one before it left it. Each is modal because
    /// something is under way that the key belongs to until it ends (a drag held, a box being typed in, a key being
    /// changed, a question waiting), so no row of the key table may take it from them, and the keys they take are fixed:
    /// <list type="number">
    /// <item>a handle being dragged in the view: Esc lets go of it, the model as it was, as the pointer is held there;</item>
    /// <item>a key being changed on the keys page: the key pressed is the new one, whatever it is;</item>
    /// <item>the banner: Esc answers a question about the document Cancel, wherever the focus is, and with the focus in the
    /// banner answers its question or dismisses its message;</item>
    /// <item>a drag in the graph: Esc cancels it, wherever the focus is, as the pointer is held in it;</item>
    /// <item>a reference image's two points being picked: Esc stops, the picture as it was;</item>
    /// <item>the box sketch mode's typing goes into, which takes a few keys a text box wouldn't (ModelView.EntryKey);</item>
    /// <item>the box a handle's value is typed into (ModelView.HandleEntryKey);</item>
    /// <item>a question waiting: the first Tab from outside the banner goes to its answers (C26);</item>
    /// <item>the focused control, for every key it has a use for, and for the node's keys wherever the focus isn't about
    /// the node (<see cref="Ui.Keeps(object?, KeyEventArgs)"/>, the one rule): only a text box's own rows of the key
    /// table reach a box being typed in;</item>
    /// <item>Enter while something is pending (D7): choosing for a selector keeps its rule, a spline being drawn is
    /// finished, the one dimension selected in sketch mode is opened to type over (<see cref="PendingEnter"/>), ahead of
    /// any key given Enter in the view;</item>
    /// <item>sketch mode's typing where the model has the keys: a figure starting a size, + and − stepping a polygon's
    /// sides or a pattern's count, each a key of one character, so only with the Single-letter keys switch on; and, with
    /// it off, Tab with the view focused starting a size, Shift+Tab or Esc leaving it (ModelView.SketchKey);</item>
    /// <item>a handle taken in the view: the arrows nudge it, Tab or a figure types it (ModelView.HandleKey).</item>
    /// </list>
    /// Then the key table (<see cref="KeyTable"/>), which has every other key Swarf has, Swarf's own and the maker's, in the
    /// contexts that apply now (<see cref="Lookup"/>).
    /// </summary>
    private void Keyed(KeyEventArgs e)
    {
        _pressed = e.KeySymbol; // what this press types, for the palette it may open (Echo)
        // A key pressed again with no release between is the key held (its repeat): the keyboard pointer speeds up on it.
        // Avalonia 12.1.6 marks no press as a repeat (KeyEventArgs has the key, its modifiers, symbol and place, nothing
        // more), so the window tells: a key-down with no key-up since, within HeldRepeat of the last, which is longer than
        // the slowest first delay and repeat any platform offers. A key-up the window never saw (let go in another window)
        // leaves a key marked held, so a press longer after its last than that isn't a repeat.
        var now = _clock.GetTimestamp();
        var repeat = _held.TryGetValue(e.Key, out var last) && _clock.GetElapsedTime(last, now) < HeldRepeat;
        // A key pressed with Cmd isn't kept: macOS sends no key-up for a key let go while Cmd is held.
        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            _held.Remove(e.Key);
        }
        else
        {
            _held[e.Key] = now;
        }
        Model.KeyHeld(e, down: true); // Alt held: sketch mode's preview infers nothing
        DragKeys(e, down: true);
        // What the maker's own layout prints on a figure or a punctuation key, learnt again at each press; where a label
        // changed, whatever names that key names it again.
        if (_labels.Learn(e))
        {
            ShowToolKeys();
        }

        if (Modal(e))
        {
            e.Handled = true;
            return;
        }

        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        var chord = KeyChord.Of(e);
        // A box being typed in keeps every key but the window's chords; a key the maker gave the text box's context is the
        // one other thing that reaches past it.
        if (chord is not null && Ui.KindOf(focused).Uses(focused).HasFlag(KeyUse.Everything) &&
            _keys.Find(chord, new KeyLookup([KeyContext.TextBox], ModelFocused: false, BackspaceDeletesNode)) is { } typing)
        {
            e.Handled = RunKey(typing);
            return;
        }

        if (Ui.Keeps(focused, e))
        {
            return;
        }

        var sketching = Store.State.Sketching is not null;
        var lookup = Lookup(focused);
        // The keyboard pointer and the list under it, ahead of Enter's pending owners: while the pointer is out Enter clicks
        // at it, and Esc, then Enter, reaches what Enter would otherwise do (C15).
        if (Model.PointerKey(e, Model.IsSurface(focused), repeat, Platform == KeyPlatform.Mac))
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && PendingEnter() ||
            sketching && Model.SketchKey(e, characters: lookup.ModelFocused && _keys.SingleLetters, tab: lookup.ViewFocused && !_keys.SingleLetters) || !sketching && Model.HandleKey(e))
        {
            e.Handled = true;
            return;
        }

        if (chord is null)
        {
            return;
        }

        if (_keys.Find(chord, lookup) is { } row)
        {
            e.Handled = RunKey(row);
        }
        else if (chord.SingleCharacter && !lookup.ModelFocused && !_saidWhereLettersAct && _keys.SingleLetters &&
                 _keys.Find(chord, lookup with { Contexts = [.. Store.State.Sketching is null ? [] : new[] { KeyContext.Sketching }, KeyContext.View, KeyContext.Everywhere], ModelFocused = true }) is not null)
        {
            // A key of one character pressed where it doesn't act (D1): said once, so a maker who expected it learns
            // where it acts, and never again this run.
            _saidWhereLettersAct = true;
            Say($"{Ui.Keys(chord.Label(_labels))} acts with the view or the graph focused.");
        }
    }

    // Whether the one-time words on where a key of one character acts have been said this run.
    private bool _saidWhereLettersAct;

    // The keys down now (pressed and not let go), each with when it was last pressed, to tell a held key's repeat from a fresh
    // press; and the longest gap between a held key's repeats: macOS's slowest first delay is about 1.8 s and GNOME's
    // accessibility settings allow 2 s, so 2.5 s is longer than any.
    private readonly Dictionary<Key, long> _held = [];
    internal static readonly TimeSpan HeldRepeat = TimeSpan.FromMilliseconds(2500);

    /// <summary>Enter's owners while something is pending (D7), ahead of any key given Enter: choosing keeps the rule
    /// shown; in sketch mode a spline being drawn is finished, else the one dimension selected opened to type over.</summary>
    private bool PendingEnter()
    {
        var sketching = Store.State.Sketching is not null;
        if (Store.State.Choosing is not null)
        {
            Store.Dispatch(Choose.Finish);
        }
        else if (sketching && SketchCommands.DrawingSpline(Store.State))
        {
            Store.Dispatch(st => SketchCommands.FinishSpline(st));
        }
        else if (sketching && Model.DimensionSelected)
        {
            Model.EditSelectedDimension();
        }
        else
        {
            return false;
        }

        return true;
    }

    // The modal owners before the focused control, in the order Keyed lists them.
    private bool Modal(KeyEventArgs e)
    {
        var esc = e.Key == Key.Escape;
        var plainEsc = esc && e.KeyModifiers == KeyModifiers.None;
        if (esc && Model.CancelHandleDrag())
        {
            return true;
        }

        if (KeysPage is { Capturing: true } page)
        {
            page.Take(e);
            return true;
        }

        if (plainEsc && BannerEscape() || esc && _graph.Dragging && Also(_graph.CancelDrag) || plainEsc && Model.StopScaling())
        {
            return true;
        }

        if (Store.State.Sketching is not null && Model.EntryFocused && Model.EntryKey(e))
        {
            return true;
        }

        return Model.HandleEntryFocused && Model.HandleEntryKey(e) || Answering(e);
    }

    private static bool Also(Action act)
    {
        act();
        return true;
    }

    /// <summary>Suppresses the selected node, or switches it back on (D2 of docs/format-4.md, "Suppress"): an ordinary
    /// edit, one undo step. A sketch's own lines can't be, and that is said.</summary>
    private void Suppress(bool on)
    {
        if (Store.State.Selected is not null)
        {
            Store.Dispatch(s => Commands.Suppress(s, s.SelectedInOrder, on));
        }
        else
        {
            ShowMessage(on ? "Nothing is selected to suppress: select a node first." : "Nothing is selected to switch back on: select a suppressed node first.", error: false);
        }
    }

    // With several selected, all of them: suppressed if any is on, else all switched back on (Commands.Suppress).
    private void ToggleSuppressed()
    {
        if (Store.State.SelectedNode is not null)
        {
            Store.Dispatch(s => Commands.Suppress(s, s.SelectedInOrder));
        }
    }

    /// <summary>
    /// The export tolerance's two named choices (the document's settings, D18: an edit, undone as any is), and what an
    /// export would come to at the tolerance it has: the choices for those who want them, while Export itself asks nothing.
    /// </summary>
    private PaletteItem[] ExportSettingCommands() =>
    [
        new(InUnit(InWords.Fixed("Export tolerance: fine, 0.01 mm")), "File", Icons.SlidersHorizontal, () => SetTolerance(ExportSettings.Default),
            Description: InUnit(InWords.Fixed("Facets no more than 0.01 mm off the true surface, and 15° between them (a small hole 48 sides): finer than any printer shows. New documents start here.")), Command: "export.tolerance-fine"),
        new(InUnit(InWords.Fixed("Export tolerance: coarse, 0.05 mm, for a large model")), "File", Icons.SlidersHorizontal, () => SetTolerance(ExportSettings.Coarse),
            Description: InUnit(InWords.Fixed("0.05 mm and 30° (a small hole 24 sides): about half the triangles of fine, still under a quarter of an FDM printer's layer; facets may show on a resin print.")), Command: "export.tolerance-coarse"),
        new("How large an export would be", "File", Icons.Search, () => Ui.Observe(SayExportSizeAsync()),
            Description: "Meshes the model at the document's tolerance and says its triangles and the size of the STL and the 3MF, writing nothing.", Command: "export.size"),
    ];

    /// <summary>
    /// Will it print (the roadmap's "Print checks"): the checks themselves, opened under the view; which way up the part
    /// prints put back as drawn; and whether exports turn it so. The face to print on is chosen on the face, with Put on
    /// the bed (PickActions), where it can be pointed at.
    /// </summary>
    /// <summary>The palette's Import…, by its title, which the synonyms and the absences name too.</summary>
    public const string ImportTitle = "Import… (STEP, FreeCAD, BREP, STL, 3MF, glTF, SVG, DXF, PNG, JPEG)";

    /// <summary>The palette's way to bring a picture in to draw over.</summary>
    public const string PictureTitle = "Reference image…";

    /// <summary>
    /// Reference images (the roadmap's "a reference image scaled by two points"): bringing a picture in, scaling it by two
    /// points picked on it (again, to rescale it), and hiding it in the view or showing it again. Every one is a command of
    /// the one shape, its reason said wherever it is chosen.
    /// </summary>
    private PaletteItem[] PictureCommands()
    {
        var s = Store.State;
        var selected = s.SelectedNode is { } node && ReferenceImages.Is(node) ? node : null;
        var hidden = selected is not null && s.View.HiddenPictures.Contains(selected.Id);
        return
        [
            new(PictureTitle, "File", Icons.FilePlus, () => Ui.Observe(ImportPictureAsync()),
                Description: "A picture (PNG or JPEG) laid on a plane to draw over: a photograph of a part, a scan of a drawing. Scale it by two points " +
                             "whose true distance you know. It is never part of the model: not exported, printed or picked. Or drop it on the window.", Command: "picture.import"),
            new(ReferenceImages.ScaleCommand, "Edit", Icons.Maximize, () => Model.ScaleByTwoPoints(Store.State.Selected!.Value),
                Description: "Click two points on the selected reference image, then type the true distance between them in its Distance: the picture " +
                             "is scaled so they lie that far apart. Again at any time to rescale it. Without a pointer, type the points and the distance in the inspector.", Command: "picture.scale")
            {
                Unavailable = ReferenceImages.Unavailable(s),
            },
            new(hidden ? "Show the reference image" : "Hide the reference image", "View", hidden ? Icons.Eye : Icons.EyeOff,
                () => Store.Dispatch(st => st.Selected is { } id ? ReferenceImages.Show(st, id, hidden) : st),
                Description: "Only the view: the picture stays in the document, and Show all faces and shapes brings it back.", Command: "picture.show-hide")
            {
                Unavailable = selected is null ? "Select a reference image first: this hides or shows it in the view." : null,
            },
        ];
    }

    // Words with their lengths carried, as this document says them.
    private string InUnit(string words) => InWords.In(words, LengthUnit);

    /// <summary>The palette's Check fit, as the menu names it.</summary>
    internal const string CheckFitTitle = "Check fit: do the parts overlap or touch?";

    private PaletteItem[] PrintCommands()
    {
        var print = Store.State.Graph.Settings.Print;
        string? AsDrawn() => print.IsAsDrawn ? "It prints as drawn already, its Z up. To print it on another face, pick the face and choose Put on the bed." : null;
        return
        [
            new("Print checks: will it print?", "Check", Icons.Search, () => Ui.Observe(Model.Print.OpenAndRunAsync()),
                Description: "Whether the part fits your printer's bed, what faces down steeply enough to droop or need supports (past 45° from vertical, or a flat ceiling too long to bridge), " +
                             "and what is thinner than your nozzle can lay (two of its lines), drawn on the model and listed. Advice from the geometry, not faults in the model.", Command: "print.checks"),
            new(CheckFitTitle, "Check", Icons.Layers, () => Ui.Observe(Model.Fit.OpenAndRunAsync()),
                Description: InUnit(InWords.Fixed("Whether the parts overlap (and by how much), touch, or come closer than the least gap you want between parts printed together (0.2 mm to start), " +
                                                 "from the exact solids: a list's items, or a part's several solids. With faces picked on two parts, those two only. Drawn on the model and listed.")), Command: "print.check-fit"),
            new("Print as drawn, Z up", "Check", Icons.ArrowUp, () => Store.Dispatch(s => Commands.SetPrint(s, s.Graph.Settings.Print with { Face = null })),
                Description: "Puts the model's own −Z back on the bed: the print checks and exports take the part as it is drawn.", Command: "print.as-drawn") { Unavailable = AsDrawn() },
            new(print.TurnExports ? "Export as drawn, not turned for printing" : "Turn exports for printing", "Check", Icons.SlidersHorizontal,
                () => Store.Dispatch(s => Commands.SetPrint(s, s.Graph.Settings.Print with { TurnExports = !s.Graph.Settings.Print.TurnExports })),
                Description: "Whether STL, 3MF, glTF, STEP and BREP exports turn the part the way up it prints (a setting of the document, undone as any edit). " +
                             "On, the slicer gets it the right way up; off, as drawn, and the checks still use the way up you chose.", Command: "print.turn-exports")
            {
                Unavailable = print.IsAsDrawn ? "It prints as drawn, so there's nothing to turn: Put on the bed, on a flat face, chooses another way up." : null,
            },
        ];
    }

    private void SetTolerance(ExportSettings choice)
    {
        Store.Dispatch(s => Commands.SetExport(s, choice));
        var now = Store.State.Graph.Settings.Export;
        ShowMessage($"Exports of this document are made to a tolerance of {InWords.In(BodyMeshes.Tolerance(now), Store.State.Graph.Settings)} and an angle of {Core.Values.NumberValue.Format(now.Degrees)}° now (undo with Ctrl+Z).", error: false);
    }

    /// <summary>What an export of the model would come to, worked out as an export is (off the UI thread, cancellable),
    /// written to nothing.</summary>
    private async Task SayExportSizeAsync()
    {
        if (await WriteExportAsync(ShapeFormat.ThreeMf, withHidden: false) is not var (file, s))
        {
            return;
        }

        var stl = 84 + 50L * file.Triangles;
        var label = Tree.Label(s.Graph, file.Node);
        ShowMessage($"Exported now, {label}'s result would be {Size(file, ShapeFormat.ThreeMf, s.Graph.Settings.Export, s.Graph.Settings.Length)} as 3MF, " +
                    $"{(stl >= 1_000_000 ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{stl / 1e6:0.0} MB") : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{stl / 1e3:0} KB"))} as STL. " +
                    "A coarser tolerance makes fewer triangles (\"Export tolerance: coarse\").", error: false,
                    warning: file.Warnings.Count > 0);
    }

    /// <summary>
    /// "Open in slicer" and the choice of slicer, where the head can start one (the desktop; <see cref="Slicer"/>). Absent
    /// in the browser, which can't start a program: there the 3MF export, a download, is the way to a slicer.
    /// </summary>
    private PaletteItem[] SlicerCommands()
    {
        if (Slicer is not { } slicer)
        {
            return [];
        }

        var chosen = slicer.Chosen().Slicer;
        return
        [
            new("Open in slicer", "File", Icons.FolderOpen, () => Ui.Observe(OpenInSlicerAsync()),
                Description: $"Exports the model as 3MF, each body named, and opens it in {chosen?.Name ?? "the system's program for 3MF"}. Again overwrites it, so the slicer can load it again.", Command: "slicer.open"),
            .. slicer.Installed.Select(found => new PaletteItem($"Slicer: use {found.Name}", "File", Icons.SlidersHorizontal, () =>
            {
                slicer.Choose(found);
                ShowMessage($"Open in slicer opens files in {found.Name} on this computer now.", error: false);
            }, Description: found.Path)),
            new("Slicer: use the system's program for 3MF", "File", Icons.SlidersHorizontal, () =>
            {
                slicer.Choose(null);
                ShowMessage("Open in slicer opens files with the program this computer opens a 3MF with now.", error: false);
            }, Command: "slicer.use-system"),
        ];
    }

    /// <summary>Commands a head adds to the palette: the desktop's registering of .swarf files and setting up Claude.</summary>
    public List<PaletteItem> HeadCommands { get; } = [];

    /// <summary>The chat's palette items, where the head has a chat.</summary>
    private PaletteItem[] ChatCommands() => Chat is null ? [] :
    [
        new("Chat with Claude", "Assistants", Icons.Sparkles, ToggleChat, Command: "chat.open"),
        new("Showcase: watch Claude design a link (a recording)", "Assistants", Icons.Sparkles, () => Ui.Observe(ShowcaseAsync()), Command: "chat.showcase"),
    ];

    // Why the selected node has no pass to step to: none selected, not in or on a loop, or the loop not worked out yet.
    private string? PassUnavailable()
    {
        var s = Store.State;
        return s.Selected is not { } n ? "Select a node in a loop, or the loop, first."
            : Ways.IsLoop(s.Graph.Find(n)?.Node.Operation ?? "") || Ways.Container(s.Graph, n) is { } c && Ways.IsLoop(s.Graph.Find(new NodeId(c))?.Node.Operation ?? "")
                ? null
                : "The selected node isn't in a loop, nor one.";
    }

    // Why every instance under the selected node can't be remembered from here: not a loop or a call, nothing worked out,
    // or some changed, which the inspector says before remembering them (C14, the code review's MUST 1).
    private string? RememberAllUnavailable()
    {
        var s = Store.State;
        if (s.SelectedNode is not { } node || !(Ways.IsLoop(node.Operation) || s.Graph.Function(node.Operation) is not null))
        {
            return "Select a loop or a call of a function first.";
        }

        var summary = Commands.RememberingUnder(s, node.Id);
        return summary.Instances == 0 ? "Nothing under it is worked out yet."
            : summary.Changed.Count > 0 ? $"{summary.Changed.Count} of them changed: the inspector says which, and remembers them all from there, once you have looked."
            : null;
    }
}
