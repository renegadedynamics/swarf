using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Viewer;
using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.Show.View;

/// <summary>
/// The Swarf viewer in VS Code (docs/vscode-extension.md, part 2): what a maker's program showed with
/// <c>Viewer.Show</c>, its bodies listed beside the view, each shown or hidden, one focused with the rest ghosted, and
/// the view's options: fit, orthographic, a section, hidden edges, exploding. A new scene replaces the last and keeps
/// the camera. Picking tells what's picked, with Kerf's index, for writing selectors in code. A scene that can't be
/// read, and a body that couldn't be meshed, say so; neither is left out quietly.
/// </summary>
public sealed class ShowView : UserControl
{
    private readonly StackPanel _list;
    private readonly TextBlock _status, _problem, _empty;
    private readonly ComboBox _section;
    private readonly ToggleButton _orthographic, _hiddenEdges, _grid, _origin;
    private readonly Slider _explode;
    private readonly StackPanel _exploding;
    private IReadOnlyList<SceneBody> _bodies = [];
    private SceneModel _together = SceneModel.Empty; // the bodies as they are, before exploding
    private readonly HashSet<string> _hidden = [];
    private string? _focus;
    private PickResult _hover = PickResult.None;

    public ShowView()
    {
        Session = ViewerControls.NewSession();
        // The ground grid and the origin, on at first as in Swarf's own view, so a program's parts show where they are;
        // Grid and Origin beside Orthographic turn them off. No printer's bed: that's a preference of Swarf's, which this
        // viewer has no way to keep.
        Session.ShowGrid = true;
        Session.ShowOrigin = true;
        var viewer = ViewerControls.Create(Session);

        _list = new StackPanel { Spacing = 2, Margin = new Thickness(Tokens.SpaceS) };
        var listPanel = new Border
        {
            Width = 200, BorderThickness = new Thickness(0, 0, 1, 0),
            Child = new ScrollViewer { Content = _list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
        }.Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);

        _status = Ui.Text("", Tokens.TextSmall);
        _status.Name = "ShowStatus";
        _status.TextWrapping = TextWrapping.Wrap;
        _problem = Ui.Text("", Tokens.TextBody, Tokens.Error);
        _problem.Name = "ShowProblem";
        _problem.TextWrapping = TextWrapping.Wrap;
        _problem.Margin = new Thickness(Tokens.SpaceM);
        _problem.IsVisible = false;
        _problem.VerticalAlignment = VerticalAlignment.Top;
        _empty = Ui.Text("Nothing shown yet. Call Viewer.Show(part) in a C# program run from VS Code's terminal, and it appears here.",
                         Tokens.TextBody, Tokens.Muted);
        _empty.Name = "ShowEmpty";
        _empty.TextWrapping = TextWrapping.Wrap;
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.VerticalAlignment = VerticalAlignment.Center;
        _empty.MaxWidth = 360;
        _empty.TextAlignment = TextAlignment.Center;

        var fit = Ui.Button("Fit", () => Session.FitAll());
        fit.Name = "ShowFit";
        ToolTip.SetTip(fit, "Fit everything shown in the view");
        _section = new ComboBox
        {
            ItemsSource = new[] { "No section", "Section across X", "Section across Y", "Section across Z", "Section box" },
            SelectedIndex = 0, Name = "ShowSection", FontSize = Tokens.TextSmall, Padding = new Thickness(8, 2),
        };
        ToolTip.SetTip(_section, "A section plane or box, its cut faces filled and hatched; drag its handles in the view");
        _section.SelectionChanged += (_, _) => Section(_section.SelectedIndex);
        _orthographic = Toggle("ShowOrthographic", "Orthographic", "Parallel lines stay parallel, as in a drawing");
        _orthographic.IsCheckedChanged += (_, _) => Session.Orthographic = _orthographic.IsChecked == true;
        _hiddenEdges = Toggle("ShowHiddenEdges", "Hidden edges", "Draw edges hidden behind faces, dashed");
        _hiddenEdges.IsCheckedChanged += (_, _) => Session.HiddenEdges = _hiddenEdges.IsChecked == true;
        _grid = Toggle("ShowGrid", "Grid", "The ground grid on Z = 0: 1, 10 and 100 mm squares as you zoom");
        _grid.IsChecked = true;
        _grid.IsCheckedChanged += (_, _) => Session.ShowGrid = _grid.IsChecked == true;
        _origin = Toggle("ShowOrigin", "Origin", "The origin, with the X, Y and Z axes in red, green and blue, each labelled");
        _origin.IsChecked = true;
        _origin.IsCheckedChanged += (_, _) => Session.ShowOrigin = _origin.IsChecked == true;
        _explode = new Slider { Minimum = 0, Maximum = 1, Width = 110, Name = "ShowExplode", VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(_explode, "Draw the bodies apart, moved out from their middle; only the view moves");
        _explode.ValueChanged += (_, _) =>
        {
            Arrange();
            ShowStatus();
        };
        _exploding = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4, IsVisible = false, VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Label("Explode"), _explode },
        };
        var options = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, VerticalAlignment = VerticalAlignment.Center,
            Children = { _exploding, _section, _orthographic, _hiddenEdges, _grid, _origin, fit },
        };
        var barContent = new DockPanel();
        DockPanel.SetDock(options, Dock.Right);
        barContent.Children.Add(options);
        barContent.Children.Add(_status);
        var bar = new Border { Child = barContent, Padding = new Thickness(Tokens.SpaceM, 4), BorderThickness = new Thickness(0, 1, 0, 0) }
            .Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);

        var view = new Grid { Children = { viewer, _empty, _problem } };
        var dock = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        DockPanel.SetDock(listPanel, Dock.Left);
        dock.Children.Add(bar);
        dock.Children.Add(listPanel);
        dock.Children.Add(view);
        Content = dock;
        this.Token(BackgroundProperty, Tokens.Background);

        Session.HoverChanged += hover =>
        {
            _hover = hover;
            ShowStatus();
        };
        Session.Picked += (pick, modifiers) =>
        {
            var picked = new HashSet<ElementRef>(modifiers.HasFlag(Modifiers.Shift) ? Session.Highlighted : []);
            if (pick.Top is { } top && !picked.Remove(top.Element))
            {
                picked.Add(top.Element);
            }

            Session.Highlighted = picked;
            ShowStatus();
        };
        Session.BoxPicked += (box, keys) =>
        {
            Session.Highlighted = BoxPicks.Apply(Session.Highlighted, box, keys).ToHashSet();
            ShowStatus();
        };
        Session.Failed += _ => ShowStatus();
        Session.CameraChanged += () =>
        {
            if ((Session.Rolled ? Session.RollDegrees : (int?)null) != _shownRoll)
            {
                ShowStatus(); // only as the roll changes: an orbit changes the camera every frame
            }
        };
        ActualThemeVariantChanged += (_, _) =>
        {
            Session.Colours = Tokens.ViewerColours(ActualThemeVariant);
            Arrange();
        };
        Session.Colours = Tokens.ViewerColours(ActualThemeVariant);
        ShowStatus();
    }

    public ViewerSession Session { get; }

    // The roll the status line says now, or null while the view is level.
    private int? _shownRoll;

    /// <summary>The bodies of the scene shown, in the program's order.</summary>
    public IReadOnlyList<SceneBody> Bodies => _bodies;

    /// <summary>
    /// How the mouse moves the view, from VS Code's settings (<c>swarf.viewer.navigation</c> and <c>swarf.viewer.trackpad</c>):
    /// a preset by its key, and whether scrolling is a trackpad's. A preset this viewer hasn't got is said (the returned
    /// words, for the extension to show) and Swarf's own used, never quietly.
    /// </summary>
    public string? Steer(string? preset, bool trackpad)
    {
        var found = Navigation.Find(preset);
        Session.Navigation = new NavigationSettings(found ?? Navigation.Swarf, Trackpad: trackpad);
        return found is null
            ? $"The setting swarf.viewer.navigation is “{preset}”, which isn't a way of moving the view this viewer has, so Swarf's own is used. " +
              $"It may be one of: {string.Join(", ", Navigation.All.Select(n => n.Key))}."
            : null;
    }

    /// <summary>
    /// The view's commands VS Code's keys reach (Keys 5): the extension contributes keybindings for them, active only while
    /// this viewer is focused, so VS Code's own Keyboard Shortcuts changes them (the "your own" layer there), and sends the
    /// command's id; the page handles no key itself, as VS Code is sent every key the viewer gets. Returns what to tell
    /// the maker where it did nothing (an id this viewer hasn't got, or nothing to level), else null.
    /// </summary>
    public string? Command(string id)
    {
        switch (id)
        {
            case "view.roll-left":
                Session.Roll(-RollStep);
                break;
            case "view.roll-right":
                Session.Roll(RollStep);
                break;
            case "view.roll-left-90":
                Session.Roll(-90);
                break;
            case "view.roll-right-90":
                Session.Roll(90);
                break;
            case "view.level":
                if (!Session.Level())
                {
                    // Said where the maker is looking, on the viewer's own status line, as the app says it: not a VS Code
                    // warning at every press.
                    Say("The view isn't rolled, so there's nothing to level.");
                    return null;
                }

                break;
            default:
                return $"The Swarf viewer has no command “{id}”.";
        }

        ShowStatus();
        return null;
    }

    // A passing note on the status line (nothing to level), and what takes it away.
    private string? _note;
    private Avalonia.Threading.DispatcherTimer? _noteTimer;

    /// <summary>The passing note on the status line, if any (for tests).</summary>
    public string? Note => _note;

    private void Say(string text)
    {
        _note = text;
        _noteTimer?.Stop();
        _noteTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _noteTimer.Tick += (_, _) =>
        {
            _noteTimer?.Stop();
            _note = null;
            ShowStatus();
        };
        _noteTimer.Start();
        ShowStatus();
    }

    /// <summary>The view's commands VS Code's keys reach, by their ids, as Swarf's own keys name them (a test holds the
    /// extension's keybindings to Swarf's own rows for these).</summary>
    public static IReadOnlyList<string> Commands { get; } = ["view.roll-left", "view.roll-right", "view.roll-left-90", "view.roll-right-90", "view.level"];

    // A small roll, as the app's Alt+Left gives (the roll ruling in C15).
    private const float RollStep = 15;

    /// <summary>
    /// Shows a scene as <c>Kerf.Swarf.Show</c> sends it, replacing the last and keeping the camera (the first is fitted).
    /// The problem if it can't be read, also shown over the view, with the last scene kept; else null.
    /// </summary>
    public string? Load(ReadOnlySpan<byte> scene)
    {
        IReadOnlyList<SceneBody> bodies;
        try
        {
            bodies = SceneFile.Read(scene);
        }
        catch (SceneFileException e)
        {
            var problem = $"A scene arrived that couldn't be shown: {e.Message}{(_bodies.Count > 0 ? " The last scene is still shown." : "")}";
            _problem.Text = problem;
            _problem.IsVisible = true;
            return problem;
        }

        _problem.IsVisible = false;
        // What was hidden or focused stays so where the same names come again, so running a program again changes
        // only what changed.
        var names = bodies.Select(b => b.Name).ToHashSet();
        var hiddenNames = _bodies.Where(b => b.Item is { } i && _hidden.Contains(i.Id)).Select(b => b.Name).Where(names.Contains).ToHashSet();
        var focusName = _bodies.FirstOrDefault(b => b.Item?.Id == _focus)?.Name;
        _bodies = bodies;
        _hidden.Clear();
        _hidden.UnionWith(bodies.Where(b => b.Item is not null && hiddenNames.Contains(b.Name)).Select(b => b.Item!.Id));
        _focus = focusName is null ? null : bodies.FirstOrDefault(b => b.Name == focusName && b.Item is not null)?.Item!.Id;
        _together = new SceneModel(bodies.Where(b => b.Item is not null).Select(b => b.Item!));
        Session.Highlighted = new HashSet<ElementRef>();
        _empty.IsVisible = false;
        List();
        Arrange();
        ShowStatus();
        return null;
    }

    /// <summary>Focuses on one body, the others ghosted and not picked; the same body again, or null, shows them all.</summary>
    public void Focus(string? id)
    {
        _focus = id == _focus ? null : id;
        if (_focus is { } f && _together.Find(f) is { } item)
        {
            Session.Fit(item.Bounds.Moved(Session.Scene.OffsetOf(f)));
        }

        List();
        Arrange();
        ShowStatus();
    }

    /// <summary>Shows or hides one body.</summary>
    public void SetShown(string id, bool shown)
    {
        if (shown ? _hidden.Remove(id) : _hidden.Add(id))
        {
            Session.Highlighted = Session.Highlighted.Where(e => e.Item != id).ToHashSet();
            Arrange();
            ShowStatus();
        }
    }

    /// <summary>The view from the bodies: hidden ones not drawn, the rest ghosted round a focused one, all exploded as
    /// far as the slider says.</summary>
    private void Arrange()
    {
        var shown = _together.Items.Where(i => !_hidden.Contains(i.Id)).ToList();
        _exploding.IsVisible = shown.Count > 1;
        var amount = shown.Count > 1 ? (float)_explode.Value : 0;
        Session.Scene = _together.WithOffsets(Exploding.Offsets(shown, amount));
        Session.Hidden = new HashSet<string>(_hidden);
        var c = Session.Colours;
        var grey = Vector3.Lerp(c.CubeText, c.Background, 0.35f);
        Session.Ghosts = _focus is { } f && !_hidden.Contains(f)
            ? shown.Where(i => i.Id != f).ToDictionary(i => i.Id, _ => (Ghost)grey)
            : new Dictionary<string, Ghost>();
    }

    private void Section(int index)
    {
        var bounds = _together.Bounds;
        if (index == 4)
        {
            Session.Section = null;
            var margin = new Vector3(0.05f * MathF.Max(bounds.Diagonal, 1));
            Session.SectionBox = bounds.IsEmpty ? null : new SectionBox(bounds.Min - margin, bounds.Max + margin);
            return;
        }

        Session.SectionBox = null;
        Session.Section = index switch
        {
            1 => new SectionPlane(Vector3.UnitX, bounds.IsEmpty ? 0 : bounds.Centre.X),
            2 => new SectionPlane(Vector3.UnitY, bounds.IsEmpty ? 0 : bounds.Centre.Y),
            3 => new SectionPlane(Vector3.UnitZ, bounds.IsEmpty ? 0 : bounds.Centre.Z),
            _ => null,
        };
    }

    /// <summary>The bodies listed: a box to show or hide each, its name to focus on it, and why one has no mesh.</summary>
    private void List()
    {
        _list.Children.Clear();
        _list.Children.Add(Ui.Label(_bodies.Count == 1 ? "1 body" : $"{_bodies.Count} bodies"));
        foreach (var body in _bodies)
        {
            if (body.Item is not { } item)
            {
                var failed = Ui.Text($"{body.Name}: {body.Error}", Tokens.TextSmall, Tokens.Error);
                failed.TextWrapping = TextWrapping.Wrap;
                failed.Name = $"Body.{body.Name}";
                _list.Children.Add(failed);
                continue;
            }

            var shown = new CheckBox { IsChecked = !_hidden.Contains(item.Id), MinWidth = 0, Padding = new Thickness(4, 0), Name = $"Shown.{item.Id}" };
            ToolTip.SetTip(shown, "Show or hide this body");
            shown.IsCheckedChanged += (_, _) => SetShown(item.Id, shown.IsChecked == true);
            var name = new Button
            {
                Content = body.Name, Padding = new Thickness(6, 2), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                FontSize = Tokens.TextBody, Name = $"Body.{item.Id}", Classes = { "flat" },
            };
            if (_focus == item.Id)
            {
                name.Token(Button.BackgroundProperty, Tokens.Selected);
            }

            ToolTip.SetTip(name, _focus == item.Id ? "Show all the bodies again" : "Focus on this body: the others ghosted, and the view fitted to it");
            name.Click += (_, _) => Focus(item.Id);
            var row = new DockPanel();
            DockPanel.SetDock(shown, Dock.Left);
            row.Children.Add(shown);
            row.Children.Add(name);
            _list.Children.Add(row);
            if (body.Warning is { } warning)
            {
                // What can't be trusted as drawn (a shape Kerf can't bound, C32), under its row.
                var warned = Ui.Text(warning, Tokens.TextSmall, Tokens.Warning);
                warned.TextWrapping = TextWrapping.Wrap;
                warned.Name = $"Warning.{item.Id}";
                _list.Children.Add(warned);
            }
        }
    }

    private void ShowStatus()
    {
        var parts = new List<string>();
        if (_note is { } note)
        {
            parts.Add(note);
        }

        if (Session.Failure is { } failure)
        {
            parts.Add(failure);
        }

        // The roll, while there is one, as the app's status line says it.
        _shownRoll = Session.Rolled ? Session.RollDegrees : null;
        if (_shownRoll is { } roll)
        {
            parts.Add(ViewerSession.RolledWords(roll));
        }

        var failed = _bodies.Count(b => b.Item is null);
        if (failed > 0)
        {
            parts.Add($"{failed} of {_bodies.Count} couldn't be meshed, and aren't drawn");
        }

        var picked = Session.Highlighted.ToList();
        if (picked.Count == 1)
        {
            parts.Add($"Picked: {Describe(picked[0])}");
        }
        else if (picked.Count == 2 && picked.All(p => p.Kind == ElementKind.Vertex) && Point(picked[0]) is { } a && Point(picked[1]) is { } b)
        {
            parts.Add($"Picked: two points {Mm(Vector3.Distance(a, b))} apart");
        }
        else if (picked.Count > 1)
        {
            parts.Add($"Picked: {picked.Count} elements");
        }

        if (_hover.Top is { } hover && !picked.Contains(hover.Element))
        {
            parts.Add(Describe(hover.Element));
        }

        if (_focus is { } f && NameOf(f) is { } focused)
        {
            parts.Add($"Focused on {focused}; click its name again to show all");
        }

        if (Session.Scene.Moved)
        {
            parts.Add("Exploded: only the view has moved them");
        }

        _status.Text = string.Join(" · ", parts);
    }

    /// <summary>
    /// What an element is, as far as a mesh can tell (the viewer has no Kerf): its body, kind and Kerf's index, with a
    /// face's area and an edge's length worked out from the mesh, so about, and a vertex's coordinates. In millimetres,
    /// as Kerf models are.
    /// </summary>
    internal string Describe(ElementRef e)
    {
        var name = NameOf(e.Item) ?? e.Item;
        if (_together.Find(e.Item) is not { } item)
        {
            return name;
        }

        return e.Kind switch
        {
            ElementKind.Face when e.Index < item.FaceCount => $"{name}, face {e.Index}: about {Number(FaceArea(item, e.Index))} mm²",
            ElementKind.Edge when e.Index < item.EdgeCount => $"{name}, edge {e.Index}: about {Mm(EdgeLength(item, e.Index))} long",
            ElementKind.Vertex when e.Index < item.VertexCount => $"{name}, vertex {e.Index}: ({Number(item.Points[e.Index].X)}, {Number(item.Points[e.Index].Y)}, {Number(item.Points[e.Index].Z)})",
            _ => name,
        };
    }

    private string? NameOf(string id) => _bodies.FirstOrDefault(b => b.Item?.Id == id)?.Name;

    private Vector3? Point(ElementRef e) =>
        _together.Find(e.Item) is { } item && e.Kind == ElementKind.Vertex && e.Index < item.VertexCount ? item.Points[e.Index] : null;

    internal static float FaceArea(SceneItem item, int face)
    {
        var area = 0f;
        for (var t = item.FaceTriangles[face]; t < item.FaceTriangles[face + 1]; t++)
        {
            var (a, b, c) = item.Tree.Corners(t);
            area += Vector3.Cross(b - a, c - a).Length() / 2;
        }

        return area;
    }

    internal static float EdgeLength(SceneItem item, int edge)
    {
        var length = 0f;
        for (var s = item.EdgeSegments[edge]; s < item.EdgeSegments[edge + 1]; s++)
        {
            length += Vector3.Distance(item.EdgePoint(2 * s), item.EdgePoint(2 * s + 1));
        }

        return length;
    }

    private static string Number(float x) => Math.Round(x, 2).ToString("0.##", CultureInfo.InvariantCulture);
    private static string Mm(float x) => $"{Number(x)} mm";

    private static ToggleButton Toggle(string name, string text, string tip)
    {
        var toggle = new ToggleButton { Content = text, Name = name, FontSize = Tokens.TextSmall, Padding = new Thickness(8, 3), CornerRadius = new CornerRadius(Tokens.RadiusS) };
        ToolTip.SetTip(toggle, tip);
        return toggle;
    }
}
