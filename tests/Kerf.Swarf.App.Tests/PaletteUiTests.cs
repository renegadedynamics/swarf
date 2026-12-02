using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.State;
using Kerf.Swarf.Theme;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The palette's rows as a maker sees them: why an item was found, its shortcut, what Swarf hasn't got, what
/// was used recently, and no stray letter from the key that opened it.</summary>
public sealed class PaletteUiTests
{
    private static (Window Window, MainView View) Open(IPreferences? preferences = null)
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        if (preferences is not null)
        {
            view.UsePreferences(preferences);
        }

        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static TextBox Search(Window window, MainView view, string text)
    {
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
        var search = Find<TextBox>(view, "PaletteSearch");
        search.Text = text;
        search.CaretIndex = text.Length;
        search.ClearSelection();
        Dispatcher.UIThread.RunJobs();
        return search;
    }

    /// <summary>The rows listed, each as its texts: title, category, hint and shortcut.</summary>
    private static List<string[]> Rows(MainView view) =>
    [
        .. ((Visual)Find<TextBlock>(view, "PaletteNote").GetVisualParent()!).GetVisualDescendants().OfType<Grid>()
            .Where(g => g.ColumnDefinitions.Count == 3 && g.GetVisualDescendants().OfType<TextBlock>().Any())
            .Select(g => g.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToArray()),
    ];

    [AvaloniaFact]
    public void A_row_found_by_a_synonym_says_which()
    {
        var (window, view) = Open();
        Search(window, view, "bevel");
        var row = Rows(view)[0];
        Assert.Equal(["Chamfer", "Features", "matches ‘bevel’"], row);
        Assert.Equal("matches ‘bevel’", Find<TextBlock>(view, "PaletteHint").Text);

        // Found by its title, a row has no hint.
        Search(window, view, "chamfer");
        Assert.Equal(["Chamfer", "Features"], Rows(view)[0]);
    }

    [AvaloniaTheory]
    [InlineData("undo", "Undo", "Ctrl+Z")]
    [InlineData("redo", "Redo", "Ctrl+Y or Ctrl+Shift+Z")]
    [InlineData("delete the node", "Delete the node", "Delete")]
    [InlineData("new graph", "New graph", "Ctrl+N")]
    [InlineData("open…", "Open…", "Ctrl+O")]
    [InlineData("save", "Save", "Ctrl+S")]
    [InlineData("save as", "Save as…", "Ctrl+Shift+S")]
    [InlineData("move the node up", "Move the node up", "Alt+Up")]
    [InlineData("splice the node down", "Splice the node down", "Alt+Shift+Down")]
    [InlineData("move the node alone down", "Move the node alone down", "Ctrl+Shift+Down")]
    [InlineData("copy the node", "Copy the node", "Ctrl+C")]
    [InlineData("cut the node", "Cut the node", "Ctrl+X")]
    [InlineData("paste", "Paste", "Ctrl+V")]
    [InlineData("move the node into the block above", "Move the node into the block above", "Alt+Right")]
    [InlineData("move the node out of its block", "Move the node out of its block", "Alt+Left")]
    [InlineData("fit", "Fit the model in the view", "F")]
    [InlineData("expand the node", "Expand the node", "Right")]
    [InlineData("collapse the node", "Collapse the node", "Left")]
    [InlineData("open the guide", "Open the guide", "F1")]
    [InlineData("previous view", "Previous view", "[ (US label)")]
    [InlineData("next view", "Next view", "] (US label)")]
    [InlineData("orthographic", "Orthographic or perspective", "5")]
    [InlineData("peel", "Peel the face under the cursor", "V")]
    [InlineData("isolate", "Isolate the picked faces", ". (US label)")]
    [InlineData("show all", "Show all faces and shapes", "A")]
    [InlineData("focus", "Focus on the selected shape", "Q")]
    [InlineData("list everything", "List everything under the cursor", "L or Alt+wheel")]
    public void Every_command_with_a_key_shows_it_as_the_platform_names_it(string query, string title, string keys)
    {
        // The headless platform has a PC's keys (ShortcutTests); on a Mac the same row reads Cmd and Option.
        var (window, view) = Open();
        Search(window, view, query);
        var row = Rows(view).First(r => r[0] == title);
        Assert.Equal(Ui.Keys(keys), row[^1]);
    }

    [AvaloniaFact]
    public void Every_item_with_a_shortcut_shows_it_on_its_row()
    {
        var (window, view) = Open();
        Search(window, view, "");
        var shown = Rows(view).ToDictionary(r => r[0], r => r[^1]);
        foreach (var item in view.PaletteCommands().Where(i => i.Shortcut is not null))
        {
            Assert.Equal(Ui.Keys(item.Shortcut!), shown[item.Title]);
        }
    }

    [AvaloniaFact]
    public void Something_Swarf_hasnt_got_is_said_plainly_above_the_ways_round_it()
    {
        var (window, view) = Open();
        Search(window, view, "wavefront");
        var note = Find<TextBlock>(view, "PaletteNote");
        Assert.True(note.IsEffectivelyVisible);
        Assert.StartsWith("Swarf imports STEP", note.Text, StringComparison.Ordinal);
        Assert.Equal([MainView.ImportTitle], Rows(view).Select(r => r[0]));

        // A real word: no note.
        Search(window, view, "helix");
        Assert.False(note.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void An_empty_result_says_so_and_what_to_try()
    {
        var (window, view) = Open();
        Search(window, view, "xyzzy");
        var note = Find<TextBlock>(view, "PaletteNote");
        Assert.True(note.IsEffectivelyVisible);
        Assert.Equal(Palette.Nothing("xyzzy", view.PaletteCommands()), note.Text);
        Assert.StartsWith("Nothing matches “xyzzy”. Try", note.Text, StringComparison.Ordinal);
        Assert.Contains($"{view.Store.Registry["op.join"].DisplayName} for combine", note.Text, StringComparison.Ordinal);
        Assert.Empty(Rows(view));
    }

    [Fact]
    public void The_empty_results_examples_are_the_catalogues_own_names()
    {
        // Renamed, the example follows (Union became Join); not offered (in a sketch), it's left out.
        PaletteItem Op(string title, string id) => new(title, "Booleans", "", () => { }, Id: id);
        var renamed = Palette.Nothing("x", [Op("Cut", "op.cut"), Op("Join", "op.join"), Op("Fillet", "op.fillet")]);
        Assert.Contains("Swarf says Cut for subtract, Join for combine, Fillet for round.", renamed, StringComparison.Ordinal);
        var none = Palette.Nothing("x", []);
        Assert.DoesNotContain("Swarf says", none, StringComparison.Ordinal);
        Assert.EndsWith("another word for the same thing. Clear the box to see everything.", none, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task What_was_used_recently_leads_the_empty_palette_and_is_remembered_between_launches()
    {
        var preferences = new MemoryPreferences();
        var (window, view) = Open(preferences);
        foreach (var query in new[] { "box", "fillet" })
        {
            Search(window, view, query);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal(["op.fillet", "part.box"], Palette.Recent(preferences.Get(Palette.RecentKey)));
        Search(window, view, "");
        Assert.Equal(["Fillet", "Box"], Rows(view).Take(2).Select(r => r[0]));

        // The next launch, with the same preferences.
        var (again, next) = Open(preferences);
        Search(again, next, "");
        Assert.Equal(["Fillet", "Box", "Number"], Rows(next).Take(3).Select(r => r[0]));
    }

    [AvaloniaFact]
    public void The_k_of_Ctrl_K_arriving_as_text_after_the_palette_opens_isnt_typed()
    {
        // In the multithreaded browser build, Ctrl+K's text reaches the search box after the palette has opened, with
        // no key down in the box first. Headless, the same order of events: the key, then its text.
        var (window, view) = Open();
        window.KeyPress(Key.K, RawInputModifiers.Control, PhysicalKey.K, "k");
        var search = Find<TextBox>(view, "PaletteSearch");
        Assert.True(search.IsFocused);
        window.KeyTextInput("k");
        Assert.Equal("", search.Text ?? "");

        // A k typed on purpose comes down as a key first, and is typed.
        window.KeyPress(Key.K, RawInputModifiers.None, PhysicalKey.K, "k");
        window.KeyTextInput("k");
        window.KeyRelease(Key.K, RawInputModifiers.None, PhysicalKey.K, "k");
        Assert.Equal("k", search.Text);
    }

    [AvaloniaFact]
    public void The_space_that_opens_the_palette_isnt_typed_either()
    {
        var (window, view) = Open();
        view.Graph.Focus();
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        var search = Find<TextBox>(view, "PaletteSearch");
        Assert.True(search.IsFocused);
        window.KeyTextInput(" ");
        Assert.Equal("", search.Text ?? "");
    }

    /// <summary>The palette in both themes: a synonym's hint with shortcuts beside the rows, and an absence (they land
    /// in the test output's screenshots folder, to be looked at).</summary>
    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public void Screenshots(string theme)
    {
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var (window, view) = Open();
            var folder = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(folder);
            foreach (var (query, name) in new[] { ("round", "synonym"), ("thread", "absent"), ("move", "shortcuts"), ("xyzzy", "nothing") })
            {
                Search(window, view, query);
                using var frame = window.CaptureRenderedFrame()!;
                frame.Save(Path.Combine(folder, $"palette-{name}-{theme}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }
}
