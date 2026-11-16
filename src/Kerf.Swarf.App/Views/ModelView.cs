using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.App.Theme;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The view (vision.md): the model as it stood at the selected row, in the viewer, with a status line below it (not
/// over it: in the browser the viewer's canvas covers anything drawn on it, C17). A selector row shows the solid it
/// selects from with its selection highlighted. Picks in the view go into the app state (C15).
/// </summary>
public sealed class ModelView : UserControl
{
    // Meshes by solid, so going back to a row doesn't mesh it again; dropped with the solid.
    private static readonly ConditionalWeakTable<ModelShape, Task<ShapeMesh>> Meshes = new();

    private readonly AppStore _store;
    private readonly TextBlock _status;
    private Shown? _shown;
    private SceneItem? _item;
    private int _version;
    private (Part Part, string Id, System.Numerics.Vector3 Tint)? _tool;
    private readonly ComboBox _filter, _section;
    private readonly ToggleButton _hidden, _operands;
    private readonly Button _flip, _showAll;

    public ModelView(AppStore store)
    {
        _store = store;
        Session = ViewerControls.NewSession();
        var viewer = ViewerControls.Create(Session);
        _status = Ui.Text("");
        _status.TextWrapping = TextWrapping.Wrap;
        _status.FontSize = Tokens.TextSmall;
        _status.Name = "ViewStatus";
        // The view's options, beside the status (C15: in the app state, not undone).
        _filter = Choice("Filter", ["Faces, edges and vertices", "Faces", "Edges", "Vertices"], "What hovering and picking find (the selection filter)");
        _section = Choice("Section", ["No section", "Section across X", "Section across Y", "Section across Z"], "A section plane, with its cut faces filled and hatched; drag its handle in the view");
        _flip = Ui.IconButton(Icons.ArrowUp, "Keep the other side of the section", () => _store.Dispatch(st => Commands.View(st, v => v with { SectionFlipped = !v.SectionFlipped })), "FlipSection");
        _hidden = Toggle("HiddenEdges", "Hidden edges", "Draw edges hidden behind faces, dashed");
        _operands = Toggle("Operands", "Tool", "Show a Boolean's tool, ghosted");
        _showAll = Ui.Button("Show all", () => _store.Dispatch(Commands.ShowAll));
        _showAll.Name = "ShowAll";
        ToolTip.SetTip(_showAll, "Show the faces peeled away (H peels the face under the cursor, I isolates the picked faces)");
        _filter.SelectionChanged += (_, _) => _store.Dispatch(st => Commands.View(st, v => v with { Filter = Filters[Math.Max(0, _filter.SelectedIndex)] }));
        _section.SelectionChanged += (_, _) => ChooseSection(_section.SelectedIndex);
        _hidden.IsCheckedChanged += (_, _) => _store.Dispatch(st => Commands.View(st, v => v with { HiddenEdges = _hidden.IsChecked == true }));
        _operands.IsCheckedChanged += (_, _) => _store.Dispatch(st => Commands.View(st, v => v with { Operands = _operands.IsChecked == true }));
        var options = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceS, VerticalAlignment = VerticalAlignment.Center,
            Children = { _showAll, _filter, _section, _flip, _hidden, _operands },
        };
        var barContent = new DockPanel { Name = "ViewBar" };
        DockPanel.SetDock(options, Dock.Right);
        barContent.Children.Add(options);
        barContent.Children.Add(_status);
        var bar = new Border { Child = barContent, Padding = new Thickness(Tokens.SpaceM, 4), BorderThickness = new Thickness(0, 1, 0, 0) }
            .Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);
        var dock = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        dock.Children.Add(bar);
        dock.Children.Add(viewer);
        Content = dock;

        Session.HoverChanged += _ => ShowStatus();
        Session.Failed += _ => ShowStatus();
        Session.Picked += (pick, modifiers) => _store.Dispatch(s => Commands.Pick(s, Picks(s, pick, modifiers)));
        Session.BoxPicked += (box, _) => _store.Dispatch(s => Commands.Pick(s, s.Picked.Concat(box).ToHashSet())); // a box adds to the picks
        Session.SectionChanged += plane =>
        {
            if (plane is { } p)
            {
                _store.Dispatch(st => Commands.View(st, v => v with { SectionAt = v.SectionFlipped ? -p.Offset : p.Offset }));
            }
        };
        Session.ToolbarClicked += id =>
        {
            if (PicksPanel.Read(_store.State).Picks is { } picks)
            {
                PicksPanel.Act(_store, picks, id);
            }
        };
        store.Changed += (_, _) => Update();
        ActualThemeVariantChanged += (_, _) => Session.Colours = Tokens.ViewerColours(ActualThemeVariant);
        Session.Colours = Tokens.ViewerColours(ActualThemeVariant);
        Update();
    }

    public ViewerSession Session { get; }

    /// <summary>Finishes when the latest change to what is shown is in the viewer (for tests).</summary>
    public Task Shown { get; private set; } = Task.CompletedTask;

    private static readonly ElementKinds[] Filters = [ElementKinds.All, ElementKinds.Faces, ElementKinds.Edges, ElementKinds.Vertices];

    private static ComboBox Choice(string name, string[] items, string tip)
    {
        var combo = new ComboBox { ItemsSource = items, SelectedIndex = 0, Name = name, FontSize = Tokens.TextSmall, MinWidth = 0, Padding = new Thickness(8, 2) };
        ToolTip.SetTip(combo, tip);
        return combo;
    }

    private static ToggleButton Toggle(string name, string text, string tip)
    {
        var toggle = new ToggleButton { Content = text, Name = name, FontSize = Tokens.TextSmall, Padding = new Thickness(8, 3), CornerRadius = new CornerRadius(Tokens.RadiusS) };
        ToolTip.SetTip(toggle, tip);
        return toggle;
    }

    private void ChooseSection(int index) =>
        Section(index switch { 1 => SectionAxis.X, 2 => SectionAxis.Y, 3 => SectionAxis.Z, _ => (SectionAxis?)null });

    /// <summary>Starts a section across an axis through the middle of the model, or ends it (null).</summary>
    public void Section(SectionAxis? axis)
    {
        var bounds = Session.Scene.Bounds;
        var middle = bounds.IsEmpty || axis is null ? 0 : axis switch { SectionAxis.X => bounds.Centre.X, SectionAxis.Y => bounds.Centre.Y, _ => bounds.Centre.Z };
        _store.Dispatch(st => st.View.Section == axis ? st : Commands.View(st, v => v with { Section = axis, SectionAt = middle, SectionFlipped = false }));
    }

    /// <summary>The view options, as the viewer takes them, and the bar's controls showing them.</summary>
    private void ApplyView()
    {
        var v = _store.State.View;
        Session.Filter = v.Filter;
        Session.HiddenEdges = v.HiddenEdges;
        Session.Peeled = v.Peeled;
        Session.Section = v.Section is { } axis
            ? new SectionPlane((axis switch { SectionAxis.X => System.Numerics.Vector3.UnitX, SectionAxis.Y => System.Numerics.Vector3.UnitY, _ => System.Numerics.Vector3.UnitZ }) * (v.SectionFlipped ? -1 : 1),
                               v.SectionFlipped ? -v.SectionAt : v.SectionAt)
            : null;
        _filter.SelectedIndex = Array.IndexOf(Filters, v.Filter) is var f and >= 0 ? f : 0;
        _section.SelectedIndex = v.Section is { } a ? (int)a + 1 : 0;
        _flip.IsVisible = v.Section is not null;
        _hidden.IsChecked = v.HiddenEdges;
        _operands.IsChecked = v.Operands;
        _showAll.IsVisible = v.Peeled.Count > 0;
    }

    /// <summary>Peels away the face under the cursor (H).</summary>
    public void PeelHovered()
    {
        if (Session.Hover.Top is { Element.Kind: ElementKind.Face } h)
        {
            _store.Dispatch(s => Commands.Peel(s, h.Element));
        }
    }

    /// <summary>Isolates the picked faces (I): every other face of their solid peeled away.</summary>
    public void IsolatePicked()
    {
        if (_item is { } item)
        {
            _store.Dispatch(s => Commands.Isolate(s, [.. s.Picked], item.FaceCount));
        }
    }

    /// <summary>The selected Boolean's tool, to show ghosted: red for a cut, green for a union, blue for an intersection.</summary>
    private static (Part Part, string Id, System.Numerics.Vector3 Tint)? Tool(AppState s, Shown? shown)
    {
        if (!s.View.Operands || shown is null || s.SelectedRow is not { } row || row.Id != shown.Row ||
            row.Operation is not ("op.cut" or "op.union" or "op.intersect") || !row.Arguments.TryGetValue("tool", out var tool) ||
            State.Shown.SolidOf(s, row.Id, tool) is not { Part: Part part })
        {
            return null;
        }

        var tint = row.Operation switch
        {
            "op.cut" => new System.Numerics.Vector3(0.9f, 0.2f, 0.15f),
            "op.union" => new System.Numerics.Vector3(0.15f, 0.7f, 0.3f),
            _ => new System.Numerics.Vector3(0.2f, 0.45f, 0.9f),
        };
        return (part, $"{row.Id.Value}/tool", tint);
    }

    private static IReadOnlySet<ElementRef> Picks(AppState s, PickResult pick, Modifiers modifiers)
    {
        var picked = new HashSet<ElementRef>(modifiers.HasFlag(Modifiers.Shift) ? s.Picked : []);
        if (pick.Top is { } top && !picked.Remove(top.Element))
        {
            picked.Add(top.Element);
        }

        return picked;
    }

    private void Update()
    {
        var shown = State.Shown.For(_store.State);
        var tool = Tool(_store.State, shown);
        var samePart = shown is not null && _shown is not null && ReferenceEquals(shown.Shape, _shown.Shape) && shown.Row == _shown.Row &&
                       ReferenceEquals(tool?.Part, _tool?.Part);
        _shown = shown;
        _tool = tool;
        if (shown is null)
        {
            _item = null;
            Session.Scene = SceneModel.Empty;
        }
        else if (!samePart)
        {
            Shown = Load(shown, tool, ++_version);
        }

        ApplyView();
        Highlight();
        UpdateToolbar();
        ShowSketch();
        ShowStatus();
    }

    private (Core.Sheets.RowId?, Core.Sheets.Sheet, IReadOnlyDictionary<Core.Sheets.RowId, Core.Values.Value>, ThemeVariant)? _sketchKey;

    /// <summary>
    /// A constrained sketch shown with what holds it (C20, part 2): its geometry fixed or free (Fusion's black and blue),
    /// construction lighter, conflicts in red; its constraints' symbols; its dimensions' lines and values. Worked out
    /// again only when the sheet, its results or the theme change.
    /// </summary>
    private void ShowSketch()
    {
        var s = _store.State;
        var target = s.SelectedRow?.Id ?? Tree.Rows(s).LastOrDefault()?.Id;
        var key = (target, s.Sheet, s.Results, ActualThemeVariant);
        if (_sketchKey is { } last && last.Item1 == key.target && ReferenceEquals(last.Item2, key.Sheet) && ReferenceEquals(last.Item3, key.Results) &&
            last.Item4 == key.ActualThemeVariant)
        {
            return;
        }

        _sketchKey = key;
        var view = target is { } id ? SketchView.Of(s, id) : null;
        if (view is null)
        {
            Session.Marks = [];
            Session.Notes = [];
            return;
        }

        var c = Session.Colours;
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        System.Numerics.Vector3 Colour(SketchMark kind) => kind switch
        {
            SketchMark.Free => dark ? new(0.35f, 0.62f, 1f) : new(0.1f, 0.42f, 0.9f),
            SketchMark.Construction => System.Numerics.Vector3.Lerp(c.CubeText, c.Background, 0.55f),
            SketchMark.Conflict => new(0.86f, 0.16f, 0.12f),
            SketchMark.Warning => new(0.88f, 0.58f, 0.05f),
            SketchMark.Dimension => System.Numerics.Vector3.Lerp(c.CubeText, c.Background, 0.2f),
            SketchMark.Constraint => System.Numerics.Vector3.Lerp(c.CubeText, c.Background, 0.45f),
            _ => c.CubeText,
        };
        Session.Marks = [.. view.Lines.Select(l => new Mark(l.From, l.To, Colour(l.Kind)))];
        Session.Notes = [.. view.Notes.Select(n => new Note(n.At, n.Text, Colour(n.Kind)))];
    }

    /// <summary>The toolbar near the selection (C17): what can be done to the picks, beside their centre.</summary>
    private void UpdateToolbar()
    {
        if (PicksPanel.Read(_store.State).Picks is not { } picks || _item is null || _item.Id != picks.Source.Value)
        {
            Session.SetToolbar([], null);
            return;
        }

        var kind = picks.Of == Core.Selection.SelectorOf.Edges ? ElementKind.Edge : ElementKind.Face;
        var bounds = Scene.Bounds.Empty;
        foreach (var n in picks.Numbers.Where(n => n < _item.Count(kind)))
        {
            bounds = bounds.Union(_item.BoundsOf(kind, n));
        }

        IReadOnlyList<ToolbarItem> items = picks.Of == Core.Selection.SelectorOf.Edges && picks.Part is Sketch
            ? [new("selector", "Selector"), new("similar", "Similar")]
            : picks.Of == Core.Selection.SelectorOf.Edges
            ? [new("fillet", "Fillet"), new("chamfer", "Chamfer"), new("selector", "Selector"), new("similar", "Similar")]
            : picks.Part is Sketch
            ? [new("extrude", "Extrude"), new("selector", "Selector"), new("similar", "Similar")]
            : [new("extrude", "Extrude"), new("shell", "Shell"), new("selector", "Selector"), new("similar", "Similar")];
        Session.SetToolbar(items, bounds.IsEmpty ? null : bounds.Centre);
    }

    /// <summary>Meshes the solid off the UI thread (C18) and shows it, unless something newer has been asked for.</summary>
    private async Task Load(Shown shown, (Part Part, string Id, System.Numerics.Vector3 Tint)? tool, int version)
    {
        try
        {
            var mesh = await Meshes.GetValue(shown.Shape, p => Task.Run(() => p.Triangulate()));
            var item = await Task.Run(() => SceneItem.FromMesh(shown.Row.Value, mesh));
            SceneItem? toolItem = null;
            if (tool is { } t)
            {
                var toolMesh = await Meshes.GetValue(t.Part, p => Task.Run(() => p.Triangulate()));
                toolItem = await Task.Run(() => SceneItem.FromMesh(t.Id, toolMesh));
            }

            if (version != _version)
            {
                return;
            }

            _item = item;
            Session.Scene = new SceneModel(toolItem is null ? [item] : [item, toolItem]);
            Session.Ghosts = tool is { } g ? new Dictionary<string, System.Numerics.Vector3> { [g.Id] = g.Tint } : new Dictionary<string, System.Numerics.Vector3>();
            UpdateToolbar();
            if (_fitPending && shown.Note is null)
            {
                // The row the document opened at, not a solid shown while it was still being worked out.
                _fitPending = false;
                Session.FitAll(animate: false);
            }

            Highlight();
            // To the console too, so a headless browser run (tools/browser-screenshots.mjs) knows what the view shows.
            Console.WriteLine($"Swarf view: showing {Tree.Label(_store.State.Sheet, shown.Row)}, {item.FaceCount} faces");
        }
        catch (Exception e)
        {
            if (version == _version)
            {
                _item = null;
                Session.Scene = SceneModel.Empty;
                _meshFailure = $"The solid couldn't be meshed for the view: {e.Message}";
            }
        }

        ShowStatus();
    }

    private string? _meshFailure;

    private void Highlight()
    {
        var highlighted = new HashSet<ElementRef>(_store.State.Picked);
        if (_shown is { } s)
        {
            var id = s.Row.Value;
            highlighted.UnionWith(s.Edges.Select(i => new ElementRef(id, ElementKind.Edge, i)));
            highlighted.UnionWith(s.Faces.Select(i => new ElementRef(id, ElementKind.Face, i)));
        }

        Session.Highlighted = highlighted;
    }

    private void ShowStatus()
    {
        var parts = new List<string>();
        if (Session.Failure is { } failure)
        {
            parts.Add(failure);
        }

        if (_meshFailure is { } m)
        {
            parts.Add(m);
            _meshFailure = null;
        }

        var s = _store.State;
        if (_shown is { } shown)
        {
            var label = Tree.Label(s.Sheet, shown.Row);
            if (shown.Inspecting is { } parameter && s.SelectedRow is { } selected)
            {
                var op = _store.Registry.Find(selected.Operation);
                var display = op?.Parameter(parameter)?.DisplayName ?? parameter;
                parts.Add($"What {Tree.Label(s.Sheet, selected.Id)}'s {display} selects, on {label}");
            }
            else
            {
                parts.Add(shown.Note ?? $"{char.ToUpperInvariant(label[0])}{label[1..]}{(s.Sheet[shown.Row].Name is { } n ? $", {n}" : "")}");
            }
            if (shown.Edges.Count > 0)
            {
                parts.Add($"{shown.Edges.Count} edge{(shown.Edges.Count == 1 ? "" : "s")} selected by {Tree.Label(s.Sheet, s.Selected ?? shown.Row)}");
            }

            if (shown.Faces.Count > 0)
            {
                parts.Add($"{shown.Faces.Count} face{(shown.Faces.Count == 1 ? "" : "s")} selected by {Tree.Label(s.Sheet, s.Selected ?? shown.Row)}");
            }
        }
        else if (Tree.Rows(s).Count > 0)
        {
            parts.Add(s.Evaluating ? "Working it out…" : "No solid at or above the selected row yet.");
        }

        if (Session.Hover.Top is { } h)
        {
            parts.Add($"under the cursor: {h.Element.Kind.ToString().ToLowerInvariant()} {h.Element.Index}");
        }

        if (s.Picked.Count > 0)
        {
            parts.Add($"picked: {s.Picked.Count}");
        }

        _status.Text = parts.Count == 0 ? $"Add a row to make a solid: {Ui.Keys("Ctrl+K")}." : string.Join(" · ", parts);
        _status.Token(TextBlock.ForegroundProperty, Session.Failure is not null ? Tokens.Error : Tokens.Muted);
    }

    /// <summary>Looks at the whole model.</summary>
    public void FitAll() => Session.FitAll();

    private bool _fitPending;

    /// <summary>Fits the view to the model once the selected row's solid is shown (after opening a document, whose
    /// rows arrive one by one).</summary>
    public void FitWhenShown() => _fitPending = true;
}
