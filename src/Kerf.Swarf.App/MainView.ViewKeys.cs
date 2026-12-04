using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App;

public sealed partial class MainView
{
    // ----- The commands the key sets need (the roadmap's keys step 2): the view's, Repeat, the chooser of views, and
    // hiding what's picked. Each a palette command first, so it has its reason why not, a menu entry and a key.

    /// <summary>How far a turn by the arrows goes, alone and with Shift; and Onshape's small turn (its set's Ctrl+arrows).</summary>
    internal const float TurnStep = 15, TurnQuarter = 90, TurnSmall = 5;

    /// <summary>Why Level the view can't be done: there's no roll to take away.</summary>
    internal const string NotRolled = "The view isn't rolled, so there's nothing to level.";

    /// <summary>How far a pan by the keys slides the view, in device-independent pixels: a scroll's step.</summary>
    internal const double PanStep = ViewerSession.ScrollStep;

    // The last command that made or edited something (D7), by its id, with the words it's repeated by: the window's view
    // state, never the store's, so nothing waits on it.
    private (string Command, string Title)? _lastMade;

    // The bodies Hide or show what's picked hid last, with their names then, and the document they were hid in: what it
    // shows again with nothing picked, in that document only (another opened, or a new one, has none of them).
    private (object? Document, IReadOnlyList<(HiddenBody Body, string Name)> Bodies) _hid = (null, []);

    private IReadOnlyList<(HiddenBody Body, string Name)> HidLast => ReferenceEquals(_hid.Document, Store.State.Document) ? _hid.Bodies : [];

    /// <summary>The command Repeat would start again, by its id, and its words (for tests).</summary>
    internal (string Command, string Title)? LastMade => _lastMade;

    /// <summary>
    /// Whether a palette command is one Repeat starts again (D7: "a command that makes or edits… never undo, redo, delete,
    /// save, a view or a selection"): adding a node of an operation (a Sketch, a Fillet, a Hole, which with one flat face
    /// picked is Hole here), a starter sketch, a placement, a sketch's constraint or dimension. Toggles (suppress, hide)
    /// and moves of a node aren't: done again they undo themselves or go further than meant.
    /// </summary>
    internal bool Repeatable(PaletteItem item) =>
        item.Id is { } id && Store.Registry.Find(id) is not null ||
        item.Command is { } command && (command.StartsWith("starter.", StringComparison.Ordinal) || command.StartsWith("place.", StringComparison.Ordinal) ||
                                        command.StartsWith("sketch.relation-", StringComparison.Ordinal) || command == "sketch.dimension");

    // Each command Repeat can start again remembers itself when it runs, whichever way in ran it (the palette, a menu, a
    // key), as the item's run is what each calls once its reason is clear; only where something landed (the graph changed),
    // so a refusal is never what Repeat starts again.
    private IEnumerable<PaletteItem> Remembering(IEnumerable<PaletteItem> items) =>
        items.Select(i => Repeatable(i) && i.CommandId is { } id ? i with { Run = () => PickActions.Landing(Store, i.Run, () => Made(id)) } : i);

    /// <summary>Remembers the command just run as the one Repeat starts again, by its id; its words are the operation's
    /// name, or the command's own.</summary>
    internal void Made(string command)
    {
        var title = Store.Registry.Find(command)?.DisplayName ?? command switch
        {
            "place.on" => "Put on that face",
            "place.flush" => "Make flush",
            "place.axes" => "Align axes",
            "sketch.dimension" => "Dimension",
            _ when command.StartsWith("starter.", StringComparison.Ordinal) => "the " + command["starter.".Length..].Replace('-', ' ') + " sketch",
            _ when command.StartsWith("sketch.relation-", StringComparison.Ordinal) &&
                   SketchCommands.Relations.FirstOrDefault(r => SwarfKeys.Relation(r.Id) == command) is { } relation => relation.Name,
            _ => command,
        };
        _lastMade = (command, title);
    }

    /// <summary>Why Repeat can't start anything now, or null where it can (D7): nothing made yet; or something pending,
    /// which Enter is the owner of first (a question, choosing, a shape being drawn). The command's own reason, where it
    /// can't be done now, is said when it's run, as every way in says it.</summary>
    private string? RepeatUnavailable(AppState s) =>
        _lastMade is null ? "Nothing to repeat yet: Repeat starts again the last command that made or edited something (a Fillet, an Extrude, Hole here)."
        : QuestionPending ? "Answer the question first: Repeat waits until nothing is pending."
        : s.Choosing is not null ? "Finish choosing first (Enter keeps what's chosen): Repeat waits until nothing is pending."
        : s.Sketching is { Clicks.Count: > 0 } ? "Finish the shape being drawn, or drop it with Esc, first: Repeat waits until nothing is pending."
        : null;

    // What Enter does where the keyboard pointer isn't out, in Enter's own order (C15's owners of Enter, D7), in words after
    // "Esc, then Enter": keeps the choice, finishes the spline, opens the dimension, repeats the last command, names the node.
    private string? EnterWithoutPointer()
    {
        var s = Store.State;
        return s.Choosing is not null ? "keeps the choice"
            : SketchCommands.DrawingSpline(s) ? "finishes the spline (so does Enter on its last point again)"
            : s.Sketching is not null && Model.DimensionSelected ? "opens the dimension"
            : s.Sketching is null && _lastMade is { } last && RepeatUnavailable(s) is null ? $"repeats {last.Title}"
            : s.Sketching is null && s.SelectedNode is not null ? "names the node"
            : null;
    }

    // Starts the last command that made or edited again, afresh on the selection there is now, asking what it always asks;
    // where it can't be done now, its own reason is said.
    private void Repeat()
    {
        if (_lastMade is not { } last)
        {
            return;
        }

        if (PaletteItems().FirstOrDefault(i => i.CommandId == last.Command) is not { } item)
        {
            Say($"{last.Title} isn't offered here now, so it can't be repeated.");
            return;
        }

        if (item.Unavailable is { } why)
        {
            Say(why);
            return;
        }

        // Said only where something landed; with the command's own words where it said what it chose (D's dimension).
        var noted = Model.NoteCount;
        PickActions.Landing(Store, item.Run, () =>
            Model.ShowNote(Model.NoteCount != noted && Model.Note is { } said ? $"Repeated: {said}" : $"Repeated: {last.Title}"));
    }

    // Shows or hides what's picked (FreeCAD's Space): the bodies picked faces, edges and vertices are on, hidden whole, as
    // each body's eye hides it; with nothing picked, the bodies it hid last shown again. Peel hides one face.
    private string? HidePickedUnavailable(AppState s) =>
        s.Picked.Count == 0 && HidLast.Count == 0
            ? "Pick a face, an edge or a vertex of the body to hide; with nothing picked, this shows again the bodies it hid last, and none are hidden by it now."
            : null;

    private void HidePicked()
    {
        var s = Store.State;
        if (HidePickedUnavailable(s) is { } why)
        {
            Say(why);
            return;
        }

        if (s.Picked.Count > 0)
        {
            var bodies = Bodies.Under(s, Model.BodiesShown, s.Picked);
            if (bodies.Count == 0)
            {
                Say("What's picked isn't on a body that can be hidden (a sketch's lines, a shape ghosted round the one shown): pick a face, an edge or a vertex of a solid or a mesh.");
                return;
            }

            Store.Dispatch(st => bodies.Aggregate(st, (a, b) => Bodies.Show(a, b, shown: false)));
            _hid = (s.Document, [.. bodies.Select(b => (b.Key, b.Name))]);
            Say($"Hidden in the view: {Listed(bodies.Select(b => b.Name))}. With nothing picked, Hide or show what's picked shows {(bodies.Count == 1 ? "it" : "them")} again; " +
                "so do the eyes and Show all.");
            return;
        }

        // Shown again: those it hid that are still hidden. One gone from the view (deleted, changed past knowing, or shown
        // already) is said, never passed over.
        var hidden = s.View.HiddenBodies;
        var still = HidLast.Where(h => hidden.Contains(h.Body)).ToList();
        var gone = HidLast.Where(h => !hidden.Contains(h.Body)).ToList();
        _hid = (null, []);
        if (still.Count > 0)
        {
            Store.Dispatch(st => Commands.View(st, v => v with { HiddenBodies = [.. v.HiddenBodies.Where(h => still.All(k => k.Body != h))] }));
        }

        var said = new List<string>();
        if (still.Count > 0)
        {
            said.Add($"Shown again: {Listed(still.Select(h => h.Name))}.");
        }

        if (gone.Count > 0)
        {
            said.Add($"{Listed(gone.Select(h => h.Name))} {(gone.Count == 1 ? "isn't" : "aren't")} hidden any more (deleted, changed or shown already), so there is nothing of " +
                     $"{(gone.Count == 1 ? "it" : "them")} to show.");
        }

        Say(string.Join(" ", said));
    }

    private static string Listed(IEnumerable<string> names)
    {
        var list = names.ToList();
        return list.Count <= 1 ? string.Concat(list) : string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1];
    }

    // The chooser of views (SOLIDWORKS's Space): the palette's follow-up choice, as a polygon's sides are offered, so it
    // works where nothing can be drawn over the view (the browser, C17), from the keys alone, and is read by a screen reader.
    private void ChooseView()
    {
        var all = PaletteItems();
        var ids = Enum.GetValues<StandardView>().Select(LookId).Append("view.face-on").ToList();
        _palette.Choose([.. ids.Select(id => all.First(i => i.CommandId == id))], "Choose a view…");
    }

    /// <summary>A standard view's command id ("view.look-front").</summary>
    internal static string LookId(StandardView view) => "view.look-" + view.ToString().ToLowerInvariant();

    // What each standard view looks along, in the maker's words: Swarf is Z up (the guide says so too).
    private static string LookWords(StandardView view) => view switch
    {
        StandardView.Front => "Looks at the model from the front: along +Y, with X to the right and Z up, as the view cube's FRONT.",
        StandardView.Back => "Looks at the model from the back: along −Y, Z up.",
        StandardView.Left => "Looks at the model from the left: along +X, Z up.",
        StandardView.Right => "Looks at the model from the right: along −X, Z up.",
        StandardView.Top => "Looks straight down on the model: along −Z, with X to the right and Y up the screen, as a drawing is.",
        StandardView.Bottom => "Looks straight up at the model from below: along +Z, with X to the right and −Y up the screen.",
        _ => "Looks at the model from the corner where X is ahead, Y behind and Z above, as the view starts.",
    };

    /// <summary>The commands of the view the key sets need, each with why it can't be done now where it can't.</summary>
    private IEnumerable<PaletteItem> ViewKeyCommands(AppState state)
    {
        foreach (var view in Enum.GetValues<StandardView>())
        {
            yield return new PaletteItem($"{StandardViews.Name(view)} view", "View", Icons.Box, () => Model.Look(view), Description: LookWords(view), Command: LookId(view));
        }

        yield return new PaletteItem("Look square at the picked face", "View", Icons.ScanLine, () => Model.FaceOnPicked(Say),
            Description: "Turns the view to look straight at the one face picked, where it was clicked, upright; again, turned a quarter at a time, " +
                         "and after three quarters, from the other side.", Command: "view.face-on")
        {
            Unavailable = ModelView.FaceOnUnavailable(state),
        };
        yield return new PaletteItem("Fit the selection in the view", "View", Icons.Maximize, () => Model.FitSelection(Say),
            Description: "Looks at what's picked, or with nothing picked the selected nodes' shapes, from where the view looks now.", Command: "view.fit-selection")
        {
            Unavailable = Model.FitSelectionUnavailable(state),
        };
        yield return new PaletteItem("Zoom in", "View", Icons.Search, () => Model.Session.ZoomStep(1), Description: "Towards the middle of the view, as far as one step of the wheel.",
            Command: "view.zoom-in");
        yield return new PaletteItem("Zoom out", "View", Icons.Search, () => Model.Session.ZoomStep(-1), Description: "Away from the middle of the view, as far as one step of the wheel.",
            Command: "view.zoom-out");
        foreach (var (angle, suffix) in new[] { (TurnStep, ""), (TurnQuarter, "-90"), (TurnSmall, "-5") })
        {
            foreach (var (way, right, up, icon) in new[] { ("left", -1f, 0f, Icons.ArrowLeft), ("right", 1f, 0f, Icons.ArrowRight), ("up", 0f, 1f, Icons.ArrowUp), ("down", 0f, -1f, Icons.ArrowDown) })
            {
                var about = up == 0 ? "about the upright (Z)" : "about the view's horizontal, stopping at straight up and straight down";
                yield return new PaletteItem($"Orbit the view {way} by {angle}°", "View", icon, () => Model.Session.Turn(right * angle, up * angle),
                    Description: $"As a drag {(up == 0 ? "to the " + way : way + "wards")} turns it: {about}, round the middle of the view.", Command: $"view.turn-{way}{suffix}");
            }
        }

        // The roll (the roll ruling in C15): about the line of sight, the model turning clockwise for Right.
        foreach (var (angle, suffix) in new[] { (TurnStep, ""), (TurnQuarter, "-90") })
        {
            foreach (var (way, sign, icon) in new[] { ("left", -1f, Icons.RefreshCcw), ("right", 1f, Icons.RefreshCw) })
            {
                yield return new PaletteItem($"Roll the view {way} by {angle}°", "View", icon, () => Model.Roll(sign * angle),
                    Description: $"Turns the view about the line of sight, the model {(sign > 0 ? "clockwise" : "anticlockwise")} as you see it; Level the view takes it away.",
                    Command: $"view.roll-{way}{suffix}");
            }
        }

        yield return new PaletteItem("Level the view", "View", Icons.Orbit, () => Model.Level(),
            Description: "Takes the roll away, and nothing else: the angle, the zoom and the point turned about are kept.", Command: "view.level")
        {
            Unavailable = Model.Session.Rolled ? null : NotRolled,
        };

        foreach (var (way, dx, dy, icon) in new[] { ("left", -1, 0, Icons.ArrowLeft), ("right", 1, 0, Icons.ArrowRight), ("up", 0, -1, Icons.ArrowUp), ("down", 0, 1, Icons.ArrowDown) })
        {
            yield return new PaletteItem($"Pan the view {way}", "View", icon, () => Model.Session.PanStep(dx * PanStep, dy * PanStep),
                Description: $"Slides the model {way}, as a drag {(dy == 0 ? "to the " + way : way + "wards")} with the button that pans does.", Command: $"view.pan-{way}");
        }

        yield return new PaletteItem("Section, on or off", "View", Icons.ScanLine, Model.SectionToggle,
            Description: "With no section, one across the model's middle, square to the axis nearest the way the view looks, the near half cut away; " +
                         "with a section or a section box, none.", Command: "view.section-toggle");
        yield return new PaletteItem("Choose a view…", "View", Icons.Box, ChooseView,
            Description: "The standard views (front, back, left, right, top, bottom, isometric) and looking square at the picked face, to choose from.", Command: "view.choose");
        yield return new PaletteItem("Hide or show what's picked", "View", Icons.EyeOff, HidePicked,
            Description: "Hides the bodies the picked faces, edges or vertices are on, as their eyes do; with nothing picked, shows again the bodies it hid last. " +
                         "Only the view's: the model, an export's checks and the file don't change.", Command: "view.hide-picked")
        {
            Unavailable = HidePickedUnavailable(state),
        };
        yield return new PaletteItem(_lastMade is { } last ? $"Repeat {last.Title}" : "Repeat the last command", "Edit", Icons.Repeat, Repeat,
            Description: "Starts the last command that made or edited something again, on what's selected and picked now, asking what it always asks.", Command: "edit.repeat")
        {
            Unavailable = RepeatUnavailable(state),
        };
    }
}
