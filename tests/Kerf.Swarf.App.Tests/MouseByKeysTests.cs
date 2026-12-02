using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Kerf.Swarf.State;
using Kerf.Swarf.Viewer;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Accessibility by keys (C15's keys and navigation; the roadmap's keys step 5): every mouse action has its way in by
/// keys, or says why not (<see cref="MouseByKeys"/>), and every drag a preset can name is among them; and the
/// Single-letter keys switch, off, turns every key of one character off in every set, every context and wherever the focus
/// is, each command that had only such keys still reached by the palette.
/// </summary>
public sealed class MouseByKeysTests
{
    private static readonly KeyPlace[] Places =
        [.. Enum.GetValues<KeyHead>().SelectMany(h => Enum.GetValues<KeyPlatform>().Select(p => new KeyPlace(h, p)))];

    [Fact]
    public void Every_drag_a_preset_can_name_is_listed_with_its_keys()
    {
        foreach (var drag in Enum.GetValues<DragAction>().Where(d => d != DragAction.None))
        {
            Assert.Contains(MouseByKeys.All, a => a.Drag == drag);
        }

        // And every drag the presets' rows use, so a row of a new kind can't be added unseen.
        foreach (var row in Navigation.All.SelectMany(n => n.Rows))
        {
            Assert.Contains(MouseByKeys.All, a => a.Drag == row.Action);
        }
    }

    [Fact]
    public void Every_mouse_action_has_a_key_of_swarfs_own_everywhere_or_says_its_way_or_its_gap()
    {
        foreach (var action in MouseByKeys.All)
        {
            Assert.All(action.Commands, c => Assert.Contains(c, SwarfKeys.Commands));
            if (action.Gap is not null)
            {
                Assert.True(action.Gap.Length > 20, action.What);
                continue;
            }

            if (action.Way is not null && action.Commands.All(c => KeyTable.Own(c) is null))
            {
                continue; // reached by the palette, said
            }

            foreach (var place in Places)
            {
                var table = KeyTable.For(place);
                Assert.True(action.Commands.Any(c => table.Of(c).Count > 0), $"{action.What} has no key on {place.Head} on {place.Platform}.");
            }
        }

        // The gaps are the known ones, for the owner: picking, and placing a sketch's points (roadmap and C15).
        Assert.Equal(["Pick a face, an edge or a vertex (a click; Shift to add)", "Pick by a box (a left drag)",
                      "List what's under the pointer (a long press; Alt and the wheel)", "Place a sketch's points (a click)"],
                     MouseByKeys.All.Where(a => a.Gap is not null).Select(a => a.What));
    }

    [Fact]
    public void Pan_orbit_zoom_and_roll_by_keys_have_a_key_on_a_mac_in_every_set()
    {
        foreach (var set in KeySets.All)
        {
            foreach (var head in Enum.GetValues<KeyHead>())
            {
                var table = KeyTable.For(new KeyPlace(head, KeyPlatform.Mac), set);
                foreach (var action in MouseByKeys.All.Where(a => a.Drag is DragAction.Orbit or DragAction.Pan or DragAction.Zoom or DragAction.Roll))
                {
                    Assert.True(action.Commands.Any(c => table.Of(c).Count > 0), $"{action.What}: no key as in {set.Name} on {head} on a Mac.");
                }
            }
        }
    }

    [Fact]
    public void With_single_letter_keys_off_no_key_of_one_character_acts_in_any_set_context_or_focus()
    {
        foreach (var set in KeySets.All)
        {
            foreach (var place in Places)
            {
                var table = KeyTable.For(place, set).WithSingleLetters(false);
                foreach (var row in table.Rows.Where(r => r.Chord.SingleCharacter))
                {
                    foreach (var (model, view) in new[] { (true, true), (true, false), (false, false) })
                    {
                        var lookup = new KeyLookup([KeyContext.Sketching, KeyContext.View, KeyContext.Everywhere], model, false, view);
                        Assert.Null(table.Find(row.Chord, lookup));
                    }
                }

                // The same rows act with it on, where the model has the focus: the switch is all that stops them.
                var on = KeyTable.For(place, set);
                Assert.All(on.Rows.Where(r => r.Chord.SingleCharacter && r.Context != KeyContext.TextBox),
                           r => Assert.NotNull(on.Find(r.Chord, new KeyLookup([r.Context, KeyContext.Everywhere], true, false, true))));
            }
        }
    }

    [AvaloniaFact]
    public void Every_command_whose_keys_are_all_of_one_character_is_in_the_palette_so_the_switch_off_still_reaches_it()
    {
        var view = new MainView(new AppStore(OnUi.Post()), new FakeFiles());
        var window = new Window { Width = 1440, Height = 900, Content = view };
        window.Show();
        var offered = view.PaletteCommands().Select(i => i.CommandId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        // Sketch mode's commands are offered while a sketch is drawn; the window's own by their other keys (Ctrl+K, Esc).
        var windowOwn = view.WindowCommands().Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var set in KeySets.All)
        {
            var table = KeyTable.For(KeyPlace.Default, set);
            foreach (var command in table.Rows.Select(r => r.Command).Distinct())
            {
                if (table.Of(command).All(r => r.Chord.SingleCharacter) && !command.StartsWith("sketch.", StringComparison.Ordinal))
                {
                    Assert.True(offered.Contains(command) || windowOwn.Contains(command) && table.Of(command).Count > 0,
                                $"{command} (as in {set.Name}) has only keys of one character and isn't in the palette.");
                }
            }
        }

        window.Close();
    }
}
