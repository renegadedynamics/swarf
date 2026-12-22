using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Modeling;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Files for tests: what "opening" gives, and what was "saved".</summary>
internal sealed class FakeFiles : IDocumentFiles
{
    public (string Name, byte[] Data)? ToOpen { get; set; }
    public byte[]? Saved { get; private set; }
    public byte[]? Exported { get; private set; }

    public Task<(string Name, byte[] Data)?> OpenAsync() => Task.FromResult(ToOpen);

    public Task<string?> SaveAsync(byte[] data, string suggestedName, bool ask)
    {
        Saved = data;
        return Task.FromResult<string?>("saved.swarf");
    }

    public Task<string?> ExportAsync(byte[] data, string suggestedName, string typeName, string extension)
    {
        Exported = data;
        return Task.FromResult<string?>(suggestedName);
    }

    public void Forget()
    {
    }

    public Task<(string Name, byte[] Data)?> OpenPathAsync(string path) => Task.FromResult(ToOpen);

    public string? CurrentPath { get; set; }

    /// <summary>What "Import…" gives: a file's name, its path if on a disk, and its content.</summary>
    public (string Name, string? Path, byte[] Data)? ToImport { get; set; }

    public Task<(string Name, string? Path, byte[] Data)?> ChooseImportAsync() => Task.FromResult(ToImport);
}

/// <summary>The app through its controls, on Avalonia's headless platform (no window on screen, C4).</summary>
public sealed class UiTests
{
    private readonly FakeFiles _files = new();

    private (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(OnUi.Post()), _files);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    /// <summary>Runs the UI thread's work until the graph is evaluated and the view shows it.</summary>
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
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Type(Window window, TextBox box, string text)
    {
        box.Focus();
        box.Text = text;
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
    }

    private static async Task OpenBracket(MainView view)
    {
        await view.OpenExampleAsync();
        await Settle(view);
    }

    [AvaloniaFact]
    public async Task The_palette_adds_a_node_and_the_inspector_edits_it_undoably()
    {
        var (window, view) = Open();
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
        var search = Find<TextBox>(view, "PaletteSearch");
        Assert.True(search.IsFocused);
        search.Text = "box";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await Settle(view);

        var node = Assert.Single(view.Store.State.Graph.Nodes);
        Assert.Equal("part.box", node.Operation);
        Assert.Equal(1000, Assert.IsType<PartValue>(view.Store.State.ResultOf(node.Id)).Part.Volume, 6);

        Type(window, Find<TextBox>(view, "Edit.length"), "35");
        await Settle(view);
        Assert.Equal(new NumberValue(35, Dimension.Length), ((Core.Graphs.Literal)view.Store.State.Graph.Nodes[0].Arguments["length"]).Value);
        Assert.Equal(3500, Assert.IsType<PartValue>(view.Store.State.ResultOf(node.Id)).Part.Volume, 6);

        Click(Find<Button>(view, "Undo"));
        await Settle(view);
        Assert.Equal(new NumberValue(10, Dimension.Length), ((Core.Graphs.Literal)view.Store.State.Graph.Nodes[0].Arguments["length"]).Value);
    }

    [AvaloniaFact]
    public async Task A_choice_shows_its_names_and_stores_its_key()
    {
        // The inspector reads names; the graph, and so the file, keeps keys (D15 of docs/format-4.md).
        var (_, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.split"));
        await Settle(view);

        var keep = Find<ComboBox>(view, "Edit.keep");
        Assert.Equal(["Top", "Bottom", "Both"], keep.Items.Select(i => i!.ToString()));
        Assert.Equal("Top", keep.SelectedItem!.ToString());

        keep.SelectedIndex = 2;
        await Settle(view);
        Assert.Equal(new ChoiceValue("both"), ((Core.Graphs.Literal)view.Store.State.Graph.Nodes[^1].Arguments["keep"]).Value);
        Assert.Contains("\"choice\": \"both\"", GraphFile.Write(view.Store.State.Graph));
    }

    [AvaloniaFact]
    public async Task A_selector_chosen_in_the_inspector_works_and_its_file_opens()
    {
        // "A selector" once built the selectors' old, version-1 form: an error on the node, saved, and then refused on
        // opening (review of #149). It must be today's form, with its steps and what it selects now remembered.
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.fillet"));
        var fillet = view.Store.State.Graph.Nodes[^1].Id;
        view.Store.Dispatch(s => Commands.SetArgument(s, fillet, "edges", null));
        await Settle(view);

        var source = Find<ComboBox>(view, "Source.edges");
        source.SelectedItem = source.Items.First(i => i!.ToString() == "A selector");
        await Settle(view);

        // The one form a selector has (D4): the argument, of the solid above, with no rule chosen for the maker (D7);
        // then the first rule it offers, chosen, and what it selects now remembered.
        Assert.Null(Sel.In(view.Store.State.Graph[fillet]).Steps);
        Click(Find<Button>(view, "Suggestion.edges.1"));
        await Settle(view);
        var edges = Sel.In(view.Store.State.Graph[fillet]);
        Assert.Equal(new Core.Graphs.NodeReference(view.Store.State.Graph.Nodes[0].Id), edges.Of);
        Assert.NotNull(edges.Steps);
        Assert.NotNull(edges.Expect);
        Assert.IsType<PartValue>(view.Store.State.ResultOf(fillet));
        var json = GraphFile.Write(view.Store.State.Graph);
        Assert.Equal(json, GraphFile.Write(GraphFile.Read(json)));
    }

    [AvaloniaFact]
    public void The_welcome_shows_on_the_first_run_and_not_once_closed()
    {
        var preferences = new MemoryPreferences();
        var (_, view) = Open();
        view.UsePreferences(preferences);
        var welcome = Find<Border>(view, "Welcome");
        Assert.True(welcome.IsVisible);

        Click(Find<Button>(view, "WelcomeClose"));
        Assert.False(welcome.IsVisible);
        Assert.Equal("yes", preferences.Get("welcome-seen"));

        // The next start, with the same preferences: no welcome, until the palette's Welcome asks for it.
        var (_, again) = Open();
        again.UsePreferences(preferences);
        Assert.False(Find<Border>(again, "Welcome").IsVisible);
    }

    [AvaloniaFact]
    public async Task F1_and_the_help_button_open_the_selected_operations_page_in_the_guide()
    {
        var (window, view) = Open();
        var asked = 0;
        view.GuideAddress = () =>
        {
            asked++;
            return Task.FromResult(new Uri("http://localhost:1234/swarf/"));
        };
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.fillet"));
        await Settle(view);
        const string page = "http://localhost:1234/swarf/reference/operations/features/op-fillet/";

        // Headless there's no browser to open it in, so Swarf says where it is: the page the guide has for Fillet.
        window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        await Settle(view);
        Assert.Equal(1, asked);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains(page, StringComparison.Ordinal) == true);

        Click(Find<Button>(view, "OperationHelp"));
        await Settle(view);
        Assert.Equal(2, asked);
    }

    [AvaloniaTheory]
    [InlineData("F1")]
    [InlineData("WelcomeGuide")]
    public async Task F1_with_nothing_selected_and_read_the_guide_open_the_window_page_not_the_landing_page(string how)
    {
        // The site's front page is the website's landing page, for someone who hasn't got Swarf yet (owner, 4 December
        // 2026): from inside Swarf the guide starts at the window.
        var (window, view) = Open();
        view.GuideAddress = () => Task.FromResult(new Uri("http://localhost:1234/swarf/"));
        if (how == "F1")
        {
            window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        }
        else
        {
            view.ShowWelcome();
            Click(Find<Button>(view, how));
        }

        await Settle(view);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(),
            t => t.Text?.Contains("http://localhost:1234/swarf/start/the-window/", StringComparison.Ordinal) == true);
    }

    [AvaloniaFact]
    public void The_palette_says_what_the_highlighted_operation_does()
    {
        // Help in the app (docs/user-guide.md): the operation's own documentation under the list, before adding it.
        var (window, view) = Open();
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
        var search = Find<TextBox>(view, "PaletteSearch");
        search.Text = "fillet";
        Dispatcher.UIThread.RunJobs();
        var description = Find<TextBlock>(view, "PaletteDescription");
        Assert.Equal(view.Store.Registry.Find("op.fillet")!.Documentation, description.Text);
        Assert.True(description.IsEffectivelyVisible);

        using (var frame = window.CaptureRenderedFrame()!)
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, "palette-description.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }

        // A command has no description: the box goes, rather than showing the last one.
        search.Text = "undo";
        Dispatcher.UIThread.RunJobs();
        Assert.False(description.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task The_inspector_shows_what_each_parameter_means_under_it()
    {
        var (_, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.shell"));
        await Settle(view);
        using (var frame = ((Window)TopLevel.GetTopLevel(view)!).CaptureRenderedFrame()!)
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, "inspector-parameter-help.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }

        var shell = view.Store.Registry.Find("op.shell")!;
        var help = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("ParameterHelp")).Select(t => t.Text).ToList();
        // One under More options is shown once that is opened.
        foreach (var p in shell.Parameters.Where(p => p.Documentation.Length > 0 && p.OnlyWhen is null && !p.Tucked))
        {
            Assert.Contains(p.Documentation, help);
        }
    }

    [AvaloniaFact]
    public async Task A_number_box_takes_an_expression_and_shows_what_it_comes_to()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "value.number"));
        view.Store.Dispatch(s => Commands.Rename(s, s.Selected!.Value, "wall"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        await Settle(view);
        var box = view.Store.State.Selected!.Value;

        Type(window, Find<TextBox>(view, "Edit.length"), "wall * 3 + 2");
        await Settle(view);
        Assert.Equal("= 32 mm", Find<TextBlock>(view, "Comes.length").Text); // wall is 10 mm; the bare 2 is given the document's unit, mm
        Assert.Equal("wall × 3 + 2 mm", Find<TextBox>(view, "Edit.length").Text);
        Assert.StartsWith("Box: (wall × 3 + 2 mm) × 10 mm × 10 mm", Kerf.Swarf.State.NodeText.Describe(view.Store.State.Graph, view.Store.Registry, view.Store.State.Graph[box]));

        // A mistake is said under the box, and nothing changes.
        var before = view.Store.State.Graph;
        Type(window, Find<TextBox>(view, "Edit.length"), "wall * (3");
        await Settle(view);
        Assert.Same(before, view.Store.State.Graph);
        Assert.Contains("closing bracket", Find<TextBlock>(view, "Problem.length").Text);
    }

    [AvaloniaFact]
    public async Task An_ifs_condition_is_typed_as_an_expression_and_a_setting_keeps_its_tick_box()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "value.number"));
        view.Store.Dispatch(s => Commands.Rename(s, s.Selected!.Value, "wall"));
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "flow.if"));
        await Settle(view);
        var branch = view.Store.State.Selected!.Value;
        Assert.Equal("yes", Find<TextBox>(view, "Edit.condition").Text);

        Type(window, Find<TextBox>(view, "Edit.condition"), "wall > 5 and wall < 20");
        await Settle(view);
        Assert.Equal("= true", Find<TextBlock>(view, "Comes.condition").Text); // wall is 10 mm
        Assert.Equal("wall > 5 mm and wall < 20 mm", Expressions.Write(view.Store.State.Graph, branch, view.Store.State.Graph[branch].Arguments["condition"]));

        // A setting (a pattern's Turn with the path) stays a tick box.
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.pattern-path"));
        await Settle(view);
        Assert.IsType<CheckBox>(view.GetVisualDescendants().OfType<Control>().First(c => c.Name == "Edit.turn"));
    }

    [AvaloniaFact]
    public async Task A_lofts_ends_show_what_they_need_and_an_emptied_weight_is_given_no_more()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "op.loft"));
        await Settle(view);
        var loft = view.Store.State.Selected!.Value;
        bool Shown(string input) => view.GetVisualDescendants().OfType<Control>().Any(c => c.Name is { } name && (name == $"Edit.{input}" || name == $"Source.{input}") && c.IsEffectivelyVisible);
        async Task Choose(string input, string choice)
        {
            view.Store.Dispatch(s => Commands.SetArgument(s, loft, input, new Core.Graphs.Literal(new ChoiceValue(choice))));
            await Settle(view);
        }

        Assert.True(Shown("start") && Shown("end"));
        Assert.False(Shown("start-weight") || Shown("start-direction"));
        await Choose("start", "along");
        Assert.True(Shown("start-weight") && Shown("start-direction"));
        Assert.False(Shown("end-weight"));

        // The weight starts empty, is typed, and emptied is not given again, never nought.
        Assert.Equal("", Find<TextBox>(view, "Edit.start-weight").Text ?? "");
        Type(window, Find<TextBox>(view, "Edit.start-weight"), "0.5");
        await Settle(view);
        Assert.True(view.Store.State.Graph[loft].Arguments.ContainsKey("start-weight"));
        Type(window, Find<TextBox>(view, "Edit.start-weight"), "");
        await Settle(view);
        Assert.False(view.Store.State.Graph[loft].Arguments.ContainsKey("start-weight"));

        await Choose("between", "straight");
        Assert.False(Shown("start") || Shown("end") || Shown("start-weight"));
    }

    [AvaloniaFact]
    public async Task Text_that_isnt_a_number_changes_nothing_and_says_why()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        await Settle(view);
        var before = view.Store.State.Graph;
        var box = Find<TextBox>(view, "Edit.width");
        Type(window, box, "ten");
        Assert.Same(before, view.Store.State.Graph);
        // Not a number, nor a name it can see: said, and nothing changed (docs/expressions.md).
        Assert.Contains(((Visual)box.Parent!).GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("no node called ten") == true);
    }

    [AvaloniaFact]
    public async Task Selecting_a_node_lights_up_what_it_uses_and_what_uses_it()
    {
        var (_, view) = Open();
        await OpenBracket(view);
        var nodes = view.Store.State.Graph.Nodes;
        view.Store.Dispatch(s => Commands.Select(s, nodes[3].Id)); // the join of the filleted plate and the boss
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Tokens.Uses, Find<Border>(view, "Mark2").Tag);
        Assert.Equal(Tokens.Uses, Find<Border>(view, "Mark3").Tag);
        Assert.Equal(Tokens.UsedBy, Find<Border>(view, "Mark6").Tag);
        Assert.Null(Find<Border>(view, "Mark1").Tag);
    }

    [AvaloniaFact]
    public async Task A_failing_node_shows_its_error_in_the_output_column_and_the_inspector()
    {
        var (window, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        view.Store.Dispatch(s => Sel.Ruled(Commands.AddNode(s, view.Store.Registry, "op.fillet"))); // its top edges chosen (D7 chooses none)
        await Settle(view);
        Type(window, Find<TextBox>(view, "Edit.radius"), "50");
        await Settle(view);

        var error = Assert.IsType<ErrorValue>(view.Store.State.ResultOf(view.Store.State.Graph.Nodes[1].Id));
        var node = Find<Border>(view, "Node2");
        Assert.Contains(node.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == error.Message);
        Assert.Equal(error.Message, Find<TextBlock>(view, "Result.error").Text);
        Assert.Contains("Node 2 failed; showing node 1, the shape it was given", Find<TextBlock>(view, "ViewStatus").Text);

        // Under the message (D17): what to try, the edges, and Kerf's own words, marked as Kerf's, never in its place.
        Assert.StartsWith("A fillet of radius 50 mm is too large", error.Message, StringComparison.Ordinal);
        Assert.Equal($"Try: {error.Try}", Find<TextBlock>(view, "Result.error.try").Text);
        Assert.Equal("Where Kerf says it failed:", Find<TextBlock>(view, "Result.error.where").Text);
        Assert.StartsWith("edge ", Find<TextBlock>(view, "Result.error.place.0").Text, StringComparison.Ordinal);
        Assert.Equal(error.Detail, Find<TextBlock>(view, "Result.error.detail").Text);
        Assert.Contains(Find<Button>(view, "Result.error.kerf").GetVisualDescendants().OfType<TextBlock>(),
                        t => t.Text == "Kerf (numbering the edges among those given)");
        Assert.DoesNotContain(error.Detail!, error.Message, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Saving_writes_the_file_and_clears_the_unsaved_mark()
    {
        var (_, view) = Open();
        await OpenBracket(view);
        Assert.StartsWith("•", Find<TextBlock>(view, "Title").Text);
        await view.SaveAsync(ask: false);
        Assert.Equal("saved.swarf", Find<TextBlock>(view, "Title").Text);
        var saved = GraphFile.Read(_files.Saved!);
        Assert.Equal(view.Store.State.Graph.Nodes.Select(r => r.Id), saved.Nodes.Select(r => r.Id));
    }

    [AvaloniaFact]
    public async Task Opening_a_file_shows_its_graph_and_a_bad_file_says_why()
    {
        var (_, view) = Open();
        _files.ToOpen = ("bracket.swarf", Encoding.UTF8.GetBytes(GraphFile.Write(Examples.Bracket())));
        await view.OpenAsync();
        await Settle(view);
        Assert.Equal(10, view.Store.State.Graph.Nodes.Count);
        Assert.Equal("bracket.swarf", Find<TextBlock>(view, "Title").Text);

        _files.ToOpen = ("broken.swarf", Encoding.UTF8.GetBytes("{ not json"));
        await view.OpenAsync();
        Assert.Contains("isn't valid JSON", Find<TextBlock>(view, "BannerText").Text);
        Assert.Equal(10, view.Store.State.Graph.Nodes.Count); // the open graph is untouched
    }

    [AvaloniaFact]
    public async Task Unsaved_changes_are_kept_unless_the_user_discards_them()
    {
        var (_, view) = Open();
        await OpenBracket(view);
        var asking = view.NewAsync();
        var banner = Find<Border>(view, "Banner");
        Assert.True(banner.IsVisible);
        Click(banner.GetVisualDescendants().OfType<Button>().Single(b => (string?)b.Content == "Cancel"));
        await asking;
        Assert.Equal(10, view.Store.State.Graph.Nodes.Count);

        asking = view.NewAsync();
        Click(banner.GetVisualDescendants().OfType<Button>().Single(b => (string?)b.Content == "Discard"));
        await asking;
        Assert.Empty(view.Store.State.Graph.Nodes);
    }

    [AvaloniaFact]
    public async Task A_file_opens_with_nothing_selected_and_Esc_ends_by_clearing_the_selection()
    {
        // The owner's ruling of 7 December 2026 (C15): opening selects nothing, the view showing the last node as before;
        // Esc's order ends: the picks, several selected, focus, then the one node selected. Each by a key pressed in the view.
        var (window, view) = Open();
        await OpenBracket(view);
        Assert.Null(view.Store.State.Selected);
        Assert.Equal(view.Store.State.Graph.Nodes[^1].Id, Shown.For(view.Store.State)!.Node);

        var nodes = view.Store.State.Graph.Nodes;
        view.Store.Dispatch(s => Selecting.Nodes(s, [nodes[0].Id, nodes[1].Id]));
        await Settle(view);
        Assert.True(view.Store.State.Selection.Several);
        view.Model.Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(view);
        Assert.False(view.Store.State.Selection.Several); // several let go to one first
        Assert.NotNull(view.Store.State.Selected);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(view);
        Assert.Null(view.Store.State.Selected); // then the one

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); // nothing left: nothing happens
        await Settle(view);
        Assert.Null(view.Store.State.Selected);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Exporting_writes_the_result_as_STEP_and_a_sketch_selected_as_STL_is_refused_and_with_nothing_selected_the_model_said()
    {
        var (window, view) = Open();
        await OpenBracket(view);
        Assert.Null(view.Store.State.Selected); // a file opens with nothing selected (the owner's ruling of 7 December 2026)
        await view.ExportShapeAsync(Core.Export.ShapeFormat.Step);
        Assert.StartsWith("ISO-10303-21;", Encoding.ASCII.GetString(_files.Exported!, 0, 13));
        Assert.StartsWith("Exported node 10's result as Model.step: ", Find<TextBlock>(view, "BannerText").Text);

        // A sketch begun after it, selected: an STL can't take a sketch, so it is refused, naming it and saying how to export
        // the model, never another node written in its place (the owner's ruling of 6 December 2026, C27).
        view.Store.Dispatch(s => Commands.AddStarter(s, view.Store.Registry, "Circle"));
        await Settle(view);
        await view.ExportShapeAsync(Core.Export.ShapeFormat.Stl);
        Assert.Equal("The selected node, node 11 (circle1), is a sketch; STL mesh needs a solid. Clear the selection (Esc) to export the model, or select a part. (swarf.export-not-a-solid)",
                     Find<TextBlock>(view, "BannerText").Text);

        // Esc, pressed in the view as a maker would, clears the selection, as the refusal says (its last step, C15).
        view.Model.Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(view);
        Assert.Null(view.Store.State.Selected);

        // With nothing selected: the model, the bracket the view ghosts behind the sketch, and which node, said (C17).
        await view.ExportShapeAsync(Core.Export.ShapeFormat.Stl);
        var banner = Find<TextBlock>(view, "BannerText").Text;
        Assert.StartsWith("Exported node 10's result as Model.stl: ", banner);
        Assert.Contains("Took node 10 (bracket), the model's end, as the view shows it: node 11 (circle1), after it, gives no part, so isn't part of the model. (swarf.model-end-taken)", banner);
    }

    [AvaloniaFact]
    public async Task The_inspector_counts_a_results_separate_solids()
    {
        var (_, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "part.box"));
        await Settle(view);
        Assert.Equal("1", Find<TextBlock>(view, "Property.Solids").Text);

        // A line of three boxes spaced wider than they are: three pieces that don't touch.
        view.Store.Dispatch(s => Commands.AddNode(s, registry, "op.pattern-line"));
        view.Store.Dispatch(s =>
        {
            var pattern = s.Graph.Nodes[1].WithArgument("spacing", new Core.Graphs.Literal(new Core.Values.NumberValue(100, Core.Values.Dimension.Length)));
            return Commands.Edit(s, s.Graph.Replace(pattern));
        });
        await Settle(view);
        Assert.Equal("3, separate pieces that don't touch", Find<TextBlock>(view, "Property.Solids").Text);
    }

    [AvaloniaFact]
    public async Task Exporting_with_a_solid_node_selected_writes_that_node()
    {
        var (_, view) = Open();
        await OpenBracket(view);
        var s = view.Store.State;
        var part = s.Graph.Nodes.Take(s.Graph.Nodes.Count - 1).First(r => s.Results.GetValueOrDefault(r.Id) is Core.Values.PartValue);
        view.Store.Dispatch(st => Commands.Select(st, part.Id));
        await Settle(view);

        await view.ExportShapeAsync(Core.Export.ShapeFormat.Stl);
        Assert.Equal($"Exported {Tree.Label(s.Graph, part.Id)}'s result as Model.stl: 12 triangles, 684 bytes, to 0.01 mm. {Exports.NotChecked}", Find<TextBlock>(view, "BannerText").Text);
        Assert.NotEqual(s.Graph.Nodes[^1].Id, part.Id);
    }

    [AvaloniaFact]
    public async Task A_graph_opens_with_its_nodes_expanded_as_they_were_left()
    {
        // Folding (C8) isn't in the file, but the preferences remember it: the hole plate's loop expanded, then opened
        // again, here and on the next start.
        var preferences = new MemoryPreferences();
        var (_, view) = Open();
        view.UsePreferences(preferences);
        var data = Encoding.UTF8.GetBytes(GraphFile.Write(Examples.HolePlate()));
        _files.ToOpen = ("plate.swarf", data);
        await view.OpenAsync();
        await Settle(view);
        var loop = view.Store.State.Graph.Nodes[^1].Id;
        Assert.DoesNotContain(loop, view.Store.State.Expanded); // collapsed the first time

        view.Store.Dispatch(s => Commands.Toggle(s, loop));
        await Settle(view);
        Assert.Contains(loop.Value, preferences.Get(Folding.Key), StringComparison.Ordinal);

        var (_, again) = Open();
        again.UsePreferences(preferences);
        await again.OpenAsync();
        await Settle(again);
        Assert.Contains(loop, again.Store.State.Expanded);

        again.Store.Dispatch(s => Commands.Toggle(s, loop)); // collapsed again: forgotten
        await Settle(again);
        Assert.DoesNotContain(loop.Value, preferences.Get(Folding.Key) ?? "", StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task A_file_given_by_its_path_opens_and_a_missing_one_says_so()
    {
        // As a double-click on a .swarf file does: the desktop passes its path on the command line.
        var (_, view) = Open();
        _files.ToOpen = ("bracket.swarf", Encoding.UTF8.GetBytes(GraphFile.Write(Examples.Bracket())));
        await view.OpenPathAsync(@"C:\models\bracket.swarf");
        await Settle(view);
        Assert.Equal("bracket.swarf", view.Store.State.FileName);
        Assert.Equal(10, view.Store.State.Graph.Nodes.Count);

        _files.ToOpen = null;
        await view.OpenPathAsync(@"C:\models\gone.swarf");
        Assert.Contains("no file at", Find<TextBlock>(view, "BannerText").Text);
    }

    [AvaloniaFact]
    public async Task A_file_opened_from_Finder_while_a_graph_has_unsaved_changes_asks_first()
    {
        // On a Mac a double-click sends the running Swarf the file (SwarfApp.OpenWhatTheSystemOpens).
        var (_, view) = Open();
        await OpenBracket(view);
        Assert.True(view.Store.State.Dirty);
        _files.ToOpen = ("other.swarf", Encoding.UTF8.GetBytes(GraphFile.Write(Examples.Bracket())));
        var banner = Find<Border>(view, "Banner");

        var opening = view.OpenFromSystemAsync("/Users/maker/other.swarf");
        Assert.True(banner.IsVisible);
        Assert.Contains(banner.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Discard them and open other.swarf?") == true);
        Click(banner.GetVisualDescendants().OfType<Button>().Single(b => (string?)b.Content == "Cancel"));
        await opening;
        Assert.NotEqual("other.swarf", view.Store.State.FileName);

        opening = view.OpenFromSystemAsync("/Users/maker/other.swarf");
        Click(banner.GetVisualDescendants().OfType<Button>().Single(b => (string?)b.Content == "Discard"));
        await opening;
        await Settle(view);
        Assert.Equal("other.swarf", view.Store.State.FileName);
    }

    [AvaloniaFact]
    public async Task A_file_changed_on_disk_is_offered_for_reloading_with_its_marks()
    {
        // As when the swarf command line adds a node to the file open in Swarf (C21).
        var folder = Directory.CreateTempSubdirectory("swarf-reload-").FullName;
        try
        {
            var path = Path.Combine(folder, "bracket.swarf");
            var text = GraphFile.Write(Examples.Bracket());
            await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
            var (_, view) = Open();
            _files.ToOpen = ("bracket.swarf", Encoding.UTF8.GetBytes(text));
            _files.CurrentPath = path;
            await view.OpenAsync();
            await Settle(view);

            await view.CheckDiskAsync(); // unchanged: nothing to say
            Assert.False(Find<Border>(view, "Banner").IsVisible);

            var added = Core.Graphs.Node.Create("part.sphere", 1) with { ByAssistant = true };
            await File.WriteAllTextAsync(path, GraphFile.Write(Examples.Bracket().Append(added)), TestContext.Current.CancellationToken);
            await view.CheckDiskAsync();
            Assert.Contains("has changed on disk", Find<TextBlock>(view, "BannerText").Text);
            Click(Find<Button>(view, "Reload"));
            await Settle(view);
            Assert.Equal(11, view.Store.State.Graph.Nodes.Count);
            Assert.True(view.Store.State.Graph.Nodes[^1].ByAssistant); // the assistant's node stays marked
            Assert.False(view.Store.State.Dirty); // it is what's on disk

            view.Store.Dispatch(Commands.Undo); // reloading is one undo step
            Assert.Equal(10, view.Store.State.Graph.Nodes.Count);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task An_assistants_node_is_marked_until_the_maker_accepts_it()
    {
        var (_, view) = Open();
        view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "part.box"));
        // As the assistant tools do: the nodes a command changed are marked as the assistant's (C21).
        view.Store.Dispatch(s => s with { Graph = Marks.Set(s.Graph, [s.Graph.Nodes[0].Id], byAssistant: true) });
        await Settle(view);
        Assert.NotNull(Find<Control>(view, "Assistant1"));

        Click(Find<Button>(view, "Accept"));
        await Settle(view);
        Assert.False(view.Store.State.Graph.Nodes[0].ByAssistant);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<Control>(), c => c.Name == "Assistant1");
    }

    [AvaloniaFact]
    public void The_window_has_Swarfs_icon()
    {
        var icon = SwarfApp.Icon();
        Assert.NotNull(icon);
        var window = SwarfApp.MainWindow();
        Assert.NotNull(window.Icon);
    }

    [AvaloniaFact]
    public async Task Exporting_writes_CSharp_named_after_the_file()
    {
        var (_, view) = Open();
        await OpenBracket(view);
        await view.SaveAsync(ask: false);
        await view.ExportAsync();
        var code = Encoding.UTF8.GetString(_files.Exported!);
        Assert.Contains("public static class Saved", code);
        Assert.Contains("Part bracket = ", code);
    }

    /// <summary>Screenshots of the app in both themes, for looking at (they land in the test output's screenshots
    /// folder). The view stays empty here: the headless platform has no OpenGL; tools/browser-screenshots.mjs shows it.</summary>
    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Screenshots(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var (window, view) = Open();
            await OpenBracket(view);
            view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[6].Id)); // the fillet of the boss's top
            await Settle(view);
            using var frame = window.CaptureRenderedFrame()!;
            var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, $"app-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            Assert.Equal(1440, frame.PixelSize.Width);

            // A selector node after it, in the inspector.
            view.Store.Dispatch(s => Commands.AddNode(s, view.Store.Registry, "select.edges"));
            await Settle(view);
            Assert.Equal("No edges chosen yet: pick them in the view, or choose a rule here.", Find<TextBlock>(view, "Count.steps").Text); // none chosen for the maker (D7)
            using var selector = window.CaptureRenderedFrame()!;
            selector.Save(Path.Combine(folder, $"app-{theme}-selector.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }
}
