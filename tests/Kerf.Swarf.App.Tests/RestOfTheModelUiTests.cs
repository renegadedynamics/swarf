using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The rest of the model Ghosted or Hidden in the app (E3 as the owner amended it, 1 December 2026; C17), headless: the
/// state named in the view's bar and on the status line in both states and in sketch mode, by the keys that act there;
/// the toggle disabled, saying why, where the selection is the whole model; how ghosts look, kept as the machine's
/// preferences; a hover over a ghost saying how to select it; and Fit all fitting what is drawn. Pictures of the bar, the
/// status line and the panel are written to screenshots/ for a person to look at.
/// </summary>
public sealed class RestOfTheModelUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node N(string op, params (string, Argument)[] arguments) => Node.Create(op, 1, arguments);

    private static Node Box(string name, double size) =>
        N("part.box", ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size))).WithName(name);

    private static (Window Window, MainView View, MemoryPreferences Preferences) Open(MemoryPreferences? preferences = null)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var kept = preferences ?? new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        view.UsePreferences(kept);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view, kept);
    }

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted || !view.Model.Measures.Idle.IsCompleted);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static string Status(MainView view) => Find<TextBlock>(view, "ViewStatus").Text ?? "";

    private static IEnumerable<string> Said(MainView view) => view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).OfType<string>();

    private static void FocusView(MainView view) => view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().Focus();

    // A picture of the window as the headless renderer draws it (the view's bar, the status line, the panel), for a person
    // to look at; nothing is compared.
    private static void Shot(Window window, string name)
    {
        using var frame = window.CaptureRenderedFrame()!;
        var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(folder);
        frame.Save(Path.Combine(folder, name), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    /// <summary>A plate, a sketch on its top face, a block raised onto it, the two joined: the join is the model's end.</summary>
    private static async Task<(Node Plate, Node Sketch, Node Block, Node End)> Raised(MainView view)
    {
        var plate = Box("plate", 60);
        var sketch = SketchNodes.Create("circle c (0, 0) 5\ncoincident c.center origin\nradius c = 5 mm")
            .WithArgument("plane", Sel.Faces(new NodeReference(plate.Id), ".GroupBy(Axis.Z).Last()")).WithName("holes");
        var block = Box("block", 10);
        var up = N("op.move", ("shape", new NodeReference(block.Id)), ("by", Literals.Vector(0, 0, 60))).WithName("raised");
        var end = N("op.join", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(up.Id))).WithName("model");
        await view.OpenExampleAsync(Graph.Of(plate, sketch, block, up, end), "Raised");
        view.Store.Dispatch(s => Commands.Select(s, block.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        return (plate, sketch, block, end);
    }

    [AvaloniaFact]
    public async Task The_bar_and_the_status_line_name_the_state_in_words_and_the_whole_model_disables_it_saying_why()
    {
        var (window, view, _) = Open();
        var (_, _, _, end) = await Raised(view);
        var model = Find<ToggleButton>(view, "ModelBehind");

        Assert.Equal("Model: Ghosted", model.Content);
        Assert.True(model.IsChecked);
        Assert.True(model.IsEnabled);
        Assert.Contains("the rest of the model (model) ghosted behind it (G or Shift+G hides it)", Status(view), StringComparison.Ordinal);
        Shot(window, "rest-bar-ghosted-light.png");

        view.Model.ToggleModelBehind();
        await Settle(view);
        Assert.Equal("Model: Hidden", model.Content);
        Assert.False(model.IsChecked);
        Assert.Contains("the rest of the model (model) hidden (G or Shift+G ghosts it)", Status(view), StringComparison.Ordinal);
        Assert.DoesNotContain("ghosted behind it", Status(view), StringComparison.Ordinal);
        Assert.Empty(view.Model.Session.Ghosts);
        Shot(window, "rest-bar-hidden-light.png");
        Avalonia.Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        await Settle(view);
        Shot(window, "rest-bar-hidden-dark.png");
        Avalonia.Application.Current!.RequestedThemeVariant = ThemeVariant.Light;

        // The whole model selected: disabled, its tip the reason; the palette, the menu and the keys say the same.
        view.Store.Dispatch(s => Commands.Select(s, end.Id));
        await Settle(view);
        Assert.False(model.IsEnabled);
        Assert.Equal(RestOfTheModel.WholeModel, ToolTip.GetTip(model));
        Assert.True(ToolTip.GetShowOnDisabled(model));
        Assert.Equal("Model: Hidden", model.Content); // the state kept, said even while it can't be used
        var item = view.PaletteCommands().Single(i => i.CommandId == "view.model-behind");
        Assert.Equal(RestOfTheModel.WholeModel, item.Unavailable);
        var entry = view.ViewMenuEntries(ViewMenuKind.View).Single(e => e.Title == MainView.RestTitle);
        Assert.Equal(RestOfTheModel.WholeModel, entry.Unavailable);
        FocusView(view);
        window.KeyPress(Key.G, RawInputModifiers.Shift, PhysicalKey.None, null);
        await Settle(view);
        Assert.False(view.Store.State.View.ModelBehind); // unchanged
        Assert.Contains(RestOfTheModel.WholeModel, Said(view));
        Shot(window, "rest-bar-whole-model-light.png");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Shift_G_in_sketch_mode_toggles_the_sketchs_own_state_and_the_line_names_only_the_keys_that_act_there()
    {
        var (window, view, _) = Open();
        var (_, sketch, _, _) = await Raised(view);
        FocusView(view);
        window.KeyPress(Key.G, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        Assert.False(view.Store.State.View.ModelBehind); // G outside sketch mode
        window.KeyPress(Key.G, RawInputModifiers.Shift, PhysicalKey.None, null);
        await Settle(view);
        Assert.True(view.Store.State.View.ModelBehind); // and Shift+G

        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);
        FocusView(view);
        var model = Find<ToggleButton>(view, "SketchModelBehind");
        Assert.Equal("Model: Ghosted", model.Content);
        Assert.Contains("the model behind the sketch ghosted (Shift+G hides it)", Status(view), StringComparison.Ordinal);

        window.KeyPress(Key.G, RawInputModifiers.Shift, PhysicalKey.None, null);
        await Settle(view);
        Assert.False(view.Store.State.View.ModelBehindSketch);
        Assert.True(view.Store.State.View.ModelBehind); // the rest's own, which sketch mode doesn't show, untouched
        Assert.Equal("Model: Hidden", model.Content);
        Assert.Contains("the model behind the sketch hidden (Shift+G ghosts it)", Status(view), StringComparison.Ordinal);
        Assert.DoesNotContain(view.Model.Session.Ghosts.Keys, k => k.EndsWith(SketchCommands.BehindSuffix, StringComparison.Ordinal));
        Shot(window, "rest-sketch-hidden-light.png");

        window.KeyPress(Key.G, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        Assert.Equal(SketchTool.Polygon, view.Store.State.Sketching!.Tool); // G is the Polygon tool's there
        Assert.False(view.Store.State.View.ModelBehindSketch);
        window.Close();
    }

    [AvaloniaFact]
    public async Task How_ghosts_look_is_kept_in_the_preferences_and_drawn_at_once()
    {
        var (window, view, preferences) = Open();
        var (_, _, _, end) = await Raised(view);
        var ghost = end.Id.Value + Shown.ContextSuffix;
        Assert.Equal(Ghost.Usual, view.Model.Session.Ghosts[ghost].Opacity, 3); // today's, by default
        Assert.Equal(1, view.Model.Session.Ghosts[ghost].Mix); // towards grey

        var palette = view.PaletteCommands();
        palette.Single(i => i.CommandId == "view.ghost-look").Invoke(_ => { });
        await Settle(view);
        var panel = Find<Border>(view, "GhostPanel");
        Assert.True(panel.IsVisible);
        Assert.Contains(view.ViewMenuEntries(ViewMenuKind.View), e => e.Title == MainView.GhostLookTitle);

        Find<Slider>(view, "GhostOpacity").Value = 60;
        Find<CheckBox>(view, "GhostKeepColours").IsChecked = true;
        Find<ComboBox>(view, "GhostTint").SelectedIndex = 1;
        await Settle(view);
        Assert.Equal("60", preferences.Get("view.ghost-opacity"));
        Assert.Equal("keep", preferences.Get("view.ghost-colours"));
        Assert.Equal("blue", preferences.Get("view.ghost-tint"));
        Assert.Equal("60%", Find<TextBlock>(view, "GhostOpacityText").Text);
        var drawn = view.Model.Session.Ghosts[ghost];
        Assert.Equal(0.6f, drawn.Opacity, 3);
        Assert.Equal(0.5f, drawn.Mix, 3); // the body's own colour kept, the tint over it half way
        Assert.Equal(GhostTint.All[0].Colour, drawn.Tint);
        Shot(window, "ghost-panel-light.png");
        Avalonia.Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        await Settle(view);
        Shot(window, "ghost-panel-dark.png");
        Avalonia.Application.Current!.RequestedThemeVariant = ThemeVariant.Light;

        // Another window, as this machine keeps them: the same look.
        var (other, again, _) = Open(preferences);
        Assert.Equal(new GhostLook { Opacity = 60, KeepColours = true, Tint = GhostTint.All[0] }, again.Model.GhostLook);
        other.Close();

        // The palette's toggle back to grey.
        palette.Single(i => i.CommandId == "view.ghost-keep-colours").Invoke(_ => { });
        await Settle(view);
        Assert.Equal("grey", preferences.Get("view.ghost-colours"));
        Assert.Equal(1, view.Model.Session.Ghosts[ghost].Mix);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_look_that_cant_be_read_is_said_on_the_status_line_and_the_default_drawn()
    {
        var kept = new MemoryPreferences();
        kept.Set("view.ghost-opacity", "95");
        kept.Set("view.ghost-tint", "mauve");
        var (window, view, _) = Open(kept);
        await Raised(view);
        var look = view.Model.GhostLook;
        Assert.Equal(GhostLook.Usual, look.Opacity);
        Assert.Null(look.Tint);

        // Said where it's seen, the panel closed: on the status line, in the warning colour, as the surroundings' are.
        Assert.False(Find<Border>(view, "GhostPanel").IsVisible);
        var status = Find<TextBlock>(view, "ViewStatus");
        Assert.Contains("isn't from 5 to 90%", status.Text, StringComparison.Ordinal);
        Assert.Contains("“mauve”", status.Text, StringComparison.Ordinal);
        Assert.Equal(Kerf.Swarf.Theme.Tokens.ColourOf(Kerf.Swarf.Theme.Tokens.Warning, status.ActualThemeVariant).ToString(),
                     (status.Foreground as Avalonia.Media.ISolidColorBrush)?.Color.ToString());

        // Chosen again, the problem goes.
        view.Model.GhostLook = view.Model.GhostLook with { Opacity = 40 };
        await Settle(view);
        Assert.DoesNotContain("mauve", status.Text, StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Two_windows_each_keep_their_own_change_of_the_look_and_a_drag_writes_once()
    {
        var kept = new MemoryPreferences();
        var (one, a, _) = Open(kept);
        var (two, b, _) = Open(kept);
        a.Model.GhostLook = a.Model.GhostLook with { Opacity = 60 };
        b.Model.GhostLook = b.Model.GhostLook with { Tint = GhostTint.All[1] };
        Assert.Equal("60", kept.Get("view.ghost-opacity")); // B's change didn't put back the opacity it read at first
        Assert.Equal("green", kept.Get("view.ghost-tint"));
        Assert.Null(kept.Get("view.ghost-colours")); // never touched, never written

        // Dragging the slider draws as it goes and writes once, when let go (or when a key moves it).
        var counting = new CountingPreferences(kept);
        var (three, c, _) = Open(new MemoryPreferences());
        c.Model.UsePreferences(counting);
        await Raised(c);
        c.Model.ShowGhostPanel();
        var slider = Find<Slider>(c, "GhostOpacity");
        var ghost = c.Model.Session.Ghosts.Keys.Single(k => k.EndsWith(Shown.ContextSuffix, StringComparison.Ordinal));
        var before = counting.Sets;
        foreach (var value in new[] { 30.0, 40, 50, 70 })
        {
            slider.Value = value;
        }

        Assert.Equal(0.7f, c.Model.Session.Ghosts[ghost].Opacity, 3); // drawn live
        Assert.Equal(before, counting.Sets); // nothing written yet
        slider.RaiseEvent(new VectorEventArgs { RoutedEvent = Thumb.DragCompletedEvent, Vector = default });
        Assert.Equal(before + 1, counting.Sets);
        Assert.Equal("70", kept.Get("view.ghost-opacity"));
        slider.Value = 71;
        slider.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = Key.Right });
        Assert.Equal("71", kept.Get("view.ghost-opacity"));
        Assert.Equal(before + 2, counting.Sets);
        one.Close();
        two.Close();
        three.Close();
    }

    // Preferences that count what's written, over others.
    private sealed class CountingPreferences(IPreferences under) : IPreferences
    {
        public int Sets { get; private set; }

        public string? Get(string key) => under.Get(key);

        public void Set(string key, string value)
        {
            Sets++;
            under.Set(key, value);
        }
    }

    [AvaloniaFact]
    public async Task Keep_colours_draws_each_body_of_the_rest_in_its_own_colour()
    {
        var (window, view, _) = Open();
        // Two blocks apart, joined: the end has two bodies; the first block is the step selected.
        var left = Box("left", 10);
        var right = Box("right", 10);
        var moved = N("op.move", ("shape", new NodeReference(right.Id)), ("by", Literals.Vector(40, 0, 0)));
        var pair = N("op.join", ("target", new NodeReference(left.Id)), ("tool", new NodeReference(moved.Id))).WithName("pair");
        await view.OpenExampleAsync(Graph.Of(left, right, moved, pair), "Pair");
        view.Store.Dispatch(s => Commands.Select(s, left.Id));
        await Settle(view);
        var ghost = pair.Id.Value + Shown.ContextSuffix;
        Assert.False(view.Model.Session.Bodies.ContainsKey(ghost)); // towards grey: one colour, no bodies needed

        view.Model.GhostLook = view.Model.GhostLook with { KeepColours = true };
        await Settle(view);
        Assert.Equal([0, 1], view.Model.Session.Bodies[ghost].Colours);
        Assert.Empty(view.Model.Session.Bodies[ghost].Hidden);
        Assert.Equal(0, view.Model.Session.Ghosts[ghost].Mix);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_hover_over_the_ghost_says_how_to_select_it_and_never_picks_it()
    {
        var (window, view, _) = Open();
        await Raised(view);
        var session = view.Model.Session;
        session.FitAll(animate: false);
        var onPlate = session.Camera.Project(new Vector3(25, 25, 60), 1000, 800)!.Value;
        session.PointerMove(onPlate.X, onPlate.Y);
        await Settle(view);
        Assert.Null(session.Hover.Top);
        Assert.EndsWith(Shown.ContextSuffix, session.GhostHover, StringComparison.Ordinal);
        Assert.Contains($"under the cursor: {ModelView.RestHovered}", Status(view), StringComparison.Ordinal);

        // Over the step itself: a pick, and nothing said of the ghost.
        var onBlock = session.Camera.Project(new Vector3(5, 5, 10), 1000, 800)!.Value;
        session.PointerMove(onBlock.X, onBlock.Y);
        await Settle(view);
        Assert.NotNull(session.Hover.Top);
        Assert.Null(session.GhostHover);
        Assert.DoesNotContain(ModelView.RestHovered, Status(view), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Fit_all_fits_what_is_drawn_the_ghost_when_ghosted_and_not_when_hidden()
    {
        var (window, view, _) = Open();
        var (_, _, block, _) = await Raised(view);
        var session = view.Model.Session;
        var step = session.Scene.Items.Single(i => i.Id == block.Id.Value).Bounds;
        Assert.True((session.Scene.Bounds.Max - session.Scene.Bounds.Min).Length() > (step.Max - step.Min).Length() * 2); // the plate's ghost in it
        session.FitAll(animate: false);
        var ghosted = Vector3.Distance(session.Camera.Pose.Eye, step.Centre);

        view.Model.ToggleModelBehind();
        await Settle(view);
        Assert.Equal(step, session.Scene.Bounds); // only the step drawn
        session.FitAll(animate: false);
        Assert.True(Vector3.Distance(session.Camera.Pose.Eye, step.Centre) < ghosted / 2, "Fit all came in to the step, the hidden rest left out");
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_keys_page_lists_the_toggle_and_how_ghosts_look()
    {
        var (window, view, _) = Open();
        var ids = view.KeyCommands().Select(i => i.CommandId).ToList();
        Assert.Contains("view.model-behind", ids);
        Assert.Contains("view.ghost-look", ids);
        Assert.Contains("view.ghost-keep-colours", ids);
        view.ShowKeys();
        await Settle(view);
        var rows = Find<StackPanel>(view, "KeysRows").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains(MainView.RestTitle, rows);
        Assert.Contains(MainView.GhostLookTitle, rows);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_file_opened_with_nothing_selected_and_a_sketch_last_ghosts_the_model_behind_the_sketch()
    {
        // Plate and block joined, then a sketch begun for the next feature; opened with nothing selected, as Esc leaves it.
        var (window, view, _) = Open();
        var plate = Box("plate", 60);
        var block = Box("block", 10);
        var end = N("op.join", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(block.Id))).WithName("model");
        var holes = SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("holes");
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(plate, block, end, holes), "holes.swarf")); // opens with nothing selected
        await Settle(view);
        Assert.Null(view.Store.State.Selected);
        Assert.Contains(end.Id.Value + Shown.ContextSuffix, view.Model.Session.Ghosts.Keys);
        var model = Find<ToggleButton>(view, "ModelBehind");
        Assert.True(model.IsEnabled);
        Assert.Equal("Model: Ghosted", model.Content);
        Assert.Contains("the rest of the model (model) ghosted behind it", Status(view), StringComparison.Ordinal);

        // Esc from the sketch's own selection: the same.
        view.Store.Dispatch(s => Commands.Select(s, holes.Id));
        await Settle(view);
        view.Store.Dispatch(s => Commands.Select(s, null));
        await Settle(view);
        Assert.Contains(end.Id.Value + Shown.ContextSuffix, view.Model.Session.Ghosts.Keys);
        Assert.True(model.IsEnabled);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Focused_the_bar_is_disabled_saying_why_and_the_menu_has_every_ghost_command()
    {
        var (window, view, _) = Open();
        var (a, b) = (Box("a", 10), Box("b", 12));
        var list = Node.Create(Flow.List, 1).WithName("parts").WithBlocks(Block.Of("items", a, b));
        var plate = Box("plate", 60);
        var end = N("op.join", ("target", new NodeReference(plate.Id)), ("tool", new NodeReference(a.Id))).WithName("model");
        await view.OpenExampleAsync(Graph.Of(list, plate, end), "Parts");
        view.Store.Dispatch(s => Commands.Focus(Commands.Select(s, a.Id), list.Id));
        await Settle(view);
        var model = Find<ToggleButton>(view, "ModelBehind");
        Assert.False(model.IsEnabled);
        Assert.Contains("Focused", ToolTip.GetTip(model) as string, StringComparison.Ordinal);
        var behind = view.Store.State.View.ModelBehind;
        FocusView(view);
        window.KeyPress(Key.G, RawInputModifiers.None, PhysicalKey.None, null);
        await Settle(view);
        Assert.Equal(behind, view.Store.State.View.ModelBehind); // refused, never flipped unseen
        Assert.Contains(Said(view), t => t.Contains("Focused", StringComparison.Ordinal));

        var titles = view.ViewMenuEntries(ViewMenuKind.View).Select(e => e.Title).ToList();
        Assert.Contains(MainView.RestTitle, titles);
        Assert.Contains(MainView.GhostLookTitle, titles);
        Assert.Contains(MainView.GhostColoursTitle, titles);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Each_body_keeps_its_own_colour_ghosted_and_solid_even_when_an_edit_reorders_the_bodies()
    {
        var (window, view, _) = Open();
        view.Model.GhostLook = view.Model.GhostLook with { KeepColours = true };
        var small = Box("small", 10);
        var big = Box("big", 12);
        var moved = N("op.move", ("shape", new NodeReference(big.Id)), ("by", Literals.Vector(40, 0, 0))).WithName("moved");
        var pair = N("op.join", ("target", new NodeReference(small.Id)), ("tool", new NodeReference(moved.Id))).WithName("pair");
        await view.OpenExampleAsync(Graph.Of(small, big, moved, pair), "Pair");
        view.Store.Dispatch(s => Commands.Select(s, pair.Id));
        await Settle(view);

        static int ColourOf(BodyList list, double volume) => list.Bodies.Single(b => Math.Abs(b.Print.Volume - volume) < 1).Colour;
        var smallSolid = ColourOf(view.Model.BodiesShown, 1000);
        var bigSolid = ColourOf(view.Model.BodiesShown, 1728);
        Assert.NotEqual(smallSolid, bigSolid);

        // A step selected: the same bodies ghosted, each in the colour it had solid.
        view.Store.Dispatch(s => Commands.Select(s, small.Id));
        await Settle(view);
        Assert.Equal(smallSolid, ColourOf(view.Model.GhostBodies, 1000));
        Assert.Equal(bigSolid, ColourOf(view.Model.GhostBodies, 1728));

        // An edit that puts the big one first in Kerf's order: each keeps its colour, ghosted and then solid.
        var swapped = pair.WithArgument("target", new NodeReference(moved.Id)).WithArgument("tool", new NodeReference(small.Id));
        view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Replace(swapped)));
        await Settle(view);
        Assert.Equal(smallSolid, ColourOf(view.Model.GhostBodies, 1000));
        Assert.Equal(bigSolid, ColourOf(view.Model.GhostBodies, 1728));
        var ghost = pair.Id.Value + Shown.ContextSuffix;
        var map = BodyMap.Of(view.Store.State.ResultOf(pair.Id) is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException("no part"));
        var bigIndex = Enumerable.Range(0, map.Count).Single(i => Math.Abs(map.Prints[i].Volume - 1728) < 1);
        Assert.Equal(bigSolid, view.Model.Session.Bodies[ghost].Colours[bigIndex]); // as drawn
        view.Store.Dispatch(s => Commands.Select(s, pair.Id));
        await Settle(view);
        Assert.Equal(smallSolid, ColourOf(view.Model.BodiesShown, 1000));
        Assert.Equal(bigSolid, ColourOf(view.Model.BodiesShown, 1728));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(KeyHead.Desktop, KeyPlatform.Windows)]
    [InlineData(KeyHead.Desktop, KeyPlatform.Mac)]
    [InlineData(KeyHead.Browser, KeyPlatform.Windows)]
    [InlineData(KeyHead.Browser, KeyPlatform.Mac)]
    public async Task Shift_G_reaches_the_toggle_in_every_mode_and_head_by_the_apps_own_lookup(KeyHead head, KeyPlatform platform)
    {
        static KeyChord K(string text) => KeyChord.Parse(text)!;
        var (window, view, _) = Open();
        var (_, sketch, _, _) = await Raised(view);
        var keys = KeyTable.For(new KeyPlace(head, platform));
        var viewer = view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single();
        var inView = view.Lookup(viewer);
        Assert.Equal("view.model-behind", keys.Find(K("G"), inView)?.Command);
        Assert.Equal("view.model-behind", keys.Find(K("Shift+G"), inView)?.Command);
        Assert.Equal("G or Shift+G", keys.ShownWhere("view.model-behind", inView));

        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);
        var inSketch = view.Lookup(viewer);
        Assert.Equal("view.model-behind", keys.Find(K("Shift+G"), inSketch)?.Command);
        Assert.Equal("sketch.polygon", keys.Find(K("G"), inSketch)?.Command);
        Assert.Equal("Shift+G", keys.ShownWhere("view.model-behind", inSketch)); // never G, the Polygon tool's there
        Assert.Equal("Shift+G", keys.ShownWhere("view.model-behind", KeyTable.InSketchMode)); // what the line's words use
        Assert.Null(keys.WithSingleLetters(false).ShownWhere("view.model-behind", inSketch)); // one character, so off
        window.Close();
    }

    [AvaloniaFact]
    public async Task In_sketch_mode_the_views_bar_has_no_Model_button_for_a_state_sketch_mode_doesnt_show()
    {
        var (window, view, _) = Open();
        var (_, sketch, _, _) = await Raised(view);
        Assert.True(Find<ToggleButton>(view, "ModelBehind").IsVisible);
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);
        Assert.False(Find<ToggleButton>(view, "ModelBehind").IsVisible);
        Assert.True(Find<ToggleButton>(view, "SketchModelBehind").IsVisible);
        window.Close();
    }
}
