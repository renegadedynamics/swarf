using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The rest of the model behind the selected node, ghosted, and the bodies shown, each its own colour with an eye to hide
/// it (the roadmap's "Measure and context"; C17). Both are the view's alone: the model, the file, an export and what's
/// measured never change with them.
/// </summary>
public sealed partial class ModelView
{
    // The rest of the model's items, by shape, so moving the selection from step to step meshes and builds it once: the
    // model's end is the same shape however many of its steps are looked at. One that failed isn't kept.
    private const string ModelBehindTip = "The rest of the model, Ghosted or Hidden, behind the selected nodes: the model as it finally is, never picked";

    /// <summary>The sketch's own: the model behind the sketch, Ghosted or Hidden.</summary>
    private const string SketchBehindTip = "The model behind the sketch, Ghosted or Hidden: the solid it is drawn on and those its model edges are of";

    /// <summary>What hovering the rest of the model says (C17): it can't be picked, so how to select it.</summary>
    public const string RestHovered = "part of the rest of the model: select it in the graph";

    private static readonly ConditionalWeakTable<ModelShape, Dictionary<string, Task<SceneItem>>> ContextItems = new();

    // The rest of the model's body maps, made with its meshes off the UI thread: what Keep colours reads, never making one.
    private static readonly ConditionalWeakTable<ModelShape, BodyMap> ContextMaps = new();

    /// <summary>For tests: whether meshing a shape for the rest of the model fails, as Kerf's triangulation might.</summary>
    internal static Func<ModelShape, bool>? FailMeshing { get; set; }

    /// <summary>For tests: what meshing a shape drawn beside the one shown throws, where it throws (<see cref="Beside"/>):
    /// as Kerf refuses, as Kerf faults, or as Swarf would.</summary>
    internal static Func<ModelShape, Action?>? BesideThrows { get; set; }

    private ToggleButton _modelBehindView = null!;
    private GhostLook _ghostLook = new();
    private Border _ghostPanel = null!;
    private Slider _ghostOpacity = null!;
    private TextBlock _ghostOpacityText = null!, _ghostProblem = null!;
    private CheckBox _ghostColours = null!;
    private ComboBox _ghostTint = null!;
    private bool _showingGhostLook; // setting the panel's controls from the look, not the maker changing them
    private Border _bodiesPanel = null!;
    private WrapPanel _bodiesList = null!;
    private TextBlock _bodiesNote = null!;
    private BodyList _bodies = BodyList.None;
    private object? _bodiesShown; // what the list was last built from

    // Kerf's words for why the rest of the model isn't drawn (it couldn't be meshed), until a load draws it.
    private string? _contextProblem;

    /// <summary>What the status line says when the rest of the model can't be meshed: Swarf's words, Kerf's in the tip.</summary>
    public const string ContextMeshFailed = "the rest of the model couldn't be drawn, so it isn't shown (Kerf's words are in this line's tip)";

    // What was hidden and let go of, as it could no longer be told, said until the selection or the graph changes.
    private List<string> _lostSaid = [];
    private (Core.Graphs.NodeId?, Core.Graphs.Graph)? _lostFor;

    /// <summary>The rest of the model's bodies, as Keep colours draws them, each by its item's id without the ghost's
    /// suffix (so a body has the same colour ghosted and solid); none while drawn towards grey.</summary>
    public BodyList GhostBodies { get; private set; } = BodyList.None;

    /// <summary>The bodies drawn solid, as the list beside the view has them.</summary>
    public BodyList BodiesShown => _bodies;

    /// <summary>
    /// The list of bodies, an eye each: in the sidebar, under the size of what's shown, while several are drawn solid. Not
    /// above or below the view: there, appearing and going as the selection moves from a list to one of its shapes, it
    /// would resize the view, and the model would jump; the sidebar's other panels already come and go so.
    /// </summary>
    public Control BodiesPanel => _bodiesPanel;

    /// <summary>The panel of how ghosts look, in the sidebar while asked for (<see cref="ShowGhostPanel"/>).</summary>
    public Control GhostPanel => _ghostPanel;

    /// <summary>What the view puts in the sidebar, under the measuring: the panel of how ghosts look, while asked for, and
    /// the list of bodies, while there are several.</summary>
    public Control SidebarPanels { get; private set; } = null!;

    /// <summary>How ghosts look (E3, C17): the machine's preferences, kept as one change and drawn at once.</summary>
    public GhostLook GhostLook
    {
        get => _ghostLook;
        set => SetLook(value, keep: true);
    }

    // The look as last read from or written to the preferences: what a change is a change of, so only what the maker
    // changed is written, never what this window read at first over another window's later change.
    private GhostLook _keptLook = new();

    // Whether the opacity was dragged and not yet kept.
    private bool _opacityPending;

    /// <summary>Draws a look at once; keeps it (only what differs from what was kept) unless it is a drag going on.</summary>
    private void SetLook(GhostLook value, bool keep)
    {
        _ghostLook = value with { Problem = null, Unread = GhostLook.NoneUnread }; // what the maker chose is what's drawn, read or not before
        _opacityPending = !keep;
        if (keep && _preferences is { } preferences)
        {
            _ghostLook.Save(preferences, _keptLook);
            _keptLook = _ghostLook;
        }

        ShowGhostLook();
    }

    /// <summary>Keeps a dragged opacity, once, when the drag ends or a key has moved it.</summary>
    private void KeepOpacity()
    {
        if (_opacityPending)
        {
            SetLook(_ghostLook, keep: true);
        }
    }

    /// <summary>The control the view is drawn in (for tests: its size).</summary>
    internal Control ViewerControl => _viewer;

    /// <summary>The switch for the rest of the model, beside the view's others, and the list of bodies.</summary>
    private void MakeContextControls()
    {
        _modelBehindView = Toggle("ModelBehind", "Model: Ghosted", ModelBehindTip, "Model: the rest of the model, Ghosted");
        ToolTip.SetShowOnDisabled(_modelBehindView, true); // disabled, it says why
        _modelBehindView.IsCheckedChanged += (_, _) =>
        {
            if (_modelBehindView.IsChecked is { } on && on != _store.State.View.ModelBehind)
            {
                _store.Dispatch(st => Commands.View(st, v => v with { ModelBehind = on }));
            }
        };
        MakeGhostPanel();
        _bodiesList = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 2, LineSpacing = 2 };
        _bodiesNote = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        _bodiesNote.TextWrapping = TextWrapping.Wrap;
        _bodiesNote.Name = "BodiesNote";
        _bodiesPanel = new Border
        {
            Name = "BodiesPanel", IsVisible = false,
            Child = new StackPanel { Spacing = Tokens.SpaceXs, Children = { Ui.Label("Bodies"), _bodiesList, _bodiesNote } },
        }.ViewOnly(); // about what the view shows: the node's keys do nothing here (Ui.Kinds)
        SidebarPanels = new StackPanel { Spacing = Tokens.SpaceS, Children = { _ghostPanel, _bodiesPanel } };
    }

    /// <summary>Toggles the rest of the model, or in sketch mode the model behind the sketch, between Ghosted and Hidden
    /// (Shift+G in every mode, G outside sketch mode).</summary>
    public void ToggleModelBehind() => _store.Dispatch(RestOfTheModel.Toggle);

    /// <summary>Why the toggle can't be used now, or null: one reason for the palette, the menu, the keys and the bars.</summary>
    public string? RestUnavailable() => RestOfTheModel.Unavailable(_store.State);

    /// <summary>The panel of how ghosts look: the opacity, Keep colours and the tint, each said in words.</summary>
    private void MakeGhostPanel()
    {
        _ghostOpacity = new Slider
        {
            Name = "GhostOpacity", Minimum = GhostLook.Least, Maximum = GhostLook.Most, SmallChange = 1, LargeChange = 5, IsSnapToTickEnabled = true,
            TickFrequency = 1, Width = 160, VerticalAlignment = VerticalAlignment.Center,
        };
        _ghostOpacityText = Ui.Text("", Tokens.TextSmall);
        _ghostOpacityText.Name = "GhostOpacityText";
        _ghostOpacityText.VerticalAlignment = VerticalAlignment.Center;
        var opacityLabel = Ui.Text("Ghost opacity", Tokens.TextSmall);
        opacityLabel.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLabeledBy(_ghostOpacity, opacityLabel);
        _ghostOpacity.PropertyChanged += (_, e) =>
        {
            if (e.Property == RangeBase.ValueProperty && !_showingGhostLook && (int)Math.Round(_ghostOpacity.Value) != _ghostLook.Opacity)
            {
                // Drawn as it moves; kept once, when let go or moved by a key, never a write for every step of a drag.
                SetLook(_ghostLook with { Opacity = (int)Math.Round(_ghostOpacity.Value) }, keep: false);
            }
        };
        _ghostOpacity.AddHandler(Thumb.DragCompletedEvent, (_, _) => KeepOpacity(), handledEventsToo: true);
        _ghostOpacity.AddHandler(PointerReleasedEvent, (_, _) => KeepOpacity(), handledEventsToo: true);
        _ghostOpacity.AddHandler(KeyUpEvent, (_, _) => KeepOpacity(), handledEventsToo: true);
        _ghostOpacity.LostFocus += (_, _) => KeepOpacity();
        _ghostColours = new CheckBox { Name = "GhostKeepColours", Content = "Keep colours", FontSize = Tokens.TextSmall };
        ToolTip.SetTip(_ghostColours, "Each body's own colour, faded. Off, ghosts are drawn towards grey, so they read as not the thing worked on whatever their colour.");
        _ghostColours.IsCheckedChanged += (_, _) =>
        {
            if (!_showingGhostLook)
            {
                GhostLook = _ghostLook with { KeepColours = _ghostColours.IsChecked == true };
            }
        };
        _ghostTint = new ComboBox { Name = "GhostTint", FontSize = Tokens.TextSmall, ItemsSource = (string[])["No tint", .. GhostTint.All.Select(t => t.Name)] };
        var tintLabel = Ui.Text("Ghost tint", Tokens.TextSmall);
        tintLabel.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLabeledBy(_ghostTint, tintLabel);
        _ghostTint.SelectionChanged += (_, _) =>
        {
            if (!_showingGhostLook && _ghostTint.SelectedIndex >= 0)
            {
                GhostLook = _ghostLook with { Tint = _ghostTint.SelectedIndex == 0 ? null : GhostTint.All[_ghostTint.SelectedIndex - 1] };
            }
        };
        _ghostProblem = Ui.Text("", Tokens.TextSmall, Tokens.Warning);
        _ghostProblem.Name = "GhostProblem";
        _ghostProblem.TextWrapping = TextWrapping.Wrap;
        var about = Ui.Text("How the rest of the model and the model behind a sketch are drawn. This machine's preference, never the file's.", Tokens.TextSmall, Tokens.Muted);
        about.TextWrapping = TextWrapping.Wrap;
        var close = Ui.IconButton(Icons.X, "Close how ghosts look", () => _ghostPanel.IsVisible = false, "GhostPanelClose");
        var heading = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        heading.Children.Add(close);
        heading.Children.Add(Ui.Label("Ghosts"));
        _ghostPanel = new Border
        {
            Name = "GhostPanel", IsVisible = false,
            Child = new StackPanel
            {
                Spacing = Tokens.SpaceXs,
                Children =
                {
                    heading, about,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { opacityLabel, _ghostOpacity, _ghostOpacityText } },
                    _ghostColours,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, Children = { tintLabel, _ghostTint } },
                    _ghostProblem,
                },
            },
        }.ViewOnly();
    }

    /// <summary>Shows the panel of how ghosts look, in the sidebar (in the browser the view's canvas would cover anything
    /// drawn over it).</summary>
    public void ShowGhostPanel()
    {
        _ghostPanel.IsVisible = true;
        _ghostPanel.BringIntoView(); // under the measuring, which may fill the sidebar
        _ghostOpacity.Focus();
    }

    /// <summary>The look in the panel's controls and in what's drawn now.</summary>
    private void ShowGhostLook()
    {
        var look = _ghostLook;
        _showingGhostLook = true;
        _ghostOpacity.Value = look.Opacity;
        _ghostOpacityText.Text = $"{look.Opacity}%";
        _ghostColours.IsChecked = look.KeepColours;
        _ghostTint.SelectedIndex = look.Tint is { } t ? GhostTint.All.ToList().IndexOf(t) + 1 : 0;
        _showingGhostLook = false;
        _ghostProblem.Text = look.Problem;
        _ghostProblem.IsVisible = look.Problem is not null;
        if (_shown is { } shown)
        {
            Session.Ghosts = Ghosts(shown, _extras);
            ShowBodies(shown);
        }

        ShowStatus();
    }

    /// <summary>The bars' Model controls: the state where the maker is, in words, disabled saying why where there's nothing
    /// to ghost or hide.</summary>
    private void ShowRestControls()
    {
        if (_modelBehindView is null || _modelBehind is null)
        {
            return; // not made yet
        }

        var s = _store.State;
        var why = RestOfTheModel.Unavailable(s, _shown);
        foreach (var (control, ghosted, tip) in new[] { (_modelBehindView, s.View.ModelBehind, ModelBehindTip), (_modelBehind, s.View.ModelBehindSketch, SketchBehindTip) })
        {
            var said = RestOfTheModel.Said(ghosted ? RestState.Ghosted : RestState.Hidden);
            control.Content = $"Model: {said}";
            control.IsChecked = ghosted;
            AutomationProperties.SetName(control, ReferenceEquals(control, _modelBehind) ? $"Model: the model behind the sketch, {said}" : $"Model: the rest of the model, {said}");
            var here = ReferenceEquals(control, _modelBehind) == (s.Sketching is not null);
            if (ReferenceEquals(control, _modelBehindView))
            {
                control.IsVisible = here; // in sketch mode only the sketch's own: never a state sketch mode doesn't show
            }

            control.IsEnabled = !here || why is null;
            var keys = ReferenceEquals(control, _modelBehind) ? Keys.InSketchMode("view.model-behind") : Keys.Of("view.model-behind");
            if (here && why is not null)
            {
                ToolTip.SetTip(control, why);
            }
            else
            {
                control.Explained(tip, keys);
            }
        }
    }

    /// <summary>The grey the rest of the model is ghosted in: lighter than the grey round a focused shape, as it is further
    /// from what's being looked at.</summary>
    private System.Numerics.Vector3 ContextGrey => System.Numerics.Vector3.Lerp(Session.Colours.CubeText, Session.Colours.Background, 0.5f);

    /// <summary>
    /// The rest of the model's items for the scene, made off the UI thread once a shape and id. One that can't be meshed is
    /// left out, never taking the step down with it: the step is shown, the problem said, and it is forgotten, so the next
    /// result is tried afresh.
    /// </summary>
    private static async Task<(List<SceneItem> Items, string? Problem)> ContextScene(Shown shown, Core.Values.NumberUnit unit)
    {
        var items = new List<SceneItem>();
        foreach (var other in shown.Context)
        {
            Task<SceneItem> made;
            var byId = ContextItems.GetOrCreateValue(other.Shape);
            lock (byId)
            {
                if (!byId.TryGetValue(other.Id, out made!))
                {
                    var shape = other.Shape;
                    made = Task.Run(async () =>
                    {
                        if (FailMeshing?.Invoke(shape) == true)
                        {
                            throw new InvalidOperationException("meshing failed, as a test asked");
                        }

                        var item = SceneItem.FromMesh(other.Id, await MeshOf(shape));
                        // Its bodies and their prints, for Keep colours, worked out here and never on the UI thread.
                        var map = BodyMap.Of(shape);
                        _ = map.Prints;
                        ContextMaps.AddOrUpdate(shape, map);
                        return item;
                    });
                    byId[other.Id] = made;
                }
            }

            try
            {
                items.Add(await made);
            }
            catch (Exception e)
            {
                lock (byId)
                {
                    byId.Remove(other.Id);
                }

                Meshes.Remove(other.Shape);
                Console.Error.WriteLine($"Swarf view: the rest of the model couldn't be meshed. {e}");
                return ([], $"Kerf: {Core.Values.InWords.Kerfs(e.Message, unit)}");
            }
        }

        return (items, null);
    }

    /// <summary>Works out which body each face, edge and vertex of the shapes drawn solid is of, off the UI thread, so
    /// listing them after costs nothing.</summary>
    private static Task MapBodies(Shown shown) =>
        Task.Run(() =>
        {
            foreach (var item in State.Bodies.Drawn(shown))
            {
                _ = State.Bodies.Remembered(item, BodyMap.Of(item.Shape)).Prints;
            }
        });

    /// <summary>
    /// The bodies of what's drawn solid, for the viewer (each body's colour, and those hidden) and for the list, which
    /// shows only while there are several. One body, the view looks as it always did: the plain colour, no list. What was
    /// hidden and can no longer be told is let go of, once the state is settled, and said.
    /// </summary>
    private void ShowBodies(Shown? shown)
    {
        var s = _store.State;
        var list = shown is null || s.Sketching is not null ? BodyList.None : State.Bodies.Of(s, shown, Known(_bodies, GhostBodies));
        _bodies = list;
        if ((s.Selected, s.Graph) != _lostFor)
        {
            (_lostSaid, _lostFor) = ([], (s.Selected, s.Graph));
        }

        if (list.Forget.Count > 0 && !s.Evaluating && !s.Stale && shown is not null)
        {
            _lostSaid.AddRange(list.Lost.Except(_lostSaid));
            var forget = list.Forget;
            Dispatcher.UIThread.Post(() => _store.Dispatch(st => State.Bodies.Forget(st, forget)));
        }

        var viewer = new Dictionary<string, ItemBodies>();
        foreach (var group in list.Bodies.GroupBy(b => b.Item))
        {
            if (group.All(b => b.Colour < 0 && b.Own is null && !b.Hidden) || State.Bodies.Drawn(shown).FirstOrDefault(i => i.Id == group.Key) is not { } item)
            {
                continue;
            }

            var map = BodyMap.Of(item.Shape);
            var colours = new int[map.Count];
            foreach (var b in group)
            {
                colours[b.Index] = b.Colour;
            }

            viewer[group.Key] = new ItemBodies(map.Faces, map.Edges, map.Vertices, colours, group.Where(b => b.Hidden).Select(b => b.Index).ToHashSet()) { Own = OwnOf(group.First()) };
        }

        // Keep colours (E3): the rest of the model's bodies each in its own colour, the colour it has solid, known again by
        // the same rule as the bodies drawn solid (Bodies.Of), so an edit that reorders them doesn't swap their colours.
        // Its items named as the end's own (the ghost's suffix taken off), so a body is the same body ghosted and solid.
        if (_ghostLook.KeepColours && shown is { Context.Count: > 0 } &&
            shown.Context.All(c => ContextMaps.TryGetValue(c.Shape, out _)))
        {
            var mapped = shown.Context.Select(c => (Item: c with { Id = c.Id[..^State.Shown.ContextSuffix.Length] }, Map: ContextMaps.TryGetValue(c.Shape, out var m) ? m : null!)).ToList();
            var bare = s with { View = s.View with { HiddenBodies = [] } }; // hiding is the solid view's, never the ghost's
            GhostBodies = State.Bodies.Of(bare, mapped, Known(_bodies, GhostBodies));
            foreach (var (item, map) in mapped)
            {
                var colours = new int[map.Count];
                System.Numerics.Vector3? own = null;
                foreach (var b in GhostBodies.Bodies.Where(b => b.Item == item.Id))
                {
                    colours[b.Index] = b.Colour;
                    own = OwnOf(b);
                }

                if (own is not null || colours.Any(c => c >= 0))
                {
                    viewer[item.Id + State.Shown.ContextSuffix] = new ItemBodies(map.Faces, map.Edges, map.Vertices, colours, new HashSet<int>()) { Own = own };
                }
            }
        }

        if (viewer.Count != Session.Bodies.Count || viewer.Any(v => !Session.Bodies.TryGetValue(v.Key, out var was) || !Same(was, v.Value)))
        {
            Session.Bodies = viewer;
        }

        var o = s.View;
        _showAll.IsVisible = o.Peeled.Count > 0 || o.Focus is not null || list.Bodies.Any(b => b.Hidden);
        ListBodies(list);
    }

    // The bodies known before, for their colours: those last drawn solid first, then those last ghosted, so a body keeps
    // its colour whichever way it was last seen.
    private static BodyList Known(BodyList solid, BodyList ghosted) =>
        ghosted.Bodies.Count == 0 ? solid : new BodyList([.. solid.Bodies, .. ghosted.Bodies], [], []);

    private static bool Same(ItemBodies a, ItemBodies b) =>
        ReferenceEquals(a.FaceBody, b.FaceBody) && a.Colours.SequenceEqual(b.Colours) && a.Own == b.Own && a.Hidden.SetEquals(b.Hidden);

    // A body's own colour, where it has one in place of the palette's.
    private static System.Numerics.Vector3? OwnOf(Body body) =>
        body.Own is { } own && Core.Values.PartColours.Read(own) is var (red, green, blue) ? new(red, green, blue) : null;

    /// <summary>What a hidden body still counts for, said wherever bodies are hidden.</summary>
    public const string HiddenStillCounts = "Hidden only in the view: still part of the model, so measured in its size and checked against the bed, but left out of an export (said, with a button to put it in).";

    /// <summary>The list: an eye, a swatch of its colour and its name for each body, while there are several.</summary>
    private void ListBodies(BodyList list)
    {
        var key = (string.Join("|", list.Bodies.Select(b => $"{b.Item}:{b.Index}:{b.Of}:{b.Name}:{b.Colour}:{b.Own}:{b.Hidden}")), ActualThemeVariant);
        if (Equals(key, _bodiesShown))
        {
            return;
        }

        _bodiesShown = key;
        _bodiesPanel.IsVisible = list.Several;
        _bodiesList.Children.Clear();
        _bodiesNote.IsVisible = list.Bodies.Any(b => b.Hidden);
        _bodiesNote.Text = HiddenStillCounts;
        if (!list.Several)
        {
            return;
        }

        var palette = Tokens.BodyColours(ActualThemeVariant);
        foreach (var body in list.Bodies)
        {
            var colour = OwnOf(body) ?? (body.Colour < 0 ? palette[0] : palette[body.Colour % palette.Count]);
            var swatch = new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Avalonia.Media.Color.FromRgb((byte)(colour.X * 255), (byte)(colour.Y * 255), (byte)(colour.Z * 255))),
                Opacity = body.Hidden ? 0.35 : 1,
                BorderThickness = new Thickness(1),
            }.Token(Border.BorderBrushProperty, Tokens.Border);
            var eye = Icons.Create(body.Hidden ? Icons.EyeOff : Icons.Eye, 14, body.Hidden ? Tokens.Muted : Tokens.Text);
            eye.VerticalAlignment = VerticalAlignment.Center;
            var name = Ui.Text(body.Name, Tokens.TextSmall, body.Hidden ? Tokens.Muted : Tokens.Text);
            var button = new Button
            {
                Name = $"Body.{body.Item}.{body.Index}", Padding = new Thickness(6, 2), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(Tokens.RadiusS), Classes = { "flat" },
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Children = { eye, swatch, name } },
            }.Named(body.Hidden ? $"Show {body.Name}" : $"Hide {body.Name}"); // what the eye does, as its tooltip begins
            // The tooltip as it was; its help only what it says beyond the button's name.
            button.TipBeyond(body.Hidden
                ? $"Show {body.Name} again"
                : $"Hide {body.Name} in the view: only the view, so the model, the file, an export and what's measured keep it",
                body.Hidden ? $"Show {body.Name}" : $"Hide {body.Name}");
            var shown = body.Hidden;
            button.Click += (_, _) => Ui.Run(() => _store.Dispatch(st => State.Bodies.Show(st, body, shown)));
            button.Tag = body;
            // A right-click (Ctrl+click on a Mac) asks for the body's menu, never pressing the eye.
            MenuClicks.Attach(button, () => BodyMenuAsked?.Invoke(body, button));
            _bodiesList.Children.Add(button);
        }
    }

    /// <summary>A body's eye in the bodies list asked for its menu.</summary>
    public event Action<Body, Control>? BodyMenuAsked;

    /// <summary>The body an eye of the bodies list is for, if it is one.</summary>
    public Body? BodyOf(Control eye) => eye.Tag as Body;

    /// <summary>What the status line says of the rest of the model and the bodies.</summary>
    private void ContextStatus(Shown shown, List<string> parts, List<string> details)
    {
        var s = _store.State;
        var of = shown.ContextOf is { } end ? Telling.Name(s.Graph, end) : "the model";
        var g = Keys.Of("view.model-behind");
        if (shown.Rest == RestState.Hidden)
        {
            parts.Add($"the rest of the model ({of}) hidden" + (g is not null ? $" ({g} ghosts it)" : ""));
        }
        else if (shown.Context.Count > 0 && _contextProblem is null)
        {
            parts.Add($"the rest of the model ({of}) ghosted behind it" + (g is not null ? $" ({g} hides it)" : ""));
        }

        // In sketch mode, the model behind the sketch's own state, by the keys that act there (G is the Polygon tool's).
        if (shown.BehindSketch is { } behind)
        {
            var shiftG = Keys.InSketchMode("view.model-behind");
            parts.Add(behind == RestState.Ghosted
                ? "the model behind the sketch ghosted" + (shiftG is not null ? $" ({shiftG} hides it)" : "")
                : "the model behind the sketch hidden" + (shiftG is not null ? $" ({shiftG} ghosts it)" : ""));
        }

        // A ghost is never picked: hovered, it says how to select what it is part of.
        if (Session.GhostHover is { } ghost)
        {
            if (ghost.EndsWith(State.Shown.ContextSuffix, StringComparison.Ordinal))
            {
                parts.Add($"under the cursor: {RestHovered}");
            }
            else if (ghost.EndsWith(SketchCommands.BehindSuffix, StringComparison.Ordinal))
            {
                parts.Add("under the cursor: part of the model behind the sketch" +
                          (Keys.InSketchMode("sketch.model-edge") is { } n ? $": {n} picks its edges" : ": Model edge picks its edges"));
            }
        }

        if (_contextProblem is { } problem)
        {
            parts.Add(ContextMeshFailed);
            details.Add(problem);
        }

        if (shown.ContextNote is { } note)
        {
            parts.Add(Keys.Fill(note));
        }

        var hidden = _bodies.Bodies.Count(b => b.Hidden);
        if (hidden > 0)
        {
            parts.Add($"{hidden} bod{(hidden == 1 ? "y" : "ies")} hidden in the view, still part of the model: measured in its size and " +
                      "checked against the bed, left out of an export" + (Keys.Of("view.show-all") is { } a ? $" ({a} shows all)" : ""));
        }

        var pinsHidden = Measures.Pinned.Count(p => p.Picks.Any(Session.Concealed));
        if (pinsHidden > 0)
        {
            parts.Add($"{pinsHidden} pinned measurement{(pinsHidden == 1 ? "" : "s")} hidden with {(hidden == 1 ? "its body" : "their bodies")}");
        }

        parts.AddRange(_bodies.Lost.Union(_lostSaid));
    }
}
