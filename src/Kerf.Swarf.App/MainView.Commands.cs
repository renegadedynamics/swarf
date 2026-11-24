using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Export;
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
                return added.Selected is { } id && added.Graph.Find(id)?.Node.Operation == Core.Operations.Flow.Sketch ? SketchCommands.Enter(added, id) : added;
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
        Store.Dispatch(s => Choose.Added(s, into is { } b ? Commands.AddInto(s, Store.Registry, operation, b.Owner, b.Block) : Commands.AddNode(s, Store.Registry, operation), Store.Registry, Store.Search));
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
        foreach (var op in Store.Registry.All.Where(o => o.Category != Core.Operations.BuiltIn.ExpressionCategory)) // those are only in expressions
        {
            var fits = sketch ? Core.Sketching.SketchNodes.Allowed(op.Id) : !Core.Sketching.SketchNodes.InSketchOnly(op.Id);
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
                    _ => "a rectangle with rounded corners, sized by its width, height and corner radius.",
                };
                items.Add(new PaletteItem(kind, "Sketches", Icons.PenLine, () => Starter(kind), Description: $"{where}: {description}"));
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
        items.Add(new PaletteItem("New function", "Functions", Icons.SquareFunction, () => Store.Dispatch(s => Commands.NewFunction(s, "Function"))));
        if (state.Editing is not null)
        {
            items.Add(new PaletteItem("Back to the graph", "Functions", Icons.ArrowLeft, () => Store.Dispatch(s => Commands.EditFunction(s, null))));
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
            new("Undo", "Edit", Icons.Undo2, () => Store.Dispatch(Commands.Undo), "Ctrl+Z"),
            new("Accept the assistant's changes", "Edit", Icons.Sparkles, () => Store.Dispatch(Commands.AcceptAll)),
            .. ChatCommands(),
            new("Redo", "Edit", Icons.Redo2, () => Store.Dispatch(Commands.Redo), Ui.Keys("Ctrl+Y", mac: "Cmd+Shift+Z")),
            // In sketch mode Delete deletes what's selected in the sketch, never the node: the palette's entry is the key's.
            state.Sketching is null
                ? new("Delete the node", "Edit", Icons.Trash2, () => Ui.Observe(DeleteAsync()), "Delete",
                    Description: "A node nothing uses goes at once. One that others use is asked about first: they are handed what it worked on, or their inputs are left missing. " +
                                 "With several selected, all of them, in one step and one question.") { Asks = () => None("delete") ?? Asked(st => Commands.Delete(st, st.SelectedInOrder, Store.Registry)) }
                : new("Delete what's selected in the sketch", "Sketch", Icons.Trash2, () => Ui.Observe(SketchDeleteAsync()), "Delete",
                    Description: "What's selected in the sketch (a point takes its line or curve, with what holds it), or the sketch's Number selected in the graph. Where something else uses it, you're asked first."),
            new("Duplicate the node", "Edit", Icons.Layers2, () => { if (selected is not null) Store.Dispatch(s => Commands.Duplicate(s, Store.Registry, s.SelectedInOrder)); },
                "Ctrl+D",
                Description: "A copy directly below it, with its blocks. Nothing uses the copy until you give it to a node. With several selected, " +
                             "copies of them all together below the last, what they use of each other used among the copies.") { Asks = () => None("duplicate") ?? Asked(st => Commands.Duplicate(st, Store.Registry, st.SelectedInOrder)) },
            // Naming the selected node in its row (F2, Enter where the node's keys act, a double-click on the name).
            new("Name the node", "Edit", Icons.Pencil, () => { if (Store.State.Selected is { } named) _graph.EditName(named); }, "F2",
                Description: "Type a name for the selected node in its row: Enter keeps it, Esc puts it back. Other nodes use it by its id, so a rename changes nothing they use, and every path that names it is rewritten.")
            {
                Unavailable = None("name") ?? (state.Sketching is not null ? "In sketch mode a node is named in the graph after leaving the sketch: Finish first." : null),
            },
            // Suppress (D2 of docs/format-4.md): Ctrl+E switches the node selected either way; each entry here does what it says.
            new("Suppress the node", "Edit", Icons.ToggleLeft, () => Suppress(true), Ui.Keys("Ctrl+E"),
                Description: "Switches it off without deleting it: the model is worked out as if it were deleted, every value it has kept. What used it is handed what it worked on; what needs it and has nothing else is off with it. " +
                             "With several selected, all of them; the key suppresses them all if any is on, and else switches them all back on.") { Asks = () => None("suppress") ?? Asked(st => Commands.Suppress(st, st.SelectedInOrder, true)) },
            new("Unsuppress the node", "Edit", Icons.ToggleRight, () => Suppress(false), Ui.Keys("Ctrl+E"),
                Description: "Switches it back on: the model is worked out with it again, as it was, and what was off with it comes back. With several selected, all of them.")
            {
                Asks = () => selected is null ? "Nothing is selected to switch back on: select a suppressed node first." : Asked(st => Commands.Suppress(st, st.SelectedInOrder, false)),
            },
            // The key's own command (Ctrl+E): one binding of a toggle, which the two entries above are the states of, so a
            // key moved moves both (KeyTable.Follows).
            new(SuppressToggle, "Edit", Icons.ToggleLeft, ToggleSuppressed, Ui.Keys("Ctrl+E"),
                Description: "Suppresses the selected node, or switches it back on if it's suppressed. With several selected, suppresses them all if any is on, and else switches them all back on.")
            {
                Asks = () => None("suppress") ?? Asked(st => Commands.Suppress(st, st.SelectedInOrder)),
            },
            // Group these and Ungroup (C15, proposed 23 November 2026): one undo step each, never changing the model.
            new(GroupTheseTitle, "Edit", Icons.Braces, () => Ui.Observe(GroupAsync()), Ui.Keys("Ctrl+G"),
                Description: "Wraps the selected nodes, side by side, in a new group in their place, selected and open: one undo step. What used them reaches them in it " +
                             "(the group itself where it used its last shape, else a path such as group1.plate), so the model doesn't change.")
            {
                // Not worked out yet is no reason: the command works the graph out first (Grouping.RunAsync).
                Asks = () => None("group") ?? (Commands.PlanGroup(state, Store.Registry, state.SelectedInOrder) is { Waiting: false, Refused: var why } ? why : null),
            },
            new(UngroupTitle, "Edit", Icons.SquareDashed, () => Ui.Observe(UngroupAsync()), Ui.Keys("Ctrl+Shift+G"),
                Description: "Lets the selected group's nodes out into its place and takes the group away: one undo step. What used the group as a shape uses its last shape; " +
                             "a path into it, the node it reached. Refused, saying why, where something uses the group as a whole.")
            {
                Asks = () => Commands.PlanUngroup(state, Store.Registry).Refused,
            },
            new("Move the node up", "Edit", Icons.ArrowUp, () => Ui.Observe(MoveAsync(-1, MoveMode.Run)), "Alt+Up",
                Description: "With the whole run it is in, up past the nearest node they don't need, taking what they use along. What any node uses never changes. " +
                             "With several selected side by side, all of them, each with its run.") { Asks = () => Moving(-1, MoveMode.Run) },
            new("Move the node down", "Edit", Icons.ArrowDown, () => Ui.Observe(MoveAsync(1, MoveMode.Run)), "Alt+Down",
                Description: "With the whole run it is in, down past the nearest node that doesn't need them, pushing what uses them along. What any node uses never changes.") { Asks = () => Moving(1, MoveMode.Run) },
            new("Splice the node up", "Edit", Icons.ArrowUp, () => Ui.Observe(MoveAsync(-1, MoveMode.Splice)), "Alt+Shift+Up",
                Description: "The node alone, up one place, out of its run and chain and into the one there: what used it is handed what it worked on, it works on the node before its new place, and takes that node's place below. Asked first. " +
                             "One node only: with several selected, select one first.") { Asks = () => Moving(-1, MoveMode.Splice) },
            new("Splice the node down", "Edit", Icons.ArrowDown, () => Ui.Observe(MoveAsync(1, MoveMode.Splice)), "Alt+Shift+Down",
                Description: "The node alone, down one place, out of its run and chain and into the one there, as splicing up does. Asked first.") { Asks = () => Moving(1, MoveMode.Splice) },
            new("Move the node alone up", "Edit", Icons.ArrowUp, () => Ui.Observe(MoveAsync(-1, MoveMode.Carry)), "Ctrl+Shift+Up",
                Description: "Without its run, as it is: up past the nearest node it doesn't need, taking what it uses along. Nothing is re-linked, so its run may be left split; what any node uses never changes. " +
                             "With several selected side by side, those, without their runs.") { Asks = () => Moving(-1, MoveMode.Carry) },
            new("Move the node alone down", "Edit", Icons.ArrowDown, () => Ui.Observe(MoveAsync(1, MoveMode.Carry)), "Ctrl+Shift+Down",
                Description: "Without its run, as it is: down past the nearest node that doesn't need it, pushing what uses it along. Nothing is re-linked; what any node uses never changes.") { Asks = () => Moving(1, MoveMode.Carry) },
            new("Move the node alone into the block above", "Edit", Icons.ArrowRight, () => Ui.Observe(MoveAcrossAsync(Moves.In, MoveMode.Carry)), "Ctrl+Shift+Right",
                Description: "Without its run, as it is, into the last block of the node above it; references kept working.") { Asks = () => Across(Moves.In, MoveMode.Carry) },
            new("Move the node alone out of its block", "Edit", Icons.ArrowLeft, () => Ui.Observe(MoveAcrossAsync(Moves.Out, MoveMode.Carry)), "Ctrl+Shift+Left",
                Description: "Without its run, as it is, out to just after the node holding it; references kept working.") { Asks = () => Across(Moves.Out, MoveMode.Carry) },
            new("Ask again before surprises", "Edit", Icons.CircleHelp, AskAgain,
                Description: "Turns back on every question you chose not to be asked again, such as before splicing, or before deleting a node others use."),
            new("Move the node into the block above", "Edit", Icons.ArrowRight, () => Ui.Observe(MoveAcrossAsync(Moves.In, MoveMode.Run)), "Alt+Right",
                Description: "With its run, into the last block of the node above the run, at its end, with what it uses; references kept working (group.node, list[2]).") { Asks = () => Across(Moves.In, MoveMode.Run) },
            new("Move the node out of its block", "Edit", Icons.ArrowLeft, () => Ui.Observe(MoveAcrossAsync(Moves.Out, MoveMode.Run)), "Alt+Left",
                Description: "With its run, out to just after the node holding it, with what uses it there; references kept working.") { Asks = () => Across(Moves.Out, MoveMode.Run) },
            new("Splice the node into the block above", "Edit", Icons.ArrowRight, () => Ui.Observe(MoveAcrossAsync(Moves.In, MoveMode.Splice)), "Alt+Shift+Right",
                Description: "Into the block above, spliced: what used it is handed what it worked on, so nothing outside needs to reach in. Asked first.") { Asks = () => Across(Moves.In, MoveMode.Splice) },
            new("Splice the node out of its block", "Edit", Icons.ArrowLeft, () => Ui.Observe(MoveAcrossAsync(Moves.Out, MoveMode.Splice)), "Alt+Shift+Left",
                Description: "Out of its block, spliced into the chain after it. Asked first.") { Asks = () => Across(Moves.Out, MoveMode.Splice) },
            .. ClipboardCommands(),
            new("New graph", "File", Icons.FilePlus, () => Ui.Observe(NewAsync()), "Ctrl+N"),
            new("Open…", "File", Icons.FolderOpen, () => Ui.Observe(OpenAsync()), "Ctrl+O"),
            .. RecentCommands(),
            new("Save", "File", Icons.Save, () => Ui.Observe(SaveAsync(false)), "Ctrl+S"),
            new("Save as…", "File", Icons.Save, () => Ui.Observe(SaveAsync(true)), "Ctrl+Shift+S"),
            // Imports (D19): the simple case is one action with nothing asked, or a file dropped on the window.
            new(ImportTitle, "File", Icons.FolderOpen, () => Ui.Observe(ImportAsync()),
                Description: "Brings a file in at true size: STEP as solids (a supplier's motor), STL or 3MF as a mesh with a report of its health (a part from a " +
                             "model site), SVG or DXF as a sketch to extrude (a logo, a laser file), a PNG or JPEG as a reference image to draw over. Or drop " +
                             "the file on the window. Kept in the document up to 2 MB, beside it by its path beyond."),
            .. PictureCommands(),
            // Make editable (C28): an imported drawing turned into a sketch of its own geometry, worked out off the UI thread.
            new(Editable.Command, "Sketches", Icons.PenLine, () => Ui.Observe(MakeEditableAsync()), Description: Editable.Description)
            {
                Unavailable = Editable.Unavailable(Store.State),
            },
            // The document's length unit (D8 of docs/format-4.md): a setting of the document, saved in it and undone as any edit.
            new("Lengths in millimetres", "File", Icons.SlidersHorizontal, () => Store.Dispatch(s => Commands.SetLengthUnit(s, Kerf.Swarf.Core.Values.NumberUnit.Millimetre)),
                Description: "The document's unit: a bare number typed into a length is in millimetres, and lengths are shown in them. " +
                             "Numbers already typed keep their units, so the model doesn't change."),
            new("Lengths in inches", "File", Icons.SlidersHorizontal, () => Store.Dispatch(s => Commands.SetLengthUnit(s, Kerf.Swarf.Core.Values.NumberUnit.Inch)),
                Description: "The document's unit: a bare number typed into a length is in inches, and lengths are shown in them. " +
                             "Numbers already typed keep their units, so the model doesn't change."),
            new("Export as C#…", "File", Icons.FileCode, () => Ui.Observe(ExportAsync())),
            new("Export as STL… (for 3D printing)", "File", Icons.FileCode, () => Ui.Observe(ExportShapeAsync(ShapeFormat.Stl))),
            new("Export as 3MF… (for 3D printing)", "File", Icons.FileCode, () => Ui.Observe(ExportShapeAsync(ShapeFormat.ThreeMf))),
            new("Export as STEP… (for other CAD programs)", "File", Icons.FileCode, () => Ui.Observe(ExportShapeAsync(ShapeFormat.Step))),
            new("Export as SVG… (an outline at true size, for a laser)", "File", Icons.FileCode, () => Ui.Observe(ExportShapeAsync(ShapeFormat.Svg)),
                Description: "For a laser cutter, a vinyl cutter or a paper template: the selected sketch, or the one flat face picked, at true size in millimetres; lines, arcs and circles as they are, hairline strokes, construction left out."),
            new("Export as DXF… (an outline, for a laser or CAD)", "File", Icons.FileCode, () => Ui.Observe(ExportShapeAsync(ShapeFormat.Dxf)),
                Description: "For a laser cutter or another CAD program: the selected sketch, or the one flat face picked, in millimetres; lines, arcs, circles, ellipses and splines as entities, construction left out."),
            .. ExportSettingCommands(),
            .. SlicerCommands(),
            .. PrintCommands(),
            new("Example: a bracket", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync())),
            .. HeadCommands,
            new("Example: a link, sketched and extruded", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync(Examples.SketchedLink(), "Sketched link example"))),
            new("Example: a constrained sketch, a link", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync(Examples.ConstrainedLink(), "Constrained link example"))),
            new("Draw the selected sketch in the view", "Sketches", Icons.PenLine, () =>
            {
                if (SketchCommands.SketchFor(Store.State) is { } node)
                {
                    Store.Dispatch(s => SketchCommands.Enter(s, node));
                }
            })
            {
                Unavailable = SketchCommands.SketchFor(state) is null ? "Select a sketch, or a node in one, first: that's what is drawn in the view." : null,
            },
            .. SketchToolCommands(),
            .. SketchConstraintCommands(),
            new("Example: a plate of holes, made by a loop and a function", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync(Examples.HolePlate(), "Hole plate example"))),
            new("Example: a parametric spacer, its sizes in an inputs group", "File", Icons.FolderOpen, () => Ui.Observe(OpenExampleAsync(Examples.Spacer(), "Spacer example"))),
            new("Fit the model in the view", "View", Icons.Maximize, Model.FitAll, "F"),
            // The model's problems (the roadmap's "Legible failure"): the list under the view, stepping through it, and check.
            new("Check the model", "Check", Icons.Search, () => Ui.Observe(Model.Problems.CheckAsync()),
                Description: "What the assistants' check does, here: every error and warning, the root cause first with the nodes waiting on it, " +
                             "the graph's result, and any nodes an assistant changed that you haven't looked over."),
            new("Problems, shown or hidden", "Check", Icons.CircleAlert, Model.Problems.Toggle,
                Description: "The list of every error and warning under the view, the root cause of each failure first. The count on the view's status line opens it too."),
            new("Next problem", "Check", Icons.ArrowDown, () => NextProblem(1), NextProblemKeys,
                Description: "Selects the next problem's node and frames its places on the model; from a node waiting on a failure, the failure."),
            new("Previous problem", "Check", Icons.ArrowUp, () => NextProblem(-1), PreviousProblemKeys,
                Description: "Selects the previous problem's node and frames its places on the model."),
            new("Show the problem on the model", "Check", Icons.Maximize, Model.FrameProblem,
                Description: "Frames the view on the edges, faces or points the selected node's error or warning concerns."),
            new("Expand every node", "View", Icons.ChevronsUpDown, () => Store.Dispatch(Commands.ExpandAll),
                Description: "Shows every node's blocks: an if's branches, a loop's nodes, a group's or a list's."),
            new("Collapse every node", "View", Icons.ChevronsDownUp, () => Store.Dispatch(Commands.CollapseAll),
                Description: "Hides every node's blocks, as a graph opens. A collapsed node marks nodes inside that failed or are still being worked out."),
            new("Expand the node", "View", Icons.ChevronDown, () => { if (selected is { } id) Store.Dispatch(s => Commands.Expand(s, id, true)); }, "Right") { Unavailable = None("expand") },
            new("Collapse the node", "View", Icons.ChevronRight, () => { if (selected is { } id) Store.Dispatch(s => Commands.Expand(s, id, false)); }, "Left") { Unavailable = None("collapse") },
            new("Open the guide", "Help", Icons.BookOpen, () => Ui.Observe(HelpAsync()), "F1",
                Description: "The user guide: tutorials, how-to guides, and a page for every operation (the selected node's, if a node is selected)."),
            new("Welcome", "Help", Icons.BookOpen, ShowWelcome, Description: "The welcome panel, with ways to begin."),
            new("About Swarf", "Help", Icons.CircleHelp, ShowAbout, Description: "Swarf's version, Kerf's, and where to report a problem."),
            new("Section across X", "View", Icons.Search, () => Model.Section(SectionAxis.X)),
            new("Section across Y", "View", Icons.Search, () => Model.Section(SectionAxis.Y)),
            new("Section across Z", "View", Icons.Search, () => Model.Section(SectionAxis.Z)),
            new("Section box", "View", Icons.Search, () => Model.SectionBox(),
                Description: "A box round the model, cutting away what's outside it; drag the handles on its faces."),
            new("Section box round the picks", "View", Icons.Search, () =>
            {
                if (Store.State.Picked.Count == 0 || !Model.SectionBox(Store.State.Picked))
                {
                    ShowMessage("Pick some faces or edges first: the box goes round them.");
                }
            }, Description: "A section box round the picked faces and edges, a little larger, to look into one part of the model."),
            new("No section", "View", Icons.X, () => Model.Section(null)),
            .. Model.SurroundingsCommands(),
            new("Previous view", "View", Icons.Search, Model.Session.Back, "[",
                Description: "Back to the view before the last orbit, pan, zoom or fit; the mouse's back button does the same."),
            new("Next view", "View", Icons.Search, Model.Session.Forward, "]",
                Description: "Forward again to a view gone back from."),
            new("Orthographic or perspective", "View", Icons.Search, () => Store.Dispatch(s => Commands.View(s, v => v with { Orthographic = !v.Orthographic })), "5",
                Description: "Parallel lines stay parallel, as in a drawing; again for perspective."),
            new("Hidden edges dashed, or not", "View", Icons.Search, () => Store.Dispatch(s => Commands.View(s, v => v with { HiddenEdges = !v.HiddenEdges }))),
            new("Peel the face under the cursor", "View", Icons.Search, Model.PeelHovered, "H"),
            new("Isolate the picked faces", "View", Icons.Search, Model.IsolatePicked, "I"),
            new("Show all faces and shapes", "View", Icons.Search, () => Store.Dispatch(Commands.ShowAll), "A",
                Description: "Shows the faces peeled away, the bodies hidden, and the shapes ghosted round a focused one."),
            new("The rest of the model, shown or hidden", "View", Icons.Eye, Model.ToggleModelBehind, "G",
                Description: "Behind a step in the middle of the model, the graph's result as it finally is, ghosted: never picked or measured, " +
                             "so the step stays what's looked at. Model in the view's bar does the same."),
            new("Focus on the selected shape", "View", Icons.Search, Focus, "Q",
                Description: "One shape of a list or group solid and picked on, the others ghosted round it; again to show them all. " +
                             "With a list shown, press Q over the shape to focus on."),
            // Measuring (the roadmap's "Measure and context"): what's picked is measured as it's picked; these keep it.
            new("Pin the measurement", "Measure", Icons.MoveRight, PinMeasurement, "M",
                Description: "Keeps what the picks measure (a distance, an angle, a length) drawn in the view while you pick other things, " +
                             $"or with nothing picked the selected shape's size, up to {ViewMeasures.MostPinned}. Each is measured again when the model changes, " +
                             "and says so if what it measured is gone or could only be followed by its number. Not saved in the file."),
            new("Clear the pinned measurements", "Measure", Icons.X, Model.Measures.Clear, "Shift+M"),
            .. Model.Measures.Pinned.Select(p => new PaletteItem($"Unpin measurement {p.Number} ({(p.Measured.Problem is null ? p.Measured.Headline : p.State == PinState.Working ? "being measured" : "gone")})", "Measure",
                                                                 Icons.X, () => Model.Measures.Unpin(p.Number))),
            new("List everything under the cursor", "Select", Icons.Search, Model.Session.OpenStack, "L or Alt+wheel"),
            new("Select similar", "Select", Icons.Search, () =>
            {
                if (PicksPanel.Read(Store.State).Picks is { } picks)
                {
                    PicksPanel.SelectSimilar(Store, picks);
                }
            }),
            // Placing one part against another (the roadmap's phase 3): the pick's actions, so the palette, the panel and the
            // menu say the same, each always here, unavailable saying what to pick where the picks don't fit.
            .. PlacementCommands(state),
            new("Keys and navigation…", "View", Icons.SlidersHorizontal, ShowKeys,
                Description: "Change any command's key, and choose how the mouse and the touchpad move the view (as in another program you know). Kept on this computer, never in the document."),
            new("Light theme", "View", Icons.SunMoon, () => SetTheme(ThemeVariant.Light)),
            new("Dark theme", "View", Icons.SunMoon, () => SetTheme(ThemeVariant.Dark)),
            new("Theme as the system's", "View", Icons.SunMoon, () => SetTheme(ThemeVariant.Default)),
        ]);
        // Each with the key it has now: Swarf's own, or the maker's (KeyTable), so the palette, the menus, the tooltips and
        // the keys page show the same.
        return _keys.Apply(items);
    }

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
            yield return new PaletteItem(action is { Unavailable: null } ? action.Label : title, "Placing", icon, () => action?.Invoke(Say), Id: id)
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
    private IEnumerable<PaletteItem> SketchConstraintCommands()
    {
        if (Store.State.Sketching is null)
        {
            yield break;
        }

        foreach (var r in SketchCommands.Relations)
        {
            var id = r.Id;
            yield return new PaletteItem($"{(r.IsDimension ? "Dimension" : "Constrain")}: {r.Name}", "Sketch", Icons.PenLine,
                () => Store.Dispatch(s => SketchCommands.Apply(s, Store.Registry, id)),
                // Its name, not its symbol: the palette's text is the app's typeface, which hasn't got ⊥ or ∥ (the view draws
                // those as lines).
                Description: $"{r.Name}, on {r.Needs} selected in the sketch.");
        }

        yield return new PaletteItem("Change the dimension's value", "Sketch", Icons.Pencil, () => Store.Dispatch(s => SketchCommands.Apply(s, Store.Registry, "edit")),
            Description: "Type over the selected dimension's value, in its box where it's drawn (Enter, or double-click the value).");
    }

    /// <summary>The keys for the next problem and the previous, as the palette shows them: F8, and Ctrl+' for a Mac's
    /// keyboard, where F8 is a media key unless fn is held.</summary>
    internal const string NextProblemKeys = "F8 or Ctrl+'", PreviousProblemKeys = "Shift+F8 or Ctrl+Shift+'";

    /// <summary>Steps to the next problem (F8) or the previous (Shift+F8), or says there are none.</summary>
    private void NextProblem(int by)
    {
        if (!Model.Problems.Step(by))
        {
            ShowMessage(Store.State.Evaluating ? "The model is still being worked out: no problems so far." : "There are no problems: every node worked.", error: false);
        }
    }

    /// <summary>Keeps the current measurement on screen (M), or says why it can't.</summary>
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
    /// A key pressed anywhere in the window, seen before the focused control sees it (C15, whose keys are whose). In this
    /// order, each owner taking the key only if every one before it left it:
    /// <list type="number">
    /// <item>the banner: Esc answers a question about the document Cancel, wherever the focus is, and with the focus in the
    /// banner answers its question or dismisses its message;</item>
    /// <item>a drag in the graph: Esc cancels it, wherever the focus is, as the pointer is held in it;</item>
    /// <item>the box sketch mode's typing goes into, which takes a few keys a text box wouldn't (ModelView.EntryKey);</item>
    /// <item>the focused control, for every key it has a use for, and for the node's keys wherever the focus isn't
    /// about the node (<see cref="Ui.Keeps(object?, KeyEventArgs)"/>, the one rule): the window does nothing with it;</item>
    /// <item>sketch mode's keys where the view has them: a figure starting a size, a tool's letter (ModelView.SketchKey);</item>
    /// <item>the window's shortcuts, below: for Esc, the list of what's under the pointer, then choosing, then sketch mode,
    /// then the view's picks and focus; for Enter, choosing, then a dimension in sketch mode, then naming the node.</item>
    /// </list>
    /// </summary>
    private void Keyed(KeyEventArgs e)
    {
        Model.KeyHeld(e, down: true); // Alt held: sketch mode's preview infers nothing
        DragKeys(e, down: true);
        // A handle being dragged in the view (C15, proposed): Esc lets go of it, the model as it was, before anything
        // else, as the pointer is held there; nothing was changed, so nothing is put back.
        if (e.Key == Key.Escape && Model.CancelHandleDrag())
        {
            e.Handled = true;
            return;
        }

        // A command's key being changed on the keys page: the key pressed is its new one, whatever it is, before anything.
        if (KeysPage is { Capturing: true } page)
        {
            page.Take(e);
            e.Handled = true;
            return;
        }

        // Esc answers a question about the document Cancel, wherever the focus is, or deals with the banner the focus is
        // in, before any other owner of Esc.
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && BannerEscape())
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && _graph.Dragging)
        {
            _graph.CancelDrag();
            e.Handled = true;
            return;
        }

        // Picking a reference image's two points: Esc stops, the picture as it was.
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && Model.StopScaling())
        {
            e.Handled = true;
            return;
        }

        var sketching = Store.State.Sketching is not null;
        // Sketch mode's typing in the view (a dimension typed over, a size while drawing) goes into a text box of its own,
        // which takes the keys a text box takes; the few it doesn't (Enter, Esc, Tab for a rectangle's height, undo) are
        // taken here first.
        if (sketching && Model.EntryFocused && Model.EntryKey(e))
        {
            e.Handled = true;
            return;
        }

        // A handle's value typed at it (ModelView.Handles): Enter keeps it, Esc leaves it; the rest is the box's.
        if (Model.HandleEntryFocused && Model.HandleEntryKey(e))
        {
            e.Handled = true;
            return;
        }

        // While a question waits, Tab from outside the banner goes to its answers first (C26).
        if (Answering(e))
        {
            e.Handled = true;
            return;
        }

        // The focused control's keys are its own (Ui.Keeps): a slider's arrows, a box's letters, a choice's Enter, and,
        // on any control of its own, the node's keys, which act on the node only where the focus is about it.
        if (Ui.Keeps(TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement(), e))
        {
            return;
        }

        // Where the view has the keys, a figure starts a size and a letter picks a tool (ModelView.SketchKey).
        if (sketching && Model.SketchKey(e))
        {
            e.Handled = true;
            return;
        }

        // A handle the keys act on (pressed or dragged in the view): the arrows nudge it, Tab or a figure types it. Only
        // once a handle is taken, so no key does anything else until then.
        if (!sketching && Model.HandleKey(e))
        {
            e.Handled = true;
            return;
        }

        // The maker's own keys (KeyTable): a key given to a command runs it; a default moved elsewhere does nothing.
        if (MakersKey(e))
        {
            e.Handled = true;
            return;
        }

        var ctrl = Ui.Ctrl(e);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        var selected = Store.State.Selected;
        var choosing = Store.State.Choosing is not null;
        Action? action = (e.Key, ctrl, shift, alt) switch
        {
            // Esc with the list of what is under the pointer open (a long press, L) closes that list, and does nothing
            // else: never also a choice's cancel, or letting go of the picks.
            (Key.Escape, false, _, _) when Model.Session.StackOpen => Model.Session.CloseStack,
            // Choosing for a selector (D7): Enter keeps the rule shown, and Esc puts the selector back as choosing found it.
            (Key.Escape, false, _, _) when choosing => () => Store.Dispatch(Choose.Cancel),
            (Key.Enter, false, false, false) when choosing => () => Store.Dispatch(Choose.Finish),
            // Sketch mode (C20, part 3): Esc steps back, and Delete deletes what's selected in the sketch (not the node),
            // asking first where something uses what goes, as any delete does. Backspace deletes too, on every platform, as
            // in drawing programs.
            (Key.Escape, false, _, _) when sketching => () => Store.Dispatch(SketchCommands.Escape),
            (Key.Delete or Key.Back, false, _, _) when sketching => () => Ui.Observe(SketchDeleteAsync()),
            // Enter while a spline is drawn finishes it with the control points clicked so far.
            (Key.Enter, false, false, false) when sketching && SketchCommands.DrawingSpline(Store.State) => () => Store.Dispatch(st => SketchCommands.FinishSpline(st)),
            // Enter with one dimension selected opens its value to type over, where it's drawn.
            (Key.Enter, false, false, false) when sketching && Model.DimensionSelected => Model.EditSelectedDimension,
            (Key.K, true, _, _) => () => _palette.Show(),
            // The menu of what the focus is on (C15, proposed): the Menu key, or Shift+F10, as on Windows and Linux.
            (Key.Apps, false, false, false) => () => MenuForFocus(),
            (Key.F10, false, true, false) => () => MenuForFocus(),
            (Key.Space, false, false, false) => () => _palette.Show(),
            (Key.F1, _, _, _) => () => Ui.Observe(HelpAsync()),
            // The next and the previous problem, as F8 and Shift+F8 step through problems in VS Code and Visual Studio; and
            // Ctrl+' (Cmd+' on a Mac, Xcode's key for the next issue), as F8 is a media key on a Mac's keyboard unless fn
            // is held. A box being typed in keeps both (Ui.Keeps): the selection mustn't change under an edit.
            (Key.F8, false, var back, false) => () => NextProblem(back ? -1 : 1),
            (Key.OemQuotes, true, var back, false) => () => NextProblem(back ? -1 : 1),
            // Naming the selected node in place, in the graph (owner, 18 November 2026).
            // With several selected, the primary (the one the inspector shows) is named.
            (Key.F2, false, false, false) when !sketching => Through("Name the node", () => _graph.EditName(Store.State.Selected!.Value)),
            (Key.Enter, false, false, false) when selected is { } named && !sketching => () => _graph.EditName(named),
            // Every node at the selection's level (Selecting.All): a box being typed in keeps Ctrl+A for its text (Ui.Keeps).
            (Key.A, true, false, false) when !sketching => () => Store.Dispatch(Selecting.All),
            (Key.N, true, _, _) => () => Ui.Observe(NewAsync()),
            (Key.O, true, _, _) => () => Ui.Observe(OpenAsync()),
            (Key.S, true, var s, _) => () => Ui.Observe(SaveAsync(s)),
            (Key.Z, true, false, _) => () => Store.Dispatch(Commands.Undo),
            (Key.Z, true, true, _) or (Key.Y, true, _, _) => () => Store.Dispatch(Commands.Redo),
            // Deleting the node. Backspace on a Mac, whose delete key it is (BackspaceDeletesNode).
            (Key.Delete, false, _, _) => Through("Delete the node", () => Ui.Observe(DeleteAsync())),
            (Key.Back, false, _, _) when BackspaceDeletesNode => Through("Delete the node", () => Ui.Observe(DeleteAsync())),
            // Duplicate (D2 of docs/format-4.md): a copy directly below, which nothing uses yet.
            (Key.D, true, false, false) when !sketching => Through("Duplicate the node", () => Store.Dispatch(s => Commands.Duplicate(s, Store.Registry, s.SelectedInOrder))),
            // Suppress, or switch back on (D2, "Suppress"; C15, settled by the owner's ruling of 24 November 2026): E for enable, a node key as Ctrl+D is.
            (Key.E, true, false, false) when !sketching => Through(SuppressToggle, ToggleSuppressed),
            // Group these and Ungroup (C15; the keys settled by the owner, 24 November 2026): G for group, as in drawing programs; with Shift, its inverse. Node
            // keys, as Ctrl+D is, so a box being typed in keeps them.
            (Key.G, true, false, false) when !sketching => Through(GroupTheseTitle, () => Ui.Observe(GroupAsync())),
            (Key.G, true, true, false) when !sketching => Through(UngroupTitle, () => Ui.Observe(UngroupAsync())),
            // Moving (release-0.2.0.md; F4 of docs/format-4.md): Alt moves the whole run, carrying what must come too (owner,
            // 20 November 2026); Shift splices the node alone. Ctrl+Shift (Cmd+Shift) moves the node alone as it is, nothing
            // re-linked (the review of #186; C15, settled by the owner's ruling of 24 November 2026): every arrow chord adding a key to Alt is some system's
            // (Ctrl+Alt switches GNOME's workspaces and turns some Windows screens, Ctrl+Option is VoiceOver's, Win+Alt
            // and Meta+Alt snap or switch windows), so it leaves Alt out. Alt held too is let be, so a hand already on it
            // isn't refused.
            // Nothing selected: the move says so, as the palette and the menu do (the moves' own refusals are said by the move).
            (Key.Up or Key.Down or Key.Right or Key.Left, true, true, _) when selected is null => Through("Move the node alone up", () => { }),
            (Key.Up or Key.Down or Key.Right or Key.Left, false, var sh, true) when selected is null => Through(sh ? "Splice the node up" : "Move the node up", () => { }),
            (Key.Up or Key.Down, true, true, _) when selected is not null =>
                () => Ui.Observe(MoveAsync(e.Key == Key.Up ? -1 : 1, MoveMode.Carry)),
            (Key.Right or Key.Left, true, true, _) when selected is not null =>
                () => Ui.Observe(MoveAcrossAsync(e.Key == Key.Right ? Moves.In : Moves.Out, MoveMode.Carry)),
            (Key.Up or Key.Down, false, var sh, true) when selected is not null =>
                () => Ui.Observe(MoveAsync(e.Key == Key.Up ? -1 : 1, sh ? MoveMode.Splice : MoveMode.Run)),
            (Key.Right or Key.Left, false, var sh, true) when selected is not null =>
                () => Ui.Observe(MoveAcrossAsync(e.Key == Key.Right ? Moves.In : Moves.Out, sh ? MoveMode.Splice : MoveMode.Run)),
            // Cut, copy and paste (F4): the platform's keys, Cmd on a Mac.
            (Key.C, true, false, false) when !sketching => Through("Copy the node", () => Copy(Store.State.SelectedInOrder)),
            (Key.X, true, false, false) when !sketching => Through("Cut the node", () => Ui.Observe(CutAsync(Store.State.SelectedInOrder))),
            (Key.V, true, false, false) when !sketching => Paste,
            // Shift extends the selection from its anchor among the selected node's siblings (Selecting.ExtendBy).
            (Key.Up, false, true, false) => () => Store.Dispatch(s => Selecting.ExtendBy(s, -1)),
            (Key.Down, false, true, false) => () => Store.Dispatch(s => Selecting.ExtendBy(s, 1)),
            (Key.Up, false, false, false) => () => Store.Dispatch(s => Commands.SelectBy(s, -1)),
            (Key.Down, false, false, false) => () => Store.Dispatch(s => Commands.SelectBy(s, 1)),
            // As in a tree: Right expands the selected node, Left collapses it or goes up to the node holding it (C8).
            (Key.Right, false, false, false) when selected is { } id => () => Store.Dispatch(s => Commands.Expand(s, id, true)),
            (Key.Left, false, false, false) => () => Store.Dispatch(Commands.CollapseOrUp),
            (Key.F, false, false, false) => Model.FitAll,
            (Key.H, false, false, false) => Model.PeelHovered,
            (Key.OemOpenBrackets, false, false, false) => Model.Session.Back,
            (Key.OemCloseBrackets, false, false, false) => Model.Session.Forward,
            (Key.D5 or Key.NumPad5, false, false, false) => () => Store.Dispatch(s => Commands.View(s, v => v with { Orthographic = !v.Orthographic })),
            (Key.I, false, false, false) => Model.IsolatePicked,
            (Key.A, false, false, false) => () => Store.Dispatch(Commands.ShowAll),
            (Key.Q, false, false, false) => Focus,
            // G shows or hides the rest of the model (C17); in sketch mode G is the Polygon tool's, taken before this (SketchKey).
            (Key.G, false, false, false) => Model.ToggleModelBehind,
            // M keeps the measurement on screen; Shift+M clears every one kept (free in sketch mode too, where M is no tool).
            (Key.M, false, false, false) => PinMeasurement,
            (Key.M, false, true, false) => Model.Measures.Clear,
            (Key.L, false, false, false) => Model.Session.OpenStack,
            // A handle the keys act on is let go before the picks (C15's Esc, proposed).
            (Key.Escape, false, _, _) when Model.HasActiveHandle => () => Model.LetGoOfHandle(),
            (Key.Escape, false, _, _) => () =>
            {
                Model.Session.CloseStack();
                // Esc lets go of the picks first, then of all but the primary of several selected, then leaves focus.
                Store.Dispatch(s => s.Picked.Count > 0 ? Commands.Pick(s, new HashSet<Scene.ElementRef>()) : s.Selection.Several ? Selecting.One(s) : Commands.Unfocus(s));
            },
            _ => null,
        };
        if (action is not null)
        {
            action();
            e.Handled = true;
        }
    }

    /// <summary>
    /// A built-in key's command, through the palette's own item (C15, proposed: one command, one reason): where the item
    /// can't be done now, its reason is said, once, as a notice, the focus left where it is; else the key does what it
    /// always did.
    /// </summary>
    private Action Through(string title, Action run) => () =>
    {
        if (PaletteItems().FirstOrDefault(i => i.Title == title)?.Unavailable is { } why)
        {
            Say(why);
            return;
        }

        run();
    };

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
        new("Export tolerance: fine, 0.01 mm", "File", Icons.SlidersHorizontal, () => SetTolerance(ExportSettings.Default),
            Description: "Facets no more than a hundredth of a millimetre off the true surface, and 15° between them (a small hole 48 sides): finer than any printer shows. New documents start here."),
        new("Export tolerance: coarse, 0.05 mm, for a large model", "File", Icons.SlidersHorizontal, () => SetTolerance(ExportSettings.Coarse),
            Description: "0.05 mm and 30° (a small hole 24 sides): about half the triangles of fine, still under a quarter of an FDM printer's layer; facets may show on a resin print."),
        new("How large an export would be", "File", Icons.Search, () => Ui.Observe(SayExportSizeAsync()),
            Description: "Meshes the model at the document's tolerance and says its triangles and the size of the STL and the 3MF, writing nothing."),
    ];

    /// <summary>
    /// Will it print (the roadmap's "Print checks"): the checks themselves, opened under the view; which way up the part
    /// prints put back as drawn; and whether exports turn it so. The face to print on is chosen on the face, with Put on
    /// the bed (PickActions), where it can be pointed at.
    /// </summary>
    /// <summary>The palette's Import…, by its title, which the synonyms and the absences name too.</summary>
    public const string ImportTitle = "Import… (STEP, STL, 3MF, SVG, DXF, PNG, JPEG)";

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
                             "whose true distance you know. It is never part of the model: not exported, printed or picked. Or drop it on the window."),
            new(ReferenceImages.ScaleCommand, "Edit", Icons.Maximize, () => Model.ScaleByTwoPoints(Store.State.Selected!.Value),
                Description: "Click two points on the selected reference image, then type the true distance between them in its Distance: the picture " +
                             "is scaled so they lie that far apart. Again at any time to rescale it. Without a pointer, type the points and the distance in the inspector.")
            {
                Unavailable = ReferenceImages.Unavailable(s),
            },
            new(hidden ? "Show the reference image" : "Hide the reference image", "View", hidden ? Icons.Eye : Icons.EyeOff,
                () => Store.Dispatch(st => st.Selected is { } id ? ReferenceImages.Show(st, id, hidden) : st),
                Description: "Only the view: the picture stays in the document, and Show all faces and shapes brings it back.")
            {
                Unavailable = selected is null ? "Select a reference image first: this hides or shows it in the view." : null,
            },
        ];
    }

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
                             "and what is thinner than your nozzle can lay (two of its lines), drawn on the model and listed. Advice from the geometry, not faults in the model."),
            new(CheckFitTitle, "Check", Icons.Layers, () => Ui.Observe(Model.Fit.OpenAndRunAsync()),
                Description: "Whether the parts overlap (and by how much), touch, or come closer than the least gap you want between parts printed together (0.2 mm to start), " +
                             "from the exact solids: a list's items, or a part's several solids. With faces picked on two parts, those two only. Drawn on the model and listed."),
            new("Print as drawn, Z up", "Check", Icons.ArrowUp, () => Store.Dispatch(s => Commands.SetPrint(s, s.Graph.Settings.Print with { Face = null })),
                Description: "Puts the model's own −Z back on the bed: the print checks and exports take the part as it is drawn.") { Unavailable = AsDrawn() },
            new(print.TurnExports ? "Export as drawn, not turned for printing" : "Turn exports for printing", "Check", Icons.SlidersHorizontal,
                () => Store.Dispatch(s => Commands.SetPrint(s, s.Graph.Settings.Print with { TurnExports = !s.Graph.Settings.Print.TurnExports })),
                Description: "Whether STL, 3MF and STEP exports turn the part the way up it prints (a setting of the document, undone as any edit). " +
                             "On, the slicer gets it the right way up; off, as drawn, and the checks still use the way up you chose.")
            {
                Unavailable = print.IsAsDrawn ? "It prints as drawn, so there's nothing to turn: Put on the bed, on a flat face, chooses another way up." : null,
            },
        ];
    }

    private void SetTolerance(ExportSettings choice)
    {
        Store.Dispatch(s => Commands.SetExport(s, choice));
        var now = Store.State.Graph.Settings.Export;
        ShowMessage($"Exports of this document are made to a tolerance of {BodyMeshes.Tolerance(now)} and an angle of {Core.Values.NumberValue.Format(now.Degrees)}° now (undo with Ctrl+Z).", error: false);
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
        ShowMessage($"Exported now, {label}'s result would be {Size(file, ShapeFormat.ThreeMf, s.Graph.Settings.Export)} as 3MF, " +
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
                Description: $"Exports the model as 3MF, each body named, and opens it in {chosen?.Name ?? "the system's program for 3MF"}. Again overwrites it, so the slicer can load it again."),
            .. slicer.Installed.Select(found => new PaletteItem($"Slicer: use {found.Name}", "File", Icons.SlidersHorizontal, () =>
            {
                slicer.Choose(found);
                ShowMessage($"Open in slicer opens files in {found.Name} on this computer now.", error: false);
            }, Description: found.Path)),
            new("Slicer: use the system's program for 3MF", "File", Icons.SlidersHorizontal, () =>
            {
                slicer.Choose(null);
                ShowMessage("Open in slicer opens files with the program this computer opens a 3MF with now.", error: false);
            }),
        ];
    }

    /// <summary>Commands a head adds to the palette: the desktop's registering of .swarf files and setting up Claude.</summary>
    public List<PaletteItem> HeadCommands { get; } = [];

    /// <summary>The chat's palette items, where the head has a chat.</summary>
    private PaletteItem[] ChatCommands() => Chat is null ? [] :
    [
        new("Chat with Claude", "Assistants", Icons.Sparkles, ToggleChat),
        new("Showcase: watch Claude design a link (a recording)", "Assistants", Icons.Sparkles, () => Ui.Observe(ShowcaseAsync())),
    ];
}
