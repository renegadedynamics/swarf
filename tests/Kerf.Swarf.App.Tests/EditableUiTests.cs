using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Make editable in the app (C28): reached by the palette, the node's menu and the inspector, all one command of the one
/// shape; the drawing made a sketch in its place, what used it using the sketch, said to no longer follow its file, one undo
/// step; and refused, saying why, where a sketch can't be the same drawing. A fresh window each case, headless.
/// </summary>
public sealed class EditableUiTests
{
    private readonly FakeFiles _files = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), _files);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    // Until the store and the view are idle and the condition holds (the work is off the UI thread, so it is waited for).
    private static async Task Until(MainView view, Func<bool> done, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, Token);
            Dispatcher.UIThread.RunJobs();
            if (view.Store.Idle.IsCompleted && view.Model.Shown.IsCompleted && done())
            {
                return;
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"The app didn't settle: {what}.");
            }
        }
    }

    private static T Find<T>(Avalonia.Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static string Svg(string body) =>
        $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100mm\" height=\"100mm\" viewBox=\"0 0 100 100\">{body}</svg>";

    // A drawing imported, and an Extrude of it after it, the drawing selected: as a maker would have it.
    private async Task<(Window Window, MainView View, NodeId Drawing, NodeId Extrude)> Imported(string name, string svg)
    {
        var (window, view) = Open();
        _files.ToImport = (name, null, Encoding.UTF8.GetBytes(svg));
        await view.ImportAsync();
        await Until(view, () => view.Store.State.Graph.Nodes.Count == 1 && view.Store.State.ResultOf(view.Store.State.Graph.Nodes[0].Id) is not null, "the import");
        var drawing = view.Store.State.Graph.Nodes[0].Id;
        var extrude = Node.Create("op.extrude", 1, ("profile", new NodeReference(drawing)), ("distance", new Literal(new NumberValue(5, Dimension.Length))));
        view.Store.Dispatch(s => Commands.Edit(s, s.Graph.Append(extrude), drawing));
        await Until(view, () => view.Store.State.ResultOf(extrude.Id) is not null, "the extrusion");
        return (window, view, drawing, extrude.Id);
    }

    private static string Told(MainView view) =>
        view.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "ToldText" && t.IsEffectivelyVisible)?.Text ?? "";

    [AvaloniaFact]
    public async Task The_inspectors_button_makes_the_drawing_a_sketch_in_its_place_said_and_undone_in_one_step()
    {
        var (window, view, drawing, extrude) = await Imported("blob.svg", Svg("<path d=\"M10 10 C 20 0 40 0 50 10 Q 60 30 50 50 L 10 50 Z\"/>"));
        var volume = Assert.IsType<PartValue>(view.Store.State.ResultOf(extrude)).Part.Volume;
        var edits = view.Store.State.History.Undo.Count;
        var button = Find<Button>(view, "MakeEditable");
        Assert.Equal(Editable.Command, button.Content);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(view, () => view.Store.State.Graph.Find(drawing)?.Node.Operation == Flow.Sketch && view.Store.State.ResultOf(extrude) is not null, "the sketch");

        var s = view.Store.State;
        Assert.Equal(edits + 1, s.History.Undo.Count);
        Assert.Equal("blob", s.Graph.Find(drawing)!.Node.Name);
        Assert.Equal(volume, Assert.IsType<PartValue>(s.ResultOf(extrude)).Part.Volume, 6);
        // Said, in words, and kept with the step in the undo history.
        Assert.Contains("Made blob editable: it is a sketch now, of 2 lines and 2 splines", Told(view), StringComparison.Ordinal);
        Assert.Contains("It no longer follows blob.svg, and blob.svg is no longer kept in the document", Told(view), StringComparison.Ordinal);
        Assert.Contains("no longer follows blob.svg", s.Told!.Said, StringComparison.Ordinal);
        // The inspector now shows a sketch, with no file and no Make editable.
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => b.Name == "MakeEditable" && b.IsEffectivelyVisible);

        view.Store.Dispatch(Commands.Undo);
        await Until(view, () => view.Store.State.Graph.Find(drawing)?.Node.Operation == BuiltIn.ImportDrawingId, "the undo");
        Assert.Equal(edits, view.Store.State.History.Undo.Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_palette_and_the_node_menu_offer_it_as_one_command_and_say_why_not_elsewhere()
    {
        var (window, view, drawing, extrude) = await Imported("square.svg", Svg("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/>"));
        var item = view.PaletteCommands().Single(i => i.Title == Editable.Command);
        Assert.Null(item.Unavailable);
        var entry = view.NodeMenuEntries().Single(e => e.Title == Editable.Command);
        Assert.Null(entry.Unavailable);

        // On the Extrude: not in its menu, and the palette says why.
        view.Store.Dispatch(s => s with { Selected = extrude });
        await Until(view, () => true, "the selection");
        Assert.DoesNotContain(view.NodeMenuEntries(), e => e.Title == Editable.Command);
        Assert.Contains("isn't an imported drawing", view.PaletteCommands().Single(i => i.Title == Editable.Command).Unavailable, StringComparison.Ordinal);

        // From the menu, on the drawing: the same command, made.
        view.Store.Dispatch(s => s with { Selected = drawing });
        await Until(view, () => true, "the selection");
        view.NodeMenuEntries().Single(e => e.Title == Editable.Command).Invoke(_ => { });
        await Until(view, () => view.Store.State.Graph.Find(drawing)?.Node.Operation == Flow.Sketch, "the sketch");
        var kinds = Core.Sketching.SketchNodes.NodesOf(view.Store.State.Graph.Find(drawing)!.Node).GroupBy(n => n.Operation).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(4, kinds["geometry.line"]);
        Assert.Equal(4, kinds["constraint.coincident"]);
        Assert.Equal(2, kinds["constraint.horizontal"]);
        Assert.Equal(2, kinds["constraint.vertical"]);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_drawing_with_a_hole_is_refused_saying_why_and_nothing_changes()
    {
        var (window, view, drawing, _) = await Imported("ring.svg", Svg("<path d=\"M10 10 H 50 V 50 H 10 Z M 20 20 V 40 H 40 V 20 Z\"/>"));
        var graph = view.Store.State.Graph;
        var said = new List<string>();
        view.Store.Refused += said.Add;
        view.PaletteCommands().Single(i => i.Title == Editable.Command).Invoke(_ => { });
        await Until(view, () => said.Count > 0, "the refusal");
        Assert.Contains("can't be made editable", said[0], StringComparison.Ordinal);
        Assert.Contains("a hole in one of its faces", said[0], StringComparison.Ordinal);
        Assert.Contains("(swarf.editable-faces)", said[0], StringComparison.Ordinal);
        Assert.Same(graph, view.Store.State.Graph);
        Assert.Equal(BuiltIn.ImportDrawingId, view.Store.State.Graph.Find(drawing)!.Node.Operation);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_inspectors_button_is_named_for_assistive_technology_and_says_what_it_does()
    {
        var (window, view, _, _) = await Imported("square.svg", Svg("<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/>"));
        var button = Find<Button>(view, "MakeEditable");
        var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(button);
        Assert.Equal(Editable.Command, peer.GetName());
        Assert.Equal(Editable.Description, Avalonia.Automation.AutomationProperties.GetHelpText(button));
        window.Close();
    }
}
