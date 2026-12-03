using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Topology;
using Kerf.Swarf.Scene;
using Kerf.Swarf.Show.View;
using Xunit;

namespace Kerf.Swarf.Show.Tests;

/// <summary>The viewer in VS Code (docs/vscode-extension.md, part 2), headless: a scene's bodies listed and shown,
/// focused, hidden and exploded, picks described, and what can't be shown said so.</summary>
public sealed class ShowViewTests
{
    private static byte[] Scene(params SceneBody[] bodies) => SceneFile.Write(bodies);

    private static SceneBody Body(string name, IShape shape) => SceneBody.Of(name, SceneItem.FromShape(name, shape));

    private static readonly byte[] Three = Scene(
        Body("plate", new Box(30, 20, 4)),
        Body("pin", new Kerf.Modeling.Location(new Point3D(0, 0, 10)) * new Cylinder(2, 12)),
        SceneBody.Failed("fillet", "The fillet is too large."));

    private static (Window Window, ShowView View) Open()
    {
        var view = new ShowView();
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show();
        return (window, view);
    }

    private static T Find<T>(ShowView view, string name) where T : Control =>
        view.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
        ?? throw new Xunit.Sdk.XunitException($"No {typeof(T).Name} named {name}.");

    [AvaloniaFact]
    public void The_navigation_setting_chooses_the_preset_and_one_the_viewer_hasnt_got_is_said_and_swarfs_own_used()
    {
        var (window, view) = Open();
        Assert.Same(Kerf.Swarf.Viewer.Navigation.Swarf, view.Session.Navigation.Preset); // before the extension says

        // Every key the extension's setting offers (vscode/package.json's enum) is one the viewer has.
        var package = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "vscode", "package.json")));
        var offered = package.RootElement.GetProperty("contributes").GetProperty("configuration").GetProperty("properties")
                             .GetProperty("swarf.viewer.navigation").GetProperty("enum").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Equal(Kerf.Swarf.Viewer.Navigation.All.Select(n => n.Key), offered);
        foreach (var key in offered)
        {
            Assert.Null(view.Steer(key, trackpad: false));
            Assert.Equal(key, view.Session.Navigation.Preset.Key);
        }

        Assert.Null(view.Steer("solidworks", trackpad: true));
        Assert.True(view.Session.Navigation.Trackpad);

        var problem = view.Steer("right-orbits", trackpad: false);
        Assert.Contains("isn't a way of moving the view this viewer has, so Swarf's own is used", problem, StringComparison.Ordinal);
        Assert.Same(Kerf.Swarf.Viewer.Navigation.Swarf, view.Session.Navigation.Preset);
        window.Close();
    }

    [AvaloniaFact]
    public void The_status_line_says_the_roll_while_there_is_one()
    {
        var (window, view) = Open();
        Assert.Null(view.Load(Three));
        Assert.DoesNotContain("Rolled", Find<TextBlock>(view, "ShowStatus").Text, StringComparison.Ordinal);
        view.Session.Roll(-30);
        Assert.Contains("Rolled \u221230°", Find<TextBlock>(view, "ShowStatus").Text, StringComparison.Ordinal);
        view.Session.Roll(30);
        Assert.DoesNotContain("Rolled", Find<TextBlock>(view, "ShowStatus").Text, StringComparison.Ordinal);
        window.Close();
    }

    // The repository's root, found from the tests' own folder.
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Swarf.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("The repository's root wasn't found.");
    }

    [AvaloniaFact]
    public void A_scene_lists_its_bodies_draws_the_meshed_ones_and_says_which_failed()
    {
        var (_, view) = Open();
        Assert.True(Find<TextBlock>(view, "ShowEmpty").IsVisible); // what to do, before anything arrives

        Assert.Null(view.Load(Three));
        Assert.False(Find<TextBlock>(view, "ShowEmpty").IsVisible);
        Assert.Equal(["plate", "pin", "fillet"], view.Bodies.Select(b => b.Name));
        Assert.Equal(["0", "1"], view.Session.Scene.Items.Select(i => i.Id));
        Assert.Contains("fillet: The fillet is too large.", Find<TextBlock>(view, "Body.fillet").Text);
        Assert.Contains("1 of 3 couldn't be meshed", Find<TextBlock>(view, "ShowStatus").Text);
    }

    [AvaloniaFact]
    public void A_bodys_warning_is_listed_under_it_in_the_warnings_colour()
    {
        // As Show sends a shape Kerf can't bound (C32): drawn, and said beside it in the viewer, not only on stderr.
        var (_, view) = Open();
        Assert.Null(view.Load(Scene(Body("plate", new Box(30, 20, 4)) with { Warning = "Kerf can't bound some of its faces." }, Body("pin", new Cylinder(2, 12)))));
        Assert.Equal("Kerf can't bound some of its faces.", Find<TextBlock>(view, "Warning.0").Text);
        Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "Warning.1");
    }

    [AvaloniaFact]
    public void A_scene_that_cant_be_read_says_so_over_the_view_and_the_last_stays()
    {
        var (_, view) = Open();
        view.Load(Three);

        var problem = view.Load("not a scene"u8);
        Assert.Contains("isn't a Swarf scene", problem);
        Assert.Contains("The last scene is still shown", problem);
        Assert.True(Find<TextBlock>(view, "ShowProblem").IsVisible);
        Assert.Equal(2, view.Session.Scene.Items.Count);

        view.Load(Three); // a good one clears it
        Assert.False(Find<TextBlock>(view, "ShowProblem").IsVisible);
    }

    [AvaloniaFact]
    public void A_body_is_focused_the_rest_ghosted_and_hidden_bodies_arent_drawn_or_exploded()
    {
        var (_, view) = Open();
        view.Load(Three);

        view.Focus("1");
        Assert.Equal(["0"], view.Session.Ghosts.Keys);
        Assert.Contains("Focused on pin", Find<TextBlock>(view, "ShowStatus").Text);
        view.Focus("1"); // its name again: all shown
        Assert.Empty(view.Session.Ghosts);

        var explode = Find<Slider>(view, "ShowExplode");
        explode.Value = 1;
        Assert.True(view.Session.Scene.Moved);
        Assert.Contains("Exploded", Find<TextBlock>(view, "ShowStatus").Text);

        view.SetShown("0", false);
        Assert.Contains("0", view.Session.Hidden);
        Assert.False(view.Session.Scene.Moved); // one body left: nothing to move apart
        Assert.False(explode.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void Running_again_keeps_what_was_hidden_and_focused_by_name_and_the_camera()
    {
        var (_, view) = Open();
        view.Load(Three);
        view.SetShown("0", false);
        view.Focus("1");
        var pose = view.Session.Camera.Pose;

        view.Load(Scene(Body("pin", new Cylinder(3, 12)), Body("plate", new Box(40, 20, 4)))); // reordered, changed
        Assert.Equal(["1"], view.Session.Hidden); // the plate, now second
        Assert.Contains("Focused on pin", Find<TextBlock>(view, "ShowStatus").Text); // the pin, now first
        Assert.Empty(view.Session.Ghosts); // the only other body is hidden
        Assert.Equal(pose, view.Session.Camera.Pose);
    }

    [AvaloniaFact]
    public void A_pick_is_described_with_its_index_and_its_size_from_the_mesh()
    {
        var (_, view) = Open();
        view.Load(Scene(Body("block", new Box(30, 20, 10))));
        var item = view.Session.Scene.Items[0];
        var top = Enumerable.Range(0, item.FaceCount).Single(f => item.BoundsOf(ElementKind.Face, f) is { Min.Z: > 4.9f });
        var edge = Enumerable.Range(0, item.EdgeCount).First(e => item.EdgeBounds(e).Size.X > 29);

        Assert.Equal($"block, face {top}: about 600 mm²", view.Describe(new ElementRef("0", ElementKind.Face, top)));
        Assert.Equal($"block, edge {edge}: about 30 mm long", view.Describe(new ElementRef("0", ElementKind.Edge, edge)));
        Assert.Matches(@"^block, vertex 0: \(-?15, -?10, -?5\)$", view.Describe(new ElementRef("0", ElementKind.Vertex, 0)));
    }

    [AvaloniaFact]
    public void The_section_choice_cuts_with_a_plane_or_a_box()
    {
        var (_, view) = Open();
        view.Load(Three);
        var section = Find<ComboBox>(view, "ShowSection");

        section.SelectedIndex = 3;
        Assert.Equal(System.Numerics.Vector3.UnitZ, view.Session.Section?.Normal);
        section.SelectedIndex = 4;
        Assert.Null(view.Session.Section);
        Assert.NotNull(view.Session.SectionBox);
        section.SelectedIndex = 0;
        Assert.Null(view.Session.SectionBox);
    }

    [AvaloniaFact]
    public void The_grid_and_the_origin_are_shown_at_first_and_switched_off_beside_the_views_other_switches()
    {
        var (_, view) = Open();
        Assert.True(view.Session.ShowGrid);
        Assert.True(view.Session.ShowOrigin);
        Assert.Null(view.Session.Bed);
        Find<ToggleButton>(view, "ShowGrid").IsChecked = false;
        Assert.False(view.Session.ShowGrid);
        Find<ToggleButton>(view, "ShowOrigin").IsChecked = false;
        Assert.False(view.Session.ShowOrigin);
    }

    [AvaloniaFact]
    public void The_roll_and_level_commands_VS_Codes_keys_send_roll_and_level_the_view_and_the_extension_sends_each()
    {
        var (window, view) = Open();
        view.Load(Three);
        Assert.Null(view.Command("view.level")); // said on the viewer's own status line, not as a VS Code warning
        Assert.Contains("The view isn't rolled, so there's nothing to level.", Find<TextBlock>(view, "ShowStatus").Text, StringComparison.Ordinal);
        Assert.Null(view.Command("view.roll-right"));
        Assert.Equal(15, view.Session.RollDegrees);
        Assert.Contains("Rolled 15°", Find<TextBlock>(view, "ShowStatus").Text, StringComparison.Ordinal);
        Assert.Null(view.Command("view.roll-left"));
        Assert.Null(view.Command("view.roll-left-90"));
        Assert.Equal(-90, view.Session.RollDegrees);
        Assert.Null(view.Command("view.roll-right-90"));
        Assert.Null(view.Command("view.roll-left"));
        Assert.Null(view.Command("view.level"));
        Assert.False(view.Session.Rolled);
        Assert.Equal("The Swarf viewer has no command “view.fly”.", view.Command("view.fly"));

        // The extension sends exactly these, each by one of its own commands (vscode/src/extension.ts).
        var extension = File.ReadAllText(Path.Combine(Root(), "vscode", "src", "extension.ts"));
        var sent = System.Text.RegularExpressions.Regex.Matches(extension, @"'swarf\.viewer\.\w+': '(?<id>[\w.-]+)'").Select(m => m.Groups["id"].Value);
        Assert.Equal(ShowView.Commands.Order(StringComparer.Ordinal), sent.Order(StringComparer.Ordinal));
        window.Close();
    }
}
