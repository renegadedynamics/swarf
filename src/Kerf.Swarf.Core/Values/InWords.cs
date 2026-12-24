using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Values;

/// <summary>
/// Lengths and places in messages, in the document's own unit (owner, 23 December 2026). What works a message out doesn't
/// know the document's unit, and its result is kept when the unit changes, so a message carries each length as a value: the
/// figure as it reads in millimetres, with the length itself beside it, between characters no text holds (Unicode's
/// noncharacters). Whoever shows the message writes it in the document's unit (<see cref="In(string, NumberUnit)"/>): in
/// millimetres that is the figure as it stands, to the letter; in inches, the length worked out again from its value,
/// never from its digits, with the unit after it changed to match.
/// </summary>
/// <remarks>
/// A figure's own words write it (<c>{F(x)} mm</c>, F giving <see cref="Figure"/>), so the unit follows it as it always has:
/// what is directly after a carried figure is Swarf's own text, which is why reading the unit there is safe where reading a
/// finished message for "10 mm" isn't (a node may be named that). A figure with no unit after it (an angle's, a count's) is
/// left as it is, unless it is marked as a length said alone (<see cref="Alone"/>), as a place in brackets is.
/// Kerf's own words are never carried nor converted: they are quoted, always in millimetres, and said to be
/// (<see cref="Kerfs"/>).
/// </remarks>
public static partial class InWords
{
    // Beside a figure, in place of the power it is said to alone: that its text has its unit in it, or is as it is typed; or
    // that no figure is there but Kerf's words begin, to be said to be Kerf's in a document that isn't in millimetres.
    private const int Included = 4, Typed = 5, Quoting = 6;

    // Noncharacters: never text in any file or name, so a carried figure can't be typed, and one left unread is seen.
    private const char Open = '\uFDD0', Beside = '\uFDD1', Close = '\uFDD2';

    /// <summary>Told of every message made, as it is made: a test's, to refuse one with a length that isn't carried
    /// (<see cref="Uncarried"/>). Null but in tests.</summary>
    internal static Action<string>? Made { get; set; }

    /// <summary>Told of words shown with a length still carried in them, not said in the document's unit. Null but in
    /// tests.</summary>
    internal static Action<string>? Left { get; set; }

    /// <summary>
    /// A figure carrying its length: <paramref name="text"/> is how it reads in millimetres, without its unit.
    /// <paramref name="places"/> is how many places it was rounded to, where the text may show fewer; <paramref name="up"/>
    /// whether it was rounded up (a least the maker must give, a bound's most) or cut down, which holds in any unit.
    /// </summary>
    public static string Figure(double mm, string text, int? places = null, bool? up = null) => Carry(mm, Plain(text), places, up, alone: 0);

    /// <summary>The same for what can't see this (the scene's words of a bed, a box): how it writes a length.</summary>
    public static string Of(double mm, string text) => Figure(mm, text);

    /// <summary>A figure that is a length though no unit follows it.</summary>
    public static string Length(double mm, string text, int? places = null, bool? up = null) => Carry(mm, Plain(text), places, up, alone: 1);

    /// <summary>The figures of a text as lengths though no unit follows them: a place, "(1, 2, 3)"; or, by
    /// <paramref name="power"/>, as areas (2) or volumes (3).</summary>
    public static string Alone(string text, int power = 1) => Again(text, f => f with { Alone = power });

    /// <summary>A length whose text has its unit in it, a unit larger than millimetres: "7.6 m", "a metre".</summary>
    public static string Whole(double mm, string text, int? places = null) => Carry(mm, Plain(text), places, null, Included);

    /// <summary>Words to type, as they would be typed ("40 mm"): what the unit of a document doesn't change.</summary>
    public static string AsTyped(string text) => Carry(0, Plain(text), null, null, Typed);

    /// <summary>A number beside a unit given as text, or a limit of it (its least rounded up, its most cut down, so typed it
    /// is taken): a length where that unit is millimetres.</summary>
    public static string Limit(string unit, double value, bool? up, string text) => unit == " mm" ? Length(value, text, null, up) : text;

    /// <summary>The figures of a text as mosts, or any that must not be passed: cut down in every unit.</summary>
    public static string CutDown(string text) => Again(text, f => f with { Up = false });

    /// <summary>The figures of a text as leasts, or any that must be reached: rounded up in every unit.</summary>
    public static string RoundedUp(string text) => Again(text, f => f with { Up = true });

    /// <summary>A figure that is no length, whatever wrote it: an order, a share.</summary>
    public static string NoLength(string text) => Plain(text);

    /// <summary>Swarf's own fixed words, each length in them ("0.01 mm will do") carried: a limit's rounded so that it is
    /// taken as it is said, "0.001 mm or more", "at least 1 mm" up, "10 mm or less", "at most 10 mm" down. Only ever a
    /// constant, so what is read for lengths is what Swarf's source says, never a name.</summary>
    [return: NotNullIfNotNull(nameof(words))]
    public static string? Fixed([ConstantExpected] string? words) => words is null ? null : Lengths().Replace(words, Carried);

    /// <summary>The same for words with values in them: only the fixed words between the values are read.</summary>
    public static string Fixed(FixedWords words) => words.Said;

    /// <summary>The words between the values of a message, read for the lengths Swarf's source writes in them; the values
    /// themselves are never read.</summary>
    [InterpolatedStringHandler]
    public readonly struct FixedWords(int literalLength, int formattedCount)
    {
        private readonly StringBuilder _said = new(literalLength + (formattedCount * 16));

        public void AppendLiteral(string words) => _said.Append(Lengths().Replace(words, Carried));

        public void AppendFormatted(string? value) => _said.Append(value);

        public void AppendFormatted<T>(T value, string? format = null) =>
            _said.Append(value is IFormattable f ? f.ToString(format, CultureInfo.InvariantCulture) : value?.ToString());

        internal string Said => _said.ToString();
    }

    /// <summary>A message as it reads in millimetres: each carried figure as it was written.</summary>
    [return: NotNullIfNotNull(nameof(words))]
    public static string? Plain(string? words)
    {
        if (words is null || words.IndexOf(Open) < 0)
        {
            return words;
        }

        var said = new StringBuilder(words.Length);
        foreach (var (figure, text) in Read(words))
        {
            said.Append(figure?.Text ?? text);
        }

        return said.ToString();
    }

    /// <summary>
    /// One piece of a message that a file keeps (a Joint frame's doubt): plain words, or a figure with the length it carries, so
    /// the file holds nothing no text can, and the message read back is said in whatever unit the document has by then.
    /// </summary>
    /// <param name="Text">The words, or the figure as it reads in millimetres.</param>
    /// <param name="Millimetres">The figure's length (an area's, a volume's), or null for words.</param>
    /// <param name="Places">How many places it was rounded to.</param>
    /// <param name="Up">Whether it was rounded up or cut down; null where to the nearest.</param>
    /// <param name="Alone">What it is where no unit after it says.</param>
    internal readonly record struct Piece(string Text, double? Millimetres = null, int Places = 0, bool? Up = null, int Alone = 0);

    /// <summary>A message as the pieces a file keeps.</summary>
    internal static IReadOnlyList<Piece> Pieces(string words) =>
        [.. Read(words).Select(p => p.Figure is { } f ? new Piece(f.Text, f.Millimetres, f.Places, f.Up, f.Alone) : new Piece(p.Text))];

    /// <summary>The message those pieces were, or null where one isn't a piece of any: a length that isn't finite, or
    /// marked as nothing is, or whose figure isn't it rounded (<see cref="Reads"/>).</summary>
    internal static string? Joined(IEnumerable<Piece> pieces)
    {
        var words = new StringBuilder();
        foreach (var p in pieces)
        {
            if (p.Text.AsSpan().IndexOfAny(Open, Beside, Close) >= 0 || p.Places is < 0 or > 15 || p.Alone is < 0 or > Quoting || p.Millimetres is { } given && !Reads(p, given))
            {
                return null;
            }

            words.Append(p.Millimetres is { } mm ? Carry(new Kept(mm, p.Text, p.Places, p.Up, p.Alone)) : p.Text);
        }

        return words.ToString();
    }

    // Whether a figure reads as its length does, rounded to its places: in millimetres one is shown and in any other unit the
    // other, so two that differ would say two things. One rounded a way may be up to a whole last place off, one to the nearest a half.
    private static bool Reads(Piece p, double mm)
    {
        if (p.Alone is Typed or Quoting)
        {
            return mm == 0; // no length: Kept so
        }

        var (figure, size) = (p.Text, 1.0);
        if (p.Alone == Included)
        {
            if (p.Text.Split(' ') is not [var number, var key] || NumberUnit.Find(key) is not { Dimension: Dimension.Length } unit)
            {
                return double.IsFinite(mm); // "a metre"
            }

            (figure, size) = (number, unit.Size);
        }

        return double.IsFinite(mm) && double.TryParse(figure, NumberStyles.Float, CultureInfo.InvariantCulture, out var read) &&
            Math.Abs(read - mm / size) <= Math.Pow(10, -p.Places) * (p.Up is null ? 0.5 : 1) + 1e-9 * Math.Max(1e-6, Math.Abs(read));
    }

    /// <summary>A message in a document's unit.</summary>
    [return: NotNullIfNotNull(nameof(words))]
    public static string? In(string? words, Settings settings) => In(words, settings.Length);

    /// <summary>A message in a unit of length, its areas and volumes in that unit squared and cubed. Said already, it holds
    /// no carried figure, so saying it again changes nothing.</summary>
    [return: NotNullIfNotNull(nameof(words))]
    public static string? In(string? words, NumberUnit unit)
    {
        if (words is null || unit == NumberUnit.Millimetre || words.IndexOf(Open) < 0)
        {
            return Plain(words);
        }

        var parts = Read(words);

        // The unit after each figure, from the last back: a figure before another ("3 × 4 mm", "(1, 2) mm") shares its unit.
        var powers = new int[parts.Count];
        for (var i = parts.Count - 1; i >= 0; i--)
        {
            if (parts[i].Figure is not { } figure)
            {
                continue;
            }

            if (figure.Alone is Included or Typed or Quoting)
            {
                powers[i] = figure.Alone;
                continue;
            }

            var after = i + 1 < parts.Count && parts[i + 1].Figure is null ? parts[i + 1].Text : "";
            powers[i] = UnitAfter().Match(after) is { Success: true } said ? Power(said.Groups["power"].Value)
                : i + 2 < parts.Count && parts[i + 2].Figure is not null && Between().IsMatch(after) && powers[i + 2] is not (Included or Typed or Quoting) ? powers[i + 2]
                : 0;
            if (powers[i] == 0)
            {
                powers[i] = figure.Alone;
            }
        }

        var written = new StringBuilder(words.Length);
        for (var i = 0; i < parts.Count; i++)
        {
            var (figure, text) = parts[i];
            written.Append(figure is { } f ? powers[i] is 0 or Typed ? f.Text : powers[i] == Quoting ? InMillimetres : powers[i] == Included ? Written(f, unit, 1) + unit.Written : Written(f, unit, powers[i])
                : i > 0 && parts[i - 1].Figure is { Alone: not Quoting } ? UnitAfter().Replace(text, m => $"{m.Groups["close"].Value} {unit.Key}{m.Groups["power"].Value}", 1)
                : text);
        }

        return written.ToString();
    }

    /// <summary>
    /// Kerf's own words as a document shows them: as Kerf said them, in millimetres, and in a document of another unit said
    /// to be, where they hold a figure. Never converted: which of Kerf's figures is a length only Kerf knows.
    /// </summary>
    [return: NotNullIfNotNull(nameof(words))]
    public static string? Kerfs(string? words, NumberUnit unit) => In(words is null ? null : Quoted(Plain(words)), unit);

    /// <summary>Kerf's words in a message of Swarf's, as Kerf said them: said to be Kerf's in a document that isn't in
    /// millimetres (<see cref="InMillimetres"/>), where they hold a figure.</summary>
    public static string Quoted(string words) =>
        words.StartsWith(InMillimetres, StringComparison.Ordinal) || !words.Any(char.IsAsciiDigit) ? words
        : Carry(new Kept(0, "", 0, null, Quoting)) + words;

    /// <summary>
    /// What an error or a warning keeps as its detail, where it isn't Kerf's words, or is and its figures aren't in
    /// millimetres (an imported file's own): never said to be Kerf's in millimetres (<see cref="Detail"/>), and each length
    /// carried in it said in the document's unit.
    /// </summary>
    [return: NotNullIfNotNull(nameof(words))]
    public static string? NotKerfs(string? words) => words is null ? null : AsTyped("") + words;

    /// <summary>A detail in a document's unit: Kerf's words said to be (<see cref="Kerfs"/>), unless it says it is none
    /// (<see cref="NotKerfs"/>), which it still says after.</summary>
    [return: NotNullIfNotNull(nameof(detail))]
    public static string? Detail(string? detail, NumberUnit unit) =>
        detail is null || detail.IndexOf(Open) < 0 ? Kerfs(detail, unit) : NotKerfs(In(detail, unit));

    /// <summary>Kerf's words as it said them, whatever document they were shown in: to find what is said already.</summary>
    [return: NotNullIfNotNull(nameof(words))]
    public static string? OfKerf(string? words) =>
        words is not null && words.StartsWith(InMillimetres, StringComparison.Ordinal) ? words[InMillimetres.Length..] : words;

    /// <summary>What is said before Kerf's words in a document that isn't in millimetres: true of them whatever their
    /// figures are, as some are counts, angles or line numbers.</summary>
    public const string InMillimetres = "(Kerf's own words, its lengths in millimetres) ";

    /// <summary>A message as it is given to an error, a warning, a place or a refusal: itself, a test told of it.</summary>
    [return: NotNullIfNotNull(nameof(words))]
    public static string? Checked(string? words)
    {
        if (words is not null)
        {
            Made?.Invoke(words);
        }

        return words;
    }

    /// <summary>
    /// Words at the edge of Swarf, where the document's unit isn't known and they should be in it already (<see cref="In(string, NumberUnit)"/>):
    /// one left carried reads in millimetres, with its unit, rather than as what carries it; a test is told of it (<see cref="Left"/>).
    /// </summary>
    [return: NotNullIfNotNull(nameof(words))]
    public static string? Shown(string? words)
    {
        if (words is null || words.IndexOf(Open) < 0)
        {
            return words;
        }

        Left?.Invoke(words);
        return Plain(words);
    }

    /// <summary>The first length of a message that isn't carried ("5 mm" written with no value), so would read in
    /// millimetres in any document; or null.</summary>
    internal static string? Uncarried(string words)
    {
        var parts = Read(words);
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i].Figure is null)
            {
                var text = parts[i].Text;
                var from = i > 0 && UnitAfter().Match(text) is { Success: true } own ? own.Length : 0;
                if (Raw().Match(text, from) is { Success: true } raw)
                {
                    return raw.Value;
                }
            }
        }

        return null;
    }

    // What is kept beside a figure: its length, how many places it was rounded to, which way, and whether it is a length
    // with no unit after it (1), or an area (2) or volume (3); nought where the words say.
    private readonly record struct Kept(double Millimetres, string Text, int Places, bool? Up, int Alone);

    private static string Carry(double mm, string text, int? places, bool? up, int alone) =>
        double.IsFinite(mm) ? Carry(new Kept(mm, text, Math.Max(places ?? 0, PlacesOf(text)), up, alone)) : text;

    private static string Carry(Kept f) => string.Create(CultureInfo.InvariantCulture,
        $"{Open}{f.Text}{Beside}{f.Millimetres:R};{f.Places};{(f.Up is { } up ? up ? 'u' : 'd' : 'n')}{f.Alone}{Close}");

    private static string Carried(Match m) =>
        Carry(double.Parse(m.Groups["figure"].Value, CultureInfo.InvariantCulture), m.Groups["figure"].Value, null,
              m.Groups["least"].Success ? true : m.Groups["most"].Success ? false : null, alone: 0);

    private static string Again(string text, Func<Kept, Kept> change) =>
        string.Concat(Read(text).Select(p => p.Figure is { } f ? Carry(change(f)) : p.Text));

    private static int PlacesOf(string text) => text.IndexOf('.') is >= 0 and var at ? text[(at + 1)..].TakeWhile(char.IsAsciiDigit).Count() : 0;

    // A message as its carried figures and the text between them. What isn't a whole carried figure is text, as it stands.
    private static List<(Kept? Figure, string Text)> Read(string words)
    {
        var parts = new List<(Kept?, string)>();
        var from = 0;
        for (var open = words.IndexOf(Open); open >= 0; open = words.IndexOf(Open, open + 1))
        {
            var beside = words.IndexOf(Beside, open);
            var close = beside < 0 ? -1 : words.IndexOf(Close, beside);
            if (close < 0 || words[(beside + 1)..close].Split(';') is not [var mm, var places, [var way, ..] marks] ||
                !double.TryParse(mm, NumberStyles.Float, CultureInfo.InvariantCulture, out var length) || !int.TryParse(places, out var rounded))
            {
                continue;
            }

            if (open > from)
            {
                parts.Add((null, words[from..open]));
            }

            parts.Add((new Kept(length, words[(open + 1)..beside], rounded, way switch { 'u' => true, 'd' => false, _ => null }, marks[^1] - '0'), ""));
            from = close + 1;
            open = close;
        }

        if (from < words.Length)
        {
            parts.Add((null, words[from..]));
        }

        return parts;
    }

    private static int Power(string said) => said switch { "²" => 2, "³" => 3, _ => 1 };

    // A length in another unit: never coarser than it reads in millimetres, so two figures told apart there are told apart
    // here, and one that isn't nought isn't said as nought; never fewer than four places, as Swarf shows a number.
    private static string Written(Kept f, NumberUnit unit, int power)
    {
        if (double.TryParse(f.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var shown) && shown == 0)
        {
            return f.Text; // as good as nothing in millimetres, so here
        }

        // To fifteen figures first: a length typed in this unit is on its own places, but for the last bit of the division.
        var x = f.Millimetres / Math.Pow(unit.Size, power);
        x = double.Parse(x.ToString("G14", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        if (x == 0)
        {
            return "0";
        }

        var places = Math.Max(Math.Max(4, f.Places + (int)Math.Ceiling(power * Math.Log10(unit.Size))), 1 - (int)Math.Floor(Math.Log10(Math.Abs(x))));
        places = Math.Clamp(places, 0, 15);
        var said = f.Up is { } up ? Operations.Checks.Rounded(x, places, up) : Math.Round(x, places);
        return (said + 0.0).ToString("0.###############", CultureInfo.InvariantCulture);
    }

    // " mm", " mm²" or " mm³" directly after a figure, or after the bracket that closes a place.
    [GeneratedRegex(@"^(?<close>\)?) mm(?<power>[²³]?)(?!\w)", RegexOptions.CultureInvariant)]
    private static partial Regex UnitAfter();

    // What stands between figures that share the unit after the last of them.
    [GeneratedRegex(@"^(?:, | × | and | or | to | by )$", RegexOptions.CultureInvariant)]
    private static partial Regex Between();

    // Each length, and whether the words beside it say it is a least or a most.
    [GeneratedRegex(@"(?:(?<=\b(?<least>at least|(?<!no )more than) )|(?<=\b(?<most>at most|no more than) )|(?<![\w.]))(?<figure>\d+(?:\.\d+)?)(?= mm[²³]?(?!\w)(?:(?<least> or more)|(?<most> or less))?)", RegexOptions.CultureInvariant)]
    private static partial Regex Lengths();

    [GeneratedRegex(@"[-\d.,)]+ ?mm[²³]?(?!\w)", RegexOptions.CultureInvariant)]
    private static partial Regex Raw();

    private sealed class SaidIn
    {
        public (NumberUnit Unit, Value Value)? Last { get; set; }
    }

    private static readonly ConditionalWeakTable<Value, SaidIn> Said = [];

    /// <summary>
    /// A node's value as a document shows it: its failure's and its warnings' words in the document's unit, all else the
    /// same; the value itself in millimetres, or where it says nothing. All the way down: a list's items, a group's values, an
    /// assembly's parts and what each places say theirs in it too, so a warning a list carries is the same one as its item's,
    /// never counted twice. Kept, so the same value gives the same one each time.
    /// </summary>
    [return: NotNullIfNotNull(nameof(value))]
    public static Value? In(Value? value, NumberUnit unit)
    {
        if (value is null || unit == NumberUnit.Millimetre ||
            (value.Warnings.Count == 0 && value is not (ErrorValue or OffValue or ListValue or GroupValue or AssemblyValue or PlacedValue)))
        {
            return value;
        }

        var said = Said.GetOrCreateValue(value);
        lock (said)
        {
            if (said.Last is not { } last || last.Unit != unit)
            {
                var held = value switch
                {
                    ErrorValue e => e.In(unit),
                    OffValue o when In(o.Passed, unit) is var passed && !ReferenceEquals(passed, o.Passed) => o with { Passed = passed },
                    ListValue l => Held(l.Items, unit) is { } items ? l with { Items = items } : l,
                    GroupValue g => Held(g, unit),
                    AssemblyValue a => Held(a, unit),
                    PlacedValue p => Held(p, unit),
                    _ => value,
                };
                said.Last = last = (unit, value.Warnings.Count == 0 ? held : held with { Warnings = [.. value.Warnings.Select(w => w.In(unit))] });
            }

            return last.Value;
        }
    }

    // What a list holds in a document's unit, or null where none of it says anything.
    private static ISchematiqList<Value>? Held(ISchematiqList<Value> items, NumberUnit unit)
    {
        var held = items;
        for (var i = 0; i < items.Count; i++)
        {
            var item = In(items[i], unit);
            held = ReferenceEquals(item, items[i]) ? held : held.SetItem(i, item);
        }

        return ReferenceEquals(held, items) ? null : held;
    }

    private static ISchematiqDictionary<string, Value> Held(ISchematiqDictionary<string, Value> named, NumberUnit unit)
    {
        var held = named;
        foreach (var (name, value) in named)
        {
            var item = In(value, unit);
            held = ReferenceEquals(item, value) ? held : held.SetItem(name, item);
        }

        return held;
    }

    private static GroupValue Held(GroupValue group, NumberUnit unit)
    {
        var (named, shape) = (Held(group.Named, unit), In(group.Shape, unit));
        return ReferenceEquals(named, group.Named) && ReferenceEquals(shape, group.Shape) ? group : group with { Named = named, Shape = shape };
    }

    private static PlacedValue Held(PlacedValue placed, NumberUnit unit)
    {
        var (shape, there) = (In(placed.Shape, unit), In(placed.Placed, unit));
        return ReferenceEquals(shape, placed.Shape) && ReferenceEquals(there, placed.Placed) ? placed : placed with { Shape = shape, Placed = there };
    }

    private static AssemblyValue Held(AssemblyValue assembly, NumberUnit unit)
    {
        var parts = assembly.Parts;
        for (var i = 0; i < parts.Count; i++)
        {
            var placed = (PlacedValue)In(parts[i].Placed, unit);
            parts = ReferenceEquals(placed, parts[i].Placed) ? parts : parts.SetItem(i, parts[i] with { Placed = placed });
        }

        var named = Held(assembly.Named, unit);
        return ReferenceEquals(parts, assembly.Parts) && ReferenceEquals(named, assembly.Named) ? assembly : assembly with { Parts = parts, Named = named };
    }
}
