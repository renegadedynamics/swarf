using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Viewer;
using Kerf.Swarf.Viewer.Drawing;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// The view (vision.md): the model as it stood at the selected node, in the viewer, with a status line below it (not
/// over it: in the browser the viewer's canvas covers anything drawn on it, C17). A selector node shows the solid it
/// selects from with its selection highlighted. Picks in the view go into the app state (C15).
/// </summary>
public sealed partial class ModelView : UserControl
{
    // Meshes by solid, so going back to a node doesn't mesh it again; dropped with the solid.
    private static readonly ConditionalWeakTable<ModelShape, Task<ViewerMesh>> Meshes = new();

    // The solids Kerf can't bound (ViewTolerances), meshed by their edges' extent, so the status line says so while one is shown.
    // Each with what the status line says of it (ViewTolerances.Said): no box finite, or only a coarser one.
    private static readonly ConditionalWeakTable<ModelShape, string> Unbounded = new();

    /// <summary>A solid's mesh for the view, off the UI thread, once: at Kerf's own tolerances where Kerf can bound it, and
    /// by its edges' extent where it can't (a damaged face), which is remembered to be said.</summary>
    private static Task<ViewerMesh> MeshOf(ModelShape shape) => Meshes.GetValue(shape, p => Task.Run(() =>
    {
        var (tolerances, bounded) = ViewTolerances.For(p);
        if (!bounded)
        {
            Unbounded.AddOrUpdate(p, ViewTolerances.Said(p));
        }

        return p.Triangulate(tolerances);
    }));

    // Whether a solid shown now is one Kerf can't bound: said on the status line, in the warning's colour.
    private bool _unboundedShown;

    // What the status line says of the first shape shown that Kerf can't bound exactly, while _unboundedShown.
    private string _unboundedSaid = ViewTolerances.Unbounded;

    // Whether any of these is a shape Kerf can't bound exactly, remembering what is said of the first.
    private bool AnyUnbounded(IEnumerable<ModelShape> shapes)
    {
        foreach (var shape in shapes)
        {
            if (Unbounded.TryGetValue(shape, out var said))
            {
                _unboundedSaid = said;
                return true;
            }
        }

        return false;
    }

    private readonly AppStore _store;
    private readonly TextBlock _status;
    private Shown? _shown;
    private SceneItem? _item;
    private int _version;
    private IReadOnlyList<Extra> _extras = [];

    // What is drawn beside the shape shown to say something of it: a tool, a guide, one of a joint's marks.
    private sealed record Extra(Part Part, string Id, Ghost Look);
    private readonly ComboBox _filter, _section;
    private readonly ToggleButton _orthographic, _hidden, _operands;
    private readonly Button _flip, _showAll;
    private readonly Slider _explode;
    private readonly StackPanel _exploding;
    private bool _showingExplode; // setting the slider from the state, not the maker moving it

    // What's drawn round the model (the grid, the origin, the printer's bed): the maker's preferences, not the model's,
    // so kept in the preferences rather than the app state, and never undone. Their switches sit with the view's others.
    private Surroundings _surroundings = new();
    private IPreferences? _preferences;
    private readonly ToggleButton _grid, _origin, _bed;
    private readonly ComboBox _printer, _placed;
    private readonly TextBox _bedWidth, _bedDepth, _bedHeight;
    private readonly StackPanel _bedOptions, _bedSize;
    private bool _showingSurroundings; // setting the controls from the preferences, not the maker changing them

    // Sketch mode (C20, part 3): its bar above the view (not over it: the browser's canvas covers what's drawn on it),
    // the pointer's point on the sketch, and the sketch node the camera last turned to.
    private readonly Border _sketchBar;
    private readonly Dictionary<SketchTool, ToggleButton> _tools = [];
    private readonly ToggleButton _construction;
    private readonly ToggleButton _modelBehind;
    private readonly TextBlock _sketchHint;
    private readonly Control _sketchSaidIcon;
    private readonly Button _free;
    private readonly TextBlock _freeText;
    private Control _freeIcon;
    private System.Numerics.Vector3? _pointer;

    // The control that shows the viewer: given the keyboard's focus by a press on the view (ViewerSession.Pressed).
    private readonly Control _viewer;
    private Core.Graphs.NodeId? _sketchNode;
    private IReadOnlyList<Mark> _sketchMarks = [];
    private SketchGrab? _grab;
    private SketchLabelGrab? _labelGrab;
    private Kerf.Geometry.Point2D? _labelTo;

    // The notes of the sketch as drawn, in the order the viewer has them, so a press on one finds its dimension.
    private IReadOnlyList<SketchNote> _sketchNoteSources = [];
    private Kerf.Geometry.Point2D? _dragTo;

    // One step of a drag: the grabbed points pulled to the newest pointer position, the sketch drawn where it went.
    private void DragStep()
    {
        if (_grab is not { } grab || _dragTo is not { } to)
        {
            _dragTo = null;
            return;
        }

        _dragTo = null;
        if (grab.Refused is not null)
        {
            return; // nothing moves: letting go says why
        }

        _grab = SketchCommands.DragTo(grab, to);
        var selected = _store.State.Sketching?.Selected.ToHashSet(StringComparer.Ordinal) ?? [];
        Draw(SketchView.OfDrag(_grab.Drawing, _grab.Solution, selected, _store.State.Graph.Settings.Length));
        // What letting go here would join it to, a mark and a word, as a click shows it.
        var tolerance = Session.WorldPerPixel(World(to)) * 8;
        var hover = Session.Colours.Hover;
        Session.Notes = [.. _sketchNotes, .. SketchCommands.DropWords(_store.State, _grab, to, tolerance, !AltHeld)
                                                         .Select(w => new Note(World(w.At), w.Words, hover))];
        // A large sketch (a drawing made editable) shows its curves as they move, and works its faces out when let go:
        // working them out at each step would keep the drag from following the pointer (said, so the faces' standing
        // still isn't taken for the answer).
        if (_grab.Drawing.Profile.Count > LargeSketch)
        {
            _dragNote = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"This sketch has {_grab.Drawing.Profile.Count:N0} curves: its faces are worked out when you let go.");
            ShowStatus();
            return;
        }

        _facesWanted = _grab;
        if (!_facesBusy)
        {
            Shown = DragFaces();
        }
    }

    /// <summary>The most curves a sketch has for its faces to be worked out at each step of a drag; past it, the curves
    /// alone follow the pointer, and the faces come when it is let go. Measured (<c>EditableDragCostTests</c>, Release, this
    /// Mac, 23 November 2026): a step's solve 3 ms at 90 curves, 16 ms at 1,800, so the curves follow at 60 frames a second
    /// and more; a step's faces 80 ms at 90 curves and 101 at 180 by Every closed path, 33 and 44 by Every region, 464 and
    /// 180 at 1,800. At 150 the faces keep to about 10 a second.</summary>
    public const int LargeSketch = 150;

    private string? _dragNote;

    // The faces keeping up with a drag: worked out off the UI thread from the newest step's solution (steps that come
    // while one is being worked out are skipped, not queued), with the same call the node uses, so they're what letting go
    // will give. They stand in for the node's faces until the node is worked out again; if that starts first, they're
    // dropped. Where a step's curves enclose nothing Kerf can make faces of, the status line says so rather than keep
    // showing the last faces as if they were right.
    private SketchGrab? _facesWanted;
    private bool _facesBusy;
    private string? _dragProblem;

    private async Task DragFaces()
    {
        _facesBusy = true;
        try
        {
            while (_facesWanted is { } grab)
            {
                _facesWanted = null;
                var version = _version;
                if (grab.Drawing.Profile.Count == 0)
                {
                    continue; // points alone (a hole node's): no faces to follow the drag
                }

                var frame = _frame;
                // Its Faces from, as the node keeps its faces (C20): every region, or by its closed paths, even-odd.
                var everyClosedPath = grab.Node is { } dragged && _store.State.Graph.Find(dragged)?.Node is { } sketchNode && Core.Sketching.SketchNodes.EveryClosedPath(sketchNode);
                var unit = _store.State.Graph.Settings.Length;
                var (item, problem) = await Task.Run(() =>
                {
                    Kerf.Result<Kerf.Modeling.Sketch> faces;
                    try
                    {
                        faces = Core.Sketching.ConstrainedSketches.Faces(grab.Drawing, grab.Solution, everyClosedPath);
                    }
                    catch (Core.Refused refused)
                    {
                        // Every closed path can't be said here (its paths branch): said, as the node will say it.
                        return ((SceneItem?)null, (string?)Core.Values.InWords.In(refused.Carrying.Said, unit));
                    }

                    if (!faces.TryGetValue(out var sketch))
                    {
                        return ((SceneItem?)null, Core.Values.Explain.Error(Core.Operations.Flow.Sketch, "Sketch", null, Core.Values.ErrorValue.From(faces)).In(unit) is var e && e.Detail is { } d ? $"{e.Message} Kerf: {d}" : e.Message);
                    }

                    // Solved in the sketch's own XY, then put on its plane, as the node's result is (D11). Faces none of which
                    // Kerf can mesh fail (meshing.failed, from Kerf 0.10.0-offline.22), where they gave an empty mesh: what
                    // Kerf throws, sorted by the one rule (C10), is said as this step's problem and never leaves the drag's
                    // loop; anything else goes on as thrown, as before.
                    try
                    {
                        return (SceneItem.FromMesh(grab.Node.Value, Core.Values.Boxes.Triangulated(Core.Operations.BuiltIn.IsXY(frame) ? sketch : Kerf.Topology.Placement.FromFrame(frame) * sketch)), (string?)null);
                    }
                    catch (Exception x) when (Core.KerfFaults.Catches(x, asWas: false, out var threw))
                    {
                        // Kerf's code only where Kerf marked the refusal as its own: one told by its frames alone would read
                        // as engine.fault, a bug, beside words that say Kerf refused (as Choose.Whose sorts it).
                        return ((SceneItem?)null, threw == Core.KerfThrew.Bug
                            ? $"Kerf met a fault of its own meshing them, a bug in Kerf, not a problem with the sketch; please report it ({Core.KerfFaults.Fault})."
                            : x is Kerf.Modeling.ModelingException m ? $"Kerf couldn't mesh them to draw ({m.Error.Code.Value})."
                            : Core.KerfMarks.Marked(x) ? $"Kerf couldn't mesh them to draw ({Core.KerfMarks.DiagnosticOf(x).Code.Value})."
                            : "Kerf couldn't mesh them to draw.");
                    }
                });
                if (version != _version || _store.State.Sketching?.Node != grab.Node)
                {
                    continue; // the node's own result is on its way, or sketch mode has moved on
                }

                _dragProblem = problem is null ? null : $"While dragging, the sketch's faces can't be made: {problem}";
                if (item is not null)
                {
                    _item = item;
                    _unboundedShown = false; // the dragged sketch's flat faces alone are shown now
                    Session.Printed = new HashSet<string>(); // a sketch's faces: not a print
                    Session.Scene = new SceneModel([item]);
                }

                ShowStatus();
            }
        }
        finally
        {
            _facesBusy = false;
        }
    }
    private IReadOnlyList<Note> _sketchNotes = [];

    public ModelView(AppStore store, TimeProvider? time = null)
    {
        _store = store;
        Session = ViewerControls.NewSession(time);
        // The view is about the node (it shows it): the node's keys are its (Ui.Keeps).
        var viewer = ViewerControls.Create(Session).AboutTheNode();
        _viewer = viewer;
        _status = Ui.Text("");
        _status.TextWrapping = TextWrapping.Wrap;
        _status.FontSize = Tokens.TextSmall;
        _status.Name = "ViewStatus";
        // The view itself, which is drawn and holds nothing assistive technology can walk, is named and described by the
        // status line's words. The line isn't live: it changes as the pointer moves, and what must be heard of it is said
        // once, by the app's announcements (C26).
        viewer.Named(ViewName);
        AutomationProperties.SetIsControlElementOverride(viewer, true);
        AutomationProperties.SetControlTypeOverride(viewer, AutomationControlType.Image);
        // The view's options, beside the status (C15: in the app state, not undone).
        _filter = Choice("Filter", ["Faces, edges and vertices", "Faces", "Edges", "Vertices"], "What hovering and picking find (the selection filter)", "Selection filter");
        _section = Choice("Section", ["No section", "Section across X", "Section across Y", "Section across Z", "Section box"],
                          "A section plane or box, with its cut faces filled and hatched; drag its handles in the view", "Section");
        _flip = Ui.IconButton(Icons.ArrowUp, "Keep the other side of the section", () => _store.Dispatch(st => Commands.View(st, v => v with { SectionFlipped = !v.SectionFlipped })), "FlipSection");
        _orthographic = Toggle("Orthographic", "Orthographic", OrthographicTip);
        _hidden = Toggle("HiddenEdges", "Hidden edges", "Draw edges hidden behind faces, dashed");
        _operands = Toggle("Operands", "Tool", "Show a Boolean's tool, ghosted", "Tool: a Boolean's tool, ghosted in the view");
        MakeContextControls();
        _showAll = Ui.Button("Show all", () => _store.Dispatch(Commands.ShowAll));
        _showAll.Name = "ShowAll";
        // Exploding (docs/picking-and-seeing.md, part 3): shown only while several shapes are, from together to apart.
        _explode = new Slider { Minimum = 0, Maximum = 1, Width = 110, Name = "Explode", VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(_explode, "Draw the shapes shown apart, moved out from their middle, or an assembly's parts along the joints that hold them; only the view moves, and exporting writes them where they are");
        _explode.ValueChanged += (_, e) =>
        {
            if (!_showingExplode && BodiesOf(_shown) is { } of)
            {
                _store.Dispatch(st => Commands.View(st, v => v with { Exploded = e.NewValue > 0 ? (of, (float)e.NewValue) : null }));
            }
        };
        _exploding = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center, IsVisible = false,
            Children = { Ui.Text("Explode", Tokens.TextSmall, Tokens.Muted), _explode },
        };
        AutomationProperties.SetLabeledBy(_explode, _exploding.Children[0]); // the slider is called by the word beside it
        _exploding.Children[0].VerticalAlignment = VerticalAlignment.Center;

        _filter.SelectionChanged += (_, _) => _store.Dispatch(st => Commands.View(st, v => v with { Filter = Filters[Math.Max(0, _filter.SelectedIndex)] }));
        _section.SelectionChanged += (_, _) => ChooseSection(_section.SelectedIndex);
        _orthographic.IsCheckedChanged += (_, _) => _store.Dispatch(st => Commands.View(st, v => v with { Orthographic = _orthographic.IsChecked == true }));
        _hidden.IsCheckedChanged += (_, _) => _store.Dispatch(st => Commands.View(st, v => v with { HiddenEdges = _hidden.IsChecked == true }));
        _operands.IsCheckedChanged += (_, _) => _store.Dispatch(st => Commands.View(st, v => v with { Operands = _operands.IsChecked == true }));
        // The grid, the origin and the printer's bed: on or off, and while the bed is shown, which printer's and where.
        _grid = Toggle("Grid", "Grid", "The ground grid on Z = 0, the print bed's plane: 1, 10 and 100 mm squares as you zoom");
        _origin = Toggle("Origin", "Origin", "The origin, with the X, Y and Z axes in red, green and blue, each labelled", "Origin: the axes, drawn in the view");
        _bed = Toggle("Bed", "Bed", "Your printer's bed and build height, with a warning in the view when the model doesn't fit");
        _printer = Choice("Printer", [.. PrinterBed.Common.Select(b => b.Name), "Custom size"], "Which printer's bed", "Printer");
        _placed = Choice("BedPlaced", ["Corner at origin", "Centred"], "The bed's front-left corner at the origin, where most printers count from, or its centre there", "Where the bed is placed");
        _bedWidth = SizeBox("BedWidth", "The bed's width, along X, in mm");
        _bedDepth = SizeBox("BedDepth", "The bed's depth, along Y, in mm");
        _bedHeight = SizeBox("BedHeight", "The build height, along Z, in mm");
        _bedSize = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children = { _bedWidth, Ui.Text("×", Tokens.TextSmall, Tokens.Muted), _bedDepth, Ui.Text("×", Tokens.TextSmall, Tokens.Muted), _bedHeight, Ui.Text("mm", Tokens.TextSmall, Tokens.Muted) },
        };
        foreach (var label in _bedSize.Children.OfType<TextBlock>())
        {
            label.VerticalAlignment = VerticalAlignment.Center;
        }

        _bedOptions = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center, IsVisible = false,
            Children = { _printer, _bedSize, _placed },
        };
        _grid.IsCheckedChanged += (_, _) => ChangeSurroundings(v => v with { Grid = _grid.IsChecked == true });
        _origin.IsCheckedChanged += (_, _) => ChangeSurroundings(v => v with { Origin = _origin.IsChecked == true });
        _bed.IsCheckedChanged += (_, _) => ChangeSurroundings(v => v with { Bed = _bed.IsChecked == true });
        _printer.SelectionChanged += (_, _) => ChoosePrinter(_printer.SelectedIndex);
        _placed.SelectionChanged += (_, _) => ChangeSurroundings(v => v with { Printer = v.Printer with { Origin = _placed.SelectedIndex == 1 ? BedOrigin.Centre : BedOrigin.Corner } });
        // The options wrap onto a second line, right-aligned, when they don't fit beside the status, which always keeps
        // some room: with the bed's choices, or the Explode slider, they're wider than a narrow view.
        var options = new WrapPanel
        {
            Orientation = Orientation.Horizontal, ItemSpacing = Tokens.SpaceS, LineSpacing = 4, VerticalAlignment = VerticalAlignment.Center,
            ItemsAlignment = WrapPanelItemsAlignment.End,
            Children = { _showAll, _exploding, _filter, _section, _flip, _orthographic, _hidden, _operands, _modelBehindView, _grid, _origin, _bed, _bedOptions },
        };
        var barContent = new StatusBarPanel { Name = "ViewBar" }.Pane("The view's bar", AutomationLandmarkType.Region);
        // The model's problems, counted first on the line, opening the list under the view (no dialogue: the model stays
        // in reach).
        Problems = new ProblemsPanel(store, FrameProblem);
        _count = new Button
        {
            Padding = new Thickness(6, 2), Margin = new Thickness(0, 0, Tokens.SpaceS, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(Tokens.RadiusS), VerticalAlignment = VerticalAlignment.Center, Classes = { "flat" }, Name = "ProblemsCount",
        };
        _count.Click += (_, _) => Problems.Toggle();
        // Beside it, how many nodes are off (D2, "Suppress"): never a problem, always said; a press selects the next.
        _off = new Button
        {
            Padding = new Thickness(6, 2), Margin = new Thickness(0, 0, Tokens.SpaceS, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(Tokens.RadiusS), VerticalAlignment = VerticalAlignment.Center, Classes = { "flat" }, Name = "SuppressedCount", IsVisible = false,
        };
        _off.Click += (_, _) => store.Dispatch(NextSuppressed);
        barContent.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { _count, _off } });
        barContent.Children.Add(_status);
        barContent.Children.Add(options);
        // The text box a handle's value is typed into, out of sight (ModelView.Handles), as sketch mode's is in its bar.
        barContent.Children.Add(HandleEntryBox());
        Problems.Changed += ShowCount;
        ShowCount();
        var bar = new Border { Child = barContent, Padding = new Thickness(Tokens.SpaceM, 4), BorderThickness = new Thickness(0, 1, 0, 0) }
            .Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);
        // Sketch mode's bar: the tools, construction, the hint, and Finish.
        // The tools wrap onto a second line in a narrow view rather than push Finish out of sight.
        var tools = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 2, LineSpacing = 2, VerticalAlignment = VerticalAlignment.Center };
        // Their keys are the key table's, named once the window has it (ShowToolKeys).
        foreach (var (tool, label) in SketchTools)
        {
            var button = Toggle($"Sketch{tool}", label, null);
            button.Click += (_, _) => _store.Dispatch(st => SketchCommands.Tool(st, tool));
            _tools[tool] = button;
            tools.Children.Add(button);
        }

        // Pattern and offset (C20): on the bar after the drawing and editing tools, with no key of their own.
        foreach (var (tool, label, tip) in CopyingTools)
        {
            var button = Toggle($"Sketch{tool}", label, tip);
            button.Click += (_, _) => _store.Dispatch(st => SketchCommands.Tool(st, tool));
            _tools[tool] = button;
            tools.Children.Add(button);
        }

        _construction = Toggle("SketchConstruction", "Construction", "Draw construction geometry: it helps, but isn't part of the sketch's faces", "Construction: draw construction geometry");
        _construction.Click += (_, _) => _store.Dispatch(st => SketchCommands.Construction(st, _construction.IsChecked == true));
        tools.Children.Add(_construction);
        // The model behind the sketch (F11b), ghosted, to see and to pick edges of: shown unless hidden here.
        _modelBehind = Toggle("SketchModelBehind", "Model: Ghosted", SketchBehindTip, "Model: the model behind the sketch, Ghosted");
        ToolTip.SetShowOnDisabled(_modelBehind, true); // disabled, it says why
        _modelBehind.Click += (_, _) => Ui.Run(() => _store.Dispatch(st => Commands.View(st, v => v with { ModelBehindSketch = _modelBehind.IsChecked == true })));
        tools.Children.Add(_modelBehind);
        var finish = Ui.Button("Finish", () => _store.Dispatch(SketchCommands.Exit), accent: true);
        finish.Name = "SketchFinish";
        _sketchHint = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        _sketchHint.Name = "SketchHint";
        _sketchHint.TextWrapping = TextWrapping.Wrap;
        _sketchHint.VerticalAlignment = VerticalAlignment.Center;
        _sketchHint.Margin = new Thickness(Tokens.SpaceM, 0);
        // What sketch mode says that the hint can't (why a constraint wasn't added): with its icon, as well as in the
        // error colour, so colour isn't all that says it's a problem.
        _sketchSaidIcon = Icons.Create(Icons.CircleAlert, 14, Tokens.Error);
        _sketchSaidIcon.VerticalAlignment = VerticalAlignment.Center;
        _sketchSaidIcon.Margin = new Thickness(Tokens.SpaceM, 0, 0, 0);
        _sketchSaidIcon.IsVisible = false;
        _sketchSaidIcon.Name = "SketchSaidIcon";
        // How the sketch stands ("2 free"), a button: clicked, it selects what's still free to move and shows which ways.
        _freeText = Ui.Text("", Tokens.TextSmall);
        _freeText.VerticalAlignment = VerticalAlignment.Center;
        _freeIcon = Icons.Create(Icons.Move, 14, Tokens.Text);
        _freeIcon.VerticalAlignment = VerticalAlignment.Center;
        _free = new Button
        {
            Name = "SketchFree", Padding = new Thickness(8, 3), Margin = new Thickness(Tokens.SpaceS, 0), VerticalAlignment = VerticalAlignment.Center,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Children = { _freeIcon, _freeText } },
        };
        _free.Click += (_, _) => _store.Dispatch(SketchCommands.ShowFree);
        // Two rows: the tools and Finish; then how the sketch stands, and what to do next or what was said. In one row the
        // tools left no room in a view of ordinary width for the rest, which went unseen.
        var toolRow = new DockPanel();
        DockPanel.SetDock(tools, Dock.Left);
        DockPanel.SetDock(finish, Dock.Right);
        toolRow.Children.Add(tools);
        toolRow.Children.Add(finish);
        _free.Margin = new Thickness(0);
        var saidRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        DockPanel.SetDock(_free, Dock.Left);
        DockPanel.SetDock(_sketchSaidIcon, Dock.Left);
        // The text box what's typed in the view goes into, out of sight (ModelView.Sketching).
        var entry = EntryText();
        DockPanel.SetDock(entry, Dock.Left);
        saidRow.Children.Add(entry);
        saidRow.Children.Add(_free);
        var toolOptions = ToolOptions();
        DockPanel.SetDock(toolOptions, Dock.Left);
        saidRow.Children.Add(toolOptions);
        saidRow.Children.Add(_sketchSaidIcon);
        saidRow.Children.Add(_sketchHint);
        var sketchContent = new StackPanel { Children = { toolRow, saidRow } };
        _sketchBar = new Border { Child = sketchContent, Padding = new Thickness(Tokens.SpaceM, 4), BorderThickness = new Thickness(0, 0, 0, 1), IsVisible = false, Name = "SketchBar" }
            .Pane("Sketch mode's bar", AutomationLandmarkType.Region)
            .Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);

        // Choosing for a selector (Choose): its own bar, above the view as sketch mode's is, shown only while choosing.
        Choosing = new ChoosingBar(store).Pane("Choosing's bar", AutomationLandmarkType.Region);
        // Top to bottom as drawn, and in that order as children, so Tab and assistive technology's tree both go down the
        // view as it is drawn: the bar of the mode the maker is in (sketch mode's, choosing's) first, then the view, the
        // problems list, and the status line's bar with the view's standing options. (A dock put the bottom bar first,
        // as it lays out its children in order, and the view last, as it fills.)
        // The print checks under it, as the problems list is: one place for will it print.
        Print = new PrintPanel(store, this, () => _preferences);
        // Check fit beside them: the same place, for whether the parts fit together.
        Fit = new FitPanel(store, this, () => _preferences);
        // The list of faces, edges and vertices (pick by keys): under the view, before the problems, where Tab reaches it next.
        Elements = new ElementsPanel(this, store);
        var dock = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,Auto,Auto,Auto,Auto") };
        foreach (var (row, child) in new[] { (0, (Control)_sketchBar), (1, Choosing), (2, viewer), (3, Elements), (4, Problems), (5, Print), (6, Fit), (7, bar) })
        {
            Grid.SetRow(child, row);
            dock.Children.Add(child);
        }

        Content = dock;

        // A press anywhere on the view takes the keyboard's focus to it, away from any text box, in both heads: the keys
        // typed next (a size, a tool's letter) are the view's, never an inspector box's still holding the focus.
        Session.Pressed += _ => FocusView(pressed: true);
        // A press in the box drawn in the view is the box's: it stays open, the caret where it was pressed.
        Session.EntryPressed += EntryPressed;
        Session.CameraChanged += ResizeArrows;
        Session.HoverChanged += _ => ShowStatus();
        Session.KeyPointerChanged += ShowStatus;
        // The keyboard pointer follows the window's focus, by every route (pick by keys): see PointerFocusMoved.
        _viewer.LostFocus += (_, _) => PointerFocusMoved();
        AttachedToVisualTree += (_, _) =>
        {
            _focusWindow = TopLevel.GetTopLevel(this);
            _focusWindow?.AddHandler(GotFocusEvent, PointerFocusMoved, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
            if (_focusWindow is WindowBase window)
            {
                window.Activated += PointerWindowActivated;
            }
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _focusWindow?.RemoveHandler(GotFocusEvent, PointerFocusMoved);
            if (_focusWindow is WindowBase window)
            {
                window.Activated -= PointerWindowActivated;
            }

            _focusWindow = null;
        };
        Session.Failed += _ => ShowStatus();
        Session.MarkHovered += mark => PlaceHovered?.Invoke(mark is { } m && m < _placeOf.Count ? _placeOf[m] : null);
        // Who a click on the model belongs to, in this order: sketch mode's (the viewer sends it as a click on the drawing
        // plane, PlaneClicked, while one is drawn); choosing for a selector's (Choose: each click adds or takes away, and
        // what isn't on the selector's shape is refused, saying why); otherwise it picks, and what's picked is measured
        // (ViewMeasures). Sketch mode and choosing never overlap: each ends the other on entering.
        Session.Picked += (pick, modifiers) => OnPicked(pick, modifiers);
        // The status line says the roll as it changes, and only then (an orbit changes the camera every frame).
        Session.CameraChanged += () =>
        {
            SketchPointerFollowsCamera();
            if ((Session.Rolled ? Session.RollDegrees : (int?)null) != _shownRoll)
            {
                ShowStatus();
            }

            if (Session.Grips.Count > 0 && HandlesLegible() != _handlesLegible)
            {
                ShowJointNotes(); // a ring came into view, or went edge on
            }
        };

        // What a left drag is, decided by the mode, ahead of the preset and Left drag orbits (Keys 3): in sketch mode, a
        // box of the sketch's own lines and points with the Select tool once its plane is known, and otherwise the tool's
        // (a drawing or editing tool, Model edge, the plane not known yet), a click where it is let go; picking a reference
        // image's two points, the click's too. Never a box of the model's picks there.
        Session.LeftDragIs = () => LeftDragNow(_store.State);
        Session.BoxPicked += (box, keys) =>
        {
            if (_store.State.Sketching is { } sketching)
            {
                if (sketching.Tool == SketchTool.Select && Session.LastBox is { } drawn && SketchView.Of(_store.State, sketching.Node) is { } view)
                {
                    var r = drawn.Box;
                    var caught = SketchCommands.InBox(view, p => Session.Camera.Project(World(p), Session.Width, Session.Height) is { } q ? (q.X, q.Y) : null,
                                                      (r.X, r.Y, r.X + r.Width, r.Y + r.Height), drawn.Inside);
                    // The selection as it is when the box lands, not when it was drawn.
                    _store.Dispatch(s => s.Sketching is { } now ? SketchCommands.BoxSelected(s, BoxPicks.Apply(now.Selected, caught, keys)) : s);
                }

                return; // in sketch mode a box is never the model's picks
            }

            if (_store.State.Choosing is not null)
            {
                // A box that caught nothing of the kind wanted is looked at again for the other, so that is said. Its keys
                // do as any box's: none replaces, Shift adds, Ctrl toggles (BoxPicks).
                var caught = box.Count == 0 && Session.LastBox is { } last ? Session.InBox(last.Box, last.Inside, ElementKinds.Edges | ElementKinds.Faces) : box;
                var on = caught.Count > 0 ? ShapeClicked(caught.First()) : null;
                _store.Dispatch(s => Choose.Box(s, caught, on, _store.Search, (picked, fits) => BoxPicks.Apply(picked, fits, keys)));
            }
            else if (_shown is not { IsWhole: true })
            {
                _store.Dispatch(s => Commands.Pick(s, new PickList(BoxPicks.Apply(PickList.Ordered(s.Picked) ?? [.. s.Picked], box, keys))));
            }
        };
        Session.SectionChanged += plane =>
        {
            if (plane is { } p)
            {
                _store.Dispatch(st => Commands.View(st, v => v with { SectionAt = v.SectionFlipped ? -p.Offset : p.Offset }));
            }
        };
        Session.SectionBoxChanged += box => _store.Dispatch(st => Commands.View(st, v => v with { SectionBox = (box.Min, box.Max) }));
        Session.PlaneClicked += (point, modifiers) =>
        {
            if (ScalingClick(point))
            {
                return; // a point on a reference image being scaled
            }

            // Within a few pixels snaps; Alt draws exactly where clicked; Shift adds to the selection. A click on a
            // dimension's value selects the dimension. Enter with the keyboard pointer at a point of the grid, or one J
            // jumped to, clicks at that point exactly (piece D), the rest as the mouse's click.
            var tolerance = Session.WorldPerPixel(point) * 8;
            var dimension = DimensionAt(point);
            var at = Session.KeyClicking && SketchKeyPoint() is { } exact ? exact : Local(point);
            _store.Dispatch(st => SketchCommands.Click(st, at, tolerance, !modifiers.HasFlag(Modifiers.Alt),
                                                       modifiers.HasFlag(Modifiers.Shift), dimension));
        };
        // A double-click on a sketch's lines, where the view shows the sketch (selected, or the nearest above, or among
        // several), enters sketch mode on it, selecting what was double-clicked: what a newcomer expects of lines they see.
        // On anything else (a solid's face) it faces the surface, as it always has (C17).
        Session.DoubleClickTaken = SketchDoubleClicked;
        // A double-click on a dimension's value opens it to type over, where it is.
        Session.PlaneDoubleClicked += point =>
        {
            if (_store.State.Sketching is { Tool: SketchTool.Select } && DimensionAt(point) is { } dimension)
            {
                _store.Dispatch(st => SketchCommands.EditDimension(st, _store.Registry, dimension));
            }
        };
        // Dragging (part 4): a press on a point or an entity grabs it; the sketch follows the pointer, solved with Kerf's
        // drag; letting go writes where it ended up, one undo step.
        Session.CanGrab = point =>
        {
            var at = Local(point);
            // A dimension's label first: it's drawn over the geometry, so a press on it is for it.
            _labelGrab = Session.NoteAt(point) is { } note && note < _sketchNoteSources.Count
                ? SketchCommands.GrabLabel(_store.State, _sketchNoteSources[note], at)
                : null;
            if (_labelGrab is not null)
            {
                _grab = null;
                return true;
            }

            var tolerance = Session.WorldPerPixel(point) * 8;
            _grab = SketchCommands.Grab(_store.State, at, tolerance);
            return _grab is not null;
        };
        Session.PlaneDragged += point =>
        {
            if (_labelGrab is { } label)
            {
                // A label moves with the pointer, nothing solved: drawn where it would go, written back when let go.
                _labelTo = Local(point);
                if (SketchCommands.DraggingLabel(_store.State, label, _labelTo.Value) is { } dragged)
                {
                    Draw(dragged);
                }

                return;
            }

            // Pointer moves faster than frames: only the newest is solved, once the UI thread is free.
            PointerKeys();
            var first = _dragTo is null;
            _dragTo = Local(point);
            if (first)
            {
                Dispatcher.UIThread.Post(DragStep, DispatcherPriority.Background);
            }
        };
        Session.PlaneDropped += (at, moved, modifiers) =>
        {
            if (_labelGrab is { } label)
            {
                _labelGrab = null;
                var to = at is { } a ? Local(a) : _labelTo;
                _labelTo = null;
                if (moved && to is { } placed)
                {
                    _sketchKey = null; // drawn afresh from the node
                    _store.Dispatch(st => SketchCommands.PlaceLabel(st, label, placed));
                }

                return;
            }

            DragStep(); // the last move, if it's still waiting
            var grab = _grab;
            _grab = null;
            _dragProblem = null; // the node's own result says what's wrong from here
            _dragNote = null;

            if (moved && grab is not null)
            {
                // Let go on a point (an end, a centre, a middle, a line): joined to it, as a click there would be, unless
                // Alt is held or it would over-constrain the sketch.
                _sketchKey = null; // drawn afresh from the node once it's worked out
                var dropped = at is { } d ? Local(d) : (Kerf.Geometry.Point2D?)null;
                var tolerance = at is { } p ? Session.WorldPerPixel(p) * 8 : 0;
                _store.Dispatch(st => SketchCommands.Drop(st, grab, dropped, tolerance, !modifiers.HasFlag(Modifiers.Alt)));
            }
        };
        Session.PlanePointer += point =>
        {
            _pointer = point;
            PointerKeys(); // Alt as the pointer says, so the preview agrees with the click
            ShowPreview();
        };
        Session.ToolbarClicked += id =>
        {
            if (_store.State.Sketching is not null && id == "delete" && SketchDelete is { } delete)
            {
                delete(); // asked first where something uses what goes, as the key is
                return;
            }

            if (_store.State.Sketching is not null)
            {
                var graph = _store.State.Graph;
                _store.Dispatch(st => SketchCommands.Apply(st, _store.Registry, id));
                // A constraint or dimension put on from the bar is what Repeat starts again, as from the palette or a key.
                if (!ReferenceEquals(graph, _store.State.Graph) && SketchCommands.Relations.Any(r => r.Id == id))
                {
                    Made?.Invoke(SwarfKeys.Relation(id));
                }

                return;
            }

            // The toolbar's buttons are the pick's actions (PickActions), each run as the panel and the menu run it.
            if (_store.State.Choosing is null && _toolbarActions.FirstOrDefault(a => a.Id == id) is { } action)
            {
                Ui.Run(() => action.Invoke(say => Said?.Invoke(say)));
            }
        };
        Session.MenuRequested += (pick, x, y) => Ui.Run(() => Menu(pick, x, y));
        // The list under the pointer says each entry in measured words, as the list of faces, edges and vertices does.
        Session.ElementWords = WordsOf;
        // The selected node's handles (ModelView.Handles): pressed, dragged, let go.
        HandleEvents();
        store.Changed += (before, after) =>
        {
            KeepHandleDragTrue();
            // Turned for printing or back as drawn: which bed is drawn follows (C29: one bed at a time).
            // And what is said of the bed is said in the document's unit, so it follows that too.
            if (before.Graph.Settings.Print.IsAsDrawn != after.Graph.Settings.Print.IsAsDrawn || before.Graph.Settings.Length != after.Graph.Settings.Length)
            {
                ShowSurroundings();
            }

            Update();
        };
        ActualThemeVariantChanged += (_, _) =>
        {
            // The viewer's colours, and everything drawn in them: a sketch's marks, a Boolean's ghosted tool.
            Session.Colours = Tokens.ViewerColours(ActualThemeVariant);
            Update();
        };
        Session.Colours = Tokens.ViewerColours(ActualThemeVariant);
        Measures.Changed += () =>
        {
            ShowMeasures();
            ShowStatus();
        };
        ShowSurroundings();
        Update();
    }

    public ViewerSession Session { get; }

    // A double-click on the model, outside sketch mode and choosing: on a sketch the view shows (a Sketch node's, by itself
    // or among several), sketch mode on it, what is under the pointer selected in it; anything else isn't taken, and the
    // view faces the surface. The ghosted rest of the model can't be picked, so it is never what is double-clicked.
    private bool SketchDoubleClicked(PickResult pick)
    {
        var s = _store.State;
        if (s.Sketching is not null || s.Choosing is not null || pick.Top is not { } top)
        {
            return false;
        }

        var item = top.Element.Item;
        Core.Graphs.NodeId? node = _shown is { IsWhole: true } whole ? whole.Items.FirstOrDefault(i => i.Id == item)?.Node
            : _shown is { } one && item == one.Node.Value ? one.Node : null;
        if (node is not { } of || s.Graph.Find(of)?.Node is not { } shown ||
            (shown.Operation != Core.Operations.Flow.Sketch && State.Tree.SketchOf(s.Graph, of) is null))
        {
            return false;
        }

        // Where on the sketch, as drawn (an exploded view draws it moved), and within a few pixels there, as a click is.
        var at = top.Point - Session.Scene.OffsetOf(item);
        var tolerance = Session.WorldPerPixel(top.Point) * 8;
        _store.Dispatch(st => SketchCommands.EnterAt(st, of, at, tolerance));
        return true;
    }

    /// <summary>
    /// What a pick does, however it came (a click, a box's single pick, the list under the pointer, a click by a key, the
    /// list of faces, edges and vertices): the one handler, so every way in reaches the same state.
    /// </summary>
    private void OnPicked(PickResult pick, Modifiers modifiers, bool byClick = true)
    {
        // Sketch mode's Model edge (F11b): an edge of the model behind the sketch, or a face for each edge round its
        // outside. Through the sketch's own faces, which lie on the face it is drawn on and may be nearer the eye: the
        // nearest hit on the model behind is taken, an edge before a face; and a click on nothing of it says what to click.
        if (_store.State.Sketching is { Tool: SketchTool.ModelEdge })
        {
            ShownItem? Behind(Hit h) => _shown?.Others.FirstOrDefault(o => o.Id == h.Element.Item && o.Id.EndsWith(SketchCommands.BehindSuffix, StringComparison.Ordinal));
            var hits = (pick.Top is { } top ? [top, .. pick.Stack] : pick.Stack).Where(h => Behind(h) is not null).ToList();
            var chosen = pick.Top is { } first && Behind(first) is not null ? first
                : hits.Cast<Hit?>().FirstOrDefault(h => h!.Value.Element.Kind == ElementKind.Edge && h.Value.Offset <= 1) ?? hits.Cast<Hit?>().FirstOrDefault(h => h!.Value.Element.Kind == ElementKind.Face);
            if (chosen is { } hit && Behind(hit) is { Node: { } of } item)
            {
                _store.Dispatch(s => SketchCommands.PickModelEdge(s, of, item.Shape, hit.Element.Kind, hit.Element.Index));
            }
            else
            {
                _store.Dispatch(SketchCommands.MissedModelEdge);
            }

            return;
        }

        if (_store.State.Choosing is not null)
        {
            // With the shape the click was on: the rule is found on what was clicked, as part of the click, even
            // before the graph's evaluation has given the selector its shape (a click straight after adding the node).
            // Hovering finds only the kind wanted, so a click on the other kind (the middle of a face, while edges
            // are chosen) finds nothing: looked at again for any kind, so the bar says what to click instead.
            var element = pick.Top?.Element ??
                          (Session.LastClickAt is { } at ? Session.PickAt(at.X, at.Y, ElementKinds.Edges | ElementKinds.Faces).Top?.Element : null);
            var on = element is { } clicked ? ShapeClicked(clicked) : null;
            _store.Dispatch(s => Choose.Click(s, element, on, _store.Search));
            return;
        }

        // The parts of an assembly are picked on together to join two of them (Commands.ReadJoint): Shift+click takes a face or an edge there.
        if (_shown is { IsWhole: true } parts && modifiers.HasFlag(Modifiers.Shift) && pick.Top is { } struck && parts.Items.FirstOrDefault(i => i.Id == struck.Element.Item) is { Part: not null, Node: not null })
        {
            _store.Dispatch(s => Commands.Pick(s, Picks(s, pick, modifiers)));
            return;
        }

        // Several shapes shown together (a list, a group showing all): a pick would be on no one node's solid, so a
        // click selects the node it came from instead, where it can be picked on.
        if (_shown is { IsWhole: true } whole)
        {
            if (pick.Top is { } top && whole.Items.FirstOrDefault(i => i.Id == top.Element.Item) is { } item)
            {
                // A shape no node stands behind (a loop's or a call's list) has no node to select: said, never a click
                // that seems to be ignored.
                _store.Dispatch(s => item.Node is { } node ? Commands.Select(s, node) : s with { Refusal = Unrowed(s, whole.Node) });
            }

            return;
        }

        // Where on the face the click was, for Hole here. A pick made some other way (the list of faces, edges and vertices)
        // was no click, so it records none and leaves the last real one be: Hole here uses that only where the one face
        // picked is the face clicked (ClickedAt), so it never stands for a pick that wasn't a click on it.
        if (byClick)
        {
            Clicked(pick);
        }

        _store.Dispatch(s => Commands.Pick(s, Picks(s, pick, modifiers)));
    }

    /// <summary>Picks one element as a click on it would (Enter in the list of faces, edges and vertices), or adds it to the
    /// picks or takes it away as a Shift+click would (<paramref name="adding"/>: Space there), through the view's one pick
    /// handler: choosing, Model edge, several shapes shown and the picks all as a click.</summary>
    public void PickElement(ElementRef element, bool adding) =>
        OnPicked(new PickResult(new Hit(element, ElementPoint(element), 0, 0, true), []), adding ? Modifiers.Shift : Modifiers.None, byClick: false);

    // The shape shown that an element picked in the view is on: the one shown, where the element is that node's (C17);
    // null for anything else (a shape shown among others), which a choice then reads from what the graph gives.
    private ModelShape? ShapeClicked(ElementRef element) =>
        _shown is { IsWhole: false } shown && element.Item == shown.Node.Value ? shown.Shape : null;

    /// <summary>The bar shown while the view chooses for a selector (D7 of docs/format-4.md).</summary>
    public ChoosingBar Choosing { get; }

    // ----- Measuring (the roadmap's "Measure and context")

    /// <summary>What's picked, measured, and the measurements kept on screen: the view's, never the document's.</summary>
    public ViewMeasures Measures { get; } = new();

    /// <summary>The window's keys as the maker reads them, for the words and tooltips here that name a key (the status
    /// line, the problems' buttons, the measure panel): set by the window, and shown again whenever they change.</summary>
    public KeyNames Keys
    {
        get => _keyNames;
        set
        {
            _keyNames.Changed -= KeysChanged;
            _keyNames = value;
            Measures.Keys = value;
            Problems.Keys = value;
            value.Changed += KeysChanged;
            KeysChanged();
        }
    }

    private KeyNames _keyNames = KeyNames.Swarfs;

    // What sketch mode said that was last announced, so it is announced once.
    private SketchSaid? _announcedSaid;

    private const string OrthographicTip = "Parallel lines stay parallel, as in a drawing, rather than perspective";

    // The view's own buttons that name a key: named as the keys are now, a key taken away named no more.
    private void ShowViewKeys()
    {
        static void Accelerator(Control c, string? keys)
        {
            if (keys is null)
            {
                c.ClearValue(AutomationProperties.AcceleratorKeyProperty);
            }
            else
            {
                AutomationProperties.SetAcceleratorKey(c, keys);
            }
        }

        string? Clause(string command, string does) => Keys.Of(command) is { } k ? $"{k} {does}" : null;
        var peel = new[] { Clause("view.peel", "peels the face under the cursor"), Clause("view.isolate", "isolates the picked faces") }.OfType<string>().ToList();
        ToolTip.SetTip(_showAll, "Show the faces peeled away" + (peel.Count > 0 ? $" ({string.Join(", ", peel)})" : "") +
                                 ", and the shapes ghosted round a focused one" + (Keys.Of("view.focus") is { } q ? $" ({q} focuses)" : ""));
        var ortho = Keys.Of("view.orthographic");
        _orthographic.Explained(OrthographicTip, ortho);
        Accelerator(_orthographic, ortho);
        if (_modelBehindView is { } behind && _modelBehind is { } sketchBehind)
        {
            ShowRestControls();
            Accelerator(behind, Keys.Of("view.model-behind"));
            Accelerator(sketchBehind, Keys.InSketchMode("view.model-behind"));
        }
    }

    // Whatever names a key once (a tooltip) names it again; the status line is worked out afresh.
    private void KeysChanged()
    {
        ShowViewKeys();
        ShowCount();
        ShowStatus();
        if (_store.State.Sketching is not null)
        {
            UpdateSketchMode();
        }
    }

    private IReadOnlyList<MeasureMark> _measureMarks = [];

    /// <summary>
    /// The measurements in the view: the current one's line or arc, and each kept one's, numbered as the sidebar lists
    /// them. Drawn only on the shape they measured, where it's drawn (an exploded view moves a shape, and its measurement
    /// with it): never on another node's shape, or a shape still being meshed, as if it were that one's.
    /// </summary>
    private void ShowMeasures()
    {
        var colour = Tokens.ViewerColour(Tokens.Text, ActualThemeVariant);
        var warning = Tokens.ViewerColour(Tokens.Warning, ActualThemeVariant);
        MeasureMark? Placed(Core.Graphs.NodeId node, ModelShape shape, MeasureMark mark, System.Numerics.Vector3? tint = null) =>
            _item is { } item && item.Id == node.Value && ReferenceEquals(_itemShape, shape) && Session.Scene.Find(item.Id) is not null
                ? mark.Moved(Session.Scene.OffsetOf(item.Id)) with { Colour = tint ?? colour }
                : null;

        var marks = new List<MeasureMark>();
        var pins = Measures.Pinned.Where(p => p.State == PinState.Current).ToList();
        if (Measures.Current is { Mark: { } current } && Measures.CurrentOf is { } of &&
            !pins.Any(p => p.Node == of.Node && ViewMeasures.SamePicks(p.Picks, of.Picks) && ReferenceEquals(p.Shape, of.Shape)) &&
            Placed(of.Node, of.Shape, current) is { } drawn)
        {
            marks.Add(drawn);
        }

        foreach (var pin in pins.OrderBy(p => p.Number))
        {
            // One followed by its number is a guess, so a warning: in the warning colour, every line dashed and its label
            // saying "check", never drawn as if certain (the sidebar says what that means).
            var shown = pin.Measured.Mark is not { } mark ? null
                : pin.Followed ? mark with { Label = $"{pin.Number}: {mark.Label} {FollowedMark}", Lines = [.. mark.Lines.Select(l => l with { Dashed = true })] }
                : mark with { Label = $"{pin.Number}: {mark.Label}" };
            if (shown is not null && !pin.Picks.Any(Session.Concealed) && Placed(pin.Node, pin.Shape, shown, pin.Followed ? warning : null) is { } kept)
            {
                marks.Add(kept);
            }
        }

        // Check fit's, drawn where the model is (its pairs are between bodies, so not on one shape's place alone): on nothing, exploded.
        if (Explosion() == 0)
        {
            marks.AddRange(_fitMarks);
        }

        // Set only when it changes, so the renderer builds the lines again only then.
        if (!marks.SequenceEqual(_measureMarks))
        {
            _measureMarks = marks;
            Session.Measures = marks;
        }
    }

    // What the joins drawn now were made from.
    private object? _joinsKey;

    /// <summary>The most lines a loft's joins are drawn as: more are a cage round the model, which says nothing of any one.</summary>
    public const int MostJoins = 100;

    /// <summary>
    /// Which point of each section a loft runs to which point of the next (step 12d of docs/kerf-features.md): the lines its sides
    /// meet along, over the selected loft's own shape, with a dot at each section. Only where that shape is what's drawn, as a
    /// measurement is: never on a later step's, whose own moves and cuts the lines don't have, nor over a sketch or a pick being
    /// made, whose own lines they would hide.
    /// </summary>
    private void ShowJoins()
    {
        var s = _store.State;
        var value = s.Selected is { } selected ? s.ResultOf(selected) : null;
        var loft = value switch { Core.Values.PartValue p => p.Loft, Core.Values.SurfaceValue f => f.Loft, _ => null };
        var drawn = loft is not null && s.Sketching is null && _shown is { IsWhole: false, Choosing: null, Inspecting: null } shown && ReferenceEquals(shown.Shape, State.Shown.ShapeOf(value)) &&
                    _item is { } item && item.Id == shown.Node.Value && ReferenceEquals(_itemShape, shown.Shape) && Session.Scene.Find(item.Id) is not null &&
                    !_bodies.Bodies.Any(b => b.Hidden);
        var by = drawn ? Session.Scene.OffsetOf(_item!.Id) : default;
        // Worked out off the app's thread; until it lands nothing is drawn, and nothing said, as it is soon there.
        var reading = drawn ? _store.Read(loft!) : LoftReading.Working;
        drawn &= reading != LoftReading.Working;
        var key = drawn ? (loft, by, ActualThemeVariant) : ((Core.Operations.LoftFound?, System.Numerics.Vector3, ThemeVariant)?)null;
        if (Equals(key, _joinsKey))
        {
            return;
        }

        _joinsKey = key;
        // Violet, as a sketch's model edges are, which are never on screen with these: neither what is picked nor what is wrong.
        var colour = ActualThemeVariant == ThemeVariant.Dark ? new System.Numerics.Vector3(0.78f, 0.52f, 1f) : new(0.52f, 0.22f, 0.78f);
        (Session.Joins, _joinLegend) = !drawn ? (null, [])
            : reading == LoftReading.TooMuch ? (null, [Said("This loft is too big to work out here which points are joined: the desktop app shows it")])
            : loft!.Joins.Count > MostJoins ? (null, [Said($"The {loft.Joins.Count} lines its sections are joined along are too many to draw")])
            : loft.Joins.Count == 0 ? (null, [Said("The lines its sections are joined along couldn't be found")])
            : (new JoinLines(colour, [.. loft.Joins.SelectMany(j => j.Line.Zip(j.Line.Skip(1), (a, b) => new MeasureLine(At(a), At(b))))], [.. loft.Joins.SelectMany(j => j.At).Select(At)]),
               (IReadOnlyList<LegendLine>)[new LegendLine("Which point of each section is joined to which of the next", colour, false) { Width = JoinLines.Width }]);
        ShowLegend();

        System.Numerics.Vector3 At(Kerf.Geometry.Point3D p) => new System.Numerics.Vector3((float)p.X, (float)p.Y, (float)p.Z) + by;
        LegendLine Said(string words) => new(words, Tokens.ViewerColour(Tokens.Muted, ActualThemeVariant), false) { Swatch = false };
    }

    /// <summary>What a pin followed by its number says on its label in the view, after its value.</summary>
    public const string FollowedMark = "(check)";

    /// <summary>Keeps the current measurement on screen (I); what's wrong, if it can't be.</summary>
    public string? PinMeasurement() => Measures.Pin();


    // ----- The places a failure concerns (the roadmap's "Legible failure")

    /// <summary>The model's problems, listed under the view.</summary>
    public ProblemsPanel Problems { get; }

    /// <summary>The print checks, under the view.</summary>
    public PrintPanel Print { get; }

    /// <summary>Check fit, under the view beside the print checks.</summary>
    public FitPanel Fit { get; }

    /// <summary>What Check fit draws over the model (a host's marks, as the measurements are): drawn with them.</summary>
    public IReadOnlyList<MeasureMark> FitMarks
    {
        get => _fitMarks;
        set
        {
            _fitMarks = value;
            ShowMeasures();
        }
    }

    private IReadOnlyList<MeasureMark> _fitMarks = [];

    private readonly Button _count;
    private readonly Button _off;

    // The shape the item in the view was meshed from, so marks are only put on the shape they were numbered against.
    private ModelShape? _itemShape;

    /// <summary>A place's mark in the view is hovered, by its number as Problems.PlacesOf numbers the selected node's
    /// places (null: none), so the inspector can show its mention.</summary>
    public event Action<int?>? PlaceHovered;

    /// <summary>The bar's Delete in sketch mode: the main view's, which asks first where something uses what goes, as the
    /// Delete key does (MainView.SketchDeleteAsync). Null, as in a view on its own, deletes at once.</summary>
    public Action? SketchDelete { get; set; }

    /// <summary>Shows a place's mark hovered, by its number as Problems.PlacesOf numbers them: its mention is hovered.</summary>
    public void HoverPlace(int? place) =>
        Session.HoveredMark = place is { } p && p >= 0 && p < _markOf.Count && _markOf[p] >= 0 ? _markOf[p] : null;

    /// <summary>How many places are labelled with their numbers in the view; more would be unreadable, and the legend
    /// says so (the inspector lists them all).</summary>
    public const int MostLabels = 12;

    // The marks as drawn, and how they map to the selected node's places: a place the view can't draw (a sketch's
    // entity) has no mark.
    private IReadOnlyList<int> _markOf = [], _placeOf = [];
    private object? _marksKey;

    // Framing asked for, for this node, to be done once its places are drawn.
    private Core.Graphs.NodeId? _frameFor;

    /// <summary>
    /// Frames the view on the selected node's problem's places (choosing a problem, F8, "Show on the model"): now if
    /// they're drawn, else as soon as the shape they're on is.
    /// </summary>
    public void FrameProblem()
    {
        _frameFor = _store.State.Selected;
        ShowMarks();
    }

    /// <summary>
    /// The selected node's problems' places as marks on the shape shown: each found among the shape's own edges, faces
    /// and vertices by Kerf's shape (so a mark is exactly the edge the message names); one the shape hasn't got marked at
    /// its centre, and said so. Kerf's named places in the error's colour (the warning's for a warning), solid; given ones
    /// quieter and dashed. Labelled as the message numbers them while few enough to read. Worked out again only when the
    /// result, the shape shown or the theme changes.
    /// </summary>
    private void ShowMarks()
    {
        var s = _store.State;
        var node = s.SelectedNode;
        var value = node is null ? null : s.ResultOf(node.Id);
        // The marks go on the shape as it's drawn: while a new one is still being meshed, none, rather than the old shape's
        // edges by the new one's numbers.
        var loading = _shown is { IsWhole: false } one && !(_item is { } drawn && drawn.Id == one.Node.Value && ReferenceEquals(_itemShape, one.Shape));
        var shape = _shown is { IsWhole: false } shown && !loading ? shown.Shape : null;
        // On a shape that isn't the one the message numbers the places in, their numbers aren't this shape's: not shown.
        var renumbered = _shown is { Renumbered: true };
        string? Label(Core.Values.Place p) => renumbered && p.Input is null ? null : State.Problems.Short(p);
        var key = (value, shape, _item, ActualThemeVariant, loading, renumbered);
        if (!Equals(key, _marksKey))
        {
            _marksKey = key;
            var places = loading ? [] : State.Problems.PlacesOf(value);
            var marks = new List<ProblemMark>();
            var markOf = new List<int>();
            var placeOf = new List<int>();
            var labelled = places.Count(p => Label(p.Place) is not null) <= MostLabels;
            var c = Tokens.ViewerColours(ActualThemeVariant);
            var muted = Tokens.ViewerColour(Tokens.Muted, ActualThemeVariant);
            System.Numerics.Vector3 Colour(Core.Values.Place p, ProblemKind kind)
            {
                var full = Tokens.ViewerColour(kind == ProblemKind.Error ? Tokens.Error : Tokens.Warning, ActualThemeVariant);
                // Where a selection was when made (D6) is quieter still than what was only given: a memory, not the model.
                return p.Source switch
                {
                    Core.Values.PlaceSource.Given => System.Numerics.Vector3.Lerp(full, muted, 0.3f),
                    Core.Values.PlaceSource.WasSelected => System.Numerics.Vector3.Lerp(full, muted, 0.6f),
                    _ => full,
                };
            }

            var off = new List<(Core.Values.Place Place, ProblemKind Kind)>();
            foreach (var (place, kind) in places)
            {
                // Where a selection was when made is a point in space, drawn there, never looked for on the shape.
                var index = shape is null || place.Source == Core.Values.PlaceSource.WasSelected ? null : State.Shown.IndexIn(shape, place);
                var at = place.At is { } a ? new System.Numerics.Vector3((float)a.X, (float)a.Y, (float)a.Z) : (System.Numerics.Vector3?)null;
                if (index is null && at is null)
                {
                    markOf.Add(-1); // nothing to draw it by: the inspector names it
                    continue;
                }

                // A changed selection's places (D6) are of the shape it selects of, not always the one shown (a
                // fillet shows its result): where one isn't there, it is drawn at its point, which is where it is.
                if (index is null && place.Source is not (Core.Values.PlaceSource.WasSelected or Core.Values.PlaceSource.NowSelected or Core.Values.PlaceSource.Candidate))
                {
                    off.Add((place, kind));
                }

                markOf.Add(marks.Count);
                placeOf.Add(markOf.Count - 1);
                var element = index is { } i ? new ElementRef(_item!.Id, place.Kind switch { "edge" => ElementKind.Edge, "face" => ElementKind.Face, _ => ElementKind.Vertex }, i) : (ElementRef?)null;
                marks.Add(new ProblemMark(at ?? System.Numerics.Vector3.Zero, Colour(place, kind), place.Source is Core.Values.PlaceSource.Given or Core.Values.PlaceSource.WasSelected)
                {
                    Element = element, Label = labelled ? Label(place) : null,
                });
            }

            (_markOf, _placeOf) = (markOf, placeOf);
            Session.ProblemMarks = marks;
            _problemLegend = marks.Count > 0 ? LegendFor(node!, places.Where((_, i) => markOf[i] >= 0).ToList(), off, labelled, renumbered, muted, Colour)
                // A failure of its own with nowhere to mark: said, so an unmarked model isn't read as "nothing wrong here".
                : !loading && value is Core.Values.ErrorValue { IsNotRun: false, Code: not "swarf.not-taken" } && places.Count == 0
                ? [new LegendLine(((Core.Values.ErrorValue)value).Code is var code && (code.StartsWith("swarf.joint", StringComparison.Ordinal) || code is Core.Operations.Joints.NotHeld or Core.Operations.Joints.NothingFixed or Core.Operations.Joints.Grounded) ? "Nothing is marked, as this isn't at one place" : "Kerf didn't say where this failed, so nothing is marked", muted, false) { Swatch = false }]
                : [];
            ShowLegend();
        }

        if (_frameFor is { } frame && (frame != s.Selected || (value is not null && !loading)))
        {
            // Framed once the places are drawn; forgotten if another node was selected first, so it can't happen later.
            _frameFor = null;
            if (frame == s.Selected)
            {
                Session.FitMarks();
            }
        }
    }

    /// <summary>The legend in the view: a line for each kind of mark drawn, saying what it is in words, with the swatch it's
    /// drawn with (solid or dashed), so colour is never all that tells them apart.</summary>
    private IReadOnlyList<LegendLine> LegendFor(Core.Graphs.Node node, List<(Core.Values.Place Place, ProblemKind Kind)> drawn,
                                                List<(Core.Values.Place Place, ProblemKind Kind)> off, bool labelled, bool renumbered,
                                                System.Numerics.Vector3 muted, Func<Core.Values.Place, ProblemKind, System.Numerics.Vector3> colour)
    {
        string Things(IReadOnlyList<Core.Values.Place> places) => ModelView.Things(places, numbered: !renumbered);
        var noun = Core.Values.Explain.Noun(node.Operation, _store.Registry.Find(node.Operation)?.DisplayName);
        var lines = new List<LegendLine>();
        foreach (var group in drawn.Where(d => !off.Contains(d)).GroupBy(d => (d.Kind, d.Place.Source)).OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.Source))
        {
            var places = group.Select(g => g.Place).ToList();
            var what = group.Key switch
            {
                (ProblemKind.Error, Core.Values.PlaceSource.Named) => $"where Kerf says the {noun} failed",
                (ProblemKind.Error, _) => $"given to the {noun}; Kerf didn't say which failed",
                (_, Core.Values.PlaceSource.Named) => "what Kerf warns of",
                (_, Core.Values.PlaceSource.NowSelected) => "what its selector selects now, unlike when it was made",
                (_, Core.Values.PlaceSource.WasSelected) => "where that selection was when its selector was made",
                (_, Core.Values.PlaceSource.Candidate) => "what the change fits as well: which was meant can't be told",
                _ => $"given to the {noun} (a warning)",
            };
            lines.Add(new LegendLine($"{Things(places)}: {what}", colour(places[0], group.Key.Kind),
                group.Key.Source is Core.Values.PlaceSource.Given or Core.Values.PlaceSource.WasSelected));
        }

        if (off.Count > 0)
        {
            lines.Add(new LegendLine($"{Things([.. off.Select(o => o.Place)])}: not on the shape shown, marked at its centre", colour(off[0].Place, off[0].Kind),
                                     off[0].Place.Source == Core.Values.PlaceSource.Given));
        }

        if (renumbered && drawn.Any(d => d.Place.Number is not null && d.Place.Input is null))
        {
            lines.Add(new LegendLine("Numbered in the shape the node was given, not this one: the inspector lists each", muted, false) { Swatch = false });
        }
        else if (!labelled)
        {
            lines.Add(new LegendLine("Too many to number here: the inspector lists each", muted, false));
        }

        return lines;
    }

    /// <summary>Places as a few words: "edges 9 and 11", "face 2", "edges 1, 5 and 9, and face 2", "14 edges".</summary>
    /// <param name="places">The places.</param>
    /// <param name="numbered">Whether their numbers may be said: not where the shape shown numbers them otherwise.</param>
    internal static string Things(IReadOnlyList<Core.Values.Place> places, bool numbered = true)
    {
        var parts = new List<string>();
        foreach (var kind in places.GroupBy(p => p.Kind))
        {
            var noun = kind.Key == "vertex" ? "corner" : kind.Key;
            var numbers = kind.Where(p => p.Number is not null && (numbered || p.Input is not null)).Select(p => p.Number!.Value).Distinct().Order().ToList();
            var count = kind.Count();
            parts.Add(numbers.Count == count && count <= 6
                ? $"{(count == 1 ? noun : noun + "s")} {And(numbers.Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList())}"
                : $"{count} {(count == 1 ? noun : noun + "s")}");
        }

        var text = And(parts);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static string And(IReadOnlyList<string> items) =>
        items.Count <= 1 ? string.Concat(items) : $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}";

    /// <summary>The count on the status line: errors in the error colour, else warnings in the warning's, else quietly
    /// none; while the model is still worked out with nothing found, quietly that.</summary>
    private void ShowCount()
    {
        var p = Problems.Current;
        var (text, colour) = p.Items.Count > 0 ? (p.Counted.Replace(", and ", ", ", StringComparison.Ordinal).Replace(" and ", ", ", StringComparison.Ordinal), p.Errors + p.Grave > 0 ? Tokens.Error : Tokens.Warning)
            : p.Working ? ("Working…", Tokens.Muted)
            : ("No problems", Tokens.Muted);
        var label = Ui.Text(text, Tokens.TextSmall, colour, p.Items.Count > 0 ? FontWeight.SemiBold : FontWeight.Normal);
        label.Name = "ProblemsCountText";
        _count.Content = p.Items.Count > 0
            ? new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Children = { Icons.Create(Icons.CircleAlert, 12, colour), label } }
            : label;
        var (nextKeys, previousKeys) = (Keys.Of("problems.next"), Keys.Of("problems.previous"));
        ToolTip.SetTip(_count, "The model's problems: open or close the list" +
                               (nextKeys is null && previousKeys is null ? "" : $" ({string.Join(", ", new[] { nextKeys is null ? null : $"{nextKeys} steps to the next", previousKeys is null ? null : $"{previousKeys} the previous" }.OfType<string>())})"));

        _off.IsVisible = p.Off is not null;
        if (p.Off is { } off)
        {
            var words = Ui.Text(off, Tokens.TextSmall, Tokens.Muted);
            words.Name = "SuppressedCountText";
            _off.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Children = { Icons.Create(Icons.ToggleLeft, 12, Tokens.Muted), words } };
            _off.Named($"{off}: select the next suppressed node");
            ToolTip.SetTip(_off, $"{off}. The model is worked out without {(p.Suppressed.Count == 1 ? "it" : "them")}. Press to select the next suppressed node, then switch it back on in the inspector{(Keys.Of("node.suppress-toggle") is { } toggle ? $", or {toggle}" : "")}.");
        }
    }

    /// <summary>The next suppressed node after the one selected, in the graph's order, selected and shown (C26: the press is
    /// the way through them, for a maker who can't see the dimmed rows).</summary>
    private static AppState NextSuppressed(AppState s)
    {
        var off = Suppressing.Suppressed(s.Graph);
        if (off.Count == 0)
        {
            return s;
        }

        var at = s.Selected is { } selected ? off.ToList().IndexOf(selected) : -1;
        var next = off[(at + 1) % off.Count];
        // One in a function's body: the function opened, as the graph shows a body only while it is edited.
        var function = s.Graph.Find(next)?.Function?.Id;
        if (function != s.Editing)
        {
            s = Commands.EditFunction(s, function);
        }

        return Commands.Reveal(Commands.Select(s, next));
    }

    // ----- What's drawn round the model

    /// <summary>The grid, the origin and the printer's bed as the view draws them now. Setting them draws them so,
    /// shows them in the bar, and keeps them in the preferences, if there are any.</summary>
    public Surroundings Surroundings
    {
        get => _surroundings;
        set
        {
            _surroundings = value with { Problem = null }; // what the preferences couldn't give is said until the maker chooses
            if (_preferences is { } preferences)
            {
                value.Save(preferences);
            }

            ShowSurroundings();
        }
    }

    /// <summary>Keeps the surroundings in the maker's preferences, starting from what they have.</summary>
    public void UsePreferences(IPreferences preferences)
    {
        _preferences = preferences;
        _surroundings = Surroundings.Load(preferences);
        ShowSurroundings();
        _ghostLook = GhostLook.Load(preferences);
        _keptLook = _ghostLook;
        ShowGhostLook();
    }

    private void ChangeSurroundings(Func<Surroundings, Surroundings> change)
    {
        if (!_showingSurroundings)
        {
            Surroundings = change(_surroundings);
        }
    }

    // Words whose lengths are carried, in the document's unit.
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(words))]
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(words))]
    private string? LengthsSaid(string? words) => Core.Values.InWords.In(words, _store.State.Graph.Settings.Length);

    /// <summary>The surroundings in the viewer and in the bar's controls.</summary>
    private void ShowSurroundings()
    {
        var v = _surroundings;
        Session.ShowGrid = v.Grid;
        Session.ShowOrigin = v.Origin;
        // One bed: on Z = 0 under the model as drawn; while the part is turned for printing, the bed it prints on is the one
        // Print checks draws against the face chosen, so this one isn't drawn (two beds at once would say two things).
        // Whether the model fits it, said in the document's unit.
        Session.JudgeBed = (bed, model) => bed.Check(model, Core.Values.InWords.Of) is var fit ? new BedFit(LengthsSaid(fit.Problem), LengthsSaid(fit.Note)) : default;
        Session.Bed = v.Bed && _store.State.Graph.Settings.Print.IsAsDrawn ? v.Printer : null;
        _showingSurroundings = true;
        _grid.IsChecked = v.Grid;
        _origin.IsChecked = v.Origin;
        _bed.IsChecked = v.Bed;
        _bedOptions.IsVisible = v.Bed;
        var custom = v.Printer.Key == PrinterBed.Custom;
        _printer.SelectedIndex = custom ? PrinterBed.Common.Count : Math.Max(0, PrinterBed.Common.ToList().FindIndex(b => b.Key == v.Printer.Key));
        _placed.SelectedIndex = v.Printer.Origin == BedOrigin.Corner ? 0 : 1;
        _bedSize.IsVisible = custom;
        foreach (var (box, value) in new[] { (_bedWidth, v.Printer.Width), (_bedDepth, v.Printer.Depth), (_bedHeight, v.Printer.Height) })
        {
            if (!box.IsFocused)
            {
                box.Text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            box.ClearValue(TextBox.BorderBrushProperty);
        }

        ToolTip.SetTip(_bed, $"Your printer's bed and build height ({LengthsSaid(v.Printer.Describe(Core.Values.InWords.Of))}), with a warning in the view when the model doesn't fit");
        _showingSurroundings = false;
        ShowStatus();
    }

    /// <summary>A common printer's bed by its place in the list, placed where that printer counts from; or after them a
    /// size of the maker's own (starting from the bed shown, to be typed over, placed as it was).</summary>
    private void ChoosePrinter(int index)
    {
        if (index < 0)
        {
            return;
        }

        ChangeSurroundings(v =>
        {
            var printer = index < PrinterBed.Common.Count
                ? PrinterBed.Common[index]
                : v.Printer.Key == PrinterBed.Custom ? v.Printer : PrinterBed.Own(v.Printer.Width, v.Printer.Depth, v.Printer.Height, v.Printer.Origin);
            return v with { Bed = true, Printer = printer };
        });
    }

    /// <summary>A box for one of a custom bed's sizes: taken when Enter is pressed or it loses the focus, and if it isn't
    /// a length, edged in the error colour and not taken, rather than quietly read as something else.</summary>
    private TextBox SizeBox(string name, string tip)
    {
        var box = new TextBox { Name = name, Width = 52, FontSize = Tokens.TextSmall, Padding = new Thickness(4, 2), MinHeight = 0, VerticalAlignment = VerticalAlignment.Center }.Tip(tip);
        void Take()
        {
            if (_showingSurroundings)
            {
                return;
            }

            if (Surroundings.Length(box.Text) is not { } length)
            {
                box.Token(TextBox.BorderBrushProperty, Tokens.Error);
                // The red edge in words, for a maker who can't see it: its help while it stands, and heard at once (C26).
                Ui.Refuse(box, $"\"{box.Text}\" isn't a length, so the bed is as it was.");
                return;
            }

            Ui.Refuse(box, null);

            ChangeSurroundings(v => v with
            {
                Printer = PrinterBed.Own(box == _bedWidth ? length : v.Printer.Width, box == _bedDepth ? length : v.Printer.Depth,
                                         box == _bedHeight ? length : v.Printer.Height, v.Printer.Origin),
            });
        }

        box.LostFocus += (_, _) => Take();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                Take();
                e.Handled = true;
            }
        };
        return box;
    }

    /// <summary>The view's palette commands for its surroundings: each shown or hidden, and the bed's printer and place.</summary>
    public IReadOnlyList<PaletteItem> SurroundingsCommands()
    {
        var items = new List<PaletteItem>
        {
            new("Grid, shown or hidden", "View", Icons.Search, () => Surroundings = _surroundings with { Grid = !_surroundings.Grid },
                Description: "The ground grid on Z = 0, the print bed's plane: lines every 1, 10 or 100 mm as you zoom, every tenth heavier.", Command: "view.grid"),
            new("Origin and axes, shown or hidden", "View", Icons.Search, () => Surroundings = _surroundings with { Origin = !_surroundings.Origin },
                Description: "The origin, with the X, Y and Z axes in red, green and blue, each labelled with its letter; faintly through the model where it's hidden.", Command: "view.origin"),
            new("Printer bed, shown or hidden", "View", Icons.Search, () => Surroundings = _surroundings with { Bed = !_surroundings.Bed },
                Description: $"Your printer's bed and build height ({LengthsSaid(_surroundings.Printer.Describe(Core.Values.InWords.Of))}); the view warns when the model doesn't fit.", Command: "view.bed"),
            new("Printer bed centred on the origin", "View", Icons.Search,
                () => Surroundings = _surroundings with { Bed = true, Printer = _surroundings.Printer with { Origin = BedOrigin.Centre } }, Command: "view.bed-centred"),
            new("Printer bed with its front-left corner at the origin", "View", Icons.Search,
                () => Surroundings = _surroundings with { Bed = true, Printer = _surroundings.Printer with { Origin = BedOrigin.Corner } },
                Description: "As most printers number their beds: X to the right, Y to the back.", Command: "view.bed-corner"),
            new("Printer bed: a size of your own", "View", Icons.Search, () =>
            {
                ChoosePrinter(PrinterBed.Common.Count);
                _bedWidth.Focus();
                _bedWidth.SelectAll();
            }, Description: "Type your bed's width, depth and build height in millimetres, under the view.", Command: "view.bed-own"),
        };
        for (var i = 0; i < PrinterBed.Common.Count; i++)
        {
            var index = i;
            var bed = PrinterBed.Common[i];
            items.Add(new PaletteItem($"Printer bed: {bed.Name}", "View", Icons.Search, () => ChoosePrinter(index),
                                      Description: $"{LengthsSaid(bed.Describe(Core.Values.InWords.Of))}."));
        }

        return items;
    }

    /// <summary>Finishes when the latest change to what is shown is in the viewer (for tests).</summary>
    public Task Shown { get; private set; } = Task.CompletedTask;

    /// <summary>What the viewer's scene shows, once its meshing has finished: the node, its label and how many faces
    /// (several shapes shown together: all their faces). Null while nothing is shown, or the last mesh failed.</summary>
    public sealed record Showing(Core.Graphs.NodeId Node, string Label, int Faces, int Shapes);

    /// <summary>What the scene shows now (<see cref="Showing"/>), for the release's start-up check.</summary>
    public Showing? InScene { get; private set; }

    /// <summary>True while the latest change to what is shown is still being meshed: the scene shows something older.</summary>
    public bool LoadPending => _loadedVersion != _version;

    /// <summary>Why the latest solid couldn't be meshed, if it couldn't; null once a later one is shown.</summary>
    public string? LoadFailure { get; private set; }

    // The version of the last load that finished (shown, or failed); _version is the latest asked for.
    private int _loadedVersion;

    private static readonly ElementKinds[] Filters = [ElementKinds.All, ElementKinds.Faces, ElementKinds.Edges, ElementKinds.Vertices];

    // A choice in the view's bar, with no label beside it (its face shows what is chosen): called <paramref name="said"/>
    // for assistive technology, its value being the choice, and its tooltip its help.
    private static ComboBox Choice(string name, string[] items, string tip, string said)
    {
        var combo = new ComboBox { ItemsSource = items, SelectedIndex = 0, Name = name, FontSize = Tokens.TextSmall, MinWidth = 0, Padding = new Thickness(8, 2) };
        ToolTip.SetTip(combo, tip);
        return combo.Named(said);
    }

    // An option of the view's bar, called by its words (or <paramref name="said"/>, where two would read the same), its
    // key, if it has one, given as its accelerator key, and its tooltip its help.
    // A tooltip of none, where it would only say the words and the key ("Line (L)"): shown so, with no help.
    /// <summary>
    /// Names each sketch tool's keys on its button, as the key table has them now (<paramref name="keysOf"/>, a command id's
    /// keys as the maker reads them, or null for none): the window calls it once it has the table, and again whenever the
    /// maker changes a key, so a button never names a key that does something else.
    /// </summary>
    public void ShowToolKeys(Func<string, string?> keysOf)
    {
        foreach (var (tool, label) in SketchTools)
        {
            var keys = keysOf(SwarfKeys.Tool(tool));
            _tools[tool].Tip(label, keys);
            Accelerator(_tools[tool], keys);
        }

        foreach (var (tool, _, tip) in CopyingTools)
        {
            var keys = keysOf(SwarfKeys.Tool(tool));
            _tools[tool].Explained(tip, keys);
            Accelerator(_tools[tool], keys);
        }

        // A key taken away is no longer named to assistive technology either.
        static void Accelerator(Control button, string? keys)
        {
            if (keys is null)
            {
                button.ClearValue(AutomationProperties.AcceleratorKeyProperty);
            }
            else
            {
                AutomationProperties.SetAcceleratorKey(button, keys);
            }
        }
    }

    private static ToggleButton Toggle(string name, string text, string? tip, string? said = null, string? keys = null)
    {
        var toggle = new ToggleButton { Content = text, Name = name, FontSize = Tokens.TextSmall, Padding = new Thickness(8, 3), CornerRadius = new CornerRadius(Tokens.RadiusS) };
        if (tip is null && keys is not null)
        {
            toggle.Tip(text, keys);
        }
        else
        {
            toggle.Explained(tip, keys);
        }

        if (said is not null)
        {
            AutomationProperties.SetName(toggle, said);
        }

        return toggle;
    }

    private void ChooseSection(int index)
    {
        if (index == 4)
        {
            if (_store.State.View.SectionBox is null)
            {
                SectionBox();
            }

            return;
        }

        Section(index switch { 1 => SectionAxis.X, 2 => SectionAxis.Y, 3 => SectionAxis.Z, _ => (SectionAxis?)null });
    }

    /// <summary>Starts a section across an axis through the middle of the model, or ends it (null). It replaces a section
    /// box.</summary>
    public void Section(SectionAxis? axis)
    {
        var bounds = Session.Scene.Bounds;
        var middle = bounds.IsEmpty || axis is null ? 0 : axis switch { SectionAxis.X => bounds.Centre.X, SectionAxis.Y => bounds.Centre.Y, _ => bounds.Centre.Z };
        _store.Dispatch(st => st.View.Section == axis && st.View.SectionBox is null
            ? st
            : Commands.View(st, v => v with { Section = axis, SectionAt = middle, SectionFlipped = false, SectionBox = null }));
    }

    /// <summary>
    /// Starts a section box (docs/picking-and-seeing.md) round the shown shape, a little larger, so nothing is cut until
    /// a face is dragged; or, given some, round the picked elements. It replaces a section plane. False, with nothing
    /// changed, when there's nothing to put it round.
    /// </summary>
    public bool SectionBox(IEnumerable<ElementRef>? round = null)
    {
        var bounds = round is null ? Session.Scene.Bounds : Session.Scene.BoundsOf(round);
        if (bounds.IsEmpty)
        {
            return false;
        }

        var margin = new System.Numerics.Vector3(0.05f * MathF.Max(bounds.Diagonal, 1));
        _store.Dispatch(st => Commands.View(st, v => v with { Section = null, SectionBox = (bounds.Min - margin, bounds.Max + margin) }));
        return true;
    }

    /// <summary>The view options, as the viewer takes them, and the bar's controls showing them.</summary>
    private void ApplyView()
    {
        var v = _store.State.View;
        // While choosing for a selector, hovering and picking find only what it selects: a newcomer sees only edges
        // light up under the pointer when edges are wanted. The maker's own filter is kept for afterwards.
        var choosing = _store.State.Choosing;
        Session.Filter = choosing is null ? v.Filter : choosing.Selects == Core.Selection.Selects.Edges
            ? Choose.TakesCorners(_store.State, choosing) ? ElementKinds.Edges | ElementKinds.Vertices : ElementKinds.Edges : ElementKinds.Faces;
        // The list of faces, edges and vertices lists only what can be picked now: built again when that changes.
        if (Elements is { IsVisible: true } list && list.BuiltFor != Session.Filter)
        {
            list.Refresh();
        }

        _filter.IsEnabled = choosing is null;
        // Disabled, it says why (C26); enabled, its tooltip is its help.
        AutomationProperties.SetHelpText(_filter, choosing is null ? "What hovering and picking find (the selection filter)"
            : $"Off while choosing: only {Choose.Plural(choosing.Selects)}{(Choose.TakesCorners(_store.State, choosing) ? " and corners" : "")} can be picked until choosing ends");
        // A second click on an edge picked takes it away: never half of a double-click that turns the view. Nor, picking
        // model edges in sketch mode, would a second click on the model turn the view away from the sketch: it is a pick,
        // which says the edge is a model edge already.
        Session.DoubleClickFaces = choosing is null && _store.State.Sketching is not { Tool: SketchTool.ModelEdge };
        Session.HiddenEdges = v.HiddenEdges;
        Session.Orthographic = v.Orthographic;
        Session.Peeled = v.Peeled;
        Session.SectionBox = v.SectionBox is { } b ? new SectionBox(b.Min, b.Max) : null;
        Session.Section = v.Section is { } axis
            ? new SectionPlane((axis switch { SectionAxis.X => System.Numerics.Vector3.UnitX, SectionAxis.Y => System.Numerics.Vector3.UnitY, _ => System.Numerics.Vector3.UnitZ }) * (v.SectionFlipped ? -1 : 1),
                               v.SectionFlipped ? -v.SectionAt : v.SectionAt)
            : null;
        _filter.SelectedIndex = Array.IndexOf(Filters, v.Filter) is var f and >= 0 ? f : 0;
        _section.SelectedIndex = v.SectionBox is not null ? 4 : v.Section is { } a ? (int)a + 1 : 0;
        _flip.IsVisible = v.Section is not null;
        _hidden.IsChecked = v.HiddenEdges;
        _orthographic.IsChecked = v.Orthographic;
        _operands.IsChecked = v.Operands;
        ShowRestControls();
        _showAll.IsVisible = v.Peeled.Count > 0 || v.Focus is not null || _bodies.Bodies.Any(b => b.Hidden); // only for what is drawn now
        _exploding.IsVisible = BodiesOf(_shown) is not null;
        _showingExplode = true;
        _explode.Value = Explosion();
        _showingExplode = false;
    }

    /// <summary>The list or group whose shapes the view shows together, whole or round a focused one, so they can be
    /// exploded; null when it shows one shape, or a list or an assembly of one.</summary>
    /// <remarks>Never a joint's two parts, nor the parts of an assembly one of its frames is on: the marks and the handle are where the parts are, and
    /// would be false of parts drawn apart.</remarks>
    private Core.Graphs.NodeId? BodiesOf(Shown? shown) =>
        shown is null || OfAJoint(shown) || shown.Items.Count == 1 ? null : shown.IsWhole ? shown.Node : shown.FocusedAmong;

    private bool OfAJoint(Shown shown) => _store.State.Graph.Find(shown.Node)?.Node.Operation == Core.Operations.Flow.Joint ||
        shown.IsWhole && _store.State.SelectedNode is { Operation: Core.Operations.Flow.JointFrame };

    /// <summary>How far the shapes shown are exploded: the state's amount if it's for them, else 0 (together).</summary>
    private float Explosion() =>
        _store.State.View.Exploded is { } e && BodiesOf(_shown) == e.Of ? e.Amount : 0;

    /// <summary>The scene drawn exploded as far as the state says: every shape shown moved out from their middle, not a
    /// Boolean's tool, or an assembly's parts each along the joint that holds it (<see cref="AssemblyExploded"/>). Only the view
    /// moves (SceneModel offsets); the shapes, and so picks, exports and the model, don't.</summary>
    private void Explode()
    {
        var scene = Session.Scene;
        var amount = Explosion();
        var assembly = amount > 0 && BodiesOf(_shown) is { } of ? AssemblyExploded.Of(_store.State, of) : null;
        if (ReferenceEquals(scene, _explodedScene) && amount == _explodedBy.Amount && Equals(assembly, _explodedBy.Assembly))
        {
            return;
        }

        // Not the rest of the model, ghosted behind: it stays where the model is.
        var bodies = scene.Items.Where(i => _extras.All(t => t.Id != i.Id) && !i.Id.EndsWith(State.Shown.ContextSuffix, StringComparison.Ordinal)).ToList();
        // While a handle is dragged, each is drawn as far out as it was: a part's own way out turns as the part moves, and would take the
        // handle from under the pointer. Let go, they are worked out again.
        var held = _handleDrag is not null && amount > 0 && _explodedScene is { Moved: true } was ? was : null;
        var offsets = held is not null ? bodies.ToDictionary(b => b.Id, b => held.OffsetOf(b.Id), StringComparer.Ordinal)
            : assembly is null ? Exploding.Offsets(bodies, amount) : Apart(bodies, amount, assembly);
        // What marks a part focused on (where a joint holds it) goes with the part.
        if (assembly is not null && _shown is { IsWhole: false } one && offsets.TryGetValue(one.Node.Value, out var by))
        {
            offsets = offsets.Concat(_extras.Select(e => KeyValuePair.Create(e.Id, by))).ToDictionary(StringComparer.Ordinal);
        }

        var exploded = scene.WithOffsets(offsets);
        (_explodedScene, _explodedBy) = (exploded, (held is null ? amount : -1, assembly));
        if (scene.Moved || exploded.Moved)
        {
            Session.Scene = exploded;
        }
        else
        {
            _explodedScene = scene; // nothing moved before or now: keep the scene as it is
        }
    }

    // An assembly's parts wholly apart, worked out once for the same parts: a slider moved asks many times over, and a thousand parts take a fifth of a second.
    private IReadOnlyDictionary<string, System.Numerics.Vector3> Apart(List<SceneItem> bodies, float amount, AssemblyExploded assembly)
    {
        if (_apart is not { } last || !last.Assembly.Equals(assembly) || !last.Bodies.SequenceEqual(bodies))
        {
            _apart = last = (bodies, assembly, Exploding.Along(bodies, 1, assembly.Holds, assembly.Still, assembly.In));
        }

        return last.Offsets.ToDictionary(o => o.Key, o => o.Value * amount, StringComparer.Ordinal);
    }

    private (List<SceneItem> Bodies, AssemblyExploded Assembly, IReadOnlyDictionary<string, System.Numerics.Vector3> Offsets)? _apart;
    private SceneModel? _explodedScene;
    private (float Amount, AssemblyExploded? Assembly) _explodedBy;

    /// <summary>Peels away the face under the cursor (V).</summary>
    public void PeelHovered()
    {
        if (Session.Hover.Top is { Element.Kind: ElementKind.Face } h)
        {
            _store.Dispatch(s => Commands.Peel(s, h.Element));
        }
    }

    /// <summary>Isolates the picked faces ("."): every other face of their solid peeled away.</summary>
    public void IsolatePicked()
    {
        if (_item is { } item)
        {
            _store.Dispatch(s => Commands.Isolate(s, [.. s.Picked], item.FaceCount));
        }
    }

    /// <summary>The selected Boolean's tool, to show ghosted: red for a cut, green for a join, blue for an intersection; or
    /// what a selected Mirror or pattern is about (its plane, axis, direction or path: <see cref="Guides"/>), in blue; or a
    /// selected point, and where a selected curve starts (<see cref="Guides.Mark"/>).</summary>
    private Extra? Tool(AppState s, Shown? shown)
    {
        if (!s.View.Operands || shown is null || s.SelectedNode is not { } node)
        {
            return null;
        }

        // A point, marked on whatever shape is shown, as it has none of its own; a curve's start, on the curve.
        if (!shown.IsWhole && Guides.Mark(s, node.Id, shown.Shape) is { } mark)
        {
            return new(mark, $"{node.Id.Value}/guide", Tokens.ViewerColour(Tokens.Uses, ActualThemeVariant));
        }

        if (node.Id != shown.Node)
        {
            return null;
        }

        if (Guides.For(s, node.Id) is { } guide)
        {
            return new(guide, $"{node.Id.Value}/guide", Tokens.ViewerColour(Tokens.Uses, ActualThemeVariant));
        }

        if (node.Operation is not ("op.cut" or "op.join" or "op.intersect") || !node.Arguments.TryGetValue("tool", out var tool) ||
            State.Shown.SolidOf(s, node.Id, tool) is not { Part: Part part })
        {
            return null;
        }

        var tint = node.Operation switch
        {
            "op.cut" => Tokens.ViewerColour(Tokens.Error, ActualThemeVariant),
            "op.join" => Tokens.ViewerColour(Tokens.UsedBy, ActualThemeVariant),
            _ => Tokens.ViewerColour(Tokens.Uses, ActualThemeVariant),
        };
        return new(part, $"{node.Id.Value}/tool", tint);
    }

    // What is drawn beside the shape shown: a joint's marks, or the one tool or guide.
    private IReadOnlyList<Extra> Tools(AppState s, Shown? shown)
    {
        if (s.View.Operands && shown is not null && s.Selected is { } id && Guides.Joint(s, id) is { } joint)
        {
            return [.. joint.Marks.Select(m => new Extra(m.Part, $"{id.Value}/guide-{m.Says.ToString().ToLowerInvariant()}", new Ghost(JointColour(m.Says), 0.9f) { Through = true }))];
        }

        return Tool(s, shown) is { } one ? [one] : [];
    }

    // The axis in the colour of a guide, nought quiet, the value as a handle is, and a limit as what stops it.
    private System.Numerics.Vector3 JointColour(Guides.JointSays says) => says switch
    {
        Guides.JointSays.Axis => Tokens.ViewerColour(Tokens.Uses, ActualThemeVariant),
        Guides.JointSays.Zero => Tokens.ViewerColour(Tokens.Joined, ActualThemeVariant),
        Guides.JointSays.Value => Session.Colours.Accent,
        _ => Tokens.ViewerColour(Tokens.Error, ActualThemeVariant),
    };

    // Which of the handles are seen well enough to be drawn, as the joint's words were last written.
    private string _handlesLegible = "";

    private string HandlesLegible() => string.Join(" ", Session.Grips.Where(Session.GripLegible).Select(g => g.Id));

    // The words at a joint's marks. A value its handle says isn't said twice; a ring seen edge on isn't drawn, so its value is said here, and why.
    private void ShowJointNotes()
    {
        var s = Viewed;
        if (s.Sketching is not null || !s.View.Operands || s.Selected is not { } node || _shown is null || Guides.Joint(s, node) is not { } joint)
        {
            return;
        }

        _handlesLegible = HandlesLegible();
        GripMark? Of(string? input) => input is null ? null : Session.Grips.FirstOrDefault(g => g.Id == $"{node.Value}/{input}" || g.Id == $"{node.Value}/{input}-shown");
        Session.Notes = [.. joint.Notes.Select(n => (Note: n, Grip: Of(n.Input))).Where(n => n.Grip is null || !Session.GripLegible(n.Grip))
            .Select(n => new Note(new((float)n.Note.At.X, (float)n.Note.At.Y, (float)n.Note.At.Z), n.Grip is null ? n.Note.Text : $"{n.Note.Text}, edge on", JointColour(n.Note.Says)) { GivesWay = true })];
    }

    /// <summary>What's ghosted: a Boolean's tool in its tint, and while focused the other shapes round the focused one,
    /// in a neutral grey.</summary>
    private Dictionary<string, Ghost> Ghosts(Shown shown, IReadOnlyList<Extra> tools)
    {
        var grey = System.Numerics.Vector3.Lerp(Session.Colours.CubeText, Session.Colours.Background, 0.35f);
        // The model behind a sketch (F11b) is ghosted, quieter than the sketch and see-through, so what of it stands in
        // front of the sketch's plane doesn't hide the sketch; with Model edge chosen it is drawn solid, its edges to be
        // picked, as ghosts never are. It is drawn as the maker's ghosts look (E3); focus's others keep their grey.
        var referring = _store.State.Sketching is { Tool: SketchTool.ModelEdge };
        var behind = _ghostLook.Over(grey);
        var ghosts = shown.Others.Where(o => !(referring && o.Id.EndsWith(SketchCommands.BehindSuffix, StringComparison.Ordinal)))
                                 .ToDictionary(o => o.Id, o => o.Id.EndsWith(SketchCommands.BehindSuffix, StringComparison.Ordinal) ? behind : (Ghost)grey);
        foreach (var g in tools)
        {
            ghosts[g.Id] = g.Look;
        }

        // The rest of the model behind the selected node: never picked, never measured, quieter than the grey round a
        // focused shape, and as the maker's ghosts look (E3).
        var context = _ghostLook.Over(ContextGrey);
        foreach (var rest in shown.Context)
        {
            ghosts[rest.Id] = context;
        }

        return ghosts;
    }

    /// <summary>
    /// Focus (docs/picking-and-seeing.md, Q): one shape among the others of a list or group, which are ghosted round it
    /// and can't be picked, while it's solid and picked on; Q again shows them all. With several shapes shown, it's the
    /// one under the cursor; otherwise the selected node's. What's wrong, if it can't, so nothing happens quietly.
    /// </summary>
    public string? Focus()
    {
        var s = _store.State;
        if (s.View.Focus is not null)
        {
            _store.Dispatch(Commands.Unfocus);
            return null;
        }

        if (_shown is { IsWhole: true } whole)
        {
            if (Session.Hover.Top is not { } hover || whole.Items.FirstOrDefault(i => i.Id == hover.Element.Item)?.Node is not { } node)
            {
                return Keys.Of("view.focus") is { } focus
                    ? $"Point at one of the shapes shown and press {focus} to focus on it, or select it in the graph and focus on it there."
                    : "Select one of the shapes shown in the graph and focus on it there.";
            }

            _store.Dispatch(st => Commands.Focus(Commands.Select(st, node), whole.Node));
            return null;
        }

        if (_shown is not { } shown)
        {
            return "There's no shape shown to focus on.";
        }

        if (State.Shown.FocusAmong(s, shown.Node) is not { } among)
        {
            return $"Nothing else is shown with {Tree.Label(s.Graph, shown.Node)}, so there's nothing to ghost: focus is for one shape " +
                   "among several, such as one of a list's.";
        }

        _store.Dispatch(st => Commands.Focus(st, among));
        return null;
    }

    /// <summary>What a left drag is in the mode now (Keys 3): sketch mode's Select tool boxes the sketch, once its plane is
    /// known; any other sketch tool, sketch mode with no plane yet, and a reference image's two points take it as the
    /// tool's; otherwise the preset says.</summary>
    internal LeftDrag LeftDragNow(AppState s) => s.Sketching switch
    {
        { Tool: SketchTool.Select } m when SketchCommands.Frame(s, m.Node) is not null => LeftDrag.Box,
        not null => LeftDrag.Tool,
        _ when Scaling => LeftDrag.Tool,
        _ => LeftDrag.Preset,
    };

    private static IReadOnlySet<ElementRef> Picks(AppState s, PickResult pick, Modifiers modifiers)
    {
        // In the order picked: a placement reads its two faces so (the part to move first, then what it goes against).
        var picked = new PickList(modifiers.HasFlag(Modifiers.Shift) ? s.Picked : []);
        if (pick.Top is { } top && !picked.Remove(top.Element))
        {
            picked.Add(top.Element);
        }

        return picked;
    }

    private void Update()
    {
        // Choosing, while the graph is worked out again after the choice's own change (or the radius typed beside it),
        // shows the shape picked on (Shown.Chosen, from Choosing.On), so a click meanwhile counts; once the evaluation has
        // answered, its answer.
        var shown = State.Shown.For(Viewed);

        var tools = Tools(Viewed, shown);
        // Shapes shown together are the same when their items are: their combined shape is made afresh each time.
        var samePart = shown is not null && _shown is not null && shown.Node == _shown.Node && tools.Count == _extras.Count && tools.Zip(_extras).All(t => ReferenceEquals(t.First.Part, t.Second.Part)) &&
                       (shown.IsWhole
                           ? _shown.IsWhole && shown.Items.Count == _shown.Items.Count &&
                             shown.Items.Zip(_shown.Items).All(p => p.First.Id == p.Second.Id && ReferenceEquals(p.First.Shape, p.Second.Shape))
                           : !_shown.IsWhole && ReferenceEquals(shown.Shape, _shown.Shape)) &&
                       shown.Others.Count == _shown.Others.Count &&
                       shown.Others.Zip(_shown.Others).All(p => p.First.Id == p.Second.Id && ReferenceEquals(p.First.Shape, p.Second.Shape)) &&
                       shown.Context.Count == _shown.Context.Count &&
                       shown.Context.Zip(_shown.Context).All(p => p.First.Id == p.Second.Id && ReferenceEquals(p.First.Shape, p.Second.Shape));
        var shownChanged = !ReferenceEquals(_shown, shown);
        _shown = shown;
        _extras = tools;
        if (shownChanged)
        {
            Elements.Refresh(); // the list of faces, edges and vertices follows what's shown
        }

        _handleCommitted &= shown is null;
        if (shown is null && _store.State.Sketching is null && _handleCommitted)
        {
            // A handle just let go (a Move added, worked out now): the scene as it was until the new one is in, so the view
            // isn't emptied and fitted afresh, turning the camera away from where the maker was dragging.
        }
        else if (shown is null && _store.State.Sketching is null)
        {
            _item = null;
            _unboundedShown = false;
            Session.Scene = SceneModel.Empty;
            InScene = null;
            _loadedVersion = _version;
        }
        else if (shown is null)
        {

            // Sketch mode: while an edit is worked out, keep showing the sketch as it was. An empty view in between would
            // make the next sketch a first scene, which the viewer fits from the default angle, turning the camera away.
        }
        else if (!samePart)
        {
            Shown = Load(shown, tools, ++_version);
        }
        else if (Ghosts(shown, tools) is var ghosts && !ghosts.OrderBy(g => g.Key, StringComparer.Ordinal).SequenceEqual(Session.Ghosts.OrderBy(g => g.Key, StringComparer.Ordinal)))
        {
            Session.Ghosts = ghosts; // the theme changed
        }

        // Not while it is still being meshed, when anything else has changed (a volume or a loft's report landing): the load shows its bodies
        // itself, once it has told them apart off this thread, and here that would be done on it, over a second for a loft of ninety sides.
        if (samePart && Shown.IsCompleted || shown is null)
        {
            ShowBodies(shown); // a body hidden or shown, or the theme: what's drawn is the same (a new shape's are shown once it's meshed)
        }

        ApplyView();
        Explode();
        Highlight();
        ShowMarks();
        Measures.Update(_store.State, Explosion() > 0);
        ShowMeasures();
        ShowJoins();
        UpdateSketchMode();
        UpdateToolbar();
        ShowSketch();
        ShowHandles();
        ShowJointNotes();
        ShowPictures();
        ShowStatus();
    }

    /// <summary>Sketch mode in the view: the drawing plane, the camera turned to face the sketch on entering, the bar.</summary>
    private void UpdateSketchMode()
    {
        var mode = _store.State.Sketching is { } m && _store.State.Graph.Find(m.Node) is not null ? m : null;
        // On the sketch's own plane (D11), wherever it is: a face's, a plane moved off XY. Not known yet (sketch mode
        // entered before the model was first worked out), there is no plane to draw on, and nothing is guessed.
        var frame = mode is null ? null : SketchCommands.Frame(_store.State, mode.Node);
        if (frame is { } known)
        {
            OnFrame(known);
        }

        // With Model edge, a click picks the model's edges, not a point on the plane (F11b).
        Session.DrawingPlane = frame is null || mode?.Tool == SketchTool.ModelEdge ? null : DrawingPlane();
        if (mode is null && ScalingPicture() is { } picture)
        {
            // Picking a reference image's two points: a click is a point on its plane, never a pick of the model.
            var normal = System.Numerics.Vector3.Normalize(new System.Numerics.Vector3((float)picture.Plane.ZDirection.X, (float)picture.Plane.ZDirection.Y, (float)picture.Plane.ZDirection.Z));
            var origin = new System.Numerics.Vector3((float)picture.Plane.Origin.X, (float)picture.Plane.Origin.Y, (float)picture.Plane.Origin.Z);
            Session.DrawingPlane = new System.Numerics.Plane(normal, -System.Numerics.Vector3.Dot(normal, origin));
        }

        _sketchBar.IsVisible = mode is not null;
        if (mode is null)
        {
            // Leaving sketch mode: the maker's own view back, as it was before sketch mode turned the camera.
            if (_viewBeforeSketch is { } before)
            {
                Session.MoveTo(before);
            }

            (_sketchNode, _pointer, _sketchFrame, _viewBeforeSketch) = (null, null, null, null);
            return;
        }

        // Entering: the view as the maker had it, to give back on leaving (from one sketch straight to another, the first
        // view is the one kept).
        _viewBeforeSketch ??= Session.Destination;

        if (frame is not null && (_sketchNode != mode.Node || _sketchFrame is not { } was || !SketchCommands.SamePlane(was, _frame)))
        {
            // Looking square at the sketch's plane, against its normal, as a maker draws on paper: straight down on XY;
            // on a face, at the face. Again only when the plane really moves (the solid under it changed): sketch mode
            // keeps the plane it knew while an edit is worked out, so the camera stays put.
            (_sketchNode, _sketchFrame) = (mode.Node, _frame);
            Session.LookAlong(-_frameZ);
        }

        foreach (var (tool, button) in _tools)
        {
            button.IsChecked = mode.Tool == tool;
        }

        _construction.IsChecked = mode.Construction;
        ShowRestControls();
        ShowToolOptions(mode);
        // What sketch mode has said, until the next thing done there; else what to do next.
        // A key the state names by a placeholder is named as the maker's keys are now (KeyText).
        // A length in what it says is in the document's unit: here, the one place its words are shown, as they are filled.
        _sketchHint.Text = SketchWords(frame is null ? SketchCommands.Working : mode.Said?.Text ?? mode.Hinted);
        _sketchHint.Token(TextBlock.ForegroundProperty, mode.Said is { Problem: true } ? Tokens.Error : mode.Said is not null ? Tokens.Text : Tokens.Muted);
        _sketchSaidIcon.IsVisible = mode.Said is { Problem: true };
        // Kerf's own words for a refusal, after Swarf's: the detail, on hovering the bar, never in place of the words.
        ToolTip.SetTip(_sketchHint, mode.Said?.Detail is { } detail ? SketchWords(detail) : null);
        // What sketch mode says, once, when it says it: never again because a key or its label changed (the bar's words
        // are named again then, quietly), so a screen reader isn't told a refusal twice.
        if (mode.Said is { } said && frame is not null && !ReferenceEquals(said, _announcedSaid))
        {
            _announcedSaid = said;
            Announcer.Say(this, SketchWords(said.Text), urgent: said.Problem); // a refusal at once
        }

        DescribeView();
    }

    // What sketch mode says, as it is shown: its keys as the maker's are, its lengths in the document's unit.
    private string SketchWords(Words words) => LengthsSaid(Keys.Fill(words));

    /// <summary>
    /// The view described for assistive technology, from the words the bars show (one source, so the two agree): in
    /// sketch mode, the tool, what sketch mode says and how free the sketch is; what is picked, by kind; then the status
    /// line (what is shown, its size where nothing is picked, what is measured). The model's faces and edges themselves
    /// can't be walked by a screen reader: the view is drawn (conventions, names for assistive technology).
    /// </summary>
    private void DescribeView()
    {
        var words = new List<string>();
        if (_store.State.Sketching is { } mode)
        {
            var tool = SketchTools.Where(t => t.Tool == mode.Tool).Select(t => t.Label).Concat(CopyingTools.Where(t => t.Tool == mode.Tool).Select(t => t.Label)).FirstOrDefault() ?? mode.Tool.ToString();
            words.Add($"Sketch mode, {tool}: {_sketchHint.Text}");
            if (!string.IsNullOrEmpty(_freeText.Text))
            {
                words.Add(_freeText.Text);
            }
        }

        if (PickedWords(_store.State.Picked) is { } picked)
        {
            words.Add(picked);
        }

        // The selected node's handles: what can be changed here, and what can't, with why (C26).
        if (Handles.Words(_store.State, _handles) is { } handles)
        {
            words.Add(handles.TrimEnd('.'));
        }

        words.Add(_status.Text ?? "");
        AutomationProperties.SetHelpText(_viewer, string.Join(". ", words.Where(w => w.Length > 0)));
    }

    private (Core.Graphs.NodeId?, Core.Graphs.Graph, IReadOnlyDictionary<Core.Graphs.NodeId, Core.Values.Value>, ThemeVariant)? _sketchKey;

    // The plane sketch mode last turned the camera to: it turns again only when the plane does.
    private global::Kerf.Geometry.Frame3D? _sketchFrame;

    // The view the maker had before sketch mode turned the camera, given back when it ends.
    private CameraPose? _viewBeforeSketch;


    private SketchMode? _sketchMode;

    /// <summary>
    /// A sketch shown with what holds it (C20, part 2): its geometry fixed or free (Fusion's black and blue),
    /// construction lighter, conflicts in red; its constraints' symbols; its dimensions' lines and values. Worked out
    /// again only when the graph, its results or the theme change.
    /// </summary>
    private void ShowSketch()
    {
        var s = _store.State;
        var target = s.SelectedNode?.Id ?? Tree.Nodes(s).LastOrDefault()?.Id;
        target = target is { } t && Tree.SketchOf(s.Graph, t) is { } sketch ? sketch : target;
        var key = (target, s.Graph, s.Results, ActualThemeVariant);
        if (_sketchKey is { } last && last.Item1 == key.target && ReferenceEquals(last.Item2, key.Graph) && ReferenceEquals(last.Item3, key.Results) &&
            last.Item4 == key.ActualThemeVariant && ReferenceEquals(_sketchMode, s.Sketching))
        {
            return;
        }

        _sketchMode = s.Sketching;

        _sketchKey = key;
        // Its marks on its own plane (D11), in sketch mode or not; none while that plane isn't known, rather than marks
        // somewhere it may not be.
        var shown = s.Sketching is { } m && s.Graph.Find(m.Node) is not null ? m.Node : target;
        var frame = shown is { } on ? SketchCommands.Frame(s, on) : null;
        if (frame is { } known)
        {
            OnFrame(known);
        }

        var view = target is { } id && frame is not null ? SketchView.Of(s, id) : null;
        ShowFreedom(s.Sketching is not null ? view : null);
        if (view is null)
        {
            Session.Marks = [];
            Session.Notes = [];
            _sketchNoteSources = [];
            _sketchLegend = [];
            ShowLegend();
            ShowEntry();
            return;
        }

        Draw(view);
    }

    /// <summary>A sketch's view as the viewer's marks and notes, in the theme's colours.</summary>
    private void Draw(SketchView view)
    {
        var c = Session.Colours;
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        System.Numerics.Vector3 Colour(SketchMark kind) => kind switch
        {
            SketchMark.Selected => c.Accent,
            SketchMark.Preview => c.Hover,
            SketchMark.Free => dark ? new(0.35f, 0.62f, 1f) : new(0.1f, 0.42f, 0.9f),
            SketchMark.Construction => System.Numerics.Vector3.Lerp(c.CubeText, c.Background, 0.55f),
            // A violet none of the sketch's other lines has, beside its long dashes and its words in the legend, so a
            // model edge is never told by colour alone.
            SketchMark.ModelEdge => dark ? new(0.78f, 0.52f, 1f) : new(0.52f, 0.22f, 0.78f),
            SketchMark.Conflict => Tokens.ViewerColour(Tokens.Error, ActualThemeVariant),
            SketchMark.Warning => Tokens.ViewerColour(Tokens.Warning, ActualThemeVariant),
            SketchMark.Dimension => System.Numerics.Vector3.Lerp(c.CubeText, c.Background, 0.2f),
            SketchMark.Constraint => System.Numerics.Vector3.Lerp(c.CubeText, c.Background, 0.45f),
            // Lighter than the curve it steers, as a guide; its fine dashes and its words in the legend tell it apart too.
            SketchMark.ControlPolygon => System.Numerics.Vector3.Lerp(c.CubeText, c.Background, 0.4f),
            _ => c.CubeText,
        };
        _sketchLines = [.. Styled(view.Lines, Colour)];
        (_freeView, _freeColour) = (view, Colour(SketchMark.Selected));
        _sketchMarks = [.. _sketchLines, .. FreeArrows(view, _freeColour), .. OriginMarks()];
        _sketchLegend = SketchLegend(view, Colour);
        ShowLegend();
        _sketchNotes = [.. view.Notes.Select(n => new Note(World(n.At), n.Text, Colour(n.Kind))), .. OriginNote()];
        _sketchNoteSources = view.Notes;
        ShowPreview();
        ShowEntry();
    }

    // ----- The sketch's own origin (D11 of docs/format-4.md), in sketch mode: the point its constraints hold things to and
    // a click joins, which the hint asks for. Shown on the sketch's plane, where it is: on a top face, the model's own
    // origin mark is under the part. A cross along the sketch's own X and Y with its name beside it, so it is told by its
    // shape and its word, never by colour alone; in the viewer's text colour, which each theme sets.

    private bool ShowingOrigin => _store.State.Sketching is { } m && _store.State.Graph.Find(m.Node) is not null;

    private IEnumerable<Mark> OriginMarks()
    {
        if (!ShowingOrigin)
        {
            yield break;
        }

        var at = World(0, 0);
        var size = Session.WorldPerPixel(at) * 10;
        var colour = Session.Colours.CubeText;
        yield return new Mark(at - _frameX * size, at + _frameX * size, colour) { Width = 1.5f };
        yield return new Mark(at - _frameY * size, at + _frameY * size, colour) { Width = 1.5f };
    }

    private IEnumerable<Note> OriginNote()
    {
        if (ShowingOrigin)
        {
            // Beside the cross, below and to the right of it on the sketch's plane, clear of a point drawn on it.
            var at = World(0, 0);
            var off = Session.WorldPerPixel(at) * 14;
            yield return new Note(at + (_frameX - _frameY) * off, SketchOriginWord, Session.Colours.CubeText);
        }
    }

    /// <summary>The word the sketch's origin is shown with in sketch mode: its name, as its constraints call it.</summary>
    public const string SketchOriginWord = Core.Sketching.SketchNodes.Origin;

    /// <summary>The count of what's free in sketch mode's bar: how the sketch stands, said in words, with its icon where it's
    /// a problem; hidden outside sketch mode.</summary>
    private void ShowFreedom(SketchView? view)
    {
        _free.IsVisible = view is not null;
        if (view is null)
        {
            return;
        }

        var freedom = SketchCommands.Freedom(view);
        _freeText.Text = freedom.Label;
        _freeText.Token(TextBlock.ForegroundProperty, freedom.Problem ? Tokens.Error : Tokens.Text);
        if (_free.Content is StackPanel panel)
        {
            panel.Children.Remove(_freeIcon);
            _freeIcon = Icons.Create(freedom.Problem ? Icons.CircleAlert : Icons.Move, 14, freedom.Problem ? Tokens.Error : Tokens.Text);
            _freeIcon.VerticalAlignment = VerticalAlignment.Center;
            _freeIcon.IsVisible = freedom.Problem || freedom.Free > 0;
            panel.Children.Insert(0, _freeIcon);
        }

        _free.TipBeyond(freedom.Tip, freedom.Label); // help: only what the tooltip says beyond the button's words
    }

    // The sketch's lines as marks, and the view and colour its arrows of what's free were drawn from: the arrows are drawn
    // again as the camera moves, so they keep their size on screen.
    private IReadOnlyList<Mark> _sketchLines = [];
    private SketchView? _freeView;
    private System.Numerics.Vector3 _freeColour;

    // The camera moved: the arrows of what's free, if they're shown, drawn again at their size on screen.
    private void ResizeArrows()
    {
        if (_store.State.Sketching is { ShowingFree: true } && _freeView is { } view && _grab is null && _labelGrab is null)
        {
            _sketchMarks = [.. _sketchLines, .. FreeArrows(view, _freeColour), .. OriginMarks()];
            ShowPreview();
        }
    }

    /// <summary>
    /// While what's free is shown (the bar's count clicked), a double-headed arrow at each point along each way Kerf says
    /// it can move, a fixed size on screen (drawn again as the camera moves): its form says "free to move this way", not
    /// its colour.
    /// </summary>
    private IEnumerable<Mark> FreeArrows(SketchView view, System.Numerics.Vector3 colour)
    {
        if (_store.State.Sketching is not { ShowingFree: true })
        {
            yield break;
        }

        foreach (var way in SketchCommands.FreeWays(view))
        {
            var at = World(way.At);
            var d = Along(way.Direction.X, way.Direction.Y);
            var across = Along(-way.Direction.Y, way.Direction.X);
            var size = Session.WorldPerPixel(at) * 24;
            var (a, b) = (at - d * size, at + d * size);
            yield return new Mark(a, b, colour) { Width = 2.5f };
            foreach (var (tip, back) in new[] { (a, d), (b, -d) })
            {
                yield return new Mark(tip, tip + (back + across * 0.6f) * size * 0.35f, colour) { Width = 2.5f };
                yield return new Mark(tip, tip + (back - across * 0.6f) * size * 0.35f, colour) { Width = 2.5f };
            }
        }
    }

    /// <summary>The sketch's marks, with sketch mode's preview of what the next click will make (in the hover colour).</summary>
    private void ShowPreview()
    {
        ShowEntry(); // a size typed follows the pointer
        if (_store.State.Sketching is null || _pointer is not { } pointer)
        {
            Session.Marks = _sketchMarks;
            Session.Notes = _sketchNotes;
            return;
        }

        var tolerance = Session.WorldPerPixel(pointer) * 8;
        // Alt held: nothing inferred, as a click with it held infers nothing.
        var (strokes, notes) = SketchCommands.Preview(_store.State, Local(pointer), tolerance, snapping: !AltHeld);
        var hover = Session.Colours.Hover;
        Session.Marks = [.. _sketchMarks, .. Styled(strokes, _ => hover)];
        Session.Notes = [.. _sketchNotes, .. notes.Select(n => new Note(World(n.At), n.Text, hover))];
    }

    // The pick's actions the toolbar shows now, by their ids.
    private IReadOnlyList<PickAction> _toolbarActions = [];

    /// <summary>Says why something asked of the view can't be done now (the main view's banner).</summary>
    public event Action<string>? Said;

    /// <summary>Told where Hole here put a hole (the main view says what it is held to, and opens its size).</summary>
    public Action<HoleSpot>? HoleMade { get; set; }

    // The last click on a face, where on it, and how far a hole may snap from there: Hole here's point (C15, proposed).
    private (ElementRef Face, System.Numerics.Vector3 At, double Reach)? _clicked;

    /// <summary>What a click on a shape shown together with others says where no node stands behind it (one of the shapes
    /// a loop or a call gives in a list): there is nothing of its own to select or pick on.</summary>
    internal static string Unrowed(AppState s, Kerf.Swarf.Core.Graphs.NodeId whole) =>
        $"This shape is one of those {Tree.Label(s.Graph, whole)} gives, made by no node of its own (a loop's or a call's), so it can't be selected " +
        $"or picked on by itself: to work on it, add a step after {Tree.Label(s.Graph, whole)} that takes it.";

    private void Clicked(PickResult pick)
    {
        if (pick.Top is { Element.Kind: ElementKind.Face } top)
        {
            var at = top.Point - Session.Scene.OffsetOf(top.Element.Item); // as drawn: an exploded view moves it
            _clicked = (top.Element, at, Session.WorldPerPixel(top.Point) * HoleSpot.SnapPixels);
        }
    }

    /// <summary>Where on the one face picked the last click on it was, and how far a hole may snap from there; null where
    /// the face was picked some other way (a box, an assistant).</summary>
    public (System.Numerics.Vector3 At, double Reach)? ClickedAt(PicksPanel.Picks picks) =>
        _clicked is { } c && picks.Of == Core.Selection.Selects.Faces && picks.Numbers is [var face] &&
        c.Face == new ElementRef(picks.Item, ElementKind.Face, face) ? (picks.On == picks.Source ? c.At : PartPicks.AsDrawn(_store.State, picks.Item, c.At), c.Reach) : null;

    /// <summary>Whether a control is the view's own (the viewer's control, which takes the keyboard's focus).</summary>
    public bool IsViewer(Visual v) => ReferenceEquals(v, _viewer) || Avalonia.VisualTree.VisualExtensions.GetVisualAncestors(v).Contains(_viewer);

    /// <summary>The menu asked for in the view (a right-click, Ctrl+click on a Mac, or the menu key): told to the main
    /// view, which builds it, with what it is for.</summary>
    public event Action<ViewMenu>? MenuAsked;

    // A right-click in the view: in sketch mode, on what's under it in the sketch (selected first, as a click would, if it
    // isn't already); else on a face or an edge (picked alone first, unless it's picked already), a vertex, or nothing.
    private void Menu(PickResult pick, double x, double y)
    {
        var s = _store.State;
        var at = new Point(x / Session.Scale, y / Session.Scale);
        if (s.Sketching is { } sketching)
        {
            if (Session.OnPlane(x, y) is { } point && SketchView.Of(s, sketching.Node) is { } view)
            {
                var local = Local(point);
                var tolerance = Session.WorldPerPixel(point) * 8;
                var hit = DimensionAt(point) ?? SketchCommands.PointAt(view, local, tolerance) ?? SketchCommands.EntityAt(view, local, tolerance);
                if (hit is not null && !sketching.Selected.Contains(hit))
                {
                    _store.Dispatch(st => st.Sketching is { } m ? SketchCommands.Selecting(st, m, [hit]) : st);
                }
            }

            MenuAsked?.Invoke(new ViewMenu(ViewMenuKind.Sketch, at, null));
            return;
        }

        // While choosing, or with several shapes shown (where a click selects a node, not a pick), and over nothing: the
        // view's own menu.
        if (s.Choosing is not null || (_shown is { IsWhole: true } && !(pick.Top is { } picked && s.Picked.Contains(picked.Element))) || pick.Top is not { } top)
        {
            MenuAsked?.Invoke(new ViewMenu(ViewMenuKind.View, at, null));
            return;
        }

        // A right-click on what's picked keeps the picks (several, to act on together); on anything else it picks that alone.
        if (!s.Picked.Contains(top.Element))
        {
            Clicked(pick);
            _store.Dispatch(st => Commands.Pick(st, new HashSet<ElementRef> { top.Element }));
        }
        else if (top.Element.Kind == ElementKind.Face)
        {
            Clicked(pick);
        }

        MenuAsked?.Invoke(new ViewMenu(top.Element.Kind == ElementKind.Vertex ? ViewMenuKind.Vertex : ViewMenuKind.Picks, at, top.Element));
    }

    /// <summary>The toolbar near the selection (C17): what can be done to the picks, beside their centre.</summary>
    private void UpdateToolbar()
    {
        if (_store.State.Sketching is { Selected.Count: > 0 } sketching && SketchView.Of(_store.State, sketching.Node) is { } sketch)
        {
            // In sketch mode: the constraints and dimensions that fit what's selected, beside it.
            var offers = SketchCommands.Offers(_store.State).Select(o => new ToolbarItem(o.Id, o.Label)).ToList();
            var at = SketchCommands.Beside(sketch, sketching.Selected).Select(id => SketchCommands.Points(sketch).Where(p => p.Reference == id || p.Reference.StartsWith(id + ".", StringComparison.Ordinal)))
                                       .SelectMany(p => p).Select(p => World(p.At)).ToList();
            var centre = at.Count > 0 ? at.Aggregate((a, b) => a + b) / at.Count : (System.Numerics.Vector3?)null;
            Session.SetToolbar(offers, centre);
            return;
        }

        if (_store.State.Sketching is not null || _store.State.Choosing is not null)
        {
            Session.SetToolbar([], null); // choosing: the picks are a selector's, and its bar says what to do with them
            return;
        }

        if (PicksPanel.Read(_store.State).Picks is not { } picks || _item is null || _item.Id != picks.Item)
        {
            Session.SetToolbar([], null);
            return;
        }

        var kind = picks.Of == Core.Selection.Selects.Edges ? ElementKind.Edge : ElementKind.Face;
        var bounds = Scene.Bounds.Empty;
        foreach (var n in picks.Numbers.Where(n => n < _item.Count(kind)))
        {
            bounds = bounds.Union(_item.BoundsOf(kind, n));
        }

        // What the pick's actions offer on the toolbar (PickActions: the one place they're declared), each made with the
        // simplest rule for the picks, found when pressed.
        _toolbarActions = [.. PickActions.For(_store, picks, () => PicksPanel.Simplest(_store, picks), ClickedAt(picks), HoleMade).Where(a => a.Toolbar is not null)];
        IReadOnlyList<ToolbarItem> items = [.. _toolbarActions.Select(a => new ToolbarItem(a.Id, a.Toolbar!))];
        // Beside the picks where they're drawn, which an exploded view moves.
        Session.SetToolbar(items, bounds.IsEmpty ? null : bounds.Moved(Session.Scene.OffsetOf(_item.Id)).Centre);
    }

    /// <summary>Meshes the solid off the UI thread (C18) and shows it, unless something newer has been asked for.</summary>
    private async Task Load(Shown shown, IReadOnlyList<Extra> tools, int version)
    {
        try
        {
            if (shown.IsWhole)
            {
                await LoadWhole(shown, tools, version);
                return;
            }

            var mesh = await MeshOf(shown.Shape);
            var item = await Task.Run(() => SceneItem.FromMesh(shown.Node.Value, mesh));
            var ghosted = new List<SceneItem>();
            var besideFailed = new List<string>();
            foreach (var t in tools)
            {
                if (await Beside(t.Id, t.Part, besideFailed, _store.State.Graph.Settings.Length) is { } toolItem)
                {
                    ghosted.Add(toolItem);
                }
            }

            foreach (var other in shown.Others)
            {
                if (await Beside(other.Id, other.Shape, besideFailed, _store.State.Graph.Settings.Length) is { } otherItem)
                {
                    ghosted.Add(otherItem);
                }
            }

            var (context, contextProblem) = await ContextScene(shown, _store.State.Graph.Settings.Length);
            ghosted.AddRange(context);
            await MapBodies(shown);
            if (version != _version)
            {
                return;
            }

            _item = item;
            _itemShape = shown.Shape;
            _besideFailed = besideFailed;
            _unboundedShown = AnyUnbounded([shown.Shape, .. tools.Select(t => (ModelShape)t.Part),
                                            .. shown.Others.Select(o => o.Shape), .. shown.Context.Select(c => c.Shape)]);
            // A sketch isn't a print; a mesh is, as an STL or 3MF writes it, so the bed's fit counts it.
            Session.Surfaces = SurfacesOf(shown, item.Id);
            Session.Printed = shown.Shape is Part || Core.Values.MeshValue.IsMesh(shown.Shape) ? new HashSet<string> { item.Id } : new HashSet<string>();
            Session.Scene = new SceneModel([item, .. ghosted]);
            _contextProblem = contextProblem;
            Session.Ghosts = Ghosts(shown, tools);
            // The model behind a sketch is drawn under it, ghosted or solid, so the sketch is always drawn over it (F11b).
            Session.Underlay = shown.Others.Where(o => o.Id.EndsWith(SketchCommands.BehindSuffix, StringComparison.Ordinal)).Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
            ShowBodies(shown);
            Explode();
            if (Session.Scene.Moved)
            {
                ShowHandles(); // they go with the shape, which may be drawn elsewhere now
            }

            if (shown.FocusedAmong is { } among && _fitted != (among, shown.Node))
            {
                // Focusing on a shape fits it, as Fusion's does (where it's drawn, exploded or not); moving round it after doesn't.
                Session.Fit(item.Bounds.Moved(Session.Scene.OffsetOf(item.Id)));
            }

            _fitted = shown.FocusedAmong is { } a ? (a, shown.Node) : null;
            UpdateToolbar();
            if (_fitPending && shown.Note is null)
            {
                // The node the document opened at, not a solid shown while it was still being worked out.
                _fitPending = false;
                Session.FitAll(animate: false);
            }

            Highlight();
            ShowMarks();
            ShowMeasures();
            ShowJoins();
            // To the console too, so a headless browser run (tools/browser-screenshots.mjs) knows what the view shows.
            Console.WriteLine($"Swarf view: showing {Tree.Label(_store.State.Graph, shown.Node)}, {item.FaceCount} faces");
            InScene = new Showing(shown.Node, Tree.Label(_store.State.Graph, shown.Node), item.FaceCount, 1);
            LoadFailure = null;
            _loadedVersion = version;
        }
        catch (Exception e)
        {
            if (version == _version)
            {
                _item = null;
                _unboundedShown = false;
                _besideFailed = [];
                Session.Scene = SceneModel.Empty;
                // Swarf's words on the status line; Kerf's, never a message of their own, in its tip and the error log, and
                // in LoadFailure for the start-up check's report.
                _meshFailure = (MeshFailed, $"Kerf: {Core.Values.InWords.Kerfs(e.Message, _store.State.Graph.Settings.Length)}");
                Console.Error.WriteLine($"Swarf view: the solid couldn't be meshed. {e}");
                InScene = null;
                LoadFailure = $"{MeshFailed} Kerf: {Core.Values.InWords.Kerfs(e.Message, _store.State.Graph.Settings.Length)}";
                _loadedVersion = version;
            }
        }

        ShowStatus();
    }

    private (string Message, string Detail)? _meshFailure;

    // Kerf's words for each shape drawn beside the one shown (a tool's ghost, another shown with it, one of several shown
    // together) that couldn't be meshed for the view, and was left out; said on the status line while the view shows the rest.
    private List<string> _besideFailed = [];

    /// <summary>What the status line says where shapes drawn beside the one shown couldn't be meshed for the view and are
    /// left out, the rest shown, before how many.</summary>
    public const string BesideMeshFailed = "couldn't be meshed for the view, so not shown; the rest is (why is in this line's tip)";

    /// <summary>
    /// A shape drawn beside the one shown, meshed for the scene, or null where Kerf can't mesh it, what was wrong kept in
    /// <paramref name="failed"/> to be said: one such shape is left out, never taking the rest of the view with it. From Kerf
    /// 0.10.0-offline.22 (its decisions 5201 to 5203) a shape none of whose faces meshes fails (<c>meshing.failed</c>) where
    /// it gave an empty mesh. Sorted by the one rule for what Kerf throws (C10, <see cref="Core.KerfFaults.Catches(Exception, bool, out Core.KerfThrew)"/>):
    /// Kerf's refusal is said with Kerf's words in the tip; a bug in Kerf as Kerf's (<c>engine.fault</c>), to be reported;
    /// anything else as a fault of Swarf's own, or, where this build can't tell whose, of Swarf's or Kerf's, to be reported,
    /// never as Kerf's refusal. All
    /// three leave that shape out rather than go on: the view's load runs in a task nothing awaits, whose fault would reach
    /// no one. The mesh is forgotten, so the next result is tried afresh.
    /// </summary>
    // The surfaces among what is drawn, solid or ghosted, by the ids the view gives them: the shape shown (its item, where one
    // is shown alone), those shown with it, and the rest of the model.
    private static HashSet<string> SurfacesOf(Shown shown, string? alone) =>
        [.. shown.Items.Concat(shown.Others).Concat(shown.Context).Where(i => Core.Values.SurfaceValue.IsSurface(i.Shape)).Select(i => i.Id),
         .. alone is not null && Core.Values.SurfaceValue.IsSurface(shown.Shape) ? [alone] : Array.Empty<string>()];

    private static async Task<SceneItem?> Beside(string id, ModelShape shape, List<string> failed, Core.Values.NumberUnit unit)
    {
        try
        {
            BesideThrows?.Invoke(shape)?.Invoke();

            var mesh = await MeshOf(shape);
            return await Task.Run(() => SceneItem.FromMesh(id, mesh));
        }
        catch (Exception e) when (e is not OperationCanceledException and not OutOfMemoryException)
        {
            Meshes.Remove(shape);
            Console.Error.WriteLine($"Swarf view: a shape beside the one shown couldn't be meshed. {e}");
            failed.Add(Core.KerfFaults.Threw(e) switch
            {
                Core.KerfThrew.Refusal => $"Kerf: {Core.Values.InWords.Kerfs(e.Message, unit)}",
                Core.KerfThrew.Bug => $"Kerf met a fault of its own meshing it, a bug in Kerf, not a problem with the model; please report it ({Core.KerfFaults.Fault}). Kerf: {Core.Values.InWords.Kerfs(e.Message, unit)}",
                // Not Kerf's by its marks, and where this build can't read the frames that would say (the web app compiled
                // ahead of time, where every bug in Kerf it doesn't mark lands here), Swarf's or Kerf's: said so (as
                // Choose.FaultSaid says it), never put on Swarf alone.
                _ when Core.KerfFaults.Whose(e) == Core.FaultOf.Unknown => $"A fault in Swarf or in Kerf (Swarf can't tell which here), not in the model; please report it: {e.GetType().Name}: {e.Message}",
                _ => $"A fault in Swarf's own code, not in Kerf or the model; please report it: {e.GetType().Name}: {e.Message}",
            });
            return null;
        }
    }

    /// <summary>What the status line says when the selected node's shape can't be meshed for the view.</summary>
    public const string MeshFailed = "The solid couldn't be meshed for the view, so it isn't shown. Kerf's words are in this line's tip.";

    // The focused shape last fitted, and what it was among, so the view fits once on focusing, not on every edit.
    private (Core.Graphs.NodeId Among, Core.Graphs.NodeId Node)? _fitted;

    /// <summary>Several shapes shown together, each its own item in the scene, where it is: its node's id, so hovering
    /// and clicking know which it is. No item is the one picked on.</summary>
    private async Task LoadWhole(Shown shown, IReadOnlyList<Extra> tools, int version)
    {
        var items = new List<SceneItem>();
        var failed = new List<string>();
        foreach (var shownItem in shown.Items)
        {
            if (await Beside(shownItem.Id, shownItem.Shape, failed, _store.State.Graph.Settings.Length) is { } made)
            {
                items.Add(made);
            }
        }

        // Every one failed: said as the view's failure, as one shape alone would be.
        if (items.Count == 0 && failed.Count > 0)
        {
            throw new InvalidOperationException(string.Join(" ", failed.Select(f => f.StartsWith("Kerf: ", StringComparison.Ordinal) ? f[6..] : f)));
        }

        // A joint's marks, between its two parts.
        var marks = new List<SceneItem>();
        foreach (var t in tools)
        {
            if (await Beside(t.Id, t.Part, failed, _store.State.Graph.Settings.Length) is { } mark)
            {
                marks.Add(mark);
            }
        }

        var (context, contextProblem) = await ContextScene(shown, _store.State.Graph.Settings.Length);
        await MapBodies(shown);
        if (version != _version)
        {
            return;
        }

        _item = null;
        _besideFailed = failed;
        _unboundedShown = AnyUnbounded([.. shown.Items.Select(i => i.Shape), .. shown.Context.Select(c => c.Shape)]);
        // A mesh beside the solids is printed with them (an export writes it beside them), so the bed's fit counts it.
        Session.Surfaces = SurfacesOf(shown, null);
        Session.Printed = shown.Items.Where(i => i.Shape is Part || Core.Values.MeshValue.IsMesh(i.Shape)).Select(i => i.Id).ToHashSet();
        Session.Scene = new SceneModel([.. items, .. marks, .. context]);
        _contextProblem = contextProblem;
        Session.Ghosts = Ghosts(shown, tools);
        Session.Underlay = new HashSet<string>();
        ShowBodies(shown);
        Explode();
        UpdateToolbar();
        if (_fitPending)
        {
            _fitPending = false;
            Session.FitAll(animate: false);
        }

        Highlight();
        ShowMarks();
        Console.WriteLine($"Swarf view: showing {Tree.Label(_store.State.Graph, shown.Node)}, {items.Count} shapes together");
        InScene = new Showing(shown.Node, Tree.Label(_store.State.Graph, shown.Node), items.Sum(i => i.FaceCount), items.Count);
        LoadFailure = null;
        _loadedVersion = version;
        ShowStatus();
    }

    private void Highlight()
    {
        var highlighted = new HashSet<ElementRef>(_store.State.Picked);
        if (_shown is { } s)
        {
            var id = s.Node.Value;
            highlighted.UnionWith(s.Edges.Select(i => new ElementRef(id, ElementKind.Edge, i)));
            highlighted.UnionWith(s.Faces.Select(i => new ElementRef(id, ElementKind.Face, i)));
        }

        Session.Highlighted = highlighted;
    }

    // The roll the status line says now, or null while the view is level.
    private int? _shownRoll;

    private void ShowStatus()
    {
        var parts = new List<string>();
        var details = new List<string>(); // Kerf's own words, for the line's tip, never on the line
        if (_note is { } passing)
        {
            parts.Add(passing);
        }

        // The roll, while there is one (the roll ruling in C15): "Rolled 30°", clockwise positive.
        _shownRoll = Session.Rolled ? Session.RollDegrees : null;
        if (_shownRoll is { } roll)
        {
            parts.Add(ViewerSession.RolledWords(roll));
        }

        if (Session.Failure is { } failure)
        {
            parts.Add(failure);
        }

        if (_dragProblem is { } dragging)
        {
            parts.Add(dragging);
        }

        if (_dragNote is { } note)
        {
            parts.Add(note);
        }

        // A handle being dragged: its figure, and whether what is shown is settled, or refused (C17's rule for results
        // shown before they're worked out).
        if (HandleStatus is { } handle)
        {
            parts.Add(handle);
        }

        if (_unboundedShown)
        {
            parts.Add($"{_unboundedSaid[..1].ToUpperInvariant()}{_unboundedSaid[1..]}");
        }

        if (_meshFailure is { } m)
        {
            parts.Add(m.Message);
            details.Add(m.Detail);
            _meshFailure = null;
        }

        if (_besideFailed.Count > 0)
        {
            parts.Add($"{(_besideFailed.Count == 1 ? "A shape" : $"{_besideFailed.Count} shapes")} drawn with it {BesideMeshFailed}");
            details.AddRange(_besideFailed);
        }

        var s = _store.State;
        if (_shown is { } shown)
        {
            var label = Tree.Label(s.Graph, shown.Node);
            if (shown.Choosing is { } choosing)
            {
                var name = s.Graph.Find(choosing.Node)?.Node.Name ?? Tree.Label(s.Graph, choosing.Node);
                parts.Add($"Choosing the {Choose.Plural(choosing.Selects)} for {name}, on {label}");
            }
            else if (shown.Inspecting is { } parameter && s.SelectedNode is { } selected)
            {
                var op = _store.Registry.Find(selected.Operation);
                var display = op?.Parameter(parameter)?.DisplayName ?? parameter;
                parts.Add($"What {Tree.Label(s.Graph, selected.Id)}'s {display} selects, on {label}");
            }
            else
            {
                parts.Add(shown.Note is { } shownNote ? Keys.Fill(shownNote) : $"{char.ToUpperInvariant(label[0])}{label[1..]}{(s.Graph.Find(shown.Node)?.Node.Name is { } n ? $", {n}" : "")}");
            }

            // Several selected (C15): how many, the view showing the primary's model, as it always shows one node's.
            if (s.Selection.Several && s.Selected is { } primary)
            {
                parts.Add($"{s.Selection.Count} nodes selected, the view showing {Tree.Label(s.Graph, primary)}");
            }

            if (Explosion() > 0)
            {
                parts.Add("Exploded: only the view has moved them; exporting writes them as modelled" + (_fitMarks.Count > 0 ? ". Check fit's marks show when they are together" : ""));
            }
            else if (s.View.Exploded is { Amount: > 0 } && OfAJoint(shown))
            {
                parts.Add("Its parts are drawn together, as its marks and its handle are where they are; select the assembly and it is exploded again");
            }

            if (shown.FocusedAmong is { } among)
            {
                parts.Add($"Focused among the {shown.Others.Count + 1} shapes of {Tree.Label(s.Graph, among)}; Q or Show all shows them all");
            }

            ContextStatus(shown, parts, details);
            if (shown.Edges.Count > 0)
            {
                parts.Add($"{shown.Edges.Count} edge{(shown.Edges.Count == 1 ? "" : "s")} selected by {Tree.Label(s.Graph, s.Selected ?? shown.Node)}");
            }

            if (shown.Faces.Count > 0)
            {
                parts.Add($"{shown.Faces.Count} face{(shown.Faces.Count == 1 ? "" : "s")} selected by {Tree.Label(s.Graph, s.Selected ?? shown.Node)}");
            }
        }
        else if (Tree.Nodes(s).Count > 0)
        {
            parts.Add(s.Evaluating ? "Working it out…" : "No solid at or above the selected node yet.");
        }

        if (Session.Hover.Top is { } h)
        {
            parts.Add($"under the cursor: {h.Element.Kind.ToString().ToLowerInvariant()} {h.Element.Index}");
        }

        if (s.Picked.Count > 0)
        {
            parts.Add($"picked: {s.Picked.Count}");
        }

        // What's measured, in a few words (the sidebar has it in full, each figure to copy).
        if (Measures.Current is { } measured)
        {
            parts.Add(measured.Problem ?? measured.Headline);
        }

        if (Measures.Pinned.Count is var pinned and > 0)
        {
            var followed = Measures.Pinned.Count(p => p.Followed);
            parts.Add($"{pinned} measurement{(pinned == 1 ? "" : "s")} pinned{(followed > 0 ? $", {followed} to check" : "")}" +
                      (Keys.Of("measure.clear") is { } clears ? $" ({clears} clears)" : ""));
        }

        PointerStatus(parts);
        if (_surroundings.ProblemIn(s.Graph.Settings.Length) is { } kept)
        {
            parts.Insert(0, kept);
        }

        // How ghosts look, where the preferences couldn't be read: said where it's seen, not only in the Ghosts panel.
        if (_ghostLook.Problem is { } look)
        {
            parts.Insert(0, look);
        }

        PictureStatus(parts);

        // The document's length unit (D8 of docs/format-4.md), always in view: what a bare number typed into a length means.
        ToolTip.SetTip(_status, details.Count == 0 ? null : string.Join(Environment.NewLine, details));
        _status.Text = (parts.Count == 0 ? $"Add a node to make a solid: {Ui.Keys("Ctrl+K")}." : string.Join(" · ", parts)) + $" · lengths in {s.Graph.Settings.Length.Key}";
        // The view described as the status line says it: what is shown, picked and measured. One source, so the two agree.
        DescribeView();
        _status.Token(TextBlock.ForegroundProperty, Session.Failure is not null || _dragProblem is not null ? Tokens.Error
                                                    : _surroundings.Problem is not null || _ghostLook.Problem is not null || _unboundedShown || Measures.Pinned.Any(p => p.Followed) ? Tokens.Warning : Tokens.Muted);
    }

    /// <summary>What the view is called for assistive technology: it is drawn, so it is one thing to a screen reader,
    /// described by what the status line says (<see cref="PickedWords"/>).</summary>
    public const string ViewName = "The view";

    /// <summary>What is picked in the view, in words, for assistive technology ("2 faces and 1 edge picked"), as the
    /// status line has room only for the count; null with nothing picked.</summary>
    public static string? PickedWords(IReadOnlySet<ElementRef> picked)
    {
        if (picked.Count == 0)
        {
            return null;
        }

        var kinds = picked.GroupBy(p => p.Kind).OrderBy(g => g.Key)
            .Select(g => g.Count() == 1 ? $"1 {g.Key switch { ElementKind.Face => "face", ElementKind.Edge => "edge", _ => "vertex" }}"
                : $"{g.Count()} {g.Key switch { ElementKind.Face => "faces", ElementKind.Edge => "edges", _ => "vertices" }}").ToList();
        return (kinds.Count == 1 ? kinds[0] : $"{string.Join(", ", kinds[..^1])} and {kinds[^1]}") + " picked";
    }

    /// <summary>Looks at the whole model.</summary>
    public void FitAll() => Session.FitAll();

    private bool _fitPending;

    /// <summary>Fits the view to the model once the selected node's solid is shown (after opening a document, whose
    /// nodes arrive one by one).</summary>
    public void FitWhenShown() => _fitPending = true;
}
