using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Words that name a key (C15's keys step 1, the review's rounds 3 and 4): every one reads the window's key table as it
/// is now, and is named again when a key changes, never an old label; a text the state makes names a key by a
/// placeholder (KeyText), which the app fills and no view ever shows as it is.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(2, "Walks every view twice, as the naming tests do.")]
public sealed class KeyWordsUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View) Open(IPreferences? preferences = null)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var kept = preferences ?? new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        view.UsePreferences(kept);
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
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
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    // Every word a control shows or says: its text, its tooltip, its watermark, and its name, help and accelerator key for
    // assistive technology.
    private static IEnumerable<(Control Control, string Kind, string Words)> Words(TopLevel root)
    {
        foreach (var c in root.GetVisualDescendants().OfType<Control>().Concat(root.GetLogicalDescendants().OfType<Control>()).Distinct())
        {
            if (c is TextBlock { Text: { } text })
            {
                yield return (c, "text", text);
            }

            if (c is TextBox { PlaceholderText: { } placeholder })
            {
                yield return (c, "placeholder", placeholder);
            }

            switch (ToolTip.GetTip(c))
            {
                case string tip:
                    yield return (c, "tooltip", tip);
                    break;
                case TextBlock { Text: { } tip }:
                    yield return (c, "tooltip", tip);
                    break;
            }

            foreach (var (kind, value) in new[] { ("name", AutomationProperties.GetName(c)), ("help", AutomationProperties.GetHelpText(c)), ("accelerator", AutomationProperties.GetAcceleratorKey(c)) })
            {
                if (!string.IsNullOrEmpty(value))
                {
                    yield return (c, kind, value);
                }
            }
        }
    }

    private static IEnumerable<(Control Control, string Kind, string Words)> Shown(Window window, MainView view) =>
        view.OpenMenu is { } menu && TopLevel.GetTopLevel(menu) is { } popup && !ReferenceEquals(popup, window)
            ? Words(window).Concat(Words(popup))
            : Words(window);

    private static string Describe(Control c) => $"{c.GetType().Name}{(c.Name is { } n ? $" {n}" : "")}";

    [AvaloniaFact]
    public async Task No_view_ever_shows_a_placeholder_of_a_key_as_it_is()
    {
        var raw = new SortedSet<string>(StringComparer.Ordinal);
        var looked = 0;
        await EveryView.Walk((window, view, where) =>
        {
            looked++;
            foreach (var (c, kind, words) in Shown(window, view).Where(w => KeyText.Unfilled(w.Words)))
            {
                raw.Add($"{Describe(c)}'s {kind} “{words}” ({where})");
            }

            // And what isn't drawn until asked for, belt and braces on the type: every palette command's words and reason,
            // and every menu entry's key and reason (its tooltip and help), in this view.
            foreach (var item in view.PaletteCommands())
            {
                foreach (var (kind, words) in new[] { ("description", item.Description), ("reason", item.Unavailable), ("keys", item.Shortcut) })
                {
                    if (KeyText.Unfilled(words))
                    {
                        raw.Add($"the palette's {item.Title}'s {kind} “{words}” ({where})");
                    }
                }
            }

            // The menus this view can open: one the app wouldn't open here (the node's in sketch mode, the sketch's outside
            // it) refuses to be made, and is passed over.
            static IReadOnlyList<MenuEntry> Menu(Func<IReadOnlyList<MenuEntry>> make)
            {
                try
                {
                    return make();
                }
                catch (InvalidOperationException)
                {
                    return [];
                }
            }

            var entries = new[] { ViewMenuKind.View, ViewMenuKind.Vertex, ViewMenuKind.Picks, ViewMenuKind.Sketch }.SelectMany(k => Menu(() => view.ViewMenuEntries(k)))
                                                                                                                  .Concat(Menu(view.NodeMenuEntries));
            foreach (var entry in entries)
            {
                foreach (var e in new[] { entry }.Concat(entry.Children ?? []))
                {
                    if (KeyText.Unfilled(e.Unavailable) || KeyText.Unfilled(e.Keys) || KeyText.Unfilled(e.Title))
                    {
                        raw.Add($"the menu's {e.Title} “{e.Unavailable}” ({where})");
                    }
                }
            }
        });
        Assert.True(looked > 20, $"Only {looked} views were walked.");

        // And a node suppressed, selected, which the walk doesn't reach: the palette's reason for its handles names the
        // suppress key (the reviewer's probe found it shown as a placeholder).
        var (window2, view2, _, _) = await Suppressed();
        foreach (var item in view2.PaletteCommands().Where(i => KeyText.Unfilled(i.Unavailable) || KeyText.Unfilled(i.Description)))
        {
            raw.Add($"the palette's {item.Title}'s reason “{item.Unavailable}” (a node suppressed)");
        }

        window2.Close();
        Assert.Empty(raw);
    }

    [AvaloniaFact]
    public async Task With_every_key_that_can_be_changed_taken_away_no_view_names_one_of_them()
    {
        // The strongest check that can be made of free words: every key that can be changed is taken away, so any word
        // still naming one names a key that does nothing. A key is found as words write one: an accelerator key, "(M)",
        // "(Shift+M clears)", "press Q", "M clears", ", or Ctrl+E". A letter alone in a sentence can't be told from a word,
        // so it's found only in those shapes.
        var table = KeyTable.Defaults;
        foreach (var row in SwarfKeys.Rows.Where(r => !KeyTable.Defaults.IsFixed(r) && !r.Quiet))
        {
            table = table.Without(row.Command, row.Context, row.Chord);
        }

        Assert.All(SwarfKeys.Rows.Where(r => !KeyTable.Defaults.IsFixed(r)), r => Assert.DoesNotContain(table.Rows, k => k.Chord == r.Chord && k.Command == r.Command && !table.IsFixed(k)));
        var preferences = new MemoryPreferences();
        table.Write(preferences);
        var old = SwarfKeys.Rows.Where(r => !KeyTable.Defaults.IsFixed(r) && !r.Quiet)
                                .Select(r => Ui.Keys(r.Chord.Text))
                                // A changeable key that is also a fixed key's label elsewhere (Space, Enter in the view) is still a key.
                                .Where(k => !SwarfKeys.Rows.Any(f => KeyTable.Defaults.IsFixed(f) && Ui.Keys(f.Chord.Text) == k))
                                .Distinct().ToList();
        string[] after = [" clears", " hides", " shows", " steps", " to focus", " over the shape"];
        // The operations' own documentation names axes and choices in brackets, "horizontal (X)", never a key.
        var documentation = Core.Operations.Registry.Default.All
            .SelectMany(o => new[] { o.Documentation }.Concat(o.Parameters.Select(p => p.Documentation))).OfType<string>().Where(d => d.Length > 0).ToHashSet(StringComparer.Ordinal);
        var named = new SortedSet<string>(StringComparer.Ordinal);
        var looked = 0;
        await EveryView.Walk((window, view, where) =>
        {
            looked++;
            foreach (var (c, kind, words) in Shown(window, view).Where(w => !documentation.Contains(w.Words)))
            {
                foreach (var key in old)
                {
                    var found = kind == "accelerator"
                        ? words.Split(" or ").Contains(key)
                        : words.Contains($"({key})", StringComparison.Ordinal) || words.Contains($"({key} ", StringComparison.Ordinal) ||
                          words.Contains($"press {key} ", StringComparison.Ordinal) || words.Contains($"press {key}.", StringComparison.Ordinal) ||
                          new[] { ".", ",", ")" }.Any(end => words.Contains($", or {key}{end}", StringComparison.Ordinal)) || words.EndsWith($", or {key}", StringComparison.Ordinal) || after.Any(a => words.Contains($" {key}{a}", StringComparison.Ordinal));
                    if (found)
                    {
                        named.Add($"{Describe(c)}'s {kind} names {key}: “{words}” ({where})");
                    }
                }
            }
        }, preferences);
        Assert.True(looked > 20, $"Only {looked} views were walked.");
        Assert.True(named.Count == 0, "Words still name a key taken away:\n" + string.Join("\n", named));
    }

    // The review's probe K: with nothing else changing, a key changed is named at once, by each of these.
    private static async Task<(Window Window, MainView View, Node Plate, Node Other)> Suppressed()
    {
        var (window, view) = Open();
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var other = Node.Create("part.box", 1, ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10))).WithName("other");
        await view.OpenExampleAsync(Graph.Of(plate, other), "Example");
        view.Store.Dispatch(s => Commands.Suppress(Commands.Select(s, plate.Id), [plate.Id], true));
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        view.ShowKeys();
        await Settle(view);
        return (window, view, plate, other);
    }

    private static string Tip(Control c) => ToolTip.GetTip(c) switch { string t => t, TextBlock { Text: { } t } => t, _ => "" };

    private static Control Named(MainView view, Func<Control, bool> which) => view.GetLogicalDescendants().OfType<Control>().First(which);

    // Gives a key with nothing else changing, as the keys page does.
    private static void Give(MainView view, string command, string key)
    {
        var state = view.Store.State;
        view.KeysPage!.Give(command, KeyChord.Parse(key)!);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(state, view.Store.State);
    }

    [AvaloniaFact]
    public async Task A_key_changed_is_named_at_once_by_the_inspectors_suppressed()
    {
        var (window, view, _, _) = await Suppressed();
        Assert.Contains("(Ctrl+E)", Tip(Named(view, c => c.Name == "Edit.suppressed")), StringComparison.Ordinal);
        Give(view, "node.suppress-toggle", "Ctrl+Shift+U");
        Assert.Contains("(Ctrl+Shift+U)", Tip(Named(view, c => c.Name == "Edit.suppressed")), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_key_changed_is_named_at_once_by_the_graphs_suppressed_tag()
    {
        var (window, view, _, _) = await Suppressed();
        static bool Tag(Control c) => c is StackPanel && c.Name?.StartsWith("Suppressed", StringComparison.Ordinal) == true;
        Assert.Contains("or Ctrl+E.", Tip(Named(view, Tag)), StringComparison.Ordinal);
        Give(view, "node.suppress-toggle", "Ctrl+Shift+U");
        Assert.Contains("or Ctrl+Shift+U.", Tip(Named(view, Tag)), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_key_changed_is_named_at_once_by_the_measure_panels_pin()
    {
        var (window, view, _, other) = await Suppressed();
        view.Store.Dispatch(s => Commands.Select(s, other.Id));
        await Settle(view);
        Assert.Equal("I", AutomationProperties.GetAcceleratorKey(Named(view, c => c.Name == "Measure.pin")));
        Give(view, "measure.pin", "Shift+K");
        Assert.Equal("Shift+K", AutomationProperties.GetAcceleratorKey(Named(view, c => c.Name == "Measure.pin")));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_key_changed_is_named_at_once_by_the_views_own_toggles_and_show_all()
    {
        var (window, view, _, _) = await Suppressed();
        Assert.Equal("5", AutomationProperties.GetAcceleratorKey(Named(view, c => c.Name == "Orthographic")));
        Assert.Contains("(Q focuses)", Tip(Named(view, c => c.Name == "ShowAll")), StringComparison.Ordinal);
        Give(view, "view.orthographic", "Shift+O");
        Give(view, "view.focus", "Shift+Q");
        Assert.Equal("Shift+O", AutomationProperties.GetAcceleratorKey(Named(view, c => c.Name == "Orthographic")));
        Assert.Contains("(Shift+Q focuses)", Tip(Named(view, c => c.Name == "ShowAll")), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_states_words_name_a_key_as_the_makers_keys_are_now()
    {
        var (window, view) = Open();
        var sketch = Core.Sketching.SketchNodes.Create("").WithName("empty");
        await view.OpenExampleAsync(Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        await Settle(view);
        string Hint() => view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text?.StartsWith("Nothing drawn yet. Choose", StringComparison.Ordinal) == true).Select(t => t.Text!).First();
        Assert.Contains("Line (L), Rectangle (R), Circle (C), Arc (A), Point (P)", Hint(), StringComparison.Ordinal);
        Assert.Equal(SketchCommands.EmptyHint, view.Store.State.Sketching!.Said!.Text); // the state's own, placeholders and all
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Give("sketch.line", KeyChord.Parse("K")!);
        view.KeysPage!.Give("sketch.point", KeyChord.Parse("P")!); // its own again
        view.KeysPage!.Give("sketch.arc", KeyChord.Parse("Ctrl+Alt+J")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Line (K), Rectangle (R), Circle (C), Arc (Ctrl+Alt+J), Point (P)", Hint(), StringComparison.Ordinal);

        // The pattern tool and Mirror with nothing selected name Select's key; with none, they name no key.
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.PatternLine));
        await Settle(view);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("with Select (S), Shift adding", StringComparison.Ordinal) == true);
        view.KeysPage!.Give("sketch.select", KeyChord.Parse("Shift+K")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("with Select (Shift+K), Shift adding", StringComparison.Ordinal) == true);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_message_naming_a_key_by_a_placeholder_names_the_makers_key()
    {
        var (window, view) = Open();
        await Settle(view);
        view.ShowMessage($"Point at one and {KeyText.Press("view.focus")}.", error: false);
        await Settle(view);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Point at one and press Q.");
        window.Close();
    }

    [Fact]
    public void A_head_with_no_keys_fills_a_placeholder_with_the_commands_words_or_leaves_a_hint_out()
    {
        Assert.StartsWith("Nothing drawn yet. Choose a tool to draw with: Line, Rectangle, Circle, Arc, Point or another on the bar;",
                          KeyText.Fill(SketchCommands.EmptyHint, null), StringComparison.Ordinal);
        Assert.Equal("point at one and choose Focus on the selected shape to focus", KeyText.Fill($"point at one and {KeyText.Press("view.focus")} to focus", null));
        Assert.Equal("switch it back on (Suppress or switch back on)", KeyText.Fill($"switch it back on ({KeyText.Key("node.suppress-toggle")})", null));
        Assert.Equal("press Q", KeyText.Fill(KeyText.Press("view.focus"), id => id == "view.focus" ? "Q" : null));
        Assert.Equal("choose Focus on the selected shape", KeyText.Fill(KeyText.Press("view.focus"), _ => null)); // a table, and no key
        Assert.False(KeyText.Unfilled(KeyText.Fill(SketchCommands.EmptyHint, null)));
        // Every command a placeholder names has words for a head with no keys, and is a command Swarf has.
        Assert.All(KeyText.Titles.Keys, id => Assert.Contains(id, SwarfKeys.Commands));
    }

    // ----- Round 5 of the review

    [AvaloniaFact]
    public async Task The_measure_panels_note_on_shapes_shown_together_names_the_focus_key_as_it_is_now()
    {
        var (window, view) = Open();
        var registry = view.Store.Registry;
        view.Store.Dispatch(s => Commands.AddNode(s, registry, Core.Operations.Flow.List));
        var list = view.Store.State.Selected!.Value;
        view.Store.Dispatch(s => Commands.AddInto(s, registry, "part.box", list, "items"));
        view.Store.Dispatch(s => Commands.AddInto(s, registry, "part.cylinder", list, "items"));
        view.Store.Dispatch(s => Commands.Select(s, list));
        await Settle(view);
        string Note() => view.GetLogicalDescendants().OfType<Control>().Where(c => c.Name == "Measure.note")
                             .SelectMany(c => c is TextBlock t ? [t] : c.GetLogicalDescendants().OfType<TextBlock>()).Select(t => t.Text).OfType<string>().FirstOrDefault() ?? "";
        Assert.Contains("point at one and press Q to focus on it among the rest", Note(), StringComparison.Ordinal);
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Give("view.focus", KeyChord.Parse("Shift+Q")!);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("point at one and press Shift+Q to focus", Note(), StringComparison.Ordinal);
        Assert.DoesNotContain("{", Note(), StringComparison.Ordinal);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_label_learnt_in_sketch_mode_names_the_bar_again_without_saying_it_again()
    {
        var (window, view) = Open();
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        await view.OpenExampleAsync(Graph.Of(sketch), "Example");
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.PatternLine)); // nothing selected: a refusal, naming Select's key
        await Settle(view);
        Assert.True(view.Store.State.Sketching!.Said!.Problem);
        var heard = new List<string>();
        view.Announcer.Announced += (words, _) => heard.Add(words);
        view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().Focus();
        // A label learnt (the ' key on a German keyboard): the bar's words are named again, nothing said again.
        window.KeyPress(Key.Oem7, RawInputModifiers.None, PhysicalKey.Quote, "ä");
        window.KeyRelease(Key.Oem7, RawInputModifiers.None, PhysicalKey.Quote, "ä");
        await Settle(view);
        view.ShowKeys();
        await Settle(view);
        view.KeysPage!.Give("sketch.select", KeyChord.Parse("Shift+K")!); // and a key changed
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("with Select (Shift+K)", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(heard, w => w.Contains("works on what's selected", StringComparison.Ordinal));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_palettes_and_the_menus_reason_for_a_suppressed_nodes_handles_names_the_key_as_it_is_now()
    {
        // The reviewer's probe: "…switch it back on ({key:node.suppress-toggle})…" in the palette's Not now and the menu.
        var (window, view, _, _) = await Suppressed();
        string Why() => view.PaletteCommands().Single(i => i.Title == "Move in the view").Unavailable ?? "";
        Assert.Contains("switch it back on (Ctrl+E)", Why(), StringComparison.Ordinal);
        Give(view, "node.suppress-toggle", "Ctrl+Shift+U");
        Assert.Contains("switch it back on (Ctrl+Shift+U)", Why(), StringComparison.Ordinal);
        Assert.DoesNotContain(view.ViewMenuEntries(ViewMenuKind.View).Concat(view.NodeMenuEntries()).SelectMany(e => new[] { e }.Concat(e.Children ?? [])),
                              e => KeyText.Unfilled(e.Unavailable));
        window.Close();
    }

    [Fact]
    public void Words_shown_without_being_filled_read_as_the_commands_words_never_a_placeholder()
    {
        Words said = $"Point at one and {KeyText.Press("view.focus")}; switch it back on ({KeyText.Key("node.suppress-toggle")}).";
        Assert.Equal("Point at one and choose Focus on the selected shape; switch it back on (Suppress or switch back on).", said.ToString());
        Assert.Equal("Point at one and choose Focus on the selected shape; switch it back on (Suppress or switch back on).", $"{said}");
        Assert.Equal("Point at one and press Q; switch it back on (Ctrl+E).", said.Fill(id => id == "view.focus" ? "Q" : "Ctrl+E"));
    }
}
