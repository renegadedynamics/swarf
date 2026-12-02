using System.Runtime.CompilerServices;
using Avalonia;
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
    private const string ModelBehindTip = "Show the rest of the model, ghosted, behind the selected node: the model as it finally is";

    private static readonly ConditionalWeakTable<ModelShape, Dictionary<string, Task<SceneItem>>> ContextItems = new();

    /// <summary>For tests: whether meshing a shape for the rest of the model fails, as Kerf's triangulation might.</summary>
    internal static Func<ModelShape, bool>? FailMeshing { get; set; }

    private ToggleButton _modelBehindView = null!;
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

    /// <summary>The bodies drawn solid, as the list beside the view has them.</summary>
    public BodyList BodiesShown => _bodies;

    /// <summary>
    /// The list of bodies, an eye each: in the sidebar, under the size of what's shown, while several are drawn solid. Not
    /// above or below the view: there, appearing and going as the selection moves from a list to one of its shapes, it
    /// would resize the view, and the model would jump; the sidebar's other panels already come and go so.
    /// </summary>
    public Control BodiesPanel => _bodiesPanel;

    /// <summary>The control the view is drawn in (for tests: its size).</summary>
    internal Control ViewerControl => _viewer;

    /// <summary>The switch for the rest of the model, beside the view's others, and the list of bodies.</summary>
    private void MakeContextControls()
    {
        _modelBehindView = Toggle("ModelBehind", "Model", ModelBehindTip, "Model: the rest of the model");
        _modelBehindView.IsCheckedChanged += (_, _) =>
        {
            if (_modelBehindView.IsChecked is { } on && on != _store.State.View.ModelBehind)
            {
                _store.Dispatch(st => Commands.View(st, v => v with { ModelBehind = on }));
            }
        };
        _bodiesList = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 2, LineSpacing = 2 };
        _bodiesNote = Ui.Text("", Tokens.TextSmall, Tokens.Muted);
        _bodiesNote.TextWrapping = TextWrapping.Wrap;
        _bodiesNote.Name = "BodiesNote";
        _bodiesPanel = new Border
        {
            Name = "BodiesPanel", IsVisible = false,
            Child = new StackPanel { Spacing = Tokens.SpaceXs, Children = { Ui.Label("Bodies"), _bodiesList, _bodiesNote } },
        }.ViewOnly(); // about what the view shows: the node's keys do nothing here (Ui.Kinds)
    }

    /// <summary>Turns the rest of the model on or off (G).</summary>
    public void ToggleModelBehind() => _store.Dispatch(st => Commands.View(st, v => v with { ModelBehind = !v.ModelBehind }));

    /// <summary>The grey the rest of the model is ghosted in: lighter than the grey round a focused shape, as it is further
    /// from what's being looked at.</summary>
    private System.Numerics.Vector3 ContextGrey => System.Numerics.Vector3.Lerp(Session.Colours.CubeText, Session.Colours.Background, 0.5f);

    /// <summary>
    /// The rest of the model's items for the scene, made off the UI thread once a shape and id. One that can't be meshed is
    /// left out, never taking the step down with it: the step is shown, the problem said, and it is forgotten, so the next
    /// result is tried afresh.
    /// </summary>
    private static async Task<(List<SceneItem> Items, string? Problem)> ContextScene(Shown shown)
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

                        return SceneItem.FromMesh(other.Id, await Meshes.GetValue(shape, p => Task.Run(() => p.Triangulate())));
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
                return ([], $"Kerf: {e.Message}");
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
                _ = BodyMap.Of(item.Shape).Prints;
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
        var list = shown is null || s.Sketching is not null ? BodyList.None : State.Bodies.Of(s, shown, _bodies);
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
            if (group.All(b => b.Colour < 0 && !b.Hidden) || State.Bodies.Drawn(shown).FirstOrDefault(i => i.Id == group.Key) is not { } item)
            {
                continue;
            }

            var map = BodyMap.Of(item.Shape);
            var colours = new int[map.Count];
            foreach (var b in group)
            {
                colours[b.Index] = b.Colour;
            }

            viewer[group.Key] = new ItemBodies(map.Faces, map.Edges, map.Vertices, colours, group.Where(b => b.Hidden).Select(b => b.Index).ToHashSet());
        }

        if (viewer.Count != Session.Bodies.Count || viewer.Any(v => !Session.Bodies.TryGetValue(v.Key, out var was) || !Same(was, v.Value)))
        {
            Session.Bodies = viewer;
        }

        var o = s.View;
        _showAll.IsVisible = o.Peeled.Count > 0 || o.Focus is not null || list.Bodies.Any(b => b.Hidden);
        ListBodies(list);
    }

    private static bool Same(ItemBodies a, ItemBodies b) =>
        ReferenceEquals(a.FaceBody, b.FaceBody) && a.Colours.SequenceEqual(b.Colours) && a.Hidden.SetEquals(b.Hidden);

    /// <summary>What a hidden body still counts for, said wherever bodies are hidden.</summary>
    public const string HiddenStillCounts = "Hidden only in the view: still part of the model, so measured in its size and checked against the bed, but left out of an export (said, with a button to put it in).";

    /// <summary>The list: an eye, a swatch of its colour and its name for each body, while there are several.</summary>
    private void ListBodies(BodyList list)
    {
        var key = (string.Join("|", list.Bodies.Select(b => $"{b.Item}:{b.Index}:{b.Of}:{b.Name}:{b.Colour}:{b.Hidden}")), ActualThemeVariant);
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
            var colour = body.Colour < 0 ? palette[0] : palette[body.Colour % palette.Count];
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
        if (shown.Context.Count > 0 && _contextProblem is null)
        {
            var of = shown.ContextOf is { } end ? Telling.Name(s.Graph, end) : "the model";
            parts.Add($"the rest of the model ({of}) ghosted behind it" + (Keys.Of("view.model-behind") is { } g ? $" ({g} hides it)" : ""));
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
