using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The palette finds things by the words people bring (PaletteSearch's remarks give the ranking rule): words from other
/// CAD programs and plain English, with typing errors and in any order; and it says plainly what Swarf hasn't got.
/// </summary>
public sealed class PaletteSearchTests
{
    /// <summary>Everything the palette offers outside a sketch, as the main view lists it.</summary>
    private static IReadOnlyList<PaletteItem> Catalogue() =>
        new MainView(new AppStore(OnUi.Post()), new FakeFiles()).PaletteCommands();

    /// <summary>Every operation, those offered only in a sketch too, and every command.</summary>
    private static List<PaletteItem> Everything() =>
    [
        .. Registry.Default.All.Where(o => o.Category != BuiltIn.ExpressionCategory)
            .Select(o => new PaletteItem(o.DisplayName, o.Category, o.Icon, () => { }, Description: o.Documentation, Id: o.Id)),
        .. Catalogue().Where(i => i.Id is null),
    ];

    private static PaletteResult Find(string query) => PaletteSearch.Find(Catalogue(), query);

    /// <summary>The first result for each word a newcomer brings, and the hint when Swarf's word for it differs. The
    /// words "Why" listed in the pull request, the synonyms asked for, typing errors and words out of order.</summary>
    [AvaloniaTheory]
    // Words from other programs that found nothing before.
    [InlineData("pocket", "Extrude", "pocket")]
    [InlineData("boss", "Extrude", "boss")]
    [InlineData("pad", "Extrude", "pad")]
    [InlineData("emboss", "Text", "emboss")]
    [InlineData("engrave", "Text", "engrave")]
    [InlineData("array", "Pattern in a line", "array")]
    [InlineData("subtract", "Cut", "subtract")]
    [InlineData("difference", "Cut", "difference")]
    [InlineData("combine", "Join", "combine")]
    [InlineData("merge", "Join", "merge")]
    [InlineData("add", "Join", "add")]
    [InlineData("bevel", "Chamfer", "bevel")]
    [InlineData("scale", "Scale", null)]
    [InlineData("resize", "Scale", "resize")]
    [InlineData("enlarge", "Scale", "enlarge")]
    [InlineData("shrink", "Scale", "shrink")]
    [InlineData("hollow", "Shell", "hollow")]
    [InlineData("thicken", "Thicken", null)]
    [InlineData("revolve", "Revolve", null)]
    [InlineData("lathe", "Revolve", "lathe")]
    [InlineData("spin", "Revolve", "spin")]
    [InlineData("loft", "Loft", null)]
    [InlineData("blend", "Loft", "blend")]
    [InlineData("sweep", "Sweep", null)]
    [InlineData("pipe", "Sweep", "pipe")]
    [InlineData("mirror", "Mirror", null)]
    [InlineData("flip", "Mirror", "flip")]
    [InlineData("reflect", "Mirror", "reflect")]
    [InlineData("pattern", "Pattern in a line", null)]
    [InlineData("repeat", "Repeat", null)] // the loop's own title comes before the patterns' synonym
    [InlineData("copy", "Copy the node", null)] // rewritten for F4: the clipboard's own command, by its title, before the patterns' synonym
    [InlineData("move", "Move", null)]
    [InlineData("translate", "Move", "translate")]
    [InlineData("rotate", "Rotate", null)]
    [InlineData("turn", "Rotate", "turn")]
    [InlineData("hole", "Hole", null)]
    [InlineData("drill", "Hole", "drill")]
    [InlineData("bore", "Hole", "bore")]
    [InlineData("counterbore", "Hole", "counterbore")]
    [InlineData("countersink", "Hole", "countersink")]
    [InlineData("text", "Text", null)]
    [InlineData("label", "Text", "label")]
    [InlineData("letters", "Text", "letters")]
    [InlineData("sketch", "Sketch", null)]
    [InlineData("draw", "Draw the selected sketch in the view", null)] // a title starting with the word comes first
    [InlineData("2d", "Sketch", "2d")]
    [InlineData("dimension", "Sketch", "dimension")]
    [InlineData("constrain", "Sketch", "constrain")] // a whole synonym before a title that has the word
    [InlineData("size", "Number", "size")]
    [InlineData("cube", "Box", "cube")]
    [InlineData("ball", "Sphere", "ball")]
    [InlineData("slice", "Split", "slice")]
    [InlineData("taper", "Draft", "taper")]
    [InlineData("spiral", "Helix", "spiral")]
    [InlineData("help", "Open the guide", "help")]
    [InlineData("zoom extents", "Fit the model in the view", "zoom extents")] // "zoom" alone finds Zoom in (keys step 2)
    [InlineData("measure", "Pin the measurement", "measure")] // measuring is no longer absent: picking measures
    [InlineData("ruler", "Pin the measurement", "ruler")]
    // Typing errors.
    [InlineData("filet", "Fillet", null)]
    [InlineData("chamfre", "Chamfer", null)]
    [InlineData("extude", "Extrude", null)]
    [InlineData("revovle", "Revolve", null)]
    [InlineData("substract", "Cut", "subtract")]
    // Anywhere in a word, and words in any order.
    [InlineData("rude", "Extrude", null)]
    [InlineData("sketch extrude", "Extrude", "extrude sketch")]
    [InlineData("corners round", "Round corners", null)]
    [InlineData("circle pattern", "Pattern round a circle", null)]
    [InlineData("press pull", "Extrude", "press pull")]
    [InlineData("tapered holes", "Extrude", "tapered holes")]
    // Descriptions, last.
    [InlineData("funnel", "Loft", "funnel")]
    [InlineData("mould", "Draft", "mould")]
    [InlineData("wall thickness", "Shell", "wall thickness")]
    [InlineData("screw", "Hole", "screw hole")]
    public void A_word_people_bring_finds_Swarfs_word_first(string query, string first, string? because)
    {
        var result = Find(query);
        Assert.Null(result.Absent);
        var top = result.Found[0];
        Assert.Equal(first, top.Item.Title);
        Assert.Equal(because, top.Because);
    }

    [AvaloniaFact]
    public void Round_finds_Fillet_third_and_says_why()
    {
        // Titles starting with "round" first, then Fillet, whose synonym is the whole word, saying so; titles that only
        // have "round" further in come after it.
        var found = Find("round").Found;
        Assert.Equal(
            [("Round corners", PaletteTier.TitleStart), ("Rounded rectangle", PaletteTier.TitleStart), ("Fillet", PaletteTier.ExactSynonym),
             ("Pattern round a circle", PaletteTier.Title), ("Full round", PaletteTier.Title)],
            found.Take(5).Select(f => (f.Item.Title, f.Tier)));
        Assert.Equal("matches ‘round’", found[2].Hint);
    }

    [AvaloniaTheory]
    [InlineData("draw", "Sketch", 1)] // after Draw the selected sketch in the view, whose title starts with the word
    [InlineData("size", "Number", 0)]
    [InlineData("constrain", "Sketch", 0)]
    public void A_whole_synonym_comes_before_commands_and_examples_that_only_contain_the_word(string query, string operation, int place)
    {
        var found = Find(query).Found;
        Assert.Equal(operation, found[place].Item.Title);
        Assert.Equal(PaletteTier.ExactSynonym, found[place].Tier);
        Assert.DoesNotContain(found.Take(place), f => f.Item.Title.StartsWith("Example", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void A_synonym_that_starts_other_titles_doesnt_jump_them()
    {
        // "repeat" is Repeat's title and the patterns' synonym; "group" is Group's title and Join's (Tinkercad's)
        // synonym: the title stays first, the synonym's operation next, before titles that only contain it.
        // (Repeat the last command, keys step 2, is a title starting with the word, so it comes before the synonym.)
        Assert.Equal(["Repeat", "Repeat the last command", "Pattern in a line", "Pattern round a circle"], Find("repeat").Found.Take(4).Select(f => f.Item.Title));
        // (Group these, 23 November 2026, is a title starting with the word, which comes before a synonym, as the tiers say.)
        Assert.Equal(["Group", "Group these", "Join"], Find("group").Found.Take(3).Select(f => f.Item.Title));

        // "sketch" is a title and one word of several synonyms ("sketch fillet", "translate sketch"): a word of a longer
        // synonym lifts nothing, so the title stays first.
        var sketch = Find("sketch").Found;
        Assert.Equal("Sketch", sketch[0].Item.Title);
        Assert.DoesNotContain(sketch, f => f.Tier == PaletteTier.ExactSynonym);

        // Two words of one synonym, in any order, are a whole synonym.
        Assert.Equal(PaletteTier.ExactSynonym, Find("pull press").Found[0].Tier);
    }

    [AvaloniaFact]
    public void The_tiers_come_in_order_and_ties_keep_the_catalogues_order()
    {
        // Exact title, then a title starting with it, then the word elsewhere in a title, then a synonym.
        // (F4 added the clipboard's "Cut the node", which starts with the word, after the operations.)
        Assert.Equal(
            [("Cut", PaletteTier.ExactTitle), ("Cut the node", PaletteTier.TitleStart), ("Extrude", PaletteTier.Synonym)],
            Find("cut").Found.Take(3).Select(f => (f.Item.Title, f.Tier)));

        // Equal matches keep the catalogue's order: a line before a circle. "merge" finds Join alone, Union all and Sketch union
        // having gone into it (D12), by its own word and by theirs.
        Assert.Equal(["Pattern in a line", "Pattern round a circle", "Pattern along a path"], Find("array").Found.Select(f => f.Item.Title));
        Assert.Equal(["Join"], Find("merge").Found.Select(f => f.Item.Title));

        // A whole synonym before the start of one ("merge sketches"), as above, and before a description: Rotate
        // ("turn") before Draft (whose description "turns").
        Assert.Equal([PaletteTier.ExactSynonym], Find("merge").Found.Select(f => f.Tier));
        var turn = Find("turn").Found;
        Assert.Equal(PaletteTier.ExactSynonym, turn[0].Tier);
        Assert.Contains(turn, f => f.Item.Title == "Draft" && f.Tier == PaletteTier.Description);
        Assert.True(turn.Select(f => f.Tier).SequenceEqual(turn.Select(f => f.Tier).Order()));

        // A typing error in the title, before a synonym: one Extrude now (D12), where Extrude sketch was a second.
        var extude = Find("extude").Found;
        Assert.Equal(PaletteTier.TitleTypo, extude[0].Tier);
        Assert.Equal("Extrude", extude[0].Item.Title);
    }

    [AvaloniaFact]
    public void The_same_search_always_lists_the_same()
    {
        var catalogue = Catalogue();
        foreach (var query in new[] { "round", "cut", "array", "s", "e", "pattern" })
        {
            var once = PaletteSearch.Find(catalogue, query).Found.Select(f => f.Item.Key).ToList();
            var again = PaletteSearch.Find([.. catalogue], query).Found.Select(f => f.Item.Key).ToList();
            Assert.Equal(once, again);
        }
    }

    [AvaloniaFact]
    public void Short_words_have_no_typing_errors_and_short_synonyms_none_either()
    {
        // "text" is one from "next", "hollow" one from "follow": neither is offered.
        Assert.DoesNotContain(Find("text").Found, f => f.Item.Title == "Next view");
        Assert.DoesNotContain(Find("hollow").Found, f => f.Item.Title == "Sweep");
        Assert.Equal(1, PaletteSearch.Distance("chamfre", "chamfer", 2));
        Assert.Equal(2, PaletteSearch.Distance("spline", "split", 2));
    }

    // ----- What Swarf hasn't got

    [AvaloniaTheory]
    [InlineData("wavefront", new[] { MainView.ImportTitle })]
    [InlineData("trace a picture", new[] { MainView.PictureTitle })]
    [InlineData("joint", new[] { "Assembly" })]
    [InlineData("stretch", new[] { "Scale", "Number" })]
    [InlineData("minkowski", new[] { "Offset", "Hull" })]
    [InlineData("gear", new[] { "New function", "Pattern round a circle" })]
    public void A_word_for_something_Swarf_hasnt_got_says_so_and_offers_only_the_ways_round_it(string query, string[] ways)
    {
        var result = Find(query);
        Assert.NotNull(result.Absent);
        Assert.StartsWith("Swarf", result.Absent.Message, StringComparison.Ordinal);
        Assert.Equal(ways, result.Found.Select(f => f.Item.Title));
    }

    /// <summary>Splines and ellipses, which sketches have now, are found as the sketch tools, by other programs' words too.</summary>
    [AvaloniaTheory]
    [InlineData("spline", "Sketch: Spline")]
    [InlineData("bezier", "Sketch: Spline")]
    [InlineData("ellipse", "Sketch: Ellipse")]
    [InlineData("oval", "Sketch: Ellipse")]
    public void A_spline_and_an_ellipse_are_found_as_the_sketch_tools(string query, string tool)
    {
        var result = Find(query);
        Assert.Null(result.Absent);
        Assert.Equal(tool, result.Found[0].Item.Title);
    }

    /// <summary>What Swarf hasn't got is said as it is today, with no promise ("yet", "soon") that no plan keeps.</summary>
    [Fact]
    public void An_absence_says_what_is_there_and_promises_nothing()
    {
        var promising = PaletteAbsent.Table.Select(a => a.Message)
            .Where(m => System.Text.RegularExpressions.Regex.IsMatch(m, @"\b(yet|soon|will be|coming|for now)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .ToList();
        Assert.True(promising.Count == 0, "These promise what may not come:\n" + string.Join("\n", promising));
    }

    /// <summary>"mate" finds the Assembly, and says as "mates" does that there are no mates.</summary>
    [AvaloniaFact]
    public void Mate_finds_the_Assembly_and_says_there_are_no_mates()
    {
        var mate = Find("mate");
        Assert.Equal("Assembly", mate.Found[0].Item.Title);
        Assert.Contains("no joints or mates", mate.Absent!.Message, StringComparison.Ordinal);
        Assert.Same(Find("mates").Absent, mate.Absent);
        Assert.Null(Find("assemble").Absent);
    }

    [AvaloniaFact]
    public void Thread_finds_the_Thread_and_the_Hole_that_cut_real_threads()
    {
        // Swarf has threads now (22 November 2026): "thread" is no longer something it hasn't got.
        var thread = Find("thread");
        Assert.Null(thread.Absent);
        Assert.Equal("Thread", thread.Found[0].Item.Title);
        Assert.Contains(Find("tapped hole").Found, f => f.Item.Title == "Hole");
        Assert.Contains(Find("heat-set insert").Found, f => f.Item.Title == "Hole");
        Assert.Contains(Find("nut trap").Found, f => f.Item.Title == "Hole");
        Assert.Contains(Find("captive nut").Found, f => f.Item.Title == "Hole");
    }

    [AvaloniaFact]
    public void Taper_finds_the_draft_and_the_extrude_each_said_by_its_own_words()
    {
        // Draft tilts faces a solid has; an Extrude's Taper leans the sides it makes. Both are found, each with its own
        // description, so a maker can tell the two apart.
        var found = Find("taper").Found.Select(f => f.Item).ToList();
        Assert.Contains(found, i => i.Title == "Draft");
        var extrude = Assert.Single(found, i => i.Title == "Extrude");
        Assert.Contains("taper leans the sides", extrude.Description, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void Typing_towards_a_real_word_isnt_taken_for_an_absent_one()
    {
        Assert.Null(Find("spli").Absent); // Split, not "spline"
        Assert.Equal("Split", Find("spli").Found[0].Item.Title);
        Assert.Null(Find("join").Absent); // Join's title, not "joint"
        Assert.Equal("Join", Find("join").Found[0].Item.Title);
    }

    /// <summary>The list can't go stale quietly: once Swarf has something (a title or a synonym matches the word as
    /// typed), the word must come off the absent list.</summary>
    [AvaloniaFact]
    public void No_absent_word_matches_a_real_operation_or_command()
    {
        var everything = Everything();
        var stale = PaletteAbsent.Table.SelectMany(a => a.Words)
            .SelectMany(w => everything.Where(i => PaletteSearch.MatchesExactly(i, w)).Select(i => $"\"{w}\" matches {i.Key}"))
            .ToList();
        Assert.True(stale.Count == 0, "These are no longer absent; take them off PaletteAbsent or reword them: " + string.Join("; ", stale));
    }

    // ----- The tables name what exists

    [AvaloniaFact]
    public void Every_synonym_and_every_way_round_names_something_the_palette_offers()
    {
        var keys = Everything().Select(i => i.Key).ToHashSet(StringComparer.Ordinal);
        // A renamed operation or command leaves its key here naming nothing: say which, so it's renamed here too.
        var missing = PaletteSynonyms.Table.Keys.Concat(PaletteAbsent.Table.SelectMany(a => a.Ways)).Where(k => !keys.Contains(k)).ToList();
        Assert.True(missing.Count == 0, "No operation or command is called: " + string.Join(", ", missing));
    }

    [AvaloniaFact]
    public void Synonyms_are_lower_case_and_not_the_titles_own_words()
    {
        foreach (var (key, synonyms) in PaletteSynonyms.Table)
        {
            Assert.All(synonyms, s => Assert.Equal(s.ToLowerInvariant(), s));
            Assert.Equal(synonyms.Length, synonyms.Distinct().Count());
            var title = Everything().First(i => i.Key == key).Title;
            Assert.DoesNotContain(synonyms, s => string.Equals(s, title, StringComparison.OrdinalIgnoreCase));
        }
    }

    // ----- Speed

    [AvaloniaFact]
    public void Searching_the_whole_catalogue_is_quick()
    {
        // A key press must feel instant. What keeps it so is how much a search does, counted (PaletteSearch.Work: each
        // character split into words, each cell of a typing error's distance), not how long this machine took this
        // minute, which a loaded machine made fail with nothing wrong. A search does the same for each item, whatever
        // else the catalogue holds (twice the catalogue is twice the work), and little for each.
        var everything = Everything();
        string[] queries = ["pocket", "round", "filet", "sketch extrude", "wall thickness", "thread", "x", "chamfre", "export as step", "zzzz", "substract", "counterbore"];
        static long WorkOf(IReadOnlyList<PaletteItem> items, string query)
        {
            PaletteSearch.Work = 0;
            PaletteSearch.Find(items, query);
            return PaletteSearch.Work;
        }

        // Tables made once, on the first search, aren't a search's work.
        PaletteSearch.Find(everything, "warm up");
        var most = 0.0;
        foreach (var query in queries)
        {
            // The catalogue once, twice and three times: each more is the same work, the catalogue's own, as the rest of a
            // search (the words typed, what Swarf hasn't got) is the same for all three.
            var (once, twice, thrice) = (WorkOf(everything, query), WorkOf([.. everything, .. everything], query), WorkOf([.. everything, .. everything, .. everything], query));
            var catalogue = twice - once;
            Assert.True(catalogue > 0, $"\"{query}\" counted no work: the count isn't reached.");
            Assert.Equal(catalogue, thrice - twice);
            var each = catalogue / (double)everything.Count;
            most = Math.Max(most, each);
            TestContext.Current.TestOutputHelper?.WriteLine($"\"{query}\": {catalogue} for {everything.Count} items, {each:F0} an item");
        }

        // About 260 an item at most (2 December 2026, 273 items; well under a millisecond for the whole catalogue on a
        // laptop), nearly all of it splitting titles, categories and synonyms into words. Twice that is a search that has
        // started doing much more for every item: a typing error's distance worked out in full, without giving up once it
        // is too far (576, with "counterbore"). Look at what, rather than raising the bound.
        Assert.True(most <= 500, $"A search did {most:F0} steps of work an item, where about 260 was usual.");
    }

    // ----- Recently used

    [Fact]
    public void Recently_used_keeps_the_newest_first_once_each_and_five_at_most()
    {
        string? list = null;
        foreach (var key in new[] { "op.fillet", "part.box", "op.fillet", "Save", "op.cut", "op.shell", "op.hole", "op.loft" })
        {
            list = Palette.Remember(list, key);
        }

        Assert.Equal(["op.loft", "op.hole", "op.shell", "op.cut", "Save"], Palette.Recent(list));
    }

    [AvaloniaFact]
    public void Recently_used_lead_an_empty_search_and_what_isnt_offered_is_passed_over()
    {
        var catalogue = Catalogue();
        var listed = Palette.RecentFirst(catalogue, "op.fillet\ngeometry.line\npart.box");
        Assert.Equal(["Fillet", "Box"], listed.Take(2).Select(i => i.Title));
        Assert.Equal(catalogue.Count, listed.Count);
        Assert.Equal(catalogue.Where(i => i.Key is not ("op.fillet" or "part.box")), listed.Skip(2));
    }

    [Fact]
    public void A_follow_up_choice_is_matched_by_its_title_alone()
    {
        PaletteItem[] sides = [new("6 sides, a hexagon", "Polygon", "", () => { }), new("8 sides, an octagon", "Polygon", "", () => { })];
        Assert.Equal(["8 sides, an octagon"], PaletteSearch.Find(sides, "8", catalogue: false).Found.Select(f => f.Item.Title));
        Assert.Null(PaletteSearch.Find(sides, "thread", catalogue: false).Absent);
    }
}
