using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The grid, the origin and the printer's bed in the app: on and off from the bar under the view and from the
/// palette, and remembered between runs as preferences, never in the model's file.</summary>
public sealed class SurroundingsUiTests
{
    private static (Window Window, MainView View) Open()
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        return (window, view);
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    private static void Run(MainView view, string title) => view.PaletteCommands().Single(i => i.Title == title).Run();

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Assert.True(DateTime.UtcNow < deadline, "The app didn't settle.");
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    [Fact]
    public void The_preferences_keep_the_surroundings_and_give_them_back()
    {
        var preferences = new MemoryPreferences();
        Assert.Equal(new Surroundings(), Surroundings.Load(preferences)); // nothing kept: grid and origin on, no bed
        Assert.True(new Surroundings() is { Grid: true, Origin: true, Bed: false, Problem: null });

        var custom = new Surroundings { Grid = false, Origin = true, Bed = true, Printer = PrinterBed.Own(123.5f, 98, 140, BedOrigin.Centre) };
        custom.Save(preferences);
        Assert.Equal(custom, Surroundings.Load(preferences));

        var common = custom with { Printer = PrinterBed.Common[4] };
        common.Save(preferences);
        Assert.Equal(common, Surroundings.Load(preferences));
        Assert.Equal(PrinterBed.Common[4].Key, preferences.Get("bed.printer")); // by its key, which lasts, not its name
    }

    [Fact]
    public void A_printer_without_a_choice_of_place_is_placed_where_it_counts_from()
    {
        var preferences = new MemoryPreferences();
        preferences.Set("bed.printer", "prusa-mini");
        Assert.Equal(PrinterBed.Find("prusa-mini"), Surroundings.Load(preferences).Printer);
        preferences.Set("bed.origin", "centre");
        Assert.Equal(BedOrigin.Centre, Surroundings.Load(preferences).Printer.Origin);
    }

    [Fact]
    public void A_printer_or_a_size_the_preferences_dont_read_as_one_is_said_not_swapped_quietly()
    {
        var preferences = new MemoryPreferences();
        preferences.Set("view.bed", "on");
        preferences.Set("bed.printer", "a-printer-since-withdrawn");
        var loaded = Surroundings.Load(preferences);
        Assert.Equal(PrinterBed.Common[0], loaded.Printer);
        Assert.Equal($"Your saved printer \"a-printer-since-withdrawn\" isn't in this version's list; showing the {PrinterBed.Common[0].Name}'s bed.", loaded.Problem);

        preferences.Set("bed.printer", PrinterBed.Custom);
        preferences.Set("bed.size", "200 x lots x 200");
        loaded = Surroundings.Load(preferences);
        Assert.Equal(PrinterBed.Common[0], loaded.Printer);
        Assert.Equal($"Your saved printer size \"200 x lots x 200\" doesn't read as one; showing the {PrinterBed.Common[0].Name}'s bed.", loaded.Problem);
        Assert.Null(Surroundings.Length("-5"));
        Assert.Equal(220f, Surroundings.Length("220 mm"));
    }

    [AvaloniaFact]
    public void What_the_preferences_couldnt_give_is_said_in_the_view_until_the_maker_chooses()
    {
        var (_, view) = Open();
        var preferences = new MemoryPreferences();
        preferences.Set("welcome-seen", "yes");
        preferences.Set("bed.printer", "a-printer-since-withdrawn");
        view.UsePreferences(preferences);
        var status = Find<TextBlock>(view, "ViewStatus");
        Assert.Contains("isn't in this version's list", status.Text);
        Run(view, "Printer bed: Prusa MINI+");
        Assert.DoesNotContain("isn't in this version's list", status.Text);
    }

    [AvaloniaFact]
    public void The_view_starts_with_the_grid_and_origin_and_no_bed()
    {
        var (_, view) = Open();
        var session = view.Model.Session;
        Assert.True(session.ShowGrid);
        Assert.True(session.ShowOrigin);
        Assert.Null(session.Bed);
        Assert.True(Find<ToggleButton>(view, "Grid").IsChecked);
        Assert.True(Find<ToggleButton>(view, "Origin").IsChecked);
        Assert.False(Find<ToggleButton>(view, "Bed").IsChecked);
        Assert.False(Find<ComboBox>(view, "Printer").IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void The_bars_switches_show_and_hide_each_and_the_choices_are_kept()
    {
        var (_, view) = Open();
        var preferences = new MemoryPreferences();
        preferences.Set("welcome-seen", "yes");
        view.UsePreferences(preferences);
        var session = view.Model.Session;

        Find<ToggleButton>(view, "Grid").IsChecked = false;
        Assert.False(session.ShowGrid);
        Find<ToggleButton>(view, "Origin").IsChecked = false;
        Assert.False(session.ShowOrigin);
        Find<ToggleButton>(view, "Bed").IsChecked = true;
        Assert.Equal(PrinterBed.Common[0], session.Bed);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<ComboBox>(view, "Printer").IsEffectivelyVisible);

        Find<ComboBox>(view, "Printer").SelectedIndex = 1;
        Assert.Equal(PrinterBed.Common[1], session.Bed); // where that printer counts from
        Find<ComboBox>(view, "BedPlaced").SelectedIndex = 1;
        Assert.Equal(PrinterBed.Common[1] with { Origin = BedOrigin.Centre }, session.Bed);

        // A new run, with the same preferences: as it was left.
        var (_, again) = Open();
        again.UsePreferences(preferences);
        Assert.False(again.Model.Session.ShowGrid);
        Assert.False(again.Model.Session.ShowOrigin);
        Assert.Equal(PrinterBed.Common[1] with { Origin = BedOrigin.Centre }, again.Model.Session.Bed);
        Assert.False(Find<ToggleButton>(again, "Grid").IsChecked);
        Assert.Equal(1, Find<ComboBox>(again, "Printer").SelectedIndex);
    }

    [AvaloniaFact]
    public void A_size_of_your_own_is_typed_under_the_view_and_a_size_that_isnt_one_is_refused_loudly()
    {
        var (_, view) = Open();
        Run(view, "Printer bed: a size of your own");
        var session = view.Model.Session;
        Assert.Equal(PrinterBed.Custom, session.Bed?.Key);
        var width = Find<TextBox>(view, "BedWidth");
        Assert.True(width.IsEffectivelyVisible);

        width.Text = "300";
        width.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
        Assert.Equal(300f, session.Bed?.Width);

        width.Text = "wide";
        width.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
        Assert.Equal(300f, session.Bed?.Width); // not taken
        Assert.NotNull(width.BorderBrush);
        Assert.Equal(Theme.Tokens.ColourOf(Theme.Tokens.Error, view.ActualThemeVariant), ((Avalonia.Media.ISolidColorBrush)width.BorderBrush!).Color);
    }

    [AvaloniaFact]
    public void The_palette_switches_each_and_chooses_the_printer()
    {
        var (_, view) = Open();
        var session = view.Model.Session;
        Run(view, "Grid, shown or hidden");
        Assert.False(session.ShowGrid);
        Run(view, "Grid, shown or hidden");
        Assert.True(session.ShowGrid);
        Run(view, "Origin and axes, shown or hidden");
        Assert.False(session.ShowOrigin);
        Run(view, "Printer bed: Prusa MINI+");
        Assert.Equal("prusa-mini", session.Bed?.Key);
        Run(view, "Printer bed centred on the origin");
        Assert.Equal(BedOrigin.Centre, session.Bed?.Origin);
        Run(view, "Printer bed, shown or hidden");
        Assert.Null(session.Bed);
        Assert.False(Find<ToggleButton>(view, "Bed").IsChecked);
    }

    [AvaloniaFact]
    public async Task A_model_too_big_for_the_bed_is_warned_of_and_one_off_the_bed_isnt()
    {
        var (_, view) = Open();
        await view.OpenExampleAsync(); // the bracket: 60 mm or so across, centred on the origin
        await Settle(view);

        view.Model.Surroundings = view.Model.Surroundings with { Bed = true }; // its corner at the origin: half the bracket off it
        Assert.Equal(BedFit.Fits, view.Model.Session.BedFit);
        view.Model.Surroundings = view.Model.Surroundings with { Printer = PrinterBed.Own(20, 20, 5) };
        Assert.StartsWith("Too big for the bed (Your printer, 20 × 20 × 5 mm):", view.Model.Session.BedFit.Problem);
    }

    [AvaloniaFact]
    public async Task A_sketch_shown_isnt_a_print_so_it_isnt_warned_of()
    {
        var (_, view) = Open();
        await view.OpenExampleAsync(Examples.SketchedLink(), "Sketched link example");
        await Settle(view);
        view.Store.Dispatch(s => Commands.Select(s, s.Graph.Nodes[0].Id)); // the link's outline, a sketch
        await Settle(view);
        Assert.NotEmpty(view.Model.Session.Scene.Items);
        view.Model.Surroundings = view.Model.Surroundings with { Bed = true, Printer = PrinterBed.Own(1, 1, 1) };
        Assert.Equal(BedFit.Fits, view.Model.Session.BedFit);
    }
}
