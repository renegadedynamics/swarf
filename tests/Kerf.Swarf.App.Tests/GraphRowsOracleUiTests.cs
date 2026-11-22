using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The graph's rows are kept from build to build for assistive technology (C26), so a kept row must never differ from a
/// new one: after every step of a long scripted run, each row as the live graph draws it is compared with the row a graph
/// built from nothing for the same state draws (an oracle, as the cache's tests have), and every row's pointer handlers
/// are run (entered, left) after every step, as none may throw. Over the hole plate and two kept files with blocks, folds
/// and failures. The shell a row is kept in is compared too, its own look as well as its order, as it is what is kept.
/// </summary>
public sealed class GraphRowsOracleUiTests
{
    private static string Kept(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = Path.Combine(dir.FullName, "tests", "files", "4", Path.Combine(name.Split('/')));
            if (File.Exists(file))
            {
                return file;
            }
        }

        throw new FileNotFoundException(name);
    }

    public static TheoryData<string> Files => new("hole-plate.swarf", "problems/failure-in-a-loop.swarf", "problems/failure-in-a-function.swarf", "constrained-link.swarf");

    private static (Window Window, MainView View) Open(string file)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)) { Strict = false }, new FakeFiles());
        view.UsePreferences(new MemoryPreferences());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        view.Store.Dispatch(_ => Commands.Opened(GraphFile.Read(File.ReadAllText(Kept(file))), Path.GetFileName(file)));
        return (window, view);
    }

    private static Task Settle(Window window, MainView view) => FocusKeysUiTests.Settle(window, view);

    private static string Colour(IBrush? brush) => brush is ISolidColorBrush b ? b.Color.ToString() : brush?.GetType().Name ?? "none";

    // Every row's drawn state, in order: what a maker sees of it.
    private static string Drawn(GraphPanel graph)
    {
        var text = new StringBuilder();
        foreach (var row in graph.GetVisualDescendants().OfType<Border>().Where(b => b.Name is { } n && n.StartsWith("Node", StringComparison.Ordinal) && b.IsEffectivelyVisible))
        {
            // The element the list holds: the row itself, or the shell assistive technology keeps it in.
            var held = row.Parent is Kerf.Swarf.Theme.ListRow shell ? (Control)shell : row;
            text.Append($"{row.Name}: background {Colour(row.Background)}, border {row.BorderThickness} {Colour(row.BorderBrush)}, shadow {row.BoxShadow}, " +
                        $"z {held.ZIndex}, opacity {row.Opacity}, margin {row.Margin}, padding {row.Padding}, classes [{string.Join(" ", row.Classes.Where(c => !c.StartsWith(':')))}]"); // a pseudo-class is the pointer's, now
            // The shell is the one thing kept from build to build, so a value left on it from before would show only here:
            // its own look, against a shell made new.
            if (held is Kerf.Swarf.Theme.ListRow kept)
            {
                text.Append($"; shell: background {Colour(kept.Background)}, border {kept.BorderThickness} {Colour(kept.BorderBrush)}, corners {kept.CornerRadius}, " +
                            $"shadow {kept.BoxShadow}, opacity {kept.Opacity}, margin {kept.Margin}, padding {kept.Padding}, " +
                            $"transform {kept.RenderTransform?.Value.ToString() ?? "none"}, visible {kept.IsVisible}, selected {kept.IsSelected}, " +
                            $"classes [{string.Join(" ", kept.Classes.Where(c => !c.StartsWith(':')))}]");
            }

            foreach (var part in row.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible))
            {
                switch (part)
                {
                    case TextBlock t:
                        text.Append($" | \"{t.Text}\" {Colour(t.Foreground)}");
                        break;
                    case Border b when !string.IsNullOrEmpty(b.Name):
                        text.Append($" | {b.Name} {Colour(b.Background)}");
                        break;
                    case Control c when !string.IsNullOrEmpty(c.Name):
                        text.Append($" | {c.Name}");
                        break;
                }
            }

            text.AppendLine();
        }

        return text.ToString();
    }

    // The live graph's rows against a graph built from nothing, now, for the same state.
    private static void SameAsNew(MainView view, string step)
    {
        var live = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        var fresh = new GraphPanel(view.Store, _ => { });
        var window = new Window { Width = live.Bounds.Width, Height = live.Bounds.Height, Content = fresh };
        window.Show();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var (was, now) = (Drawn(fresh), Drawn(live));
        window.Close();
        Assert.True(was == now, $"After {step}, the live graph's rows differ from a new graph's:\nnew:\n{was}\nlive:\n{now}");
        LookSelected(view, live, step);
    }

    // The rows as drawn against the selection itself, as a maker sees it, whatever the code that draws them: every
    // selected row shaded as selected, no other row so; and, with several, the primary's row alone outlined in the accent.
    // (Two graphs built by the same code agree with each other however a selected row is drawn: this holds them to the
    // state.)
    private static void LookSelected(MainView view, GraphPanel graph, string step)
    {
        var s = view.Store.State;
        var selectedColour = Colour(graph.FindResource(graph.ActualThemeVariant, Kerf.Swarf.Theme.Tokens.Selected) as IBrush);
        var accent = Colour(graph.FindResource(graph.ActualThemeVariant, Kerf.Swarf.Theme.Tokens.Accent) as IBrush);
        foreach (var row in graph.GetVisualDescendants().OfType<Border>().Where(b => b.Name is { } n && n.StartsWith("Node", StringComparison.Ordinal) && b.IsEffectivelyVisible))
        {
            if (row.Parent is not Kerf.Swarf.Theme.ListRow { Key: NodeId id })
            {
                continue;
            }

            var selected = s.Selection.Contains(id);
            Assert.True(selected == (Colour(row.Background) == selectedColour), $"After {step}, {row.Name} is {(selected ? "selected but not drawn so" : "drawn selected but isn't")}.");
            var outlined = row.BorderThickness.Left > 0 && Colour(row.BorderBrush) == accent;
            var primary = s.Selection.Several && s.Selected == id;
            Assert.True(primary == outlined, $"After {step}, {row.Name} is {(primary ? "the primary of several but not outlined" : "outlined but isn't the primary of several")}.");
        }
    }

    // Every row entered and left by the pointer, as a maker's pass over the graph: no handler may throw. Unless it moves
    // away after, the pointer rests on the last row, so the next step's rebuild happens under it.
    private static async Task PassOverRows(Window window, MainView view, bool away = true)
    {
        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        foreach (var row in graph.GetVisualDescendants().OfType<Border>().Where(b => b.Name is { } n && n.StartsWith("Node", StringComparison.Ordinal) && b.IsEffectivelyVisible).ToList())
        {
            if (row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window) is { } at)
            {
                window.MouseMove(at);
            }
        }

        if (away)
        {
            window.MouseMove(new Point(window.Width - 5, window.Height - 5));
        }

        await Settle(window, view);
    }

    private static NodeId? FirstWith(AppState s, Func<Node, bool> what) => Tree.AllNodes(s.Graph).FirstOrDefault(what)?.Id;

    [AvaloniaTheory]
    [MemberData(nameof(Files))]
    public async Task A_kept_row_is_drawn_as_a_new_one_after_every_step(string file)
    {
        var (window, view) = Open(file);
        await Settle(window, view);
        view.Store.Dispatch(Commands.ExpandAll);
        await Settle(window, view);
        var registry = view.Store.Registry;
        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        var steps = new List<(string, Func<Task>)>();
        void Do(string what, Func<AppState, AppState> command) => steps.Add((what, () =>
        {
            view.Store.Dispatch(command);
            return Task.CompletedTask;
        }));

        var all = Tree.AllNodes(view.Store.State.Graph);
        var first = all[0].Id;
        var last = all[^1].Id;
        var folding = FirstWith(view.Store.State, n => n.Blocks.Count > 0);
        var numbered = Tree.AllNodes(view.Store.State.Graph).FirstOrDefault(n => n.Arguments.Any(a => a.Value is Literal { Value: NumberValue }));
        Do("selecting the first node", s => Commands.Select(s, first));
        Do("selecting the last node", s => Commands.Select(s, last));
        Do("selecting the first again", s => Commands.Select(s, first));
        // Several selected at once (C15, C26): every row's selected state true to it, kept rows as new ones.
        Do("every top node selected", Selecting.All);
        Do("the first taken out of them", s => Selecting.Toggle(s, first));
        Do("the first added again", s => Selecting.Toggle(s, first));
        Do("several, edited", s => Commands.Rename(s, first, "several"));
        Do("back to one", Selecting.One);
        Do("a rename", s => Commands.Rename(s, first, "renamed"));
        if (numbered is not null)
        {
            var parameter = numbered.Arguments.First(a => a.Value is Literal { Value: NumberValue }).Key;
            Do("an edit", s => Commands.SetArgument(s, numbered.Id, parameter, Literal.Number(7, NumberUnit.Millimetre), registry));
            Do("an error", s => Commands.SetArgument(s, numbered.Id, parameter, Literal.Number(-50, NumberUnit.Millimetre), registry));
            Do("its undo", Commands.Undo);
        }

        if (folding is { } f)
        {
            Do("selecting what folds", s => Commands.Select(s, f));
            Do("folding it", s => Commands.Toggle(s, f));
            Do("opening it", s => Commands.Toggle(s, f));
        }

        Do("a delete", s => Commands.DeleteNode(s, last, registry));
        Do("its undo", Commands.Undo);
        Do("adding after the first", s => Commands.AddNode(Commands.Select(s, first), registry, "part.box"));
        Do("adding after the last", s => Commands.AddNode(Commands.Select(s, Tree.AllNodes(s.Graph)[^1].Id), registry, "part.cylinder"));
        steps.Add(("a move down", async () =>
        {
            view.Store.Dispatch(s => Commands.Select(s, first));
            await Settle(window, view);
            graph.Focus();
            window.KeyPress(Key.Down, RawInputModifiers.Alt, PhysicalKey.ArrowDown, null);
        }));
        steps.Add(("a drag dropped in place", async () =>
        {
            var row = graph.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Node2");
            var at = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;
            window.MouseDown(at, MouseButton.Left);
            window.MouseMove(at + new Point(0, 12));
            await Settle(window, view);
            window.MouseMove(at);
            window.MouseUp(at, MouseButton.Left);
            await Settle(window, view);
            window.MouseMove(new Point(window.Width - 5, window.Height - 5)); // the pointer leaves, as a maker's does
        }));
        steps.Add(("the pointer in and out", () => PassOverRows(window, view)));
        if (FirstWith(view.Store.State, n => n.Operation == Flow.Sketch) is { } sketch)
        {
            Do("sketch mode", s => SketchCommands.Enter(s, sketch));
            Do("sketch mode left", SketchCommands.Exit);
        }

        Do("another document", _ => Commands.Opened(Examples.HolePlate(), "other.swarf"));
        Do("everything open in it", Commands.ExpandAll);
        Do("a node selected in it", s => Commands.Select(s, Tree.AllNodes(s.Graph)[^1].Id));

        foreach (var (what, step) in steps)
        {
            await step();
            await Settle(window, view);
            SameAsNew(view, what);
        }

        window.Close();
    }

    /// <summary>The review's sequence, with the pointer over every row after every step: no row's handler throws (it read
    /// a map a later build had emptied).</summary>
    [AvaloniaFact]
    public async Task No_rows_pointer_handler_throws_through_the_reviews_sequence()
    {
        var (window, view) = Open("hole-plate.swarf");
        await Settle(window, view);
        var registry = view.Store.Registry;
        var drilled = FirstWith(view.Store.State, n => n.Name == "drilled") ?? Tree.AllNodes(view.Store.State.Graph)[^1].Id;
        var numbered = Tree.AllNodes(view.Store.State.Graph).First(n => n.Arguments.Any(a => a.Value is Literal { Value: NumberValue }));
        var parameter = numbered.Arguments.First(a => a.Value is Literal { Value: NumberValue }).Key;
        var steps = new (string, Func<AppState, AppState>)[]
        {
            ("everything open", Commands.ExpandAll),
            ("a rename", s => Commands.Rename(s, numbered.Id, "renamed")),
            ("an error", s => Commands.SetArgument(s, numbered.Id, parameter, Literal.Number(-50, NumberUnit.Millimetre), registry)),
            ("its undo", Commands.Undo),
            ("drilled selected", s => Commands.Select(s, drilled)),
            ("drilled folded", s => Commands.Toggle(s, drilled)),
            ("drilled opened", s => Commands.Toggle(s, drilled)),
            ("a delete", s => Commands.DeleteNode(s, numbered.Id, registry)),
            ("its undo", Commands.Undo),
            ("a node added after the first", s => Commands.AddNode(Commands.Select(s, Tree.AllNodes(s.Graph)[0].Id), registry, "part.box")),
        };
        foreach (var (what, step) in steps)
        {
            view.Store.Dispatch(step);
            await Settle(window, view);
            await PassOverRows(window, view, away: false);
        }

        // Then a click on drilled's row.
        var graph = view.GetVisualDescendants().OfType<GraphPanel>().Single();
        var row = graph.GetVisualDescendants().OfType<Border>().First(b => b.Name is { } n && n.StartsWith("Node", StringComparison.Ordinal) &&
                                                                          b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "drilled"));
        var at = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        await Settle(window, view);
        await PassOverRows(window, view);
        Assert.Equal(drilled, view.Store.State.Selected);
        window.Close();
    }
}
