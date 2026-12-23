using System.Globalization;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.State;

/// <summary>
/// The maker's printer, as the print checks and the view's bed read it: its bed and build height (<see cref="PrinterBed"/>),
/// and its figures for the checks (<see cref="PrintLimits"/>: the nozzle, the thinnest wall, the steepest overhang, the
/// longest bridge). They belong to the printer and its filament, not to any part, so they are preferences, kept on the
/// machine (a file on the desktop, the page's storage in the browser), never in a .swarf file. The one place that reads
/// and keeps them: the app, the command line and the assistants' tools on a file all load a printer from here, so a part
/// is checked against the same figures however it is checked. A named set of printers (a printer's fit profile, after
/// 1.0) would be a list of these.
/// </summary>
public sealed record Printer(PrinterBed Bed, PrintLimits Limits)
{
    /// <summary>The first common printer's bed, and the common figures: what a maker who has chosen nothing is checked against.</summary>
    public static Printer Default { get; } = new(PrinterBed.Common[0], PrintLimits.Default);

    /// <summary>What couldn't be used from the preferences, said plainly, and what is used instead; null if everything could.</summary>
    public string? Problem { get => InWords.Plain(_problem); init => _problem = value; }

    /// <summary>The same with its lengths carried (<see cref="InWords"/>), for words it is said within.</summary>
    public string? ProblemCarrying => _problem;

    private readonly string? _problem;

    /// <summary><see cref="Problem"/> in a document's unit.</summary>
    public string? ProblemIn(NumberUnit unit) => InWords.In(_problem, unit);

    /// <summary>Whether the maker has given any of these figures; if not, they are Swarf's, and the checks say so.</summary>
    public bool Chosen { get; init; }

    /// <summary>The least gap the maker wants between separate parts printed together, in millimetres (Check fit warns
    /// of pairs closer than it): 0.2 mm to start, the figure a thread's allowance starts at, since a printer that needs that
    /// much on a thread's diameter fuses parts printed closer than about that.</summary>
    public double Gap { get; init; } = DefaultGap;

    /// <summary>Whether the maker has given the least gap; if not, it is Swarf's, and Check fit says so.</summary>
    public bool GapChosen { get; init; }

    /// <summary>The least gap to start with, in millimetres.</summary>
    public const double DefaultGap = 0.2;

    /// <summary>The largest least gap, in millimetres.</summary>
    public const double MostGap = 5;

    /// <summary>The largest least gap as a limit said: cut down, so typed it is taken, and to the places a gap of it is said
    /// to (<see cref="FitChecks.Line"/>), so that a gap at the limit never reads over it.</summary>
    public static string MostGapSaid => InWords.Figure(MostGap, "5", 4, up: false);

    /// <summary>Why a least gap can't be used, or null: from 0 to 5 mm.</summary>
    public static string? GapProblem(double v) =>
        v is >= 0 and <= MostGap ? null : $"the least gap must be from {InWords.Figure(0, "0", up: true)} mm to {MostGapSaid} mm; it is {InWords.Figure(v, NumberValue.Format(v), 4)} mm";

    // The preferences' keys: the bed's, as the view has always kept them, and the checks'.
    private const string PrinterKey = "bed.printer", SizeKey = "bed.size", PlacedKey = "bed.origin";
    private const string NozzleKey = "print.nozzle", WallKey = "print.wall", OverhangKey = "print.overhang", BridgeKey = "print.bridge",
                         FirstLayerKey = "print.first-layer", LayerKey = "print.layer", GapKey = "fit.gap";

    /// <summary>
    /// The printer as the preferences have it, anything they don't have as at first. A printer that's no longer in the
    /// list, a size or a figure that doesn't read, is left at the first, and <see cref="Problem"/> says so: never swapped
    /// quietly. Where the bed is put is the printer's own unless the maker chose.
    /// </summary>
    public static Printer Load(IPreferences? preferences)
    {
        if (preferences is null)
        {
            return Default;
        }

        var key = preferences.Get(PrinterKey);
        var first = PrinterBed.Common[0];
        var problems = new List<string>();
        PrinterBed bed;
        if (key is null)
        {
            bed = first;
        }
        else if (key == PrinterBed.Custom)
        {
            var kept = preferences.Get(SizeKey);
            bed = ParseSize(kept) is { } size ? PrinterBed.Own(size.Width, size.Depth, size.Height) : first;
            if (bed == first)
            {
                problems.Add($"Your saved printer size \"{kept}\" doesn't read as one; showing the {first.Name}'s bed.");
            }
        }
        else
        {
            bed = PrinterBed.Find(key) ?? first;
            if (PrinterBed.Find(key) is null)
            {
                problems.Add($"Your saved printer \"{key}\" isn't in this version's list; showing the {first.Name}'s bed.");
            }
        }

        var placed = preferences.Get(PlacedKey) switch { "corner" => BedOrigin.Corner, "centre" => BedOrigin.Centre, _ => bed.Origin };
        double? Figure(string what, string prefKey, string unit)
        {
            // Nothing kept (an empty wall is the nozzle's two lines): Swarf's own.
            if (preferences.Get(prefKey) is not { Length: > 0 } text)
            {
                return null;
            }

            var t = text.Trim();
            if (t.EndsWith(unit, StringComparison.OrdinalIgnoreCase))
            {
                t = t[..^unit.Length].TrimEnd();
            }

            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && PrintLimits.Problem(what, v) is null)
            {
                return v;
            }

            problems.Add($"Your saved {what} \"{text}\" doesn't read as one; checking with Swarf's.");
            return null;
        }

        var limits = PrintLimits.Default;
        var nozzle = Figure("nozzle", NozzleKey, "mm");
        var wall = Figure("wall", WallKey, "mm");
        var overhang = Figure("overhang", OverhangKey, "°");
        var bridge = Figure("bridge", BridgeKey, "mm");
        var firstLayer = Figure("first layer", FirstLayerKey, "mm");
        var layerHeight = Figure("layer height", LayerKey, "mm");
        double? gap = null;
        if (preferences.Get(GapKey) is { Length: > 0 } gapText)
        {
            var t = gapText.Trim();
            t = t.EndsWith("mm", StringComparison.OrdinalIgnoreCase) ? t[..^2].TrimEnd() : t;
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && GapProblem(v) is null)
            {
                gap = v;
            }
            else
            {
                problems.Add($"Your saved least gap \"{gapText}\" doesn't read as one; checking with Swarf's, {InWords.Figure(DefaultGap, NumberValue.Format(DefaultGap))} mm.");
            }
        }

        limits = limits with
        {
            Nozzle = nozzle ?? limits.Nozzle, Wall = wall, Overhang = overhang ?? limits.Overhang, Bridge = bridge ?? limits.Bridge,
            FirstLayer = firstLayer ?? limits.FirstLayer, Layer = layerHeight ?? limits.Layer,
        };
        return new Printer(bed with { Origin = placed }, limits)
        {
            Problem = problems.Count == 0 ? null : string.Join(" ", problems),
            Chosen = key is not null || nozzle is not null || wall is not null || overhang is not null || bridge is not null || firstLayer is not null || layerHeight is not null,
            Gap = gap ?? DefaultGap,
            GapChosen = gap is not null,
        };
    }

    /// <summary>Keeps the printer in the preferences: the bed by its key, which lasts, not its name; each figure the maker
    /// gave; the wall only where it isn't the nozzle's two lines.</summary>
    public void Save(IPreferences preferences)
    {
        SaveBed(preferences, Bed);
        SaveLimits(preferences);
    }

    /// <summary>Keeps a bed alone: by its key, where it is put, and a size of the maker's own.</summary>
    public static void SaveBed(IPreferences preferences, PrinterBed bed)
    {
        preferences.Set(PrinterKey, bed.Key);
        preferences.Set(PlacedKey, bed.Origin == BedOrigin.Corner ? "corner" : "centre");
        if (bed.Key == PrinterBed.Custom)
        {
            preferences.Set(SizeKey, FormatSize(bed.Width, bed.Depth, bed.Height));
        }
    }

    /// <summary>Keeps the figures for the checks alone.</summary>
    public void SaveLimits(IPreferences preferences)
    {
        static string F(double v) => v.ToString(CultureInfo.InvariantCulture);
        preferences.Set(NozzleKey, F(Limits.Nozzle));
        preferences.Set(WallKey, Limits.Wall is { } w ? F(w) : "");
        preferences.Set(OverhangKey, F(Limits.Overhang));
        preferences.Set(BridgeKey, F(Limits.Bridge));
        preferences.Set(FirstLayerKey, F(Limits.FirstLayer));
        preferences.Set(LayerKey, F(Limits.Layer));
    }

    /// <summary>Keeps the least gap alone.</summary>
    public void SaveGap(IPreferences preferences) => preferences.Set(GapKey, Gap.ToString(CultureInfo.InvariantCulture));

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

        var values = parts.Select(Length).ToArray();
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

    /// <summary>The figures the checks use, as the panel and the tools say them: "Prusa MK4 or MK4S, 250 × 210 × 220 mm;
    /// a 0.4 mm nozzle, walls from 0.8 mm, overhangs to 45°, bridges to 10 mm, a first layer of 0.2 mm".</summary>
    public string Describe() => InWords.Plain(Described);

    /// <summary>The same in a document's unit.</summary>
    public string Describe(NumberUnit unit) => InWords.In(Described, unit);

    private string Described =>
        $"{Bed.Describe(InWords.Of)}; a {InWords.Figure(Limits.Nozzle, NumberValue.Format(Limits.Nozzle), 4)} mm nozzle, walls from {InWords.Figure(Limits.WallLimit, NumberValue.Format(Limits.WallLimit), 4)} mm" +
        $"{(Limits.Wall is null ? " (two of its lines)" : "")}, overhangs to {NumberValue.Format(Limits.Overhang)}° from vertical, bridges to {InWords.Figure(Limits.Bridge, NumberValue.Format(Limits.Bridge), 4)} mm, " +
        $"a first layer of {InWords.Figure(Limits.FirstLayer, NumberValue.Format(Limits.FirstLayer), 4)} mm, layers of {InWords.Figure(Limits.Layer, NumberValue.Format(Limits.Layer), 4)} mm";
}
