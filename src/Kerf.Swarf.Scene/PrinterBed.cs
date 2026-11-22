using System.Globalization;
using System.Numerics;

namespace Kerf.Swarf.Scene;

/// <summary>Where a printer's bed is put against the model's origin: its front-left corner there (where most printers
/// count from), or its centre.</summary>
public enum BedOrigin
{
    Corner,
    Centre,
}

/// <summary>Whether a model, by its size, would print on a bed: a warning if it's too big (what, and by how much), or a
/// quiet note if it fits only turned a quarter turn; neither if it fits as it is.</summary>
public readonly record struct BedFit(string? Problem, string? Note)
{
    public static BedFit Fits => default;
}

/// <summary>
/// A printer's bed and build height, in millimetres, on Z = 0: a preference of the maker's (it belongs to their printer,
/// not to the model). Its front is the model's front, towards −Y (C17). <see cref="Key"/> is what preferences keep; the
/// common ones come from printers.tsv, shipped with the scene.
/// </summary>
public sealed record PrinterBed(string Key, string Name, float Width, float Depth, float Height, BedOrigin Origin = BedOrigin.Corner)
{
    /// <summary>A little slack, so a part exactly the bed's size fits.</summary>
    private const float Slack = 0.01f;

    /// <summary>Where the figures come from (the printer's maker), for the common ones.</summary>
    public string? Source { get; init; }

    /// <summary>The key of a size of the maker's own.</summary>
    public const string Custom = "custom";

    /// <summary>A size of the maker's own.</summary>
    public static PrinterBed Own(float width, float depth, float height, BedOrigin origin = BedOrigin.Corner) =>
        new(Custom, "Your printer", width, depth, height, origin);

    /// <summary>Some common printers' beds, from printers.tsv: enough to start from, with a size of one's own for any
    /// other.</summary>
    public static IReadOnlyList<PrinterBed> Common { get; } = Read();

    /// <summary>A common printer by its key, or null if this version doesn't have it.</summary>
    public static PrinterBed? Find(string? key) => Common.FirstOrDefault(b => b.Key == key);

    private static List<PrinterBed> Read()
    {
        using var stream = typeof(PrinterBed).Assembly.GetManifestResourceStream("Kerf.Swarf.Scene.printers.tsv")
            ?? throw new InvalidOperationException("The list of printers (printers.tsv) isn't in the scene's assembly.");
        using var reader = new StreamReader(stream);
        var beds = new List<PrinterBed>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            // Loud, not wrong: a row that doesn't read is a fault in the shipped file, which the tests find.
            var f = line.Split('\t');
            if (f.Length != 7 || !float.TryParse(f[2], CultureInfo.InvariantCulture, out var w) ||
                !float.TryParse(f[3], CultureInfo.InvariantCulture, out var d) || !float.TryParse(f[4], CultureInfo.InvariantCulture, out var h) ||
                f[5] is not ("corner" or "centre"))
            {
                throw new InvalidOperationException($"printers.tsv has a row that doesn't read: {line}");
            }

            beds.Add(new PrinterBed(f[0], f[1], w, d, h, f[5] == "centre" ? BedOrigin.Centre : BedOrigin.Corner) { Source = f[6] });
        }

        return beds;
    }

    /// <summary>The build volume: the bed, and up to the build height.</summary>
    public Bounds Volume => Origin == BedOrigin.Corner
        ? new(Vector3.Zero, new Vector3(Width, Depth, Height))
        : new(new Vector3(-Width / 2, -Depth / 2, 0), new Vector3(Width / 2, Depth / 2, Height));

    /// <summary>"Prusa MK4 or MK4S, 250 × 210 × 220 mm".</summary>
    public string Describe() => $"{Name}, {Mm(Width)} × {Mm(Depth)} × {Mm(Height)} mm";

    /// <summary>
    /// Whether a model of this size would print on the bed. Size alone counts, not where the model is: a slicer places a
    /// part on the bed wherever it was modelled, and the bed's outline shows where it is anyway. Its footprint must fit
    /// the bed as it is or turned a quarter turn about Z, and its height the build height. Too big is a warning saying
    /// what's too big and by how much; fitting only when turned is a quiet note. An empty model (nothing shown, a failed
    /// result) or a flat one (a sketch, a face) isn't a print, so it has neither.
    /// </summary>
    public BedFit Check(Bounds model)
    {
        if (model.IsEmpty)
        {
            return BedFit.Fits;
        }

        var size = model.Size;
        if (size.X < 1e-4f || size.Y < 1e-4f || size.Z < 1e-4f)
        {
            return BedFit.Fits;
        }

        static bool Within(float a, float b) => a <= b + Slack;
        var asIs = Within(size.X, Width) && Within(size.Y, Depth);
        var turned = Within(size.X, Depth) && Within(size.Y, Width);
        var over = new List<string>();
        if (!asIs && !turned)
        {
            // What's too big as the model stands: turning it wouldn't help, or it would fit.
            if (!Within(size.X, Width))
            {
                over.Add($"{Mm(size.X)} mm long (the bed is {Mm(Width)} mm)");
            }

            if (!Within(size.Y, Depth))
            {
                over.Add($"{Mm(size.Y)} mm wide (the bed is {Mm(Depth)} mm deep)");
            }
        }

        if (!Within(size.Z, Height))
        {
            over.Add($"{Mm(size.Z)} mm tall (it prints up to {Mm(Height)} mm)");
        }

        if (over.Count > 0)
        {
            return new BedFit($"Too big for the bed ({Describe()}): {string.Join(", ", over)}", null);
        }

        return asIs ? BedFit.Fits : new BedFit(null, $"Fits the bed ({Describe()}) only turned a quarter turn");
    }

    private static string Mm(float value) => value.ToString(MathF.Abs(value) >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture);
}
