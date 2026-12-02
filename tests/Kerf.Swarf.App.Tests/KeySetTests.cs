using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The key sets, Keys as in… a program (C15's keys and navigation, D1, D3, D6 and D8; the roadmap's keys step 4): each
/// read from its data file with nothing set aside, only the keys C15's tables give it, every command one Swarf has; laid
/// between Swarf's own and the maker's own, a key of Swarf's own given away only where the set gives it to another
/// command; swept over every head and platform, no key twice in one context, no fixed key in force, the keys a head
/// refuses exactly those expected and each with another way in, and no chord macOS keeps once Ctrl is Cmd; a clash with
/// the maker's own keys found both ways and answered one key at a time; and the preferences keeping the set's name and the
/// maker's changes, never a copy of the set.
/// </summary>
public sealed class KeySetTests
{
    private static KeyChord K(string text) => KeyChord.Parse(text) ?? throw new InvalidOperationException(text);

    private static KeySet Set(string name) => KeySets.Find(name) ?? throw new InvalidOperationException(name);

    private static readonly KeyPlace[] Places =
        [.. Enum.GetValues<KeyHead>().SelectMany(h => Enum.GetValues<KeyPlatform>().Select(p => new KeyPlace(h, p)))];

    private static string Row(KeyRow r) => $"{KeyTable.Name(r.Context)} {r.Chord.Text} {r.Command}";

    // C15's tables of the sets (settled by the owner, 1 December 2026), written out again by hand, so the data files can't
    // drift from them unseen.
    public static TheoryData<string, string[]> Expected => new()
    {
        { "fusion", ["view F op.fillet", "view F6 view.fit", "sketching X sketch.construction", "sketching P sketch.model-edge"] },
        {
            "onshape",
            [
                "view Shift+I view.isolate", "sketching Shift+I sketch.pattern-line", "view Y view.peel", "view Shift+Y view.show-all", "view [ measure.pin",
                "everywhere Alt+C app.palette", "view ` view.list-under", "view Ctrl+Left view.turn-left-5", "view Ctrl+Right view.turn-right-5",
                "view Ctrl+Up view.turn-up-5", "view Ctrl+Down view.turn-down-5", "sketching G sketch.rectangle", "sketching R sketch.centre-rectangle",
                "sketching M sketch.trim", "sketching T sketch.relation-tangent", "sketching U sketch.model-edge", "sketching I sketch.relation-coincident",
                "sketching B sketch.relation-parallel", "sketching Shift+L sketch.relation-perpendicular", "sketching Shift+M sketch.relation-midpoint",
                "sketching Shift+Q sketch.relation-symmetric", "sketching Shift+J sketch.relation-fix",
            ]
        },
        {
            "solidworks",
            [
                "view Ctrl+1 view.look-front", "view Ctrl+2 view.look-back", "view Ctrl+3 view.look-left", "view Ctrl+4 view.look-right", "view Ctrl+5 view.look-top",
                "view Ctrl+6 view.look-bottom", "view Ctrl+7 view.look-isometric", "view Ctrl+8 view.face-on", "view Space view.choose",
            ]
        },
        {
            "freecad",
            [
                "view 0 view.look-isometric", "view 1 view.look-front", "view 2 view.look-top", "view 3 view.look-right", "view 4 view.look-back",
                "view 5 view.look-bottom", "view 6 view.look-left", "view Space view.hide-picked", "sketching C sketch.relation-coincident",
                "sketching Shift+C sketch.circle", "sketching P sketch.relation-parallel", "sketching N sketch.relation-perpendicular",
                "sketching T sketch.relation-tangent", "sketching S sketch.relation-symmetric",
            ]
        },
    };

    [Theory]
    [MemberData(nameof(Expected))]
    public void Each_set_loads_whole_with_only_the_keys_C15_gives_it(string name, string[] rows)
    {
        var set = Set(name);
        Assert.Empty(set.Problems);
        Assert.Equal(rows.Order(StringComparer.Ordinal), set.Rows.Select(Row).Order(StringComparer.Ordinal));
        Assert.All(set.Rows, r => Assert.True(KeySets.Known(r.Command), r.Command));
        Assert.All(set.Rows, r => Assert.Equal(KeySource.Set, r.Source));
        Assert.All(set.Rows, r => Assert.False(string.IsNullOrWhiteSpace(r.Why)));
    }

    [Fact]
    public void The_sets_are_swarfs_own_and_the_four_in_order()
    {
        Assert.Equal(["swarf", "fusion", "onshape", "solidworks", "freecad"], KeySets.All.Select(s => s.Name));
        Assert.Equal(["Swarf's own", "Fusion", "Onshape", "SOLIDWORKS", "FreeCAD"], KeySets.All.Select(s => s.Choice));
        Assert.Empty(KeySet.Swarf.Rows);
        Assert.Null(KeySets.Find("creo"));
    }

    // C15's "what then has no key" and "Swarf's own" columns: the keys of Swarf's own each set gives another command.
    public static TheoryData<string, string[]> GivenAway => new()
    {
        { "fusion", ["view F view.fit", "sketching X sketch.extend", "sketching P sketch.point"] },
        {
            "onshape",
            [
                "view Shift+I sketch.pattern-line", "view [ view.back", "view Ctrl+Left view.pan-left", "view Ctrl+Right view.pan-right", "view Ctrl+Up view.pan-up",
                "view Ctrl+Down view.pan-down", "sketching G sketch.polygon", "sketching R sketch.rectangle", "sketching M sketch.mirror", "sketching T sketch.trim",
                "sketching U sketch.rounded-rectangle", "sketching Shift+L sketch.spline",
            ]
        },
        // Space is the palette's everywhere, not the view's: SOLIDWORKS's and FreeCAD's Space in the view shadow it only
        // with the 3D view focused, and give nothing away.
        { "solidworks", [] },
        {
            "freecad",
            [
                "view 5 view.orthographic", "sketching C sketch.circle", "sketching Shift+C sketch.ellipse", "sketching P sketch.point",
                "sketching N sketch.model-edge", "sketching T sketch.trim", "sketching S sketch.select",
            ]
        },
    };

    [Theory]
    [MemberData(nameof(GivenAway))]
    public void A_set_takes_from_swarfs_own_only_the_keys_it_gives_another_command(string name, string[] lost)
    {
        var table = KeyTable.For(KeyPlace.Default, Set(name));
        Assert.Equal(lost.Order(StringComparer.Ordinal), table.GivenAway.Select(g => Row(g.Lost)).Order(StringComparer.Ordinal));
        // Every other key of Swarf's own stays (point 2): a command the set gives a key keeps its own as well.
        Assert.Equal(KeyTable.For(KeyPlace.Default).Rows.Except(table.GivenAway.Select(g => g.Lost)).Select(Row).Order(StringComparer.Ordinal),
                     table.Rows.Where(r => r.Source == KeySource.SwarfsOwn).Select(Row).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_sets_space_in_the_view_leaves_the_palette_its_space_everywhere()
    {
        // Space is Swarf's own palette everywhere; a set's Space in the view shadows it there with the 3D view focused,
        // which the table counts as given away only in the same context: the palette keeps Space everywhere else.
        var table = KeyTable.For(KeyPlace.Default, Set("solidworks"));
        Assert.Contains(table.Rows, r => r.Chord == K("Space") && r.Context == KeyContext.Everywhere && r.Command == "app.palette");
        Assert.Contains(table.Rows, r => r.Chord == K("Space") && r.Context == KeyContext.View && r.Command == "view.choose");
    }

    // What each head and platform refuses of each set (D6): exactly these, so a new refusal is seen, not shrugged off.
    private static IEnumerable<string> ExpectedRefusals(string set, KeyPlace place)
    {
        var browserish = place.Head is KeyHead.Browser or KeyHead.VsCodeViewer;
        return set switch
        {
            "fusion" when browserish => ["view F6 view.fit"],
            "solidworks" when browserish =>
            [
                "view Ctrl+1 view.look-front", "view Ctrl+2 view.look-back", "view Ctrl+3 view.look-left", "view Ctrl+4 view.look-right", "view Ctrl+5 view.look-top",
                "view Ctrl+6 view.look-bottom", "view Ctrl+7 view.look-isometric", "view Ctrl+8 view.face-on",
            ],
            "onshape" when place.Platform == KeyPlatform.Mac || place.Head == KeyHead.VsCodeViewer =>
                ["view Ctrl+Left view.turn-left-5", "view Ctrl+Right view.turn-right-5", "view Ctrl+Up view.turn-up-5", "view Ctrl+Down view.turn-down-5"],
            _ => [],
        };
    }

    public static TheoryData<string, KeyHead, KeyPlatform> EverySetEverywhere()
    {
        var data = new TheoryData<string, KeyHead, KeyPlatform>();
        foreach (var set in KeySets.Names)
        {
            foreach (var place in Places)
            {
                data.Add(set, place.Head, place.Platform);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EverySetEverywhere))]
    public void Every_set_everywhere_gives_no_key_twice_no_fixed_key_and_refuses_only_what_the_head_takes(string name, KeyHead head, KeyPlatform platform)
    {
        var place = new KeyPlace(head, platform);
        var table = KeyTable.For(place, Set(name));
        Assert.Null(table.Clash());
        Assert.All(table.Rows.Where(r => r.Source == KeySource.Set), r => Assert.Null(KeyTable.Fixed(r.Chord, r.Context, head, platform)));
        Assert.Equal(ExpectedRefusals(name, place).Order(StringComparer.Ordinal),
                     table.SetAside.Select(a => $"{KeyTable.Name(a.Context)} {a.Chord.Text} {a.Command}").Order(StringComparer.Ordinal));
        // Each refused key has another way in: another key or the mouse's way, or else the palette, which every command
        // with an id is in; those with a key or the mouse's way are the ones C15 names.
        foreach (var refused in table.SetAside)
        {
            var other = table.OtherWay(refused.Command, refused.Chord);
            if (refused.Command.StartsWith("view.look-", StringComparison.Ordinal) || refused.Command == "view.face-on")
            {
                Assert.NotNull(other); // Shift+1 to 7, Home and N: Swarf's own, which the set leaves
            }
            else if (refused.Command == "view.fit")
            {
                Assert.Equal("a double click of the middle button", other);
            }
            else
            {
                Assert.Null(other); // the 5° turns: the palette only
            }
        }
    }

    // What macOS keeps for itself with Cmd, written out apart from the table's own refusals, so neither can miss one.
    private static readonly string[] MacKeeps =
        ["Ctrl+H", "Ctrl+M", "Ctrl+Q", "Ctrl+W", "Ctrl+Tab", "Ctrl+`", "Ctrl+Shift+`", "Ctrl+Space", "Ctrl+Shift+3", "Ctrl+Shift+4", "Ctrl+Shift+5", "Ctrl+Alt+Esc"];

    [Fact]
    public void No_key_of_any_set_is_one_macOS_keeps_once_ctrl_becomes_cmd_and_the_table_refuses_each_there()
    {
        foreach (var set in KeySets.All)
        {
            foreach (var row in set.Rows)
            {
                Assert.DoesNotContain(row.Chord.Text, MacKeeps);
            }
        }

        foreach (var head in Enum.GetValues<KeyHead>())
        {
            foreach (var key in MacKeeps)
            {
                Assert.NotNull(KeyTable.Fixed(K(key), KeyContext.View, head, KeyPlatform.Mac));
            }
        }
    }

    [Theory]
    [InlineData("F5")]
    [InlineData("F6")]
    [InlineData("Shift+F6")]
    [InlineData("Ctrl+F5")]
    public void F5_and_F6_are_the_browsers_and_the_desktops_to_give(string key)
    {
        Assert.NotNull(KeyTable.Fixed(K(key), KeyContext.View, KeyHead.Browser, KeyPlatform.Windows));
        Assert.NotNull(KeyTable.Fixed(K(key), KeyContext.View, KeyHead.VsCodeViewer, KeyPlatform.Mac));
        Assert.Null(KeyTable.Fixed(K(key), KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows));
    }

    [Fact]
    public void Ctrl_shift_figures_other_than_3_4_and_5_are_free_on_a_mac_desktop()
    {
        Assert.Null(KeyTable.Fixed(K("Ctrl+Shift+2"), KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac));
        Assert.Null(KeyTable.Fixed(K("Ctrl+Shift+3"), KeyContext.View, KeyHead.Desktop, KeyPlatform.Windows));
        Assert.Null(KeyTable.Fixed(K("Ctrl+1"), KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac));
    }

    [Fact]
    public void A_makers_own_key_a_head_now_refuses_is_set_aside_with_another_way_in()
    {
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.Preference, """{"format":1,"changes":[{"command":"view.fit","context":"view","keys":[["F6"]]}]}""");
        var (browser, problems, _) = KeyTable.Read(preferences, new KeyPlace(KeyHead.Browser, KeyPlatform.Windows));
        var aside = Assert.Single(browser.Aside);
        Assert.Equal(K("F6"), aside.Chord);
        Assert.Contains("browser", aside.Why, StringComparison.Ordinal);
        Assert.Equal("a double click of the middle button", browser.OtherWay("view.fit", K("F6")));
        Assert.Contains(problems, p => p.Contains("F6", StringComparison.Ordinal));
        var (desktop, _, _) = KeyTable.Read(preferences, KeyPlace.Default);
        Assert.Empty(desktop.Aside);
        Assert.Equal("F6", desktop.Shown("view.fit"));
    }

    // ----- New shadowings: a set's key in sketch mode over a key of the view's, each named in C15

    [Fact]
    public void The_view_keys_a_sets_sketching_keys_hide_in_sketch_mode_are_those_C15_names()
    {
        var shadowed = new List<string>();
        foreach (var set in KeySets.All)
        {
            var table = KeyTable.For(KeyPlace.Default, set);
            foreach (var row in table.Rows.Where(r => r.Source == KeySource.Set && r.Context == KeyContext.Sketching))
            {
                // Only where Swarf's own sketch mode had no key of its own there: those it hid already.
                if (SwarfKeys.Rows.Any(r => r.Context == KeyContext.Sketching && r.Chord == row.Chord))
                {
                    continue;
                }

                foreach (var under in table.Rows.Where(r => r.Context == KeyContext.View && r.Chord == row.Chord && r.Command != row.Command))
                {
                    shadowed.Add($"{set.Name} {row.Chord.Text} {under.Command}");
                }
            }
        }

        // Onshape's I (coincident) and Shift+M (midpoint) over measuring, as its table says, and its Shift+I, which stays
        // Pattern in a line in a sketch over its own Isolate in the view.
        Assert.Equal(["onshape I measure.pin", "onshape Shift+I view.isolate", "onshape Shift+M measure.clear"], shadowed.Order(StringComparer.Ordinal));
    }

    // ----- Layers: the maker's own over the set

    private static KeyTable Mine(KeySet set, string changes)
    {
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.Preference, changes);
        preferences.Set(KeyTable.SetPreference, set.Name);
        return KeyTable.Read(preferences, KeyPlace.Default).Table;
    }

    [Fact]
    public void The_makers_own_keys_win_over_the_set_and_going_back_to_swarfs_own_keeps_them()
    {
        // The maker gave F to Hide or show what's picked, in Swarf's own (where F is Fit all's).
        var table = Mine(KeySet.Swarf, """{"format":1,"changes":[{"command":"view.hide-picked","context":"view","keys":[["F"]]}]}""");
        var fusion = table.WithSet(Set("fusion"));
        Assert.Equal("view.hide-picked", fusion.Find(K("F"), new KeyLookup([KeyContext.View, KeyContext.Everywhere], true, false))!.Command);
        Assert.Contains(fusion.Displaced, d => d.Command == "op.fillet" && d.Chord == K("F"));
        var back = fusion.WithSet(KeySet.Swarf);
        Assert.Equal(table.Changes, back.Changes);
        Assert.Empty(fusion.Clashes(KeySet.Swarf)); // Swarf's own has no keys of its own to clash
    }

    [Fact]
    public void A_clash_is_found_both_ways_and_answered_one_key_at_a_time()
    {
        // (a) F given to Hide or show what's picked, which Fusion's set gives Fillet; (b) Fit all's keys changed to J,
        // leaving out Fusion's F6.
        var table = Mine(KeySet.Swarf, """
            {"format":1,"changes":[{"command":"view.fit","context":"view","keys":[["J"]]},{"command":"view.hide-picked","context":"view","keys":[["F"]]}]}
            """);
        var clashes = table.Clashes(Set("fusion"));
        Assert.Equal(2, clashes.Count);
        var taken = Assert.Single(clashes, c => c.Holder is not null);
        Assert.Equal(("op.fillet", "view.hide-picked", K("F")), (taken.SetRow.Command, taken.Holder, taken.SetRow.Chord));
        var left = Assert.Single(clashes, c => c.Holder is null);
        Assert.Equal(("view.fit", K("F6")), (left.SetRow.Command, left.SetRow.Chord));

        // Keep mine: the set, the maker's keys as they were.
        var kept = table.WithSet(Set("fusion"));
        Assert.Equal("J", kept.Shown("view.fit"));
        Assert.Equal("Shift+F", kept.Shown("op.fillet"));

        // The set's, one at a time: only that key moves.
        var a = kept.UseTheSets(taken);
        Assert.Equal("Shift+F or F", a.Shown("op.fillet"));
        Assert.Null(a.Shown("view.hide-picked"));
        Assert.Equal("J", a.Shown("view.fit"));
        var b = kept.UseTheSets(left);
        Assert.Equal("J or F6", b.Shown("view.fit"));
        Assert.Equal("F", b.Shown("view.hide-picked"));
        Assert.Empty(a.UseTheSets(left).Clashes(Set("fusion")));
    }

    [Fact]
    public void A_change_that_comes_back_to_the_sets_keys_is_forgotten_whatever_their_order()
    {
        var table = KeyTable.For(KeyPlace.Default, Set("fusion")).With("op.fillet", KeyContext.View, [K("F"), K("Shift+F")]);
        Assert.Empty(table.Changes);
        Assert.Equal("Shift+F or F", table.SetKeys("op.fillet"));
    }

    // ----- Kept on this machine: the set's name and the maker's changes, never a copy of the set

    [Fact]
    public void The_preferences_keep_the_sets_name_and_the_makers_changes_never_the_set()
    {
        var preferences = new MemoryPreferences();
        KeyTable.For(KeyPlace.Default, Set("onshape")).Write(preferences);
        Assert.Equal("onshape", preferences.Get(KeyTable.SetPreference));
        Assert.Equal("", preferences.Get(KeyTable.Preference));

        var changed = KeyTable.Read(preferences, KeyPlace.Default).Table.With("view.fit", KeyContext.View, [K("J")]);
        changed.Write(preferences);
        Assert.Equal("""{"format":1,"changes":[{"command":"view.fit","context":"view","keys":[["J"]]}]}""", preferences.Get(KeyTable.Preference));
        Assert.Equal("onshape", KeyTable.Read(preferences, KeyPlace.Default).Table.KeySet.Name);
    }

    [Fact]
    public void A_later_fix_to_a_set_reaches_a_maker_whose_preferences_are_untouched()
    {
        // The same maker's change over two versions of one set: the set's rows come from the set, never the preferences.
        var before = KeySets.Read("fusion", """{"format":1,"set":"fusion","program":"Fusion","keys":[{"command":"view.fit","context":"view","keys":[["F6"]],"why":"w"}]}""", KeySets.Known);
        var after = KeySets.Read("fusion", """{"format":1,"set":"fusion","program":"Fusion","keys":[{"command":"view.fit","context":"view","keys":[["F7"]],"why":"w"}]}""", KeySets.Known);
        var change = KeyTable.For(KeyPlace.Default, before).With("op.fillet", KeyContext.View, [K("J")]);
        Assert.Equal("F or F6", change.Shown("view.fit"));
        Assert.Equal("F or F7", change.WithSet(after).Shown("view.fit"));
        Assert.Equal("J", change.WithSet(after).Shown("op.fillet"));
    }

    [Fact]
    public void A_set_swarf_hasnt_got_is_said_swarfs_own_used_and_its_name_kept()
    {
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.SetPreference, "creo");
        var (table, problems, _) = KeyTable.Read(preferences, KeyPlace.Default);
        Assert.True(table.KeySet.IsSwarfsOwn);
        Assert.Contains(problems, p => p.Contains("“creo”", StringComparison.Ordinal));
        table.Write(preferences);
        Assert.Equal("creo", preferences.Get(KeyTable.SetPreference));
    }

    // ----- Loud loading: a set's file that can't be used, row by row

    [Theory]
    [InlineData("""{"command":"view.fit-everything","context":"view","keys":[["F6"]],"why":"w"}""", "a command Swarf hasn't got")]
    [InlineData("""{"command":"view.fit","context":"view","keys":[["Hyper+F"]],"why":"w"}""", "isn't a key Swarf knows")]
    [InlineData("""{"command":"view.fit","context":"the-moon","keys":[["F6"]],"why":"w"}""", "isn't a place")]
    [InlineData("""{"command":"view.fit","context":"text-box","keys":[["F6"]],"why":"w"}""", "isn't a place")]
    [InlineData("""{"command":"view.fit","context":"view","keys":[["Esc"]],"why":"w"}""", "fixed wherever Swarf runs")]
    [InlineData("""{"command":"view.fit","context":"everywhere","keys":[["J"]],"why":"w"}""", "one character, given everywhere")]
    [InlineData("""{"command":"view.fit","context":"view","keys":[["F"]],"why":"w"}""", "in Swarf's own keys already")]
    [InlineData("""{"command":"view.fit","context":"view","keys":[["V","F"]],"why":"w"}""", "a key after a key")]
    [InlineData("""{"command":"view.fit","context":"view","keys":[["F6"]]}""", "its keys and why")]
    public void A_row_a_set_cant_use_is_said_and_the_rest_of_the_set_loads(string bad, string said)
    {
        var set = KeySets.Read("fusion", $$"""{"format":1,"set":"fusion","program":"Fusion","keys":[{{bad}},{"command":"op.fillet","context":"view","keys":[["F"]],"why":"w"}]}""",
                               KeySets.Known);
        Assert.Contains(said, Assert.Single(set.Problems), StringComparison.Ordinal);
        Assert.Equal("view F op.fillet", Row(Assert.Single(set.Rows)));
    }

    [Fact]
    public void A_key_given_twice_in_a_set_keeps_the_first_and_says_the_second()
    {
        var set = KeySets.Read("fusion", """
            {"format":1,"set":"fusion","program":"Fusion","keys":[{"command":"op.fillet","context":"view","keys":[["F"]],"why":"w"},
             {"command":"view.peel","context":"view","keys":[["F6"],["F"]],"why":"w"}]}
            """, KeySets.Known);
        Assert.Contains("given to op.fillet and view.peel", Assert.Single(set.Problems), StringComparison.Ordinal);
        Assert.Equal(["view F op.fillet"], set.Rows.Select(Row)); // the second entry whole, F6 included, isn't half used
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"format":2,"set":"fusion","program":"Fusion","keys":[]}""")]
    [InlineData("""{"format":1,"set":"onshape","program":"Onshape","keys":[]}""")]
    public void A_sets_file_that_cant_be_read_is_said_and_gives_no_keys(string json)
    {
        var set = KeySets.Read("fusion", json, KeySets.Known);
        Assert.Empty(set.Rows);
        Assert.Contains("couldn't be read", Assert.Single(set.Problems), StringComparison.Ordinal);
    }
}
