using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Swarf's screw table (D18 of docs/format-4.md), every figure pinned to the value and the source it was checked against
/// (20 November 2026), so that none can change by accident: a maker drills and prints to these. A figure changed on
/// purpose changes here too, with where it was checked.
/// <para>
/// Checked against: ISO 273 (medium clearance holes) and ISO 2306 (tapping drills, about the thread's diameter less its
/// pitch); DIN 974-1's counterbores and their depths for ISO 4762 heads, M3 to M12; ASME B18.3.1M's drill and counterbore
/// table for M2 and M2.5 (4.4 and 5.4 mm, as Machinery's Handbook gives it), where DIN 974-1's figure couldn't be confirmed;
/// ISO 10642 and ISO 7046 countersunk heads, their theoretical sharp diameters; the usual free-fit clearance and 75%
/// thread tap drill charts for inch screws (#4-40: #30, 0.1285 in, not #29, 0.136 in, which is #8-32's tapping drill);
/// ASME B18.3's counterbore table for socket head cap screws, whose head height is the screw's diameter; and ASME B18.3's
/// 82° socket flat heads, theoretical sharp (B18.6.3's machine-screw flat heads are smaller: 0.507 in at 1/4).
/// </para>
/// </summary>
public sealed class ScrewTableTests
{
    private const string Metric = "ISO 273 medium clearance; ISO 2306 tapping drill; DIN 974-1 counterbore and its depth, for ISO 4762; " +
                                  "ISO 10642 countersink, the head's theoretical sharp diameter";

    private static string Small(string key, string head) =>
        $"ISO 273 medium clearance; ISO 2306 tapping drill; counterbore from ASME B18.3.1M's drill and counterbore table (DIN 974-1's could not be " +
        $"confirmed for {key}); depth: the head's height, {head} mm (ISO 4762), plus 0.4 mm, as DIN 974-1 adds from M3 to M6; ISO 7046 countersink, " +
        "the head's theoretical sharp diameter (ISO 10642 starts at M3)";

    private const string Inch = "free-fit clearance drill and 75% thread tapping drill, as the common tap and clearance drill charts give them " +
                                "(no standard sets them); counterbore from ASME B18.3's drill and counterbore table, its depth the head's height " +
                                "(ASME B18.3) plus 1/64 in, Swarf's own allowance, to the nearest thousandth; countersink: ASME B18.3 82° socket flat " +
                                "head, the head's theoretical sharp diameter, a little wider than an ASME B18.6.3 machine-screw flat head, which sits " +
                                "just below flush in it";

    // Key, clearance, tap, counterbore, its depth, countersink, its angle (lengths in the row's unit), the unit, and the source.
    public static TheoryData<string, double, double, double, double, double, double, string, string> Rows => new()
    {
        { "M2", 2.4, 1.6, 4.4, 2.4, 4.4, 90, "mm", Small("M2", "2") },
        { "M2.5", 2.9, 2.05, 5.4, 2.9, 5.5, 90, "mm", Small("M2.5", "2.5") },
        { "M3", 3.4, 2.5, 6.5, 3.4, 6.72, 90, "mm", Metric },
        { "M4", 4.5, 3.3, 8, 4.4, 8.96, 90, "mm", Metric },
        { "M5", 5.5, 4.2, 10, 5.4, 11.2, 90, "mm", Metric },
        { "M6", 6.6, 5, 11, 6.4, 13.44, 90, "mm", Metric },
        { "M8", 9, 6.8, 15, 8.6, 17.92, 90, "mm", Metric },
        { "M10", 11, 8.5, 18, 10.6, 22.4, 90, "mm", Metric },
        { "M12", 13.5, 10.2, 20, 12.6, 26.88, 90, "mm", Metric },
        // Head heights 0.112, 0.138, 0.164, 0.190, 0.250, 0.3125 and 0.375 in, each with 1/64 in (0.015625) added.
        { "#4-40", 0.1285, 0.089, 0.219, 0.128, 0.255, 82, "in", Inch },
        { "#6-32", 0.1495, 0.1065, 0.281, 0.154, 0.307, 82, "in", Inch },
        { "#8-32", 0.177, 0.136, 0.3125, 0.18, 0.359, 82, "in", Inch },
        { "#10-24", 0.201, 0.1495, 0.375, 0.206, 0.411, 82, "in", Inch },
        { "1/4-20", 0.266, 0.201, 0.4375, 0.266, 0.531, 82, "in", Inch },
        { "5/16-18", 0.332, 0.257, 0.53125, 0.328, 0.656, 82, "in", Inch },
        { "3/8-16", 0.397, 0.3125, 0.625, 0.391, 0.781, 82, "in", Inch },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void Every_figure_is_the_one_checked_with_its_source(string key, double clearance, double tap, double counterbore, double depth,
                                                                double countersink, double angle, string unit, string source)
    {
        var row = TableLibrary.Swarf.Row(TableKind.Screws, key);
        Assert.NotNull(row);
        Assert.Equal(source, row.Source);
        foreach (var (column, figure) in new[]
                 {
                     ("clearance", clearance), ("tap", tap), ("counterbore", counterbore), ("counterbore-depth", depth), ("countersink", countersink),
                 })
        {
            var (number, written) = row.Values[column].Written;
            Assert.Equal((figure, unit), (number, written!.Key));
        }

        var (degrees, deg) = row.Values["countersink-angle"].Written;
        Assert.Equal((angle, "deg"), (degrees, deg!.Key));
        Assert.Equal(TableKind.Screws.Columns.Count, row.Values.Count);
        Assert.Empty(TableKind.Screws.Doubts(row));
    }

    [Fact]
    public void The_table_has_these_rows_and_no_others() =>
        Assert.Equal(Rows.Select(r => r.Data.Item1), TableLibrary.Swarf.Rows(TableKind.Screws).Select(r => r.Key));

    [Fact]
    public void An_inch_counterbore_is_a_sixty_fourth_deeper_than_its_head_and_a_metric_one_deeper_still()
    {
        // The column's own words: "the head's height, and a little more". A head at its tallest stands proud otherwise.
        foreach (var (key, head) in new[] { ("#4-40", 0.112), ("#6-32", 0.138), ("#8-32", 0.164), ("#10-24", 0.19), ("1/4-20", 0.25), ("5/16-18", 0.3125), ("3/8-16", 0.375) })
        {
            var more = TableLibrary.Swarf.Row(TableKind.Screws, key)!.Number("counterbore-depth") / 25.4 - head;
            Assert.InRange(more, 0.015, 0.0165);
        }
    }

    [Fact]
    public void A_row_whose_figures_give_away_a_slip_is_doubted()
    {
        // 34 typed for 3.4: the clearance is ten times the counterbore, and wider than the tapping hole.
        var row = TableLibrary.Swarf.Row(TableKind.Screws, "M3")!.With("clearance", new Literal(new NumberValue(34, Dimension.Length)));
        Assert.Equal(["M3's counterbore, 6.5 mm, isn't wider than its clearance hole, 34 mm.", "M3's countersink, 6.72 mm, isn't wider than its clearance hole, 34 mm."],
                     TableKind.Screws.Doubts(row).Select(d => Values.InWords.Plain(d)));
        var tight = TableLibrary.Swarf.Row(TableKind.Screws, "M3")!.With("tap", new Literal(new NumberValue(3.4, Dimension.Length)));
        Assert.Equal(["M3's clearance hole, 3.4 mm, isn't wider than its tapping hole, 3.4 mm."], TableKind.Screws.Doubts(tight).Select(d => Values.InWords.Plain(d)));
    }
}
