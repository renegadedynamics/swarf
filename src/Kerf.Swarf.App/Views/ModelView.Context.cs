using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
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
    // graph's result is the same shape however many of its steps are looked at.
    private static readonly ConditionalWeakTable<ModelShape, Dictionary<string, Task<SceneItem>>> ContextItems = new();

    private ToggleButton _modelBehindView = null!;
    private Border _bodiesBar = null!;
    private WrapPanel _bodiesList = null!;
    private BodyList _bodies = BodyList.None;
    private object? _bodiesShown; // what the list was last built from

    /// <summary>The bodies listed over the view, with an eye each, while several are drawn solid.</summary>
    public BodyList BodiesShown => _bodies;

    /// <summary>The switch for the rest of the model, beside the view's others, and the bar of bodies above the view.</summary>
    private void MakeContextControls()
    {
        _modelBehindView = Toggle("ModelBehind", "Model", "Show the rest of the model, ghosted, behind the selected node: the graph's result as it finally is (G)");
        _modelBehindView.IsCheckedChanged += (_, _) =>
        {
            if (_modelBehindView.IsChecked is { } on && on != _store.State.View.ModelBehind)
            {
                _store.Dispatch(st => Commands.View(st, v => v with { ModelBehind = on }));
            }
        };
        _bodiesList = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 2, LineSpacing = 2, VerticalAlignment = VerticalAlignment.Center };
        _bodiesBar = new Border
        {
            Child = _bodiesList, Padding = new Thickness(Tokens.SpaceM, 3), BorderThickness = new Thickness(0, 0, 0, 1), IsVisible = false, Name = "BodiesBar",
        }.Token(Border.BackgroundProperty, Tokens.Surface).Token(Border.BorderBrushProperty, Tokens.Border);
    }

    /// <summary>Turns the rest of the model on or off (G).</summary>
    public void ToggleModelBehind() => _store.Dispatch(st => Commands.View(st, v => v with { ModelBehind = !v.ModelBehind }));

    /// <summary>The grey the rest of the model is ghosted in: lighter than the grey round a focused shape, as it is further
    /// from what's being looked at.</summary>
    private System.Numerics.Vector3 ContextGrey => System.Numerics.Vector3.Lerp(Session.Colours.CubeText, Session.Colours.Background, 0.5f);

    /// <summary>The rest of the model's items for the scene, made off the UI thread once a shape and id.</summary>
    private static async Task<List<SceneItem>> ContextScene(Shown shown)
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
                    made = Task.Run(async () => SceneItem.FromMesh(other.Id, await Meshes.GetValue(shape, p => Task.Run(() => p.Triangulate()))));
                    byId[other.Id] = made;
                }
            }

            items.Add(await made);
        }

        return items;
    }

    /// <summary>Works out which body each face, edge and vertex of the shapes drawn solid is of, off the UI thread, so
    /// listing them after costs nothing.</summary>
    private static Task MapBodies(Shown shown) =>
        Task.Run(() =>
        {
            foreach (var item in State.Bodies.Drawn(shown))
            {
                _ = BodyMap.Of(item.Shape);
            }
        });

    /// <summary>
    /// The bodies of what's drawn solid, for the viewer (each body's colour, and those hidden) and for the bar over the
    /// view, which shows only while there are several. One body, the view looks as it always did: the plain colour, no bar.
    /// </summary>
    private void ShowBodies(Shown? shown)
    {
        var s = _store.State;
        var list = shown is null || s.Sketching is not null ? BodyList.None : State.Bodies.Of(s, shown);
        _bodies = list;
        var viewer = new Dictionary<string, ItemBodies>();
        foreach (var group in list.Bodies.GroupBy(b => b.Item))
        {
            if (group.All(b => b.Colour < 0 && !b.Hidden) || Bodies.Drawn(shown).FirstOrDefault(i => i.Id == group.Key) is not { } item)
            {
                continue;
            }

            var map = BodyMap.Of(item.Shape);
            var colours = new int[map.Count];
            foreach (var b in group)
            {
                colours[b.Solid] = b.Colour;
            }

            viewer[group.Key] = new ItemBodies(map.Faces, map.Edges, map.Vertices, colours, group.Where(b => b.Hidden).Select(b => b.Solid).ToHashSet());
        }

        if (viewer.Count != Session.Bodies.Count || viewer.Any(v => !Session.Bodies.TryGetValue(v.Key, out var was) || !Same(was, v.Value)))
        {
            Session.Bodies = viewer;
        }

        ListBodies(list);
    }

    private static bool Same(ItemBodies a, ItemBodies b) =>
        ReferenceEquals(a.FaceBody, b.FaceBody) && a.Colours.SequenceEqual(b.Colours) && a.Hidden.SetEquals(b.Hidden);

    /// <summary>The bar over the view: an eye, a swatch of its colour and its name for each body, while there are several.</summary>
    private void ListBodies(BodyList list)
    {
        var key = (string.Join("|", list.Bodies.Select(b => $"{b.Item}:{b.Solid}:{b.Of}:{b.Name}:{b.Colour}:{b.Hidden}")), ActualThemeVariant);
        if (Equals(key, _bodiesShown))
        {
            return;
        }

        _bodiesShown = key;
        _bodiesBar.IsVisible = list.Several;
        _bodiesList.Children.Clear();
        if (!list.Several)
        {
            return;
        }

        var label = Ui.Label("Bodies");
        label.Margin = new Thickness(0, 0, Tokens.SpaceS, 0);
        _bodiesList.Children.Add(label);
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
                Name = $"Body.{body.Item}.{body.Solid}", Padding = new Thickness(6, 2), Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(Tokens.RadiusS), Classes = { "flat" },
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Tokens.SpaceXs, Children = { eye, swatch, name } },
            };
            ToolTip.SetTip(button, body.Hidden
                ? $"Show {body.Name} again"
                : $"Hide {body.Name} in the view: only the view, so the model, the file, an export and what's measured keep it");
            var shown = body.Hidden;
            button.Click += (_, _) => Ui.Run(() => _store.Dispatch(st => State.Bodies.Show(st, body, shown)));
            _bodiesList.Children.Add(button);
        }
    }

    /// <summary>What the status line says of the rest of the model and the bodies.</summary>
    private void ContextStatus(Shown shown, List<string> parts)
    {
        if (shown.Context.Count > 0)
        {
            parts.Add($"the rest of the model ghosted behind it ({Ui.Keys("G")} hides it)");
        }

        if (shown.ContextNote is { } note)
        {
            parts.Add(note);
        }

        var hidden = _bodies.Bodies.Count(b => b.Hidden);
        if (hidden > 0)
        {
            parts.Add($"{hidden} bod{(hidden == 1 ? "y" : "ies")} hidden in the view ({Ui.Keys("A")} shows all)");
        }

        parts.AddRange(_bodies.Lost);
    }
}
