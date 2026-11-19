using System.Globalization;
using Kerf.Swarf.Viewer;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// What the view draws round the model: the ground grid, the origin and its axes, and the printer's bed. They belong to
/// the maker, not to the model, so they're preferences, kept between runs (IPreferences: a file on the desktop, the
/// page's storage in the browser) and never saved in a .swarf file. The grid and the origin are on at first; the bed is
/// off, and is a common printer's (by its lasting key, from the viewer's printers.tsv) or a size of the maker's own, with
/// its front-left corner at the origin or its centre there.
/// </summary>
public sealed record Surroundings
{
    public bool Grid { get; init; } = true;
    public bool Origin { get; init; } = true;
    public bool Bed { get; init; }

    /// <summary>The printer's bed, whether or not it's shown: the first common one until the maker chooses.</summary>
    public PrinterBed Printer { get; init; } = PrinterBed.Common[0];

    /// <summary>What couldn't be used from the preferences, said plainly (a printer this version doesn't have, a size
    /// that doesn't read), and what's shown instead; null if everything could.</summary>
    public string? Problem { get; init; }

    // The preferences' keys.
    private const string GridKey = "view.grid", OriginKey = "view.origin", BedKey = "view.bed";
    private const string PrinterKey = "bed.printer", SizeKey = "bed.size", PlacedKey = "bed.origin";

    /// <summary>
    /// The surroundings as the preferences have them, anything they don't have as at first. A printer that's no longer in
    /// the list, or a size that doesn't read as one, is left at the first, and <see cref="Problem"/> says so: never
    /// swapped quietly. Where the bed is put is the printer's own unless the maker chose.
    /// </summary>
    public static Surroundings Load(IPreferences preferences)
    {
        bool On(string key, bool otherwise) => preferences.Get(key) switch { "on" => true, "off" => false, _ => otherwise };
        var key = preferences.Get(PrinterKey);
        var first = PrinterBed.Common[0];
        string? problem = null;
        PrinterBed printer;
        if (key is null)
        {
            printer = first;
        }
        else if (key == PrinterBed.Custom)
        {
            var kept = preferences.Get(SizeKey);
            printer = ParseSize(kept) is { } size ? PrinterBed.Own(size.Width, size.Depth, size.Height) : first;
            problem = printer == first ? $"Your saved printer size \"{kept}\" doesn't read as one; showing the {first.Name}'s bed." : null;
        }
        else
        {
            printer = PrinterBed.Find(key) ?? first;
            problem = PrinterBed.Find(key) is null ? $"Your saved printer \"{key}\" isn't in this version's list; showing the {first.Name}'s bed." : null;
        }

        var placed = preferences.Get(PlacedKey) switch { "corner" => BedOrigin.Corner, "centre" => BedOrigin.Centre, _ => printer.Origin };
        return new Surroundings
        {
            Grid = On(GridKey, true), Origin = On(OriginKey, true), Bed = On(BedKey, false), Printer = printer with { Origin = placed },
            Problem = problem,
        };
    }

    /// <summary>Keeps these surroundings in the preferences: the printer by its key, which lasts, not its name.</summary>
    public void Save(IPreferences preferences)
    {
        static string OnOff(bool on) => on ? "on" : "off";
        preferences.Set(GridKey, OnOff(Grid));
        preferences.Set(OriginKey, OnOff(Origin));
        preferences.Set(BedKey, OnOff(Bed));
        preferences.Set(PrinterKey, Printer.Key);
        preferences.Set(PlacedKey, Printer.Origin == BedOrigin.Corner ? "corner" : "centre");
        if (Printer.Key == PrinterBed.Custom)
        {
            preferences.Set(SizeKey, FormatSize(Printer.Width, Printer.Depth, Printer.Height));
        }
    }

    /// <summary>"250 x 210 x 220", as a size is kept.</summary>
    public static string FormatSize(float width, float depth, float height) =>
        string.Join(" x ", new[] { width, depth, height }.Select(v => v.ToString(CultureInfo.InvariantCulture)));

    /// <summary>A size as kept, or null if it isn't three lengths each over 0 and at most 10 m.</summary>
    public static (float Width, float Depth, float Height)? ParseSize(string? text)
    {
        var parts = (text ?? "").Split('x', StringSplitOptions.TrimEntries);
        if (parts.Length != 3)
        {
            return null;
        }

        var values = parts.Select(p => Length(p)).ToArray();
        return values.All(v => v is not null) ? (values[0]!.Value, values[1]!.Value, values[2]!.Value) : null;
    }

    /// <summary>A bed's length in millimetres as typed: a number over 0 and at most 10 m, "mm" allowed after it.</summary>
    public static float? Length(string? text)
    {
        var t = (text ?? "").Trim();
        if (t.EndsWith("mm", StringComparison.OrdinalIgnoreCase))
        {
            t = t[..^2].TrimEnd();
        }

        return float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 && v <= 10_000 && float.IsFinite(v) ? v : null;
    }
}
