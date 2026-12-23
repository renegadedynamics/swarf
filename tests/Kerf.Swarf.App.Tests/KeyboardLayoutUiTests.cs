using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The physical keys pressed and shown with UK, German and French layouts (C15's keys batch, point 15; the roadmap's keys
/// step 5): a figure or a punctuation key is the key in its place on the keyboard, whatever it types, and is shown by the
/// label the maker's layout gives it once pressed (a figure always by its figure); a letter is the layout's letter,
/// wherever it sits. Each layout is written out as Windows' own gives it (Key, what a plain press types, what one with
/// Shift types, by place), from Microsoft's published layouts KBDUK, KBDGR and KBDFR, so a press here is what a real
/// keyboard of that layout sends Avalonia on Windows. No real keyboard of these layouts has been tried; the browser's and
/// macOS's own mapping of a key to Avalonia's Key isn't covered (a letter and a place are what Swarf reads, and those are
/// the same there).
/// </summary>
public sealed class KeyboardLayoutUiTests
{
    /// <summary>What a key in a place gives on a layout: Avalonia's Key (Windows' virtual key), and what it types alone and
    /// with Shift (null for a dead key, an accent waiting for its letter).</summary>
    private sealed record Place(Key Key, string? Plain, string? Shifted);

    // The places whose key differs from a US keyboard's, on each layout; any other place gives what a US keyboard's does.
    private static readonly Dictionary<string, Dictionary<PhysicalKey, Place>> Layouts = new(StringComparer.Ordinal)
    {
        ["UK"] = new()
        {
            [PhysicalKey.Backquote] = new(Key.Oem8, "`", "¬"),
            [PhysicalKey.Digit2] = new(Key.D2, "2", "\""),
            [PhysicalKey.Digit3] = new(Key.D3, "3", "£"),
            [PhysicalKey.Quote] = new(Key.OemTilde, "'", "@"),
            [PhysicalKey.Backslash] = new(Key.OemQuotes, "#", "~"),
            [PhysicalKey.IntlBackslash] = new(Key.OemPipe, "\\", "|"),
        },
        ["German"] = new()
        {
            [PhysicalKey.Backquote] = new(Key.OemPipe, null, "°"),
            [PhysicalKey.Digit2] = new(Key.D2, "2", "\""),
            [PhysicalKey.Digit3] = new(Key.D3, "3", "§"),
            [PhysicalKey.Digit6] = new(Key.D6, "6", "&"),
            [PhysicalKey.Digit7] = new(Key.D7, "7", "/"),
            [PhysicalKey.Digit8] = new(Key.D8, "8", "("),
            [PhysicalKey.Digit9] = new(Key.D9, "9", ")"),
            [PhysicalKey.Digit0] = new(Key.D0, "0", "="),
            [PhysicalKey.Minus] = new(Key.OemOpenBrackets, "ß", "?"),
            [PhysicalKey.Equal] = new(Key.OemCloseBrackets, null, null),
            [PhysicalKey.BracketLeft] = new(Key.OemSemicolon, "ü", "Ü"),
            [PhysicalKey.BracketRight] = new(Key.OemPlus, "+", "*"),
            [PhysicalKey.Semicolon] = new(Key.OemTilde, "ö", "Ö"),
            [PhysicalKey.Quote] = new(Key.OemQuotes, "ä", "Ä"),
            [PhysicalKey.Backslash] = new(Key.OemQuestion, "#", "'"),
            [PhysicalKey.Comma] = new(Key.OemComma, ",", ";"),
            [PhysicalKey.Period] = new(Key.OemPeriod, ".", ":"),
            [PhysicalKey.Slash] = new(Key.OemMinus, "-", "_"),
            [PhysicalKey.IntlBackslash] = new(Key.OemBackslash, "<", ">"),
            [PhysicalKey.Y] = new(Key.Z, "z", "Z"),
            [PhysicalKey.Z] = new(Key.Y, "y", "Y"),
        },
        ["French"] = new()
        {
            [PhysicalKey.Backquote] = new(Key.OemQuotes, "²", null),
            [PhysicalKey.Digit1] = new(Key.D1, "&", "1"),
            [PhysicalKey.Digit2] = new(Key.D2, "é", "2"),
            [PhysicalKey.Digit3] = new(Key.D3, "\"", "3"),
            [PhysicalKey.Digit4] = new(Key.D4, "'", "4"),
            [PhysicalKey.Digit5] = new(Key.D5, "(", "5"),
            [PhysicalKey.Digit6] = new(Key.D6, "-", "6"),
            [PhysicalKey.Digit7] = new(Key.D7, "è", "7"),
            [PhysicalKey.Digit8] = new(Key.D8, "_", "8"),
            [PhysicalKey.Digit9] = new(Key.D9, "ç", "9"),
            [PhysicalKey.Digit0] = new(Key.D0, "à", "0"),
            [PhysicalKey.Minus] = new(Key.OemOpenBrackets, ")", "°"),
            [PhysicalKey.Equal] = new(Key.OemPlus, "=", "+"),
            [PhysicalKey.BracketLeft] = new(Key.OemCloseBrackets, null, null),
            [PhysicalKey.BracketRight] = new(Key.OemSemicolon, "$", "£"),
            [PhysicalKey.Semicolon] = new(Key.M, "m", "M"),
            [PhysicalKey.Quote] = new(Key.OemTilde, "ù", "%"),
            [PhysicalKey.Backslash] = new(Key.OemPipe, "*", "µ"),
            [PhysicalKey.M] = new(Key.OemComma, ",", "?"),
            [PhysicalKey.Comma] = new(Key.OemPeriod, ";", "."),
            [PhysicalKey.Period] = new(Key.OemQuestion, ":", "/"),
            [PhysicalKey.Slash] = new(Key.Oem8, "!", "§"),
            [PhysicalKey.IntlBackslash] = new(Key.OemBackslash, "<", ">"),
            [PhysicalKey.Q] = new(Key.A, "a", "A"),
            [PhysicalKey.A] = new(Key.Q, "q", "Q"),
            [PhysicalKey.W] = new(Key.Z, "z", "Z"),
            [PhysicalKey.Z] = new(Key.W, "w", "W"),
        },
    };

    private static readonly PhysicalKey[] Physicals = Enum.GetValues<PhysicalKey>();

    // What a place gives on a layout: its own entry, else a US keyboard's.
    private static Place At(string layout, PhysicalKey physical)
    {
        if (Layouts[layout].TryGetValue(physical, out var place))
        {
            return place;
        }

        var key = physical.ToQwertyKey();
        return new Place(key, physical.ToQwertyKeySymbol(false), physical.ToQwertyKeySymbol(true));
    }

    // Where a chord's key is on a layout: a letter where the layout has that letter; a figure or a punctuation key in the
    // place a US keyboard has it, as Swarf reads those by place.
    private static PhysicalKey Where(string layout, Key key) =>
        key is >= Key.A and <= Key.Z
            ? Physicals.First(p => p != PhysicalKey.None && At(layout, p).Key == key)
            : Physicals.First(p => p != PhysicalKey.None && KeyChord.IsFigureOrPunctuation(p) && p.ToQwertyKey() == key);

    // A chord pressed on a layout as its keyboard sends it: the place, the layout's key there, and what it types.
    private static void Press(Window window, string layout, KeyChord chord)
    {
        var physical = Where(layout, chord.Key);
        var place = At(layout, physical);
        var modifiers = (chord.Ctrl ? RawInputModifiers.Control : 0) | (chord.Shift ? RawInputModifiers.Shift : 0) | (chord.Alt ? RawInputModifiers.Alt : 0);
        window.KeyPress(place.Key, modifiers, physical, chord.Ctrl || chord.Alt ? null : chord.Shift ? place.Shifted : place.Plain);
        window.KeyRelease(place.Key, modifiers, physical, null);
    }

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static (Window Window, MainView View) Open(string set = "swarf")
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles()) { Head = KeyHead.Desktop, Platform = KeyPlatform.Windows };
        var kept = new MemoryPreferences();
        kept.Set("welcome-seen", "yes");
        kept.Set(KeyTable.SetPreference, set);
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

    private static void FocusView(MainView view) => view.Model.GetVisualDescendants().OfType<Viewer.Desktop.DesktopViewer>().Single().Focus();

    private static async Task<Node> PlateAndSketch(MainView view)
    {
        var plate = Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        await view.OpenExampleAsync(Graph.Of(plate, sketch), "Example");
        view.Store.Dispatch(s => Commands.Select(s, plate.Id));
        await Settle(view);
        view.Model.Session.Resize(1000, 800, 1);
        view.Model.Session.FitAll(animate: false);
        FocusView(view);
        return sketch;
    }

    // A key whose place matters: a letter, a figure or a punctuation key, with any keys held.
    private static bool Placed(KeyRow row) => !row.Quiet && (row.Chord.Key is >= Key.A and <= Key.Z || KeyChord.IsFigureOrPunctuation(row.Chord.Key));

    public static TheoryData<string, string> LayoutsAndSets => new()
    {
        { "UK", "swarf" }, { "German", "swarf" }, { "French", "swarf" },
        { "UK", "fusion" }, { "German", "onshape" }, { "French", "freecad" },
        { "German", "freecad" }, { "French", "onshape" }, { "UK", "solidworks" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(LayoutsAndSets))]
    public async Task Every_letter_figure_and_punctuation_key_of_the_view_and_sketch_mode_reaches_its_command_on_the_layout(string layout, string set)
    {
        var (window, view) = Open(set);
        var sketch = await PlateAndSketch(view);
        var rows = view.Keys.Rows.Where(r => Placed(r) && r.Context is KeyContext.View or KeyContext.Sketching or KeyContext.Pointer).ToList();
        Assert.NotEmpty(rows);
        var missed = new List<string>();
        foreach (var sketching in new[] { false, true })
        {
            if (sketching)
            {
                view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
                await Settle(view);
            }

            // Sketch mode's own rows there; outside it the view's (sketch mode's rows narrower, looked up first).
            foreach (var row in rows.Where(r => r.Context == (sketching ? KeyContext.Sketching : KeyContext.View)))
            {
                if (sketching && view.Store.State.Sketching is null)
                {
                    view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
                    await Settle(view);
                }
                else if (!sketching && view.Store.State.Sketching is not null)
                {
                    view.Store.Dispatch(SketchCommands.Exit);
                    await Settle(view);
                }

                FocusView(view);
                view.LastKeyCommand = null;
                Press(window, layout, row.Chord);
                await Settle(view);
                if (view.LastKeyCommand != row.Command)
                {
                    missed.Add($"{row.Chord.Text} ({KeyTable.Said(row.Context)}) reached {view.LastKeyCommand ?? "nothing"}, not {row.Command}");
                }

                // Whatever opened is closed, and a tool chosen put back, so the next key starts where this one did.
                if (view.GetVisualDescendants().OfType<Palette>().Single().IsOpen || view.Store.State.Choosing is not null)
                {
                    window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                    await Settle(view);
                }

                if (view.Store.State.Sketching is { Tool: not SketchTool.Select })
                {
                    view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Select));
                    await Settle(view);
                }

                // K brings the keyboard pointer out: put away, so the next key starts where this one did.
                view.Model.Session.HideKeyPointer();
            }
        }

        // The keyboard pointer's own rows (pick by keys), pressed with it out, in sketch mode and out of it.
        foreach (var row in rows.Where(r => r.Context == KeyContext.Pointer))
        {
            foreach (var sketching in new[] { false, true })
            {
                if (sketching != (view.Store.State.Sketching is not null))
                {
                    view.Store.Dispatch(s => sketching ? SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id) : SketchCommands.Exit(s));
                    await Settle(view);
                }

                FocusView(view);
                view.Model.Session.ShowKeyPointer();
                view.LastKeyCommand = null;
                Press(window, layout, row.Chord);
                await Settle(view);
                if (view.LastKeyCommand != row.Command)
                {
                    missed.Add($"{row.Chord.Text} ({KeyTable.Said(row.Context)}{(sketching ? ", in sketch mode" : "")}) reached {view.LastKeyCommand ?? "nothing"}, not {row.Command}");
                }

                view.Model.Session.DropKeyBox();
                view.Model.Session.HideKeyPointer();
            }
        }

        Assert.True(missed.Count == 0, $"On a {layout} keyboard with {set}'s keys: {string.Join("; ", missed)}.");
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("German")]
    [InlineData("French")]
    public async Task Ctrl_z_and_the_others_with_ctrl_are_the_layouts_letters(string layout)
    {
        var (window, view) = Open();
        await PlateAndSketch(view);
        view.Graph.Focus();
        foreach (var (key, command) in new[] { ("Ctrl+Z", "edit.undo"), ("Ctrl+Y", "edit.redo"), ("Ctrl+A", "node.select-all"), ("Ctrl+D", "node.duplicate") })
        {
            view.LastKeyCommand = null;
            Press(window, layout, KeyChord.Parse(key)!);
            await Settle(view);
            Assert.True(command == view.LastKeyCommand, $"{key} on {layout}: {view.LastKeyCommand}");
        }

        window.Close();
    }

    // A punctuation key's label, as the layout prints it (its plain character, a letter upper-case), once it's been pressed;
    // a dead key not yet learnt, and so marked. A figure is always its figure.
    public static TheoryData<string, string, string> Labels => new()
    {
        { "UK", "view.back", "[" }, { "UK", "view.fit-selection", "/" }, { "UK", "view.isolate", "." }, { "UK", "view.look-front", "Shift+1" },
        { "German", "view.back", "Ü" }, { "German", "view.forward", "+" }, { "German", "view.fit-selection", "-" }, { "German", "view.isolate", "." },
        { "German", "view.look-front", "Shift+1" }, { "German", "view.orthographic", "5" },
        { "French", "view.back", "[ (US label)" }, { "French", "view.forward", "$" }, { "French", "view.fit-selection", "!" },
        { "French", "view.isolate", ":" }, { "French", "view.look-front", "Shift+1" }, { "French", "view.orthographic", "5" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Labels))]
    public async Task Each_key_is_shown_by_the_label_its_layout_gives_it_once_pressed_and_a_figure_by_its_figure(string layout, string command, string shown)
    {
        var (window, view) = Open();
        await PlateAndSketch(view);
        // Every figure and punctuation place pressed once, alone, in a box that types (so nothing acts), as a maker typing
        // would: the labels are learnt from what each types.
        var box = view.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.IsEnabled);
        box.Focus();
        foreach (var physical in Physicals.Where(KeyChord.IsFigureOrPunctuation))
        {
            var place = At(layout, physical);
            window.KeyPress(place.Key, RawInputModifiers.None, physical, place.Plain);
            window.KeyRelease(place.Key, RawInputModifiers.None, physical, null);
        }

        await Settle(view);
        Assert.Equal(shown, view.PaletteCommands().Single(i => i.CommandId == command).Shortcut);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("German")]
    [InlineData("French")]
    [InlineData("UK")]
    public async Task A_size_typed_and_a_polygons_sides_stepped_by_the_keys_the_layout_types_them_with(string layout)
    {
        var (window, view) = Open();
        var sketch = await PlateAndSketch(view);
        view.Store.Dispatch(s => SketchCommands.Enter(Commands.Select(s, sketch.Id), sketch.Id));
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Line));
        view.Store.Dispatch(s => SketchCommands.Click(s, new Kerf.Geometry.Point2D(0, 0), 1, true, false));
        await Settle(view);
        FocusView(view);

        // The figure 2 as the layout types it (with Shift on a French keyboard): a size begins, never a view's key.
        var two = Physicals.First(p => p == PhysicalKey.Digit2);
        var place = At(layout, two);
        var shift = place.Shifted == "2";
        window.KeyPress(place.Key, shift ? RawInputModifiers.Shift : RawInputModifiers.None, two, "2");
        await Settle(view);
        Assert.Equal("2", view.Store.State.Sketching!.Size?.Text);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle(view);

        // + and − as the layout types them step a polygon's sides.
        view.Store.Dispatch(s => SketchCommands.Tool(s, SketchTool.Polygon));
        await Settle(view);
        FocusView(view);
        var sides = view.Store.State.Sketching!.Sides;
        var plus = Physicals.First(p => p != PhysicalKey.None && (At(layout, p).Plain == "+" || At(layout, p).Shifted == "+"));
        var minus = Physicals.First(p => p != PhysicalKey.None && KeyChord.IsFigureOrPunctuation(p) && At(layout, p).Plain == "-");
        window.KeyPress(At(layout, plus).Key, At(layout, plus).Plain == "+" ? RawInputModifiers.None : RawInputModifiers.Shift, plus, "+");
        await Settle(view);
        Assert.Equal(sides + 1, view.Store.State.Sketching!.Sides);
        window.KeyPress(At(layout, minus).Key, RawInputModifiers.None, minus, "-");
        window.KeyPress(At(layout, minus).Key, RawInputModifiers.None, minus, "-");
        await Settle(view);
        Assert.Equal(sides - 1, view.Store.State.Sketching!.Sides);
        window.Close();
    }
}
