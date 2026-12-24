using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;

namespace Kerf.Swarf.App;

/// <summary>What a menu asked for in the view is about.</summary>
public enum ViewMenuKind
{
    /// <summary>The view itself: empty space, or anything while choosing or with several shapes shown.</summary>
    View,

    /// <summary>The faces or edges picked.</summary>
    Picks,

    /// <summary>A vertex picked.</summary>
    Vertex,

    /// <summary>What's selected in sketch mode.</summary>
    Sketch,
}

/// <summary>A menu asked for in the view: what it is about, and where in the view (in its own coordinates).</summary>
public sealed record ViewMenu(ViewMenuKind Kind, Point At, ElementRef? On);

/// <summary>
/// One entry of a menu (C15, proposed): a command of the palette's, or an action after a pick, by its words, its key as
/// the palette shows it, why it can't be done now, and how it is run: the same command, never a second one.
/// </summary>
public sealed record MenuEntry(string Title, string? Keys, string? Unavailable, Action<Action<string>> Invoke, IReadOnlyList<MenuEntry>? Children = null)
{
    /// <summary>A line between groups.</summary>
    public static MenuEntry Separator { get; } = new("-", null, null, _ => { });

    public bool IsSeparator => ReferenceEquals(this, Separator);

    /// <summary>A palette command as an entry: its title, its key, its reason, and its own run.</summary>
    public static MenuEntry Of(PaletteItem item) => new(item.Title, item.Shortcut is { } keys ? Ui.Keys(keys) : null, item.Unavailable, item.Invoke);

    /// <summary>An action after a pick as an entry, with the key of the palette command that does the same, if any.</summary>
    public static MenuEntry Of(PickAction action, string? keys = null) => new(action.Label, keys, action.Unavailable, action.Invoke);
}

public sealed partial class MainView
{
    // ----- Menus where a maker points (C15, proposed): every entry one of the palette's commands or the pick's actions

    /// <summary>The node's menu, by the palette's keys: what can be done to the selected node (or nodes), in groups.</summary>
    internal static readonly string[][] NodeMenu =
    [
        ["Name the node", "Draw the selected sketch in the view", Editable.Command, "Move in the view"],
        ["Duplicate the node", "Suppress the node", "Unsuppress the node"],
        ["Remember every pass or call", "Show the pass before", "Show the pass after"],
        [GroupTheseTitle, UngroupTitle],
        ["Copy the node", "Cut the node", "Paste"],
        ["Show the problem on the model", "Open the guide"],
        ["Delete the node"],
    ];

    /// <summary>The node menu's Move entry: each way the keys move a node.</summary>
    internal static readonly string[] MoveMenu =
    [
        "Move the node up", "Move the node down", "Move the node into the block above", "Move the node out of its block",
        "Move the node alone up", "Move the node alone down", "Move the node alone into the block above", "Move the node alone out of its block",
        "Splice the node up", "Splice the node down", "Splice the node into the block above", "Splice the node out of its block",
    ];

    /// <summary>The rest of the model's toggle (E3), as the palette and the menus call it.</summary>
    internal const string RestTitle = "The rest of the model: Ghosted or Hidden";

    /// <summary>How ghosts look, as the palette and the menus call it.</summary>
    internal const string GhostLookTitle = "How ghosts look…";

    /// <summary>Keep colours or towards grey, as the palette and the menus call it.</summary>
    internal const string GhostColoursTitle = "Ghosts: keep colours, or towards grey";

    /// <summary>The view's own menu, over empty space.</summary>
    internal static readonly string[][] ViewOwnMenu =
    [
        ["Fit the model in the view", "Fit the selection in the view", "Level the view", "Previous view", "Next view"],
        ["Orthographic or perspective", "Hidden edges dashed, or not", RestTitle, GhostLookTitle, GhostColoursTitle, "Show all faces and shapes", "Hide or show what's picked"],
        ["Section, on or off", "Section across X", "Section across Y", "Section across Z", "Section box", "No section"],
        ["Print checks: will it print?", CheckFitTitle],
    ];

    /// <summary>Sketch mode's menu with something selected: the tools that copy it.</summary>
    internal static readonly string[] CopyingMenu = ["Sketch: Mirror", "Sketch: Pattern in a line", "Sketch: Pattern round a circle", "Sketch: Offset"];

    /// <summary>What follows the pick's actions in its menu.</summary>
    internal static readonly string[] PicksMenu =
        ["Pin the measurement", "Section box round the picks", "Isolate the picked faces", "Look square at the picked face", "Fit the selection in the view", "Hide or show what's picked"];

    /// <summary>The view's own menu's submenus, by command id: the views (with the chooser), and moving the view by steps,
    /// as the keys do.</summary>
    internal static readonly (string Title, string[] Commands)[] ViewSubmenus =
    [
        ("Views", ["view.look-front", "view.look-back", "view.look-left", "view.look-right", "view.look-top", "view.look-bottom", "view.look-isometric", "view.choose"]),
        ("Move the view", ["view.zoom-in", "view.zoom-out", "view.turn-left", "view.turn-right", "view.turn-up", "view.turn-down", "view.turn-left-90", "view.turn-right-90",
                           "view.turn-up-90", "view.turn-down-90", "view.pan-left", "view.pan-right", "view.pan-up", "view.pan-down",
                           "view.roll-left", "view.roll-right", "view.roll-left-90", "view.roll-right-90"]),
    ];

    // Repeat <command> (D7): the first entry of the view's menus, by its id, as its title names the command.
    private static MenuEntry RepeatEntry(IReadOnlyList<PaletteItem> palette) => MenuEntry.Of(palette.First(i => i.CommandId == "edit.repeat"));

    /// <summary>The menu open now, if any (for tests).</summary>
    internal ContextMenu? OpenMenu { get; private set; }

    /// <summary>The entries the menu shows for one context, each the palette's own command. A name the palette hasn't
    /// got now is a fault in Swarf, said, never an entry left out quietly.</summary>
    private static MenuEntry Named(IReadOnlyList<PaletteItem> palette, string key) =>
        palette.FirstOrDefault(i => i.Key == key) is { } item ? MenuEntry.Of(item)
            : throw new InvalidOperationException($"The menu names \"{key}\", which the palette hasn't got.");

    private static List<MenuEntry> Groups(IReadOnlyList<PaletteItem> palette, IEnumerable<IEnumerable<string>> groups)
    {
        var entries = new List<MenuEntry>();
        foreach (var group in groups.Select(g => g.ToList()).Where(g => g.Count > 0))
        {
            if (entries.Count > 0)
            {
                entries.Add(MenuEntry.Separator);
            }

            entries.AddRange(group.Select(k => Named(palette, k)));
        }

        return entries;
    }

    /// <summary>The menu of the selected node's row, or of several selected (C15's table says what each does with
    /// several): only Draw for a sketch (or a node in one), and whichever of Suppress and Unsuppress applies.</summary>
    internal IReadOnlyList<MenuEntry> NodeMenuEntries()
    {
        var s = Store.State;
        var palette = PaletteItems();
        var sketch = SketchCommands.SketchFor(s) is not null;
        var suppressed = s.SelectedInOrder.Count > 0 && s.SelectedInOrder.All(id => s.Graph.Find(id)?.Node.Suppressed == true);
        // Make editable only for an imported drawing (its reason said there where it can't be done now); Ungroup only on a
        // group, as the other entries are about what's selected.
        var drawing = !s.Selection.Several && s.SelectedNode?.Operation == Core.Operations.BuiltIn.ImportDrawingId;
        var group = !s.Selection.Several && s.SelectedNode is { Operation: Core.Operations.Flow.Group };
        var groups = NodeMenu.Select(g => g.Where(k => (k != "Draw the selected sketch in the view" || sketch) && (k != Editable.Command || drawing) &&
                                                       (k != "Suppress the node" || !suppressed) && (k != "Unsuppress the node" || suppressed) &&
                                                       (k != UngroupTitle || group))).ToList();
        var entries = Groups(palette, groups);
        // The selected node's handles, each typed at it in the view (and one shown only when asked for, a Hole's Depth,
        // asked for so): the palette's own "Change … in the view", after Move in the view.
        var changes = palette.Where(i => i.Title.StartsWith("Change ", StringComparison.Ordinal) && i.Title.EndsWith(" in the view", StringComparison.Ordinal)).Select(MenuEntry.Of).ToList();
        entries.InsertRange(entries.FindIndex(e => e.Title == "Move in the view") + 1, changes);
        // A sketch's points are where holes go: its menu holds Hole, which drills at them (the Hole's At is the sketch).
        if (!s.Selection.Several && s.SelectedNode is { Operation: Core.Operations.Flow.Sketch } && s.Sketching is null && palette.Any(i => i.Key == "op.hole"))
        {
            entries.InsertRange(entries.FindIndex(e => e.Title == "Duplicate the node"), [Named(palette, "op.hole"), MenuEntry.Separator]);
        }

        // Move, with every way the keys move it, after the clipboard's group.
        var at = entries.FindIndex(e => e.Title == "Paste") + 1;
        entries.InsertRange(at, [MenuEntry.Separator, new MenuEntry("Move", null, s.Selected is null ? "Select a node first." : null, _ => { },
            [.. MoveMenu.Select(k => Named(palette, k))])]);
        return entries;
    }

    /// <summary>The menu asked for in the view: of the picks (their actions, from the one place they're declared, then the
    /// view's own for picks), of a vertex, of what's selected in sketch mode, or the view's own.</summary>
    internal IReadOnlyList<MenuEntry> ViewMenuEntries(ViewMenuKind kind)
    {
        var s = Store.State;
        var palette = PaletteItems();
        string? KeyOf(string key) => palette.FirstOrDefault(i => i.Key == key)?.Shortcut is { } k ? Ui.Keys(k) : null;
        switch (kind)
        {
            case ViewMenuKind.Picks when PicksPanel.Read(s).Picks is { } picks:
            {
                // Sketch here and Hole here are what Sketch and Hole do with one flat face picked: their keys, shown.
                var actions = PickActions.For(Store, picks, () => PicksPanel.Simplest(Store, picks), Model.ClickedAt(picks), HoleMade)
                    .Select(a => MenuEntry.Of(a, a.Id switch { "sketch" => KeyOf(Core.Operations.Flow.Sketch), "hole" => KeyOf("op.hole"), _ => null })).ToList();
                return [RepeatEntry(palette), MenuEntry.Separator, .. actions, MenuEntry.Separator,
                        .. PicksMenu.Where(k => k is not ("Isolate the picked faces" or "Look square at the picked face") || picks.Of == Core.Selection.Selects.Faces).Select(k => Named(palette, k))];
            }

            case ViewMenuKind.Picks when PicksPanel.ReadPair(s).Pair is { } pair:
                // Two faces on two parts: the placements, from the one place they're declared.
                return [RepeatEntry(palette), MenuEntry.Separator, .. PickActions.ForPair(Store, pair).Select(a => MenuEntry.Of(a)), MenuEntry.Separator, Named(palette, "Pin the measurement")];

            case ViewMenuKind.Picks when Commands.ReadJoint(s).Picks is { } joint:
                return [RepeatEntry(palette), MenuEntry.Separator, .. PickActions.ForJoint(Store, joint).Select(a => MenuEntry.Of(a)), MenuEntry.Separator, Named(palette, "Pin the measurement")];

            case ViewMenuKind.Picks or ViewMenuKind.Vertex:
                // Picks no selector can take (vertices, or edges and faces together): what can still be done, and Hole here
                // saying what to pick.
                var why = kind == ViewMenuKind.Vertex ? PickActions.HoleNeedsAFace : NotTakenWhy(s);
                return
                [
                    RepeatEntry(palette),
                    MenuEntry.Separator,
                    .. PickActions.NotTaken(why).Select(a => MenuEntry.Of(a, a.Id == "hole" ? KeyOf("op.hole") : null)),
                    MenuEntry.Separator,
                    Named(palette, "Pin the measurement"),
                    MenuEntry.Of(PickActions.Clear(Store)),
                ];
            case ViewMenuKind.Sketch:
                return SketchMenuEntries(palette);
            default:
                var own = Groups(palette, ViewOwnMenu);
                own.InsertRange(own.FindIndex(e => e.Title == "Next view") + 1,
                    ViewSubmenus.Select(m => new MenuEntry(m.Title, null, null, _ => { }, [.. m.Commands.Select(id => MenuEntry.Of(palette.First(i => i.CommandId == id)))])));
                return [RepeatEntry(palette), MenuEntry.Separator, .. own];
        }
    }

    // Why picks no rule takes can't be filleted, extruded or drilled: a mesh's triangles, or the picks' own problem.
    private static string NotTakenWhy(AppState s)
    {
        var item = s.Picked.Select(p => p.Item).FirstOrDefault();
        if (item is not null && s.Graph.Find(new NodeId(item)) is not null && s.ResultOf(new NodeId(item)) is Core.Values.MeshValue)
        {
            return "A mesh is triangles, not a solid's faces and edges: nothing can be rounded or extruded on it. Cut, join or drill it as a whole, or make a solid of it with Mesh to solid to work on its faces.";
        }

        return PicksPanel.Read(s).Problem ?? PickActions.HoleNeedsAFace;
    }

    // In sketch mode: what fits what's selected, as the toolbar beside it offers it (the palette's constraint commands, and
    // the toolbar's own construction), then the tools that copy what's selected (Mirror, the patterns, Offset), then
    // changing a dimension's value and deleting, the palette's.
    private List<MenuEntry> SketchMenuEntries(IReadOnlyList<PaletteItem> palette)
    {
        var s = Store.State;
        // Repeat <command> first, as in every menu of the view (D7).
        var entries = new List<MenuEntry> { RepeatEntry(palette), MenuEntry.Separator };
        var start = entries.Count;
        foreach (var (id, label) in SketchCommands.Offers(s))
        {
            if (SketchCommands.Relations.FirstOrDefault(r => r.Id == id) is { } relation)
            {
                entries.Add(Named(palette, $"{(relation.IsDimension ? "Dimension" : "Constrain")}: {relation.Name}"));
            }
            else if (id is "construction" or SketchCommands.NameOffer)
            {
                var offer = id;
                entries.Add(new MenuEntry(label, null, null, _ => Store.Dispatch(st => SketchCommands.Apply(st, Store.Registry, offer))));
            }
        }

        if (entries.Count > start)
        {
            entries.Add(MenuEntry.Separator);
        }

        // The tools that work on what's selected, by the palette's own entries, so Pattern in a line shows its key.
        if (s.Sketching is { Selected.Count: > 0 })
        {
            entries.AddRange(CopyingMenu.Select(k => Named(palette, k)));
            entries.Add(MenuEntry.Separator);
        }

        entries.Add(Named(palette, "Change the dimension's value"));
        entries.Add(Named(palette, "Delete what's selected in the sketch"));
        return entries;
    }

    /// <summary>The menu of a body in the bodies list: its eye's own command, and showing every body again.</summary>
    internal IReadOnlyList<MenuEntry> BodyMenuEntries(Body body)
    {
        var shown = body.Hidden;
        return
        [
            new MenuEntry(shown ? $"Show {body.Name}" : $"Hide {body.Name}", null, null, _ => Store.Dispatch(st => State.Bodies.Show(st, body, shown))),
            MenuEntry.Separator,
            Named(PaletteItems(), "Show all faces and shapes"),
        ];
    }

    /// <summary>The menu of a problem's row: showing it on the model, then the menu of its node (chosen as the row's
    /// press chooses it).</summary>
    internal IReadOnlyList<MenuEntry> ProblemMenuEntries() => [.. NodeMenuEntries()];

    /// <summary>
    /// Opens a menu of <paramref name="entries"/> on <paramref name="target"/>, at <paramref name="at"/> in it (else below
    /// it), named <paramref name="name"/> for assistive technology. A real menu: its items named in the palette's words,
    /// each with its key as its accelerator key, one that can't be done now disabled with why as its help; opened and
    /// closed by the platform's own menu, which assistive technology hears, and the focus put back where it was when it
    /// closes. It is view state: whatever changes what it was about (the graph, the selection, the picks, sketch mode's
    /// selection, choosing) closes it, so it never acts on something gone or other than it showed. In the browser, where
    /// the view's canvas would cover a menu drawn over it (C17), its entries are offered in the palette instead.
    /// </summary>
    internal void ShowMenu(string name, IReadOnlyList<MenuEntry> entries, Control target, Point? at = null)
    {
        OpenMenu?.Close();
        if (MenusInPalette)
        {
            _palette.Choose([.. Flattened(entries).Select(e => new PaletteItem(e.Title, "Menu", Icons.ChevronRight, () => e.Invoke(Say), e.Keys) { Unavailable = e.Unavailable })], name);
            return;
        }

        var before = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        // Held by the view it is in, or the whole window's, at the target's place there, never by the target: Avalonia closes a menu as
        // soon as what holds it leaves the window, and a row does whenever its list is drawn again, as when a volume lands a
        // moment after the model is worked out. (The model's view, for what is in it, as its pointer stays out for its own menus.)
        Control holder = ReferenceEquals(target, Model) || Model.IsVisualAncestorOf(target) ? Model : this;
        var menu = new ContextMenu
        {
            Name = "Menu",
            Placement = at is null ? PlacementMode.Bottom : PlacementMode.AnchorAndGravity,
            PlacementRect = target.TranslatePoint(at ?? default, holder) is { } corner ? new Rect(corner, at is null ? target.Bounds.Size : new Size(1, 1)) : null,
            PlacementAnchor = PopupAnchor.TopLeft, PlacementGravity = PopupGravity.BottomRight,
        };
        AutomationProperties.SetName(menu, name);
        menu.ItemsSource = Items(entries, () => ReferenceEquals(OpenMenu, menu) && menu.IsOpen);
        void Changed(AppState before0, AppState after)
        {
            if (!ReferenceEquals(before0.Graph, after.Graph) || before0.Selection != after.Selection || !ReferenceEquals(before0.Picked, after.Picked) ||
                (before0.Choosing is null) != (after.Choosing is null) || !SameSelected(before0, after))
            {
                menu.Close();
            }
        }

        Store.Changed += Changed;
        menu.Closed += (_, _) =>
        {
            Store.Changed -= Changed;
            if (ReferenceEquals(OpenMenu, menu))
            {
                OpenMenu = null;
            }

            // The focus back where it was, if the menu took it and it's still there to go back to.
            if (before is Visual { } visual && TopLevel.GetTopLevel(visual) is not null && before.Focusable &&
                !ReferenceEquals(TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement(), before))
            {
                before.Focus();
            }
        };
        OpenMenu = menu;
        menu.Open(holder);
    }

    // Sketch mode's selection compared by what it holds (a list rebuilt with the same entries is the same selection).
    private static bool SameSelected(AppState a, AppState b) =>
        (a.Sketching?.Selected ?? []).SequenceEqual(b.Sketching?.Selected ?? []);

    /// <summary>Whether menus are offered in the palette rather than drawn as menus: the browser, whose view's canvas
    /// covers anything drawn over it (tests set it, to see both).</summary>
    internal bool MenusInPalette { get; set; } = OperatingSystem.IsBrowser();

    private static IEnumerable<MenuEntry> Flattened(IEnumerable<MenuEntry> entries) =>
        entries.Where(e => !e.IsSeparator).SelectMany(e => e.Children is { } children ? Flattened(children) : [e]);

    // The items, each acting only while its menu is open: a closed menu's item, raised by anything, does nothing.
    private List<object> Items(IEnumerable<MenuEntry> entries, Func<bool> open)
    {
        var items = new List<object>();
        foreach (var entry in entries)
        {
            if (entry.IsSeparator)
            {
                items.Add(new Separator());
                continue;
            }

            // The title, with the key at the right in the palette's words, as the palette shows it.
            var header = new DockPanel { LastChildFill = true };
            if (entry.Keys is { } keys)
            {
                var shown = Ui.Text(keys, Tokens.TextSmall, Tokens.Muted);
                shown.Margin = new Thickness(Tokens.SpaceL, 0, 0, 0);
                shown.Name = "MenuKeys";
                DockPanel.SetDock(shown, Dock.Right);
                header.Children.Add(shown);
            }

            header.Children.Add(Ui.Text(entry.Title));
            var item = new MenuItem { Header = header, Name = $"Menu.{entry.Title}", IsEnabled = entry.Unavailable is null };
            AutomationProperties.SetName(item, entry.Title);
            if (entry.Keys is { } accelerator)
            {
                AutomationProperties.SetAcceleratorKey(item, accelerator);
            }

            if (entry.Unavailable is { } why)
            {
                // Never left out where a maker would look for it: shown, disabled, and saying why, to the pointer and aloud.
                AutomationProperties.SetHelpText(item, why);
                ToolTip.SetTip(item, why);
                ToolTip.SetShowOnDisabled(item, true);
            }

            if (entry.Children is { } children)
            {
                item.ItemsSource = Items(children, open);
            }
            else
            {
                var run = entry;
                item.Click += (_, _) =>
                {
                    if (!open())
                    {
                        return;
                    }

                    OpenMenu?.Close();
                    Ui.Run(() => run.Invoke(Say));
                };
            }

            items.Add(item);
        }

        return items;
    }

    // Why a command chosen can't be done now: said in the banner, as a note. It is the answer to what the maker has just
    // done (a key, the palette, a menu), so it is shown at once, before a message waiting to be dismissed, which waits on
    // behind it; never over a question (BannerMessage). The focus stays where it was.
    private void Say(string why) => ShowMessage(why, error: false, now: true);

    /// <summary>Opens the menu of the thing the keyboard's focus is on (the Menu key, Shift+F10): the graph's (the
    /// selected node's row), the view's (the picks, or the view's own), a problem's row, a body's eye. False where the
    /// focus is on nothing of these, and the key is left alone.</summary>
    private bool MenuForFocus()
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        // With the keyboard pointer out, the menu is what's under it, at it, as a right-click there would open it.
        if (focused is Visual p && Model.IsViewer(p) && Model.MenuAtPointer())
        {
            return true;
        }

        if (focused is Visual v && Model.IsViewer(v))
        {
            var kind = Store.State.Sketching is not null ? ViewMenuKind.Sketch : PicksPanel.Read(Store.State).Picks is not null || PicksPanel.ReadPair(Store.State).Pair is not null || Commands.ReadJoint(Store.State).Picks is not null ? ViewMenuKind.Picks
                : Store.State.Picked.Count > 0 ? ViewMenuKind.Vertex : ViewMenuKind.View;
            ShowViewMenu(new ViewMenu(kind, new Point(Model.Bounds.Width / 2, Model.Bounds.Height / 2), null));
            return true;
        }

        if (focused is Control { Tag: NodeId } row && Ui.InViewOnly(row) is false && row.Name?.StartsWith("Problem.", StringComparison.Ordinal) == true)
        {
            ShowMenu("Menu for the problem's node", ProblemMenuEntries(), row);
            return true;
        }

        if (focused is Button { Name: { } body } eye && body.StartsWith("Body.", StringComparison.Ordinal) && Model.BodyOf(eye) is { } b)
        {
            ShowMenu($"Menu for {b.Name}", BodyMenuEntries(b), eye);
            return true;
        }

        if (focused is null or TopLevel || ReferenceEquals(focused, _graph))
        {
            if (Store.State.Selected is not { } id)
            {
                return false;
            }

            ShowMenu(MenuName(), NodeMenuEntries(), _graph.RowOf(id) ?? (Control)_graph);
            return true;
        }

        return false;
    }

    // The node menu's name: for which node, or how many.
    private string MenuName() => Store.State.Selection.Several
        ? $"Menu for the {Store.State.Selection.Count} nodes selected"
        : Store.State.Selected is { } id ? $"Menu for {Telling.Name(Store.State.Graph, id)}" : "Menu";

    // The view's menu, where it was asked for.
    private void ShowViewMenu(ViewMenu menu)
    {
        var name = menu.Kind switch
        {
            ViewMenuKind.Picks => "Menu for what's picked",
            ViewMenuKind.Vertex => "Menu for the vertex picked",
            ViewMenuKind.Sketch => "Menu for what's selected in the sketch",
            _ => "Menu for the view",
        };
        ShowMenu(name, ViewMenuEntries(menu.Kind), Model, menu.At);
    }

    // Hole here made a hole: say what it is held to, and open its size, where the maker chooses it next.
    private void HoleMade(HoleSpot spot)
    {
        ShowMessage($"A hole {spot.Where}. {Core.Values.InWords.In(spot.Follows, Store.State.Graph.Settings)}", error: false);
        _inspector.OpenChoice("size");
    }
}
