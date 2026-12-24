using Kerf.Swarf.Scene;
using Kerf.Swarf.State;

namespace Kerf.Swarf.App.Views;

/// <summary>
/// What the view draws round the model: the ground grid, the origin and its axes, and the printer's bed. They belong to
/// the maker, not to the model, so they're preferences, kept between runs (IPreferences: a file on the desktop, the
/// page's storage in the browser) and never saved in a .swarf file. The grid and the origin are on at first; the bed is
/// off, and is a common printer's (by its lasting key, from printers.tsv) or a size of the maker's own, with its
/// front-left corner at the origin or its centre there. The bed is kept and read by <see cref="State.Printer"/>, the one
/// place that holds the printer's figures, so the view's bed and the print checks' are the same.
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
    public string? Problem { get => Core.Values.InWords.Plain(_problem); init => _problem = value; }

    /// <summary><see cref="Problem"/> in a document's unit.</summary>
    public string? ProblemIn(Core.Values.NumberUnit unit) => Core.Values.InWords.In(_problem, unit);

    // Its words, their lengths carried (InWords).
    private readonly string? _problem;

    // The preferences' keys.
    private const string GridKey = "view.grid", OriginKey = "view.origin", BedKey = "view.bed";

    /// <summary>
    /// The surroundings as the preferences have them, anything they don't have as at first. A printer that's no longer in
    /// the list, or a size that doesn't read as one, is left at the first, and <see cref="Problem"/> says so: never
    /// swapped quietly. Where the bed is put is the printer's own unless the maker chose.
    /// </summary>
    public static Surroundings Load(IPreferences preferences)
    {
        bool On(string key, bool otherwise) => preferences.Get(key) switch { "on" => true, "off" => false, _ => otherwise };
        var printer = State.Printer.Load(preferences);
        return new Surroundings
        {
            Grid = On(GridKey, true), Origin = On(OriginKey, true), Bed = On(BedKey, false), Printer = printer.Bed, Problem = printer.ProblemCarrying,
        };
    }

    /// <summary>Keeps these surroundings in the preferences: the printer by its key, which lasts, not its name.</summary>
    public void Save(IPreferences preferences)
    {
        static string OnOff(bool on) => on ? "on" : "off";
        preferences.Set(GridKey, OnOff(Grid));
        preferences.Set(OriginKey, OnOff(Origin));
        preferences.Set(BedKey, OnOff(Bed));
        State.Printer.SaveBed(preferences, Printer);
    }

    /// <summary>"250 x 210 x 220", as a size is kept.</summary>
    public static string FormatSize(float width, float depth, float height) => State.Printer.FormatSize(width, depth, height);

    /// <summary>A size as kept, or null if it isn't three lengths each over 0 and at most 10 m.</summary>
    public static (float Width, float Depth, float Height)? ParseSize(string? text) => State.Printer.ParseSize(text);

    /// <summary>A bed's length in millimetres as typed: a number over 0 and at most 10 m, "mm" allowed after it.</summary>
    public static float? Length(string? text) => State.Printer.Length(text);
}
