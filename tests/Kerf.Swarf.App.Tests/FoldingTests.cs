using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Collapsing and expanding rows' blocks (C8, folding): a sheet opens collapsed, and the selected row is always
/// in sight.</summary>
public sealed class FoldingTests
{
    private static readonly Registry Registry = Registry.Default;

    /// <summary>The spacer example, opened: two objects (inputs and derived) and four rows after them. Each call makes
    /// new row ids.</summary>
    private static AppState Spacer() => Commands.Opened(Examples.Spacer(), "spacer.swarf");

    private static Row Inputs(AppState s) => s.Sheet.Rows[0];

    private static Row Length(AppState s) => Inputs(s).Block("properties")!.Rows[0];

    [Fact]
    public void A_sheet_opens_with_every_row_collapsed()
    {
        var s = Spacer();
        Assert.Empty(s.Expanded);
        Assert.Equal(s.Sheet.Rows.Select(r => r.Id), Tree.Showing(s).Select(r => r.Id)); // only the top level
        Assert.Empty(Commands.New().Expanded);
    }

    [Fact]
    public void A_row_added_with_blocks_starts_expanded_to_be_filled()
    {
        var s = Commands.AddRow(Spacer(), Registry, Flow.For);
        Assert.Contains(s.Selected!.Value, s.Expanded);

        var plain = Commands.AddRow(s, Registry, "part.box");
        Assert.DoesNotContain(plain.Selected!.Value, plain.Expanded);
    }

    [Fact]
    public void Selecting_a_row_inside_a_collapsed_block_expands_what_holds_it()
    {
        var s = Spacer();
        var length = Length(s).Id;
        Assert.Contains(Inputs(s).Id, Commands.Reveal(Commands.Select(s, length)).Expanded);
        Assert.Same(s, Commands.Reveal(s)); // nothing hidden is selected: nothing changes

        // The store does it after every command, however the row was selected.
        var store = new AppStore(a => a());
        store.Dispatch(_ => s);
        store.Dispatch(st => Commands.Select(st, length));
        Assert.Contains(Inputs(s).Id, store.State.Expanded);
    }

    [Fact]
    public void Collapsing_the_row_holding_the_selection_selects_it()
    {
        var spacer = Spacer();
        var s = Commands.Reveal(Commands.Select(spacer, Length(spacer).Id));
        var folded = Commands.Expand(s, Inputs(s).Id, false);
        Assert.DoesNotContain(Inputs(s).Id, folded.Expanded);
        Assert.Equal(Inputs(s).Id, folded.Selected);

        // A row elsewhere keeps its selection.
        var other = Commands.Expand(Commands.Select(s, s.Sheet.Rows[2].Id), Inputs(s).Id, false);
        Assert.Equal(s.Sheet.Rows[2].Id, other.Selected);
    }

    [Fact]
    public void Expand_and_collapse_every_row()
    {
        var s = Spacer();
        var all = Commands.ExpandAll(s);
        Assert.Equal(new HashSet<RowId> { Inputs(s).Id, s.Sheet.Rows[1].Id }, all.Expanded);

        var selected = Commands.Select(all, Length(s).Id);
        var folded = Commands.CollapseAll(selected);
        Assert.Empty(folded.Expanded);
        Assert.Equal(Inputs(s).Id, folded.Selected); // the outermost row holding it
    }

    [Fact]
    public void Up_and_down_skip_a_collapsed_rows_blocks()
    {
        var spacer = Spacer();
        var s = Commands.Select(spacer, Inputs(spacer).Id);
        Assert.Equal(s.Sheet.Rows[1].Id, Commands.SelectBy(s, 1).Selected);

        var open = Commands.Expand(s, Inputs(s).Id, true);
        Assert.Equal(Length(s).Id, Commands.SelectBy(open, 1).Selected);
    }

    [Fact]
    public void Left_collapses_the_row_then_goes_up_to_the_row_holding_it()
    {
        var spacer = Spacer();
        var s = Commands.Reveal(Commands.Select(spacer, Length(spacer).Id));
        var up = Commands.CollapseOrUp(s);
        Assert.Equal(Inputs(s).Id, up.Selected); // a plain row: up to its owner, still expanded
        Assert.Contains(Inputs(s).Id, up.Expanded);

        var folded = Commands.CollapseOrUp(up);
        Assert.Equal(Inputs(s).Id, folded.Selected);
        Assert.DoesNotContain(Inputs(s).Id, folded.Expanded);
        Assert.Same(folded, Commands.CollapseOrUp(folded)); // collapsed, at the top: nowhere to go
    }

    [Fact]
    public void A_row_moved_into_a_collapsed_block_stays_in_sight()
    {
        var store = new AppStore(a => a());
        store.Dispatch(_ => Spacer());
        var derived = store.State.Sheet.Rows[1].Id;
        store.Dispatch(st => Commands.Select(st, st.Sheet.Rows[2].Id)); // the plate, after derived
        store.Dispatch(st => Commands.MoveIn(st, st.Selected!.Value));
        Assert.True(store.State.Sheet.Find(store.State.Selected!.Value)!.Owners.Count > 0);
        Assert.Contains(derived, store.State.Expanded);
    }

    [Fact]
    public void Folding_is_how_the_maker_is_looking_not_an_edit()
    {
        var s = Spacer();
        var open = Commands.ExpandAll(s);
        Assert.Same(s.Sheet, open.Sheet);
        Assert.False(open.Dirty);
        Assert.False(open.CanUndo);
    }
}
