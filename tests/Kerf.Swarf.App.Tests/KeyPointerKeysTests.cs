using Avalonia.Input;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The keyboard pointer's keys in the one table (pick by keys, piece B; C15, D1): a context of their own, active with the
/// view, sketching and everywhere at once, so the sweep refuses any of its keys another of those has, in Swarf's own keys
/// and every set, on every head and platform; Onshape's box on W, as its B is Parallel in a sketch; K the pointer's and
/// Shift+K free for the list of faces, edges and vertices (piece C); the arrows and Enter the pointer's own, fixed there.
/// </summary>
public sealed class KeyPointerKeysTests
{
    private static readonly KeyPlace[] Places =
        [.. Enum.GetValues<KeyHead>().SelectMany(h => Enum.GetValues<KeyPlatform>().Select(p => new KeyPlace(h, p)))];

    private static readonly KeyContext[] AtOnce = [KeyContext.Everywhere, KeyContext.View, KeyContext.Sketching];

    private static KeyChord K(string text) => KeyChord.Parse(text)!;

    [Fact]
    public void No_key_of_the_pointers_is_another_commands_in_a_context_active_with_it_in_any_set_head_or_platform()
    {
        foreach (var set in KeySets.All)
        {
            foreach (var place in Places)
            {
                var table = KeyTable.For(place, set);
                var pointer = table.Rows.Where(r => r.Context == KeyContext.Pointer).ToList();
                foreach (var row in pointer)
                {
                    var clash = table.Rows.FirstOrDefault(r => r.Chord == row.Chord && r.Command != row.Command && AtOnce.Contains(r.Context));
                    Assert.True(clash is null, $"As in {set.Name} on {place.Head} on {place.Platform}: {row.Chord.Text} is {row.Command}'s with the pointer out and {clash?.Command}'s in {KeyTable.Said(clash?.Context ?? KeyContext.Everywhere)}.");
                }

                // Each of the pointer's commands has a key wherever it is.
                foreach (var command in new[] { "view.pointer", "view.pointer-box", "view.pointer-jump" })
                {
                    Assert.True(table.Of(command).Count > 0, $"{command} has no key as in {set.Name} on {place.Head} on {place.Platform}.");
                }
            }
        }
    }

    [Fact]
    public void As_in_Onshape_the_box_is_W_and_Swarfs_B_gives_way_to_its_Parallel()
    {
        var onshape = KeySets.Find("onshape")!;
        foreach (var place in Places)
        {
            var table = KeyTable.For(place, onshape);
            Assert.Equal(["W"], table.Of("view.pointer-box").Select(r => r.Chord.Text));
            Assert.Equal("sketch.relation-parallel", table.Holder(K("B"), KeyContext.Sketching)?.Command);
            Assert.Contains(table.GivenAway, g => g.Lost.Command == "view.pointer-box" && g.Lost.Chord == K("B") && g.Taker.Command == "sketch.relation-parallel");
        }

        // Swarf's own and the other sets keep B.
        foreach (var set in KeySets.All.Where(s => s.Name != "onshape"))
        {
            Assert.Equal(["B"], KeyTable.For(KeyPlace.Default, set).Of("view.pointer-box").Select(r => r.Chord.Text));
        }
    }

    [Fact]
    public void K_is_the_pointers_alone_and_Shift_K_the_lists_alone_everywhere()
    {
        foreach (var set in KeySets.All)
        {
            foreach (var place in Places)
            {
                var table = KeyTable.For(place, set);
                Assert.All(table.Rows.Where(r => r.Chord == K("K")), r => Assert.Equal("view.pointer", r.Command));
                Assert.All(table.Rows.Where(r => r.Chord == K("Shift+K")), r => Assert.Equal("view.elements", r.Command));
                Assert.Contains(table.Rows, r => r.Chord == K("Shift+K") && r.Command == "view.elements");
                Assert.DoesNotContain(table.Rows, r => r.Chord == K("J") && r.Command != "view.pointer-jump");
            }
        }
    }

    [Fact]
    public void The_arrows_and_Enter_are_the_pointers_own_there_and_its_letters_may_be_given()
    {
        foreach (var place in Places)
        {
            foreach (var key in new[] { "Left", "Right", "Up", "Down", "Enter", "Shift+Enter", "Ctrl+Enter", "Alt+Enter", "Shift+Left" })
            {
                Assert.NotNull(KeyTable.Fixed(K(key), KeyContext.Pointer, place.Head, place.Platform));
            }

            Assert.Null(KeyTable.Fixed(K("B"), KeyContext.Pointer, place.Head, place.Platform));
            Assert.Null(KeyTable.Fixed(K("Shift+B"), KeyContext.Pointer, place.Head, place.Platform));
        }
    }

    [Fact]
    public void The_pointers_context_is_written_read_looked_up_first_and_said()
    {
        Assert.Equal("pointer", KeyTable.Name(KeyContext.Pointer));
        Assert.Equal(KeyContext.Pointer, KeyTable.ContextOf("pointer"));
        Assert.Equal("the keyboard pointer", KeyTable.Said(KeyContext.Pointer));
        Assert.Equal(KeyContext.Pointer, KeyTable.Home("view.pointer-box"));

        // Looked up first while it's out and the 3D view itself is focused; never otherwise.
        var table = KeyTable.Defaults;
        Assert.Equal("view.pointer-box", table.Find(K("B"), KeyTable.Where(sketching: true, modelFocused: true, viewFocused: true, pointer: true))?.Command);
        Assert.Null(table.Find(K("B"), KeyTable.Where(sketching: false, modelFocused: true, viewFocused: false, pointer: true)));
        Assert.Null(table.Find(K("B"), KeyTable.Where(sketching: false, modelFocused: true, viewFocused: true, pointer: false)));

        // A maker's key in sketching that the pointer's hides while it's out is said so.
        Assert.Contains("keyboard pointer", table.Shadowing(K("B"), KeyContext.Sketching, "sketch.line", c => c), StringComparison.Ordinal);
    }

    [Fact]
    public void A_makers_own_key_for_the_pointer_is_kept_and_read_back()
    {
        var prefs = new MemoryPreferences();
        prefs.Set(KeyTable.Preference, """{"format":2,"changes":[{"command":"view.pointer-box","context":"pointer","add":[["Shift+B"]],"remove":[["B"]]}]}""");
        var (table, problems, unread) = KeyTable.Read(prefs, KeyPlace.Default);
        Assert.Empty(problems);
        Assert.Null(unread);
        Assert.Equal(["Shift+B"], table.Of("view.pointer-box").Select(r => r.Chord.Text));
        Assert.Equal(KeyContext.Pointer, Assert.Single(table.Of("view.pointer-box")).Context);
    }
}
