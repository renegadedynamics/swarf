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
        // Fusion's F in a sketch is beyond C15's table: proposed by the directing session (keys step 4, review 1).
        { "fusion", ["view F op.fillet", "view F6 view.fit", "sketching F sketch.fillet", "sketching X sketch.construction", "sketching P sketch.model-edge"] },
        {
            "onshape",
            [
                "view Shift+I view.isolate", "sketching Shift+I sketch.pattern-line", "view Y view.peel", "view Shift+Y view.show-all", "view [ measure.pin",
                "everywhere Alt+C app.palette", "view ` view.list-under", "view Ctrl+Left view.turn-left-5", "view Ctrl+Right view.turn-right-5",
                "view Ctrl+Up view.turn-up-5", "view Ctrl+Down view.turn-down-5", "sketching G sketch.rectangle", "sketching R sketch.centre-rectangle",
                "sketching M sketch.trim", "sketching T sketch.relation-tangent", "sketching U sketch.model-edge", "sketching I sketch.relation-coincident",
                "sketching B sketch.relation-parallel", "sketching Shift+L sketch.relation-perpendicular", "sketching Shift+M sketch.relation-midpoint",
                "sketching Shift+Q sketch.relation-symmetric", "sketching Shift+J sketch.relation-fix", "pointer W view.pointer-box",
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
                "sketching U sketch.rounded-rectangle", "sketching Shift+L sketch.spline", "pointer B view.pointer-box",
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

    // ----- Keys 5: the keys a browser takes, in two tiers

    [Theory]
    // The first tier: never reaches a page (Chromium's reserved commands, Firefox's reserved keys).
    [InlineData("Ctrl+T", true)] [InlineData("Ctrl+Shift+T", true)] [InlineData("Ctrl+N", true)] [InlineData("Ctrl+Shift+N", true)]
    [InlineData("Ctrl+W", true)] [InlineData("Ctrl+Shift+W", true)] [InlineData("Ctrl+Q", true)] [InlineData("Ctrl+Page Up", true)]
    [InlineData("Ctrl+Page Down", true)] [InlineData("Ctrl+F4", true)] [InlineData("Ctrl+Shift+P", true)]
    // The second tier: a page may stop them, but a maker expects the browser's.
    [InlineData("Ctrl+F", false)] [InlineData("F3", false)] [InlineData("Shift+F3", false)] [InlineData("Ctrl+G", false)] [InlineData("Ctrl+Shift+G", false)]
    [InlineData("Ctrl+U", false)] [InlineData("Ctrl+E", false)] [InlineData("Ctrl+=", false)] [InlineData("Ctrl+-", false)] [InlineData("Ctrl+0", false)]
    [InlineData("Ctrl+Shift+I", false)] [InlineData("Ctrl+Shift+J", false)] [InlineData("Ctrl+Shift+C", false)] [InlineData("Ctrl+Shift+B", false)]
    [InlineData("Ctrl+Shift+O", false)] [InlineData("Ctrl+Shift+Delete", false)] [InlineData("Alt+D", false)] [InlineData("Alt+Home", false)] [InlineData("F7", false)]
    public void The_browsers_keys_cant_be_given_there_and_the_first_tier_are_no_keys_at_all(string key, bool never)
    {
        foreach (var head in new[] { KeyHead.Browser, KeyHead.VsCodeViewer })
        {
            foreach (var platform in Enum.GetValues<KeyPlatform>())
            {
                Assert.NotNull(KeyTable.Fixed(K(key), KeyContext.View, head, platform));
                Assert.Equal(never, KeyTable.Unreachable(K(key), head, platform) is not null);
            }
        }

        // On the desktop the browser's own don't apply (a key may still be the window's or the system's).
        Assert.Null(KeyTable.Unreachable(K(key), KeyHead.Desktop, KeyPlatform.Windows));
    }

    [Fact]
    public void A_key_the_browser_never_lets_through_is_no_key_of_swarfs_own_there_and_its_others_stay()
    {
        var browser = KeyTable.For(new KeyPlace(KeyHead.Browser, KeyPlatform.Windows));
        Assert.Null(browser.Shown("file.new"));
        Assert.Equal("Ctrl+N", KeyTable.Defaults.Shown("file.new"));
        // Its quiet variants go with it, and its reason is the browser's, said first (the review, round 1).
        Assert.DoesNotContain(browser.Rows, r => r.Command == "file.new");
        Assert.Contains("never lets a page have", KeyTable.Fixed(K("Ctrl+N"), KeyContext.Everywhere, KeyHead.Browser, KeyPlatform.Windows), StringComparison.Ordinal);
        Assert.Contains("window's own", KeyTable.Fixed(K("Ctrl+N"), KeyContext.Everywhere, KeyHead.Desktop, KeyPlatform.Windows), StringComparison.Ordinal);
        Assert.Equal("Ctrl+N", Assert.Single(browser.NeverHere("file.new")).Chord.Text);
        Assert.Empty(KeyTable.Defaults.NeverHere("file.new"));
        // The second tier's keys of Swarf's own still act there, fixed (as Ctrl+D always was).
        Assert.Equal("Ctrl+G", browser.Shown("node.group"));
        Assert.True(browser.IsFixed(browser.Of("node.group").Single()));
        Assert.False(KeyTable.Defaults.IsFixed(KeyTable.Defaults.Of("node.group").Single()));
        // A Mac's browser: Cmd with the arrows and the brackets are Back and Forward, Cmd+Shift+[ and ] and Cmd+Option with
        // the arrows its tabs.
        Assert.NotNull(KeyTable.Fixed(K("Ctrl+["), KeyContext.View, KeyHead.Browser, KeyPlatform.Mac));
        Assert.Null(KeyTable.Fixed(K("Ctrl+["), KeyContext.View, KeyHead.Desktop, KeyPlatform.Mac));
        Assert.NotNull(KeyTable.Unreachable(K("Ctrl+Shift+]"), KeyHead.Browser, KeyPlatform.Mac));
        Assert.NotNull(KeyTable.Unreachable(K("Ctrl+Alt+Left"), KeyHead.Browser, KeyPlatform.Mac));
        Assert.Null(KeyTable.Unreachable(K("Ctrl+Alt+Left"), KeyHead.Browser, KeyPlatform.Windows)); // the roll's stand-in there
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

    // ----- What a set's key in a narrower context hides of a wider one's, each said on the keys page

    public static TheoryData<string, string[]> Hides => new()
    {
        { "fusion", ["F op.fillet"] },
        { "onshape", ["G view.model-behind", "I measure.pin", "M op.move", "Shift+I view.isolate", "Shift+M measure.clear", "T select.smooth-run"] },
        { "solidworks", ["Space app.palette"] },
        { "freecad", ["N view.face-on", "S app.palette", "Space app.palette", "T select.smooth-run"] },
    };

    [Theory]
    [MemberData(nameof(Hides))]
    public void What_a_sets_narrower_key_hides_of_a_wider_one_is_listed_to_be_said(string name, string[] hidden)
    {
        var table = KeyTable.For(KeyPlace.Default, Set(name));
        Assert.Equal(hidden.Order(StringComparer.Ordinal), table.Hidden.Where(h => !h.Hidden.Quiet).Select(h => $"{h.By.Chord.Text} {h.Hidden.Command}").Order(StringComparer.Ordinal));
        Assert.All(table.Hidden, h => Assert.Equal(KeySource.Set, h.By.Source));
    }

    [Theory]
    [InlineData("fusion")]
    [InlineData("onshape")]
    [InlineData("solidworks")]
    [InlineData("freecad")]
    public void No_key_of_a_set_turns_a_working_key_in_sketch_mode_into_an_operation_that_refuses_there(string name)
    {
        // In sketch mode an operation says to finish the sketch first: a set's key in the view mustn't reach one where
        // Swarf's own key reached something that works there, unless the set gives the key a row of sketch mode's.
        var sketching = new KeyLookup([KeyContext.Sketching, KeyContext.View, KeyContext.Everywhere], ModelFocused: true, BackspaceDeletes: false, ViewFocused: true);
        var set = KeyTable.For(KeyPlace.Default, Set(name));
        foreach (var row in set.Rows.Where(r => r.Source == KeySource.Set && r.Context == KeyContext.View))
        {
            var now = set.Find(row.Chord, sketching)?.Command;
            var before = KeyTable.Defaults.Find(row.Chord, sketching)?.Command;
            var refuses = now is not null && now.StartsWith("op.", StringComparison.Ordinal);
            Assert.False(refuses && before is not null && !before.StartsWith("op.", StringComparison.Ordinal),
                         $"{row.Chord.Text} in sketch mode reached {before}, and now {now}, which refuses there.");
        }
    }

    // ----- Layers: the maker's own, kept as what they add and take away, over Swarf's own and the set

    private static KeyTable Mine(KeySet set, string changes)
    {
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.Preference, changes);
        preferences.Set(KeyTable.SetPreference, set.Name);
        var (table, _, unread) = KeyTable.Read(preferences, KeyPlace.Default);
        Assert.Null(unread);
        Assert.Empty(table.Unread);
        return table;
    }

    private static readonly KeyLookup View = new([KeyContext.View, KeyContext.Everywhere], ModelFocused: true, BackspaceDeletes: false);

    [Fact]
    public void A_key_added_under_a_set_is_kept_as_added_and_going_back_to_swarfs_own_brings_nothing_of_the_set()
    {
        // The review's M2: with Fusion chosen, Y added to Fillet (a key of no command's; K is the keyboard pointer's now);
        // back to Swarf's own, F is Fit all's again.
        var fusion = KeyTable.For(KeyPlace.Default, Set("fusion")).Give("op.fillet", KeyContext.View, K("Y"), add: true);
        var change = Assert.Single(fusion.Changes);
        Assert.Equal(["Y"], change.Add.Select(k => k.Text));
        Assert.Empty(change.Remove);
        Assert.Equal("Shift+F or F or Y", fusion.Shown("op.fillet"));
        var swarf = fusion.WithSet(KeySet.Swarf);
        Assert.Empty(fusion.Clashes(KeySet.Swarf));
        Assert.Equal("Shift+F or Y", swarf.Shown("op.fillet"));
        Assert.Equal("view.fit", swarf.Find(K("F"), View)!.Command);
        Assert.Equal(KeySource.SwarfsOwn, swarf.Find(K("F"), View)!.Source);
        // And back again: the set's F, not a copy of it.
        Assert.Equal("op.fillet", swarf.WithSet(Set("fusion")).Find(K("F"), View)!.Command);
        Assert.Equal(KeySource.Set, swarf.WithSet(Set("fusion")).Find(K("F"), View)!.Source);
    }

    [Fact]
    public void Keep_mine_leaves_no_key_dead_a_set_takes_swarfs_own_only_with_a_key_still_in_force()
    {
        // The review's M1: Fillet's keys made Shift+F and Y, then Fusion chosen, Keep mine: F is Fillet's (the set's, as
        // the maker took nothing of it away), and never a key of nobody's.
        var table = KeyTable.Defaults.Give("op.fillet", KeyContext.View, K("Y"), add: true).WithSet(Set("fusion"));
        Assert.Equal("op.fillet", table.Find(K("F"), View)!.Command);

        // The maker taking the set's F away from Fillet gives Swarf's own F back to Fit all, never leaves it dead.
        var taken = table.Without("op.fillet", KeyContext.View, K("F"));
        Assert.Equal("view.fit", taken.Find(K("F"), View)!.Command);
        Assert.DoesNotContain(taken.GivenAway, g => g.Lost.Chord == K("F"));

        // Onshape's M when Trim was changed: M is Trim's, Mirror's M taken only while Trim has it.
        var onshape = KeyTable.Defaults.Give("sketch.trim", KeyContext.Sketching, K("Shift+K"), add: false).WithSet(Set("onshape"));
        var inSketch = new KeyLookup([KeyContext.Sketching, KeyContext.View, KeyContext.Everywhere], true, false);
        Assert.Equal("sketch.trim", onshape.Find(K("M"), inSketch)!.Command);
        Assert.Equal("sketch.mirror", onshape.Without("sketch.trim", KeyContext.Sketching, K("M")).Find(K("M"), inSketch)!.Command);
    }

    [Fact]
    public void Giving_a_sets_key_to_another_command_takes_it_from_swarfs_own_beneath_too()
    {
        // F given to Hide or show what's picked under Fusion: taken from Fillet (the set's) and Fit all (Swarf's own,
        // beneath it), so nothing is displaced and nothing said at start.
        var table = KeyTable.For(KeyPlace.Default, Set("fusion")).Give("view.hide-picked", KeyContext.View, K("F"), add: false);
        Assert.Equal("view.hide-picked", table.Find(K("F"), View)!.Command);
        Assert.Empty(table.Displaced);
        Assert.Equal("view.hide-picked", table.WithSet(KeySet.Swarf).Find(K("F"), View)!.Command);
        // Going back to Swarf's own, whose F is Fit all's, asks: Fit all never lost F before the maker's eyes.
        var asked = Assert.Single(table.Clashes(KeySet.Swarf));
        Assert.Equal(("view.fit", "view.hide-picked", true), (asked.Row.Command, asked.Holder, asked.Removed));
    }

    // Three clashes of Fusion's F with the maker's keys made under Swarf's own: (a) F given to Hide or show what's
    // picked; (b) Fillet's F taken away; both at once (the review's S3).
    private const string GivenOnly = """{"format":2,"changes":[{"command":"view.fit","context":"view","remove":[["F"]]},{"command":"view.hide-picked","context":"view","add":[["F"]]}]}""";
    private const string RemovedOnly = """{"format":2,"changes":[{"command":"op.fillet","context":"view","remove":[["F"]]}]}""";
    private const string Both = """{"format":2,"changes":[{"command":"op.fillet","context":"view","remove":[["F"]]},{"command":"view.fit","context":"view","remove":[["F"]]},""" +
                                """{"command":"view.hide-picked","context":"view","add":[["F"]]}]}""";

    [Theory]
    [InlineData(GivenOnly, "view.hide-picked", false, "view.hide-picked")]
    [InlineData(RemovedOnly, null, true, "view.fit")]
    [InlineData(Both, "view.hide-picked", true, "view.hide-picked")]
    public void A_clash_of_either_kind_or_both_is_asked_once_and_keep_mine_or_use_the_sets_moves_only_that_key(string changes, string? holder, bool removed, string fKept)
    {
        var table = Mine(KeySet.Swarf, changes);
        var clash = Assert.Single(table.Clashes(Set("fusion")));
        Assert.Equal(("op.fillet", K("F"), holder, removed), (clash.Row.Command, clash.Row.Chord, clash.Holder, clash.Removed));

        // Keep mine: the maker's as they were, F never dead.
        var kept = table.WithSet(Set("fusion"));
        Assert.Equal(fKept, kept.Find(K("F"), View)!.Command);
        Assert.Null(kept.Clash());

        // Use the set's: F is Fillet's, and nobody else's.
        var used = kept.UseTheSets(clash);
        Assert.Equal("op.fillet", used.Find(K("F"), View)!.Command);
        Assert.Null(used.Clash());
        Assert.DoesNotContain(used.Rows, r => r.Chord == K("F") && r.Context == KeyContext.View && r.Command != "op.fillet");
        Assert.Empty(table.WithSet(KeySet.Swarf).UseTheSets(clash).WithSet(Set("fusion")).Clashes(Set("fusion")));
    }

    [Fact]
    public void Going_back_to_swarfs_own_asks_too_where_the_makers_key_keeps_swarfs_own_out()
    {
        // Given on the keys page under Fusion, X is taken from Construction and from Extend beneath it (so nothing is
        // displaced there); Extend never had X before the maker's eyes, so going back to Swarf's own asks about it.
        var given = KeyTable.For(KeyPlace.Default, Set("fusion")).Give("sketch.offset", KeyContext.Sketching, K("X"), add: true);
        Assert.Empty(given.Displaced);
        var asked = Assert.Single(given.Clashes(KeySet.Swarf));
        Assert.Equal(("sketch.extend", "sketch.offset", true), (asked.Row.Command, asked.Holder, asked.Removed));
        var sketching = new KeyLookup([KeyContext.Sketching, KeyContext.View, KeyContext.Everywhere], true, false);
        Assert.Equal("sketch.offset", given.WithSet(KeySet.Swarf).Find(K("X"), sketching)!.Command);
        Assert.Equal("sketch.extend", given.WithSet(KeySet.Swarf).UseTheSets(asked).Find(K("X"), sketching)!.Command);

        // Kept only as added (as a hand or an older Swarf might have written it): back to Swarf's own, whose X is
        // Extend's, the maker's X would keep Extend's out, so it's asked.
        var fusion = Mine(Set("fusion"), """{"format":2,"changes":[{"command":"sketch.offset","context":"sketching","add":[["X"]]}]}""");
        var clash = Assert.Single(fusion.Clashes(KeySet.Swarf));
        Assert.Equal(("sketch.extend", "sketch.offset", false, KeySource.SwarfsOwn), (clash.Row.Command, clash.Holder, clash.Removed, clash.Row.Source));
        Assert.Equal("sketch.offset", fusion.WithSet(KeySet.Swarf).Find(K("X"), sketching)!.Command);
        Assert.Equal("sketch.extend", fusion.WithSet(KeySet.Swarf).UseTheSets(clash).Find(K("X"), sketching)!.Command);
    }

    // The maker's changes the sweep tries: for every key of every set, given to another command, taken from its own
    // command, and both; and the set's commands given another key.
    private static IEnumerable<(string Name, Func<KeyTable, KeyTable> Change)> MakerChanges()
    {
        foreach (var row in KeySets.All.SelectMany(s => s.Rows).DistinctBy(r => (r.Chord, r.Context, r.Command)))
        {
            var other = row.Context == KeyContext.Sketching ? "sketch.slot" : row.Context == KeyContext.View ? "view.hide-picked" : "help.about";
            yield return ($"{row.Chord.Text} to {other}", t => t.Give(other, row.Context, row.Chord, add: true));
            yield return ($"{row.Chord.Text} from {row.Command}", t => t.Without(row.Command, row.Context, row.Chord));
            yield return ($"{row.Command} changed to Ctrl+Alt+J", t => t.Give(row.Command, row.Context, K("Ctrl+Alt+J"), add: false));
        }
    }

    [Fact]
    public void No_key_is_ever_dead_or_doubled_across_every_set_and_a_sweep_of_the_makers_changes_either_answer()
    {
        var failures = new List<string>();
        foreach (var from in KeySets.All)
        {
            foreach (var (name, change) in MakerChanges())
            {
                var made = change(KeyTable.For(KeyPlace.Default, from));
                foreach (var to in KeySets.All)
                {
                    var clashes = made.Clashes(to);
                    foreach (var (answer, table) in new[] { ("keep mine", made.WithSet(to)), ("use theirs", clashes.Aggregate(made.WithSet(to), (t, c) => t.UseTheSets(c))) })
                    {
                        var where = $"{from.Name} → {to.Name}, {name}, {answer}";
                        if (table.Clash() is { } two)
                        {
                            failures.Add($"{where}: {two}");
                        }

                        // Dead: a key that would act with no change of the maker's acts for nobody, though the maker took
                        // it from nobody.
                        foreach (var row in table.SetRows.Where(r => !table.Rows.Any(n => n.Chord == r.Chord && n.Context == r.Context) &&
                                                                     !table.Removed.Any(m => m.Chord == r.Chord && m.Context == r.Context)))
                        {
                            failures.Add($"{where}: {row.Chord.Text} ({row.Context}) acts for nobody");
                        }

                        // A key of Swarf's own is taken only by a key of the set's still in force.
                        foreach (var g in table.GivenAway.Where(g => !table.Rows.Contains(g.Taker)))
                        {
                            failures.Add($"{where}: {g.Lost.Chord.Text} taken from {g.Lost.Command} by {g.Taker.Command}, which hasn't it");
                        }

                        if (answer == "use theirs")
                        {
                            foreach (var c in clashes.Where(c => !table.Rows.Any(r => r.Chord == c.Row.Chord && r.Context == c.Row.Context && r.Command == c.Row.Command)))
                            {
                                failures.Add($"{where}: {c.Row.Chord.Text} isn't {c.Row.Command}'s after using theirs");
                            }
                        }
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures.Take(20)));
    }

    [Fact]
    public void A_change_that_comes_back_to_the_layers_keys_is_forgotten()
    {
        var table = KeyTable.For(KeyPlace.Default, Set("fusion")).With("op.fillet", KeyContext.View, [K("F"), K("Shift+F")]);
        Assert.Empty(table.Changes);
        Assert.Equal("Shift+F or F", table.SetKeys("op.fillet"));
        Assert.Empty(table.Give("op.fillet", KeyContext.View, K("J"), add: true).Without("op.fillet", KeyContext.View, K("J")).Changes);
    }

    // ----- Kept on this machine: the set's name and the maker's changes, never a copy of the set

    [Fact]
    public void The_preferences_keep_the_sets_name_and_the_makers_changes_never_the_set()
    {
        var preferences = new MemoryPreferences();
        KeyTable.For(KeyPlace.Default, Set("onshape")).Write(preferences);
        Assert.Equal("onshape", preferences.Get(KeyTable.SetPreference));
        Assert.Equal("", preferences.Get(KeyTable.Preference));

        var changed = KeyTable.Read(preferences, KeyPlace.Default).Table.Give("view.peel", KeyContext.View, K("J"), add: true);
        changed.Write(preferences);
        Assert.Equal("""{"format":2,"changes":[{"command":"view.peel","context":"view","add":[["J"]]}]}""", preferences.Get(KeyTable.Preference));
        Assert.Equal("onshape", KeyTable.Read(preferences, KeyPlace.Default).Table.KeySet.Name);
        Assert.Equal("V or Y or J", KeyTable.Read(preferences, KeyPlace.Default).Table.Shown("view.peel"));
    }

    [Fact]
    public void A_later_fix_to_a_set_reaches_a_command_the_maker_touched()
    {
        // The set's Fit all key fixed from F6 to F7: a maker who added J to Fit all gets F7 beside it, as their change is
        // only J.
        var before = KeySets.Read("fusion", """{"format":1,"set":"fusion","program":"Fusion","keys":[{"command":"view.fit","context":"view","keys":[["F6"]],"why":"w"}]}""", KeySets.Known);
        var after = KeySets.Read("fusion", """{"format":1,"set":"fusion","program":"Fusion","keys":[{"command":"view.fit","context":"view","keys":[["F7"]],"why":"w"}]}""", KeySets.Known);
        var touched = KeyTable.For(KeyPlace.Default, before).Give("view.fit", KeyContext.View, K("J"), add: true);
        Assert.Equal("F or F6 or J", touched.Shown("view.fit"));
        Assert.Equal("F or F7 or J", touched.WithSet(after).Shown("view.fit"));
    }

    [Fact]
    public void Form_1_kept_by_builds_before_is_read_as_changes_over_swarfs_own()
    {
        var table = Mine(KeySet.Swarf, """{"format":1,"changes":[{"command":"view.fit","context":"view","keys":[["Shift+J"]]},{"command":"view.peel","context":"view","keys":[]}]}""");
        Assert.Equal("Shift+J", table.Shown("view.fit"));
        Assert.Null(table.Shown("view.peel"));
        var fit = table.Changes.Single(c => c.Command == "view.fit");
        Assert.Equal(["Shift+J"], fit.Add.Select(k => k.Text));
        Assert.Equal(["F"], fit.Remove.Select(k => k.Text));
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
    [InlineData("""{"command":5,"context":"view","keys":[["F6"]],"why":"w"}""", "its keys and why")]
    [InlineData("""{"command":"view.fit","context":"view","keys":[["F6"]],"why":3}""", "its keys and why")]
    [InlineData("""{"command":"view.fit","context":2,"keys":[["F6"]],"why":"w"}""", "its keys and why")]
    [InlineData("""{"command":"view.fit","context":"view","keys":[[6]],"why":"w"}""", "isn't one key")]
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
    [InlineData("""{"format":"1","set":"fusion","program":"Fusion","keys":[]}""")]
    [InlineData("""{"format":1,"set":7,"program":"Fusion","keys":[]}""")]
    [InlineData("""{"format":1.5,"set":"fusion","program":"Fusion","keys":[]}""")]
    [InlineData("""[]""")]
    public void A_sets_file_that_cant_be_read_is_said_and_gives_no_keys(string json)
    {
        var set = KeySets.Read("fusion", json, KeySets.Known);
        Assert.Empty(set.Rows);
        Assert.Contains("couldn't be read", Assert.Single(set.Problems), StringComparison.Ordinal);
    }

    // ----- Keys 5: remembered Keep mine answers (N2), and what Put back and Reset count (N1)

    private const string FToHide = """{"format":2,"changes":[{"command":"view.hide-picked","context":"view","add":[["F"]]}]}""";

    [Fact]
    public void A_clash_answered_keep_mine_isnt_asked_again_a_different_one_is_and_reset_forgets_them()
    {
        var table = Mine(KeySet.Swarf, FToHide);
        var clash = Assert.Single(table.Clashes(Set("fusion")));
        var kept = table.WithSet(Set("fusion")).KeptOver(Set("fusion"), [clash]);
        Assert.Equal(("fusion", "op.fillet", "view.hide-picked"), (Assert.Single(kept.Kept).Set, kept.Kept[0].Command, kept.Kept[0].Holder));
        Assert.Single(kept.KeptNow);

        // Back to Swarf's own and to Fusion again: not asked again.
        Assert.Empty(kept.WithSet(KeySet.Swarf).Clashes(Set("fusion")));
        // The memory is the answer's alone: a table without it still asks.
        Assert.Single(table.Clashes(Set("fusion")));

        // A different clash (Fusion's F6 for Fit all, which the maker gives Peel too) is asked, the remembered one isn't.
        var more = kept.WithSet(KeySet.Swarf).Give("view.peel", KeyContext.View, K("F6"), add: true);
        var asked = Assert.Single(more.Clashes(Set("fusion")));
        Assert.Equal(("view.fit", K("F6")), (asked.Row.Command, asked.Row.Chord));

        // Answered Use the set's later (the maker's F taken away), the memory no longer holds now, and isn't marked.
        Assert.Empty(kept.UseTheSets(clash).KeptNow);

        // Reset to the set forgets every answer, and Put back on the command forgets its own.
        Assert.Empty(kept.ResetAll().Kept);
        Assert.Empty(kept.Reset("view.hide-picked").Kept);
        Assert.Single(kept.Reset("view.peel").Kept);
    }

    [Fact]
    public void What_the_maker_kept_out_of_the_set_left_isnt_asked_about_on_coming_back()
    {
        // F given to Hide under Swarf's own (Fit all's F taken then, as the keys page asked): to Fusion and back.
        var table = Mine(KeySet.Swarf, FToHide);
        var fusion = table.KeepingWhatIsKeptOut().WithSet(Set("fusion")).KeptOver(Set("fusion"), table.Clashes(Set("fusion")));
        var swarf = Assert.Single(fusion.Kept, k => k.Set == "swarf");
        Assert.Equal(("view.fit", "view.hide-picked", false), (swarf.Command, swarf.Holder, swarf.Removed));
        Assert.Empty(fusion.KeepingWhatIsKeptOut().Clashes(KeySet.Swarf));
        // Without the memory it would be asked (Keys 4's behaviour).
        Assert.Single(table.WithSet(Set("fusion")).Clashes(KeySet.Swarf));
        // Nothing kept out: nothing remembered.
        Assert.Same(KeyTable.Defaults, KeyTable.Defaults.KeepingWhatIsKeptOut());
    }

    [Fact]
    public void Keep_mine_answers_are_kept_on_the_machine_and_an_unreadable_memory_is_said_and_asked_again()
    {
        var preferences = new MemoryPreferences();
        var table = Mine(KeySet.Swarf, FToHide);
        var kept = table.WithSet(Set("fusion")).KeptOver(Set("fusion"), table.Clashes(Set("fusion")));
        kept.Write(preferences);
        Assert.Contains("\"set\":\"fusion\"", preferences.Get(KeyTable.KeptPreference), StringComparison.Ordinal);
        var (read, problems, _) = KeyTable.Read(preferences, KeyPlace.Default);
        Assert.DoesNotContain(problems, p => p.Contains("asks about them again", StringComparison.Ordinal));
        Assert.Equal(kept.Kept, read.Kept);
        Assert.Empty(read.WithSet(KeySet.Swarf).Clashes(Set("fusion")));

        foreach (var bad in new[] { "not json", """{"format":2,"kept":[]}""", """{"format":1,"kept":[{"set":"fusion","key":"Ctrl+Nope","context":"view","command":"x"}]}""" })
        {
            preferences.Set(KeyTable.KeptPreference, bad);
            var (again, said, _) = KeyTable.Read(preferences, KeyPlace.Default);
            Assert.Empty(again.Kept);
            Assert.Contains(said, p => p.Contains("asks about them again", StringComparison.Ordinal));
        }

        kept.ResetAll().Write(preferences);
        Assert.Equal("", preferences.Get(KeyTable.KeptPreference));
    }

    [Fact]
    public void Put_back_and_reset_count_only_commands_whose_keys_in_force_differ_and_say_the_rest_apart()
    {
        // F6 taken from Fit all is Fusion's key: under Swarf's own it changes nothing here, kept for that set.
        var elsewhere = Mine(KeySet.Swarf, """{"format":2,"changes":[{"command":"view.fit","context":"view","remove":[["F6"]]}]}""");
        Assert.False(elsewhere.Differs("view.fit"));
        Assert.Equal((0, 0, 1), Counts(elsewhere.ChangedCommands()));

        // A key the browser refuses: set aside here, kept for where it can act.
        var preferences = new MemoryPreferences();
        preferences.Set(KeyTable.Preference, """{"format":2,"changes":[{"command":"view.fit","context":"view","add":[["F6"]]}]}""");
        var browser = KeyTable.Read(preferences, new KeyPlace(KeyHead.Browser, KeyPlatform.Windows)).Table;
        Assert.False(browser.Differs("view.fit"));
        Assert.Equal((0, 1, 0), Counts(browser.ChangedCommands()));

        // Two changes of one command count once; a toggle's two states are its one command.
        var two = KeyTable.Defaults.Give("view.fit", KeyContext.View, K("Shift+J"), add: true).Give("view.fit", KeyContext.Sketching, K("Shift+K"), add: true)
                          .Give("node.suppress", KeyContext.Everywhere, K("Ctrl+Alt+J"), add: true);
        Assert.True(two.Differs("view.fit"));
        Assert.True(two.Differs("node.unsuppress"));
        Assert.Equal((2, 0, 0), Counts(two.ChangedCommands()));
        Assert.False(two.Differs("view.peel"));
    }

    private static (int, int, int) Counts((IReadOnlyList<string> A, IReadOnlyList<string> B, IReadOnlyList<string> C) c) => (c.A.Count, c.B.Count, c.C.Count);
}
