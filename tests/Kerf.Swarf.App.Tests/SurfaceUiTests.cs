using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>A surface in the window (step 13 of docs/kerf-features.md): drawn as one, offered where it is taken and nowhere
/// else, and a pick on it measured but made nothing of.</summary>
public sealed class SurfaceUiTests
{
    private static Node N(string op, params (string, Argument)[] a) => Node.Create(op, Registry.Default.Find(op)!.Version, a);

    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static async Task Settle(MainView view)
    {
        for (var i = 0; i < 6 || !view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(i < 6000, "Never settled.");
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static List<string?> Offered(MainView view, string input) =>
        [.. view.GetVisualDescendants().OfType<ComboBox>().Single(c => AutomationProperties.GetAutomationId(c) == $"Source.{input}" || c.Name == $"Source.{input}").Items.Cast<object>().Select(i => i.ToString())];

    [AvaloniaFact]
    public async Task It_is_drawn_as_a_surface_offered_to_Thicken_and_Split_and_not_to_Cut_and_a_pick_on_it_says_why_it_makes_nothing()
    {
        var through = N("value.list").WithBlocks(Block.Of("items",
            N("curve.line", ("start", Literals.Vector(0, 0, 0)), ("end", Literals.Vector(10, 0, 0))), N("curve.line", ("start", Literals.Vector(0, 0, 20)), ("end", Literals.Vector(10, 0, 20)))));
        var skin = N("op.surface-loft", ("sections", new NodeReference(through.Id))).WithName("skin");
        var block = N("part.box").WithName("block");
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(through, block, skin), "skin.swarf") with { Selected = skin.Id });
        await Settle(view);
        Assert.Contains(skin.Id.Value.ToString(), view.Model.Session.Surfaces.Select(i => i.Split('/')[0]));
        Assert.Contains(view.Model.Session.Scene.Items, i => view.Model.Session.Surfaces.Contains(i.Id));

        var picked = view.Store.State with { Picked = new HashSet<ElementRef> { new(skin.Id.Value.ToString(), ElementKind.Face, 0) } };
        var (picks, problem) = PicksPanel.Read(picked);
        Assert.Null(picks);
        Assert.Contains("on a surface", problem, StringComparison.Ordinal);

        foreach (var (operation, input, taken) in new[] { ("op.thicken", "faces", true), ("op.split", "plane", true), ("op.cut", "tool", false) })
        {
            view.Store.Dispatch(s => Commands.AddNode(s with { Selected = skin.Id }, view.Store.Registry, operation));
            await Settle(view);
            Assert.Equal(taken, Offered(view, input).Any(o => o?.Contains("skin", StringComparison.Ordinal) == true));
            view.Store.Dispatch(Commands.Undo);
            await Settle(view);
        }

        // Chosen for a Split whose plane was moved along its normal, it takes the plane's place whole: a surface isn't moved so.
        view.Store.Dispatch(s => Commands.AddNode(s with { Selected = skin.Id }, view.Store.Registry, "op.split"));
        await Settle(view);
        var combo = view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "Source.plane");
        combo.SelectedItem = combo.Items.Cast<object>().Single(i => i.ToString()!.Contains("skin", StringComparison.Ordinal));
        await Settle(view);
        var split = view.Store.State.Graph[view.Store.State.Selected!.Value];
        Assert.Equal(new NodeReference(skin.Id), split.Arguments["plane"]);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBox>(), t => t.Name == "Edit.plane.distance");
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_new_Surface_loft_after_a_list_takes_it_and_a_new_Thicken_after_a_surface_takes_that()
    {
        var through = N("value.list").WithBlocks(Block.Of("items",
            N("curve.line", ("start", Literals.Vector(0, 0, 0)), ("end", Literals.Vector(10, 0, 0))), N("curve.line", ("start", Literals.Vector(0, 0, 20)), ("end", Literals.Vector(10, 0, 20)))));
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(through), "skin.swarf") with { Selected = through.Id });
        await Settle(view);
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.surface-loft"));
        await Settle(view);
        Assert.IsType<SurfaceValue>(view.Store.State.ResultOf(view.Store.State.Selected!.Value));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.thicken"));
        await Settle(view);
        var made = view.Store.State.ResultOf(view.Store.State.Selected!.Value);
        Assert.True(made is PartValue, made?.Summary + (made as ErrorValue)?.Message);
        window.Close();
    }

    // Step 14: the edges round a box's top picked in the view, and one press.
    [AvaloniaFact]
    public async Task Edges_picked_in_the_view_are_patched_in_one_press_and_the_node_says_how_close_it_came()
    {
        var box = N("part.box").WithName("box");
        var (window, view) = Open();
        view.Store.Dispatch(_ => Commands.Opened(Graph.Of(box), "lid.swarf") with { Selected = box.Id });
        await Settle(view);
        var part = ((PartValue)view.Store.State.ResultOf(box.Id)!).Part;
        var edges = part.Edges();
        var top = Enumerable.Range(0, edges.Count).Where(i => edges[i].PositionAt(0.5).Z > 9.99).Select(i => new ElementRef(box.Id.Value.ToString(), ElementKind.Edge, i)).ToHashSet();
        Assert.Equal(4, top.Count);
        view.Store.Dispatch(s => s with { Picked = top });
        await Settle(view);
        var (picks, problem) = PicksPanel.Read(view.Store.State);
        Assert.True(picks is not null, problem);
        PickActions.For(view.Store, picks, () => PicksPanel.Simplest(view.Store, picks)).Single(a => a.Id == "patch").Run();
        await Settle(view);
        var patch = view.Store.State.Graph[view.Store.State.Selected!.Value];
        Assert.Equal("op.patch", patch.Operation);
        var made = view.Store.State.ResultOf(patch.Id);
        Assert.True(made is SurfaceValue { Area: > 99.99 and < 100.01, Warnings.Count: 0 }, $"{made?.Summary} {(made as ErrorValue)?.Message} {string.Join(", ", made?.Warnings.Select(w => w.Message) ?? [])}");

        string Shown() => string.Join("\n", view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Concat(view.GetVisualDescendants().OfType<SelectableTextBlock>().Select(t => t.Text)));
        Assert.Contains("it lies on them", Shown(), StringComparison.Ordinal);
        // Faces is asked for only once it is to carry on some.
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<ComboBox>(), c => c.Name == "Source.faces");
        view.Store.Dispatch(s => Commands.SetArgument(s, patch.Id, "beside", new Literal(new ChoiceValue("tangent")), view.Store.Registry));
        await Settle(view);
        Assert.Contains(view.GetVisualDescendants().OfType<ComboBox>(), c => c.Name == "Source.faces");
        Assert.Contains("outside it, which the patch is to carry on", (view.Store.State.ResultOf(patch.Id) as ErrorValue)?.Try ?? "", StringComparison.Ordinal);
        view.Store.Dispatch(Commands.Undo);
        await Settle(view);

        // An Enclose after it takes it, and says what is missing.
        view.Store.Dispatch(s => Commands.AddNode(s with { Selected = patch.Id }, view.Store.Registry, "op.enclose"));
        await Settle(view);
        var open = Assert.IsType<ErrorValue>(view.Store.State.ResultOf(view.Store.State.Selected!.Value));
        Assert.Equal("swarf.enclose-open", open.Code);
        window.Close();
    }
}
