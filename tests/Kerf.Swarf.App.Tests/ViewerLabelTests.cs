using Avalonia.Headless.XUnit;
using Kerf.Swarf.Viewer.Drawing;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>The viewer's labels (owner, 16 November 2026: blurry and heavy): drawn at the size asked, in a cell the size of
/// its button on screen, rather than stretched to whatever the cell was.</summary>
public sealed class ViewerLabelTests
{
    // How many rows of a cell have any ink: the text's height, near enough.
    private static int InkRows(byte[] rgba, int width, int height, int cell, int cellWidth)
    {
        var rows = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = cell * cellWidth; x < (cell + 1) * cellWidth; x++)
            {
                if (rgba[(y * width + x) * 4 + 3] > 64)
                {
                    rows++;
                    break;
                }
            }
        }

        return rows;
    }

    [AvaloniaFact]
    public void A_label_given_a_size_is_that_size_whatever_its_cell()
    {
        // A toolbar button 92 × 28 at 1× and the same at 2×: the text twice as tall, not stretched to the cell.
        var (one, w1, h1) = AvaloniaLabels.Draw(["Fillet"], 92, 28, 12.5);
        var (two, w2, h2) = AvaloniaLabels.Draw(["Fillet"], 184, 56, 25);
        Assert.Equal((92, 28), (w1, h1));
        var ink1 = InkRows(one, w1, h1, 0, 92);
        var ink2 = InkRows(two, w2, h2, 0, 184);
        Assert.InRange(ink1, 8, 14); // "Fillet" at 12.5 px: about a capital's height
        // Twice as tall, give or take hinting, which rounds small text to whole pixels differently on each system
        // (Linux's made 1× a row taller); a label stretched to its cell would be far off.
        Assert.InRange(ink2, (int)Math.Floor(1.7 * ink1), (int)Math.Ceiling(2.3 * ink1));

        // A taller cell doesn't make the text taller.
        var (tall, w3, h3) = AvaloniaLabels.Draw(["Fillet"], 92, 80, 12.5);
        Assert.Equal(ink1, InkRows(tall, w3, h3, 0, 92));
    }

    [AvaloniaFact]
    public void Without_a_size_the_view_cubes_names_fill_their_cells_as_before()
    {
        var (rgba, w, h) = AvaloniaLabels.Draw(["FRONT"], 128, 128);
        Assert.InRange(InkRows(rgba, w, h, 0, 128), 15, 40);
    }
}
