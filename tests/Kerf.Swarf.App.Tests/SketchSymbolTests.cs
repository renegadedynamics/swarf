using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Every symbol sketch mode draws is in the app's typeface (Inter, C16), which is the only one the browser has: a symbol
/// it hasn't got is drawn as an empty box there, so the constraint it stands for can't be told (∥, ⊥, ◎, ∈, ⚓ and ⌀ were).
/// </summary>
public sealed class SketchSymbolTests
{
    private static void Drawn(GlyphTypeface inter, string text, string where)
    {
        var missing = text.Where(c => !char.IsWhiteSpace(c) && !inter.CharacterToGlyphMap.TryGetGlyph(c, out _)).ToList();
        Assert.True(missing.Count == 0, $"{where} \"{text}\" has {string.Join(" ", missing)}, which the app's typeface hasn't got.");
    }

    [AvaloniaFact]
    public void Every_constraints_symbol_and_label_is_in_the_apps_typeface()
    {
        var inter = new Typeface(new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter")).GlyphTypeface;
        foreach (var r in SketchCommands.Relations)
        {
            Drawn(inter, r.Label, "The toolbar's label");
        }

        foreach (var symbol in SketchView.Symbols.Values)
        {
            Drawn(inter, symbol, "The view's symbol");
        }

        foreach (var words in SketchCommands.InferenceWords)
        {
            Drawn(inter, words, "The preview's words");
        }

        Drawn(inter, SketchView.DiameterMark + "12", "A diameter's value");
    }
}
