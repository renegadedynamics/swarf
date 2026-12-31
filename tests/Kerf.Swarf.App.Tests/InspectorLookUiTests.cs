using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The inspector's two choices of look: its explanations in view or asked for, and its spacing.</summary>
public sealed class InspectorLookUiTests
{
    private static async Task<(Window Window, MainView View, MemoryPreferences Kept)> Open(string operation, MemoryPreferences? kept = null)
    {
        kept ??= new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        view.UsePreferences(kept);
        var window = new Window { Width = 1440, Height = 2000, Content = view };
        window.Show();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, operation));
        await FocusKeysUiTests.Settle(window, view);
        return (window, view, kept);
    }

    private static void Choose(MainView view, string title)
    {
        view.PaletteCommands().First(i => i.Title == title).Invoke(_ => { });
        Dispatcher.UIThread.RunJobs();
    }

    private static List<TextBlock> Helps(Visual view) =>
        view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("ParameterHelp") || t.Name == "OperationMeaning").ToList();

    private static double Tall(MainView view) =>
        view.GetVisualDescendants().OfType<Inspector>().Single().GetVisualDescendants().OfType<ScrollViewer>().First().Content is Control all ? all.DesiredSize.Height : 0;

    private static void Picture(Window window, string name)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(folder);
        using var frame = window.CaptureRenderedFrame()!;
        frame.Save(Path.Combine(folder, name), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    [AvaloniaTheory]
    [InlineData("op.hole")]
    [InlineData("op.shell")]
    [InlineData("op.fillet")]
    [InlineData("op.extrude")]
    [InlineData("part.box")]
    public async Task Each_choice_makes_the_inspector_shorter(string operation)
    {
        var (window, view, _) = await Open(operation);
        var usual = Tall(view);
        Picture(window, $"look-{operation}-usual.png");
        Choose(view, MainView.CompactTitle);
        var compact = Tall(view);
        Picture(window, $"look-{operation}-compact.png");
        Choose(view, MainView.ExplanationsTitle);
        var both = Tall(view);
        Picture(window, $"look-{operation}-both.png");
        Choose(view, MainView.CompactTitle);
        var quiet = Tall(view);
        Picture(window, $"look-{operation}-quiet.png");
        Assert.True(compact < usual, $"compact {compact}, usual {usual}");
        Assert.True(quiet < usual, $"quiet {quiet}, usual {usual}");
        Assert.True(both < compact && both < quiet, $"both {both}, compact {compact}, quiet {quiet}");
        Choose(view, MainView.ExplanationsTitle);
        Assert.Equal(usual, Tall(view)); // and back, exactly as it was
    }

    [AvaloniaFact]
    public async Task An_explanation_put_away_is_a_hover_or_a_press_of_its_name_away_and_stays_open_through_an_edit()
    {
        var (window, view, _) = await Open("part.box");
        Assert.All(Helps(view), h => Assert.True(h.IsVisible));
        Choose(view, MainView.ExplanationsTitle);
        Assert.NotEmpty(Helps(view));
        Assert.All(Helps(view), h => Assert.False(h.IsVisible));

        TextBlock Name() => view.GetVisualDescendants().OfType<FieldPanel>().Select(f => f.Children[0]).OfType<TextBlock>().First(t => t.Text == "Length");
        TextBlock Help() => (TextBlock)((Panel)Name().Parent!).Children[1];
        Assert.Equal(Help().Text, ToolTip.GetTip(Name()));
        Press(window, Name());
        Assert.True(Help().IsVisible);
        Assert.Null(ToolTip.GetTip(Name())); // it is in view: the tooltip would only say it again
        Assert.Single(Helps(view), h => h.IsVisible);

        // An edit builds the fields again.
        view.Store.Dispatch(s => Commands.SetArgument(s, s.Selected!.Value, "width", new Core.Graphs.Literal(new Core.Values.NumberValue(33, Core.Values.Dimension.Length)), view.Store.Registry));
        await FocusKeysUiTests.Settle(window, view);
        Assert.True(Help().IsVisible);
        Press(window, Name());
        Assert.False(Help().IsVisible);

        // Opened again, then another node: that one starts with them put away.
        Press(window, Name());
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        await FocusKeysUiTests.Settle(window, view);
        Assert.All(Helps(view), h => Assert.False(h.IsVisible));
    }

    [AvaloniaFact]
    public async Task Changing_the_look_leaves_what_is_being_typed_and_the_focus()
    {
        var (window, view, _) = await Open("part.box");
        var box = FocusKeysUiTests.Find<TextBox>(view, "Edit.length");
        box.Focus();
        box.Text = "12.";
        var node = view.Store.State.Graph;
        view.GetVisualDescendants().OfType<Inspector>().Single().Look = new PanelLook(false, true);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(box, FocusKeysUiTests.Find<TextBox>(view, "Edit.length"));
        Assert.Same(box, window.FocusManager!.GetFocusedElement());
        Assert.Equal("12.", box.Text);
        Assert.Same(node, view.Store.State.Graph);
    }

    [AvaloniaFact]
    public async Task A_problem_shows_in_every_look()
    {
        var (window, view, _) = await Open("part.box");
        Choose(view, MainView.ExplanationsTitle);
        Choose(view, MainView.CompactTitle);
        var box = FocusKeysUiTests.Find<TextBox>(view, "Edit.length");
        box.Focus();
        box.Text = "abc mm";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        var problem = FocusKeysUiTests.Find<TextBlock>(view, "Problem.length");
        Assert.True(problem.IsEffectivelyVisible && problem.Bounds.Height > 0);
        Assert.Contains("can't be read", problem.Text, StringComparison.Ordinal);
        Picture(window, "look-problem-both.png");
    }

    [AvaloniaFact]
    public async Task The_look_is_kept_for_next_time_and_its_menu_is_in_the_inspector()
    {
        var (_, view, kept) = await Open("part.box");
        Assert.NotNull(FocusKeysUiTests.Find<Button>(view, "InspectorLook"));
        Choose(view, MainView.ExplanationsTitle);
        Choose(view, MainView.CompactTitle);
        var (_, again, _) = await Open("part.box", kept);
        var look = again.GetVisualDescendants().OfType<Inspector>().Single().Look;
        Assert.False(look.Explained);
        Assert.True(look.Compact);
        Assert.All(Helps(again), h => Assert.False(h.IsVisible));
    }

    private static void Press(Window window, Visual on)
    {
        var at = on.TranslatePoint(new Point(4, on.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
