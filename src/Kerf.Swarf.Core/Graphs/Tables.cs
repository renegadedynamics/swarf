using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Graphs;

/// <summary>One column of a kind of table (D18 of docs/format-4.md): its key in the file, its name, and what its numbers
/// measure, so a row's figure keeps the unit it was written in (D8) and can't be read as another kind of number.</summary>
public sealed record TableColumn(string Key, string Name, Dimension Dimension, string Documentation);

/// <summary>
/// A kind of table Swarf reads (D18): its key in the file (<c>screws</c>), its name for messages, and its columns. A
/// document holds only the kinds Swarf knows, each row with every column: anything else is refused on reading, as
/// anything unknown in a file is (D16).
/// </summary>
public sealed record TableKind(string Key, string Name, string RowName, IReadOnlyList<TableColumn> Columns)
{
    /// <summary>
    /// Screw sizes: the holes a screw needs, by its size (<c>M3</c>, <c>#4-40</c>). Read by the Hole's Size. Lengths
    /// are the diameters a maker measures with callipers and drills with (D13), and the depth of a counterbore.
    /// </summary>
    public static TableKind Screws { get; } = new("screws", "screw table", "screw size",
    [
        new("clearance", "Clearance hole", Dimension.Length, "The hole the screw passes through, a little wider than the screw."),
        new("tap", "Tapping hole", Dimension.Length, "The hole to drill for a thread to be cut in it (a tap's drill)."),
        new("counterbore", "Counterbore", Dimension.Length, "The counterbore's diameter, wider than a socket head cap screw's head."),
        new("counterbore-depth", "Counterbore depth", Dimension.Length, "How deep the counterbore goes: the head's height, and a little more."),
        new("countersink", "Countersink", Dimension.Length, "The countersink's diameter at the surface: the countersunk head's widest."),
        new("countersink-angle", "Countersink angle", Dimension.Angle, "The countersink's included angle: 90° for metric screws, 82° for most imperial ones."),
    ]);

    /// <summary>
    /// Thread sizes (proposed, 22 November 2026): a thread's basic major diameter and its pitch, from which the ISO 68-1
    /// basic profile gives the rest. Read by a threaded Hole's Thread and by the Thread operation. Metric rows in
    /// millimetres; unified (UNC, UNF) rows in inches, the pitch one inch over the threads per inch.
    /// </summary>
    public static TableKind Threads { get; } = new("threads", "thread table", "thread size",
    [
        new("major", "Major diameter", Dimension.Length, "The thread's basic major diameter: a screw's nominal size, 5 mm for M5."),
        new("pitch", "Pitch", Dimension.Length, "How far the thread rises in a turn: 0.8 mm for M5, 1/20 in for 1/4-20."),
    ]);

    /// <summary>
    /// Heat-set inserts (proposed, 22 November 2026): the pocket a brass insert is pressed into with a hot iron, by its
    /// thread. Read by a Hole whose Kind is Heat-set insert.
    /// </summary>
    public static TableKind Inserts { get; } = new("inserts", "insert table", "insert size",
    [
        new("diameter", "Pocket diameter", Dimension.Length, "The pocket's diameter: a little less than the insert's knurl, so the insert melts its way in and grips."),
        new("depth", "Pocket depth", Dimension.Length, "The least depth of a blind pocket: the insert's length and room for the plastic it displaces."),
        new("wall", "Least wall", Dimension.Length, "The least wall of part round the pocket, which the insert's knurl needs to grip without splitting it."),
    ]);

    /// <summary>
    /// Hex nuts (proposed, 23 November 2026): a nut's width across flats and its thickness, a regular nut's (ISO 4032) and
    /// a thin one's (ISO 4035), and the clearance hole of the bolt that goes through it. Read by a Hole whose Kind is Nut
    /// trap. The row holds its own clearance hole, as one row makes a trap: the screw table's row of the same size isn't
    /// read, so opening it doesn't open a trap's hole, and the nut's row is the one place for that.
    /// </summary>
    public static TableKind Nuts { get; } = new("nuts", "nut table", "nut size",
    [
        new("flats", "Across flats", Dimension.Length, "The nut's width across its flats, the spanner size: 5.5 mm for M3."),
        new("thickness", "Thickness", Dimension.Length, "A regular nut's thickness (ISO 4032's greatest): 2.4 mm for M3."),
        new("thin", "Thin nut's thickness", Dimension.Length, "A thin nut's thickness (ISO 4035's greatest): 1.8 mm for M3."),
        new("clearance", "Clearance hole", Dimension.Length, "The hole the bolt passes through beyond the nut, a little wider than the bolt."),
    ]);

    /// <summary>Every kind of table Swarf knows, in the order a file writes them.</summary>
    public static IReadOnlyList<TableKind> All { get; } = [Screws, Threads, Inserts, Nuts];

    /// <summary>The kind with this key, or null.</summary>
    public static TableKind? Find(string key) => All.FirstOrDefault(k => k.Key == key);

    /// <summary>The column with this key, or null.</summary>
    public TableColumn? Column(string key) => Columns.FirstOrDefault(c => c.Key == key);

    /// <summary>
    /// Why a key can't be one, or null: one rule for a table's row keys and a Choice node's options alike (D15, D18 of
    /// docs/format-4.md, as the review of F12 decided), so every row can be offered by a Choice node, and every option
    /// written in the tools' text form ("M3 of M3, M4"), which a comma or " of " would break. Something to read, with no
    /// spaces round it, no control character, and at most 40 characters. Keys are stored and compared exactly; only the
    /// tools and the inspector's typing match what is typed to the keys offered without regard to case.
    /// </summary>
    public static string? KeyRule(string key) =>
        string.IsNullOrWhiteSpace(key) ? "it is empty"
        : key.Trim() != key ? "it has spaces round it"
        : key.Any(char.IsControl) ? "it has a control character in it"
        : key.Contains(',', StringComparison.Ordinal) ? "it has a comma in it"
        : key.Contains(" of ", StringComparison.Ordinal) ? "it has \" of \" in it"
        : key.Length > 40 ? "it is longer than 40 characters"
        : null;

    /// <summary>Why a row's key can't be one, or null: <see cref="KeyRule"/>, and <c>custom</c> is the Hole's own word for
    /// numbers typed by hand.</summary>
    public static string? KeyProblem(string key) =>
        KeyRule(key) is { } problem ? $"the row \"{key}\" can't be a key: {problem}"
        : string.Equals(key, Custom, StringComparison.OrdinalIgnoreCase) ? $"\"{key}\" is the word for sizes typed by hand, and can't name a row"
        : null;

    /// <summary>The choice that isn't a row: sizes typed by hand.</summary>
    public const string Custom = "custom";

    /// <summary>
    /// What looks wrong with a row's figures, each in a sentence, or none: a slip of the keyboard that the figures
    /// themselves give away (34 typed for 3.4), said wherever the row is shown or read, since a maker drills to these. For
    /// screws: a clearance hole no wider than the tapping hole, or a counterbore or a countersink no wider than the
    /// clearance hole.
    /// </summary>
    /// <summary>
    /// What looks wrong with a row as the document holds it, beside its other tables: <see cref="Doubts(TableRow)"/>, and for
    /// a nut's row, a clearance hole other than the screw table's row of the same size (the nut traps' first review, 23
    /// November 2026: the nut's row holds its own, so a maker who opened the screw table's M3 for their printer would have
    /// M3 traps with the narrower hole, said nowhere).
    /// </summary>
    public IReadOnlyList<string> Doubts(TableRow row, IEnumerable<Table> tables)
    {
        var doubts = new List<string>(Doubts(row));
        if (this == Nuts && tables.FirstOrDefault(t => t.Kind == Screws)?.Row(row.Key) is { } screw &&
            screw.Values.TryGetValue("clearance", out var theirs) && row.Values.TryGetValue("clearance", out var ours) &&
            theirs.Value is NumberValue a && ours.Value is NumberValue b && Math.Abs(a.Number - b.Number) > 1e-9)
        {
            doubts.Add($"{row.Key}'s clearance hole is {Shown(ours)} in the nut table and {Shown(theirs)} in the screw table, so the bolt hole of a nut trap for {row.Key} and a " +
                       $"plain {row.Key} hole differ. To make them agree, set {row.Key}'s Clearance hole under a nut trap's Nut to {Shown(theirs, exact: true)}, or the screw " +
                       $"table's to {Shown(ours, exact: true)}.");
        }

        return doubts;
    }

    public IReadOnlyList<string> Doubts(TableRow row)
    {
        var doubts = new List<string>();
        double? Figure(string column) => row.Values.TryGetValue(column, out var l) && l.Value is NumberValue n ? n.Number : null;
        if (this == Threads)
        {
            // A pitch is a small part of the diameter: from about a twentieth (fine) to a fifth (M2's coarse); a third or
            // more, or less than a hundredth, is a slip (8 typed for 0.8, or the diameter typed as the pitch).
            if (Figure("major") is { } major && Figure("pitch") is { } pitch && (pitch >= major / 3 || pitch < major / 100))
            {
                doubts.Add($"{row.Key}'s pitch, {Shown(row.Values["pitch"])}, is {(pitch >= major / 3 ? "more than a third" : "less than a hundredth")} of its major " +
                           $"diameter, {Shown(row.Values["major"])}.");
            }

            return doubts;
        }

        if (this == Inserts)
        {
            // A pocket is a few millimetres across and about as deep as it is wide, or deeper.
            if (Figure("diameter") is { } across && Figure("depth") is { } deep && deep < across / 2)
            {
                doubts.Add($"{row.Key}'s pocket depth, {Shown(row.Values["depth"])}, is less than half its pocket diameter, {Shown(row.Values["diameter"])}.");
            }

            return doubts;
        }

        if (this == Nuts)
        {
            // A nut is wider across its flats than its bolt's hole, thinner than it is wide, and a thin one thinner than a
            // regular one: anything else is a slip (55 typed for 5.5, or two columns swapped).
            if (Figure("flats") is { } flats && Figure("clearance") is { } hole && !(flats > hole))
            {
                doubts.Add($"{row.Key}'s width across flats, {Shown(row.Values["flats"])}, isn't wider than its clearance hole, {Shown(row.Values["clearance"])}.");
            }

            if (Figure("flats") is { } wide && Figure("thickness") is { } thick && !(thick < wide))
            {
                doubts.Add($"{row.Key}'s thickness, {Shown(row.Values["thickness"])}, isn't less than its width across flats, {Shown(row.Values["flats"])}.");
            }

            if (Figure("thickness") is { } regular && Figure("thin") is { } thin && !(thin < regular))
            {
                doubts.Add($"{row.Key}'s thin nut's thickness, {Shown(row.Values["thin"])}, isn't less than its thickness, {Shown(row.Values["thickness"])}.");
            }

            return doubts;
        }

        if (this != Screws)
        {
            return [];
        }

        void Wider(string wide, string narrow)
        {
            if (row.Values.TryGetValue(wide, out var w) && row.Values.TryGetValue(narrow, out var n) &&
                w.Value is NumberValue a && n.Value is NumberValue b && !(a.Number > b.Number))
            {
                doubts.Add($"{row.Key}'s {Column(wide)!.Name.ToLowerInvariant()}, {Shown(w)}, isn't wider than its {Column(narrow)!.Name.ToLowerInvariant()}, {Shown(n)}.");
            }
        }

        Wider("clearance", "tap");
        Wider("counterbore", "clearance");
        Wider("countersink", "clearance");
        return doubts;
    }

    // A figure as it was written: its number and its unit. One to be typed (exact) is said in another unit to as many
    // places as the figures are compared by, so that typed it is the same.
    private static string Shown(Literal literal, bool exact = false) => literal.Written is var (n, unit)
        ? InWords.Whole(literal.Value is NumberValue v ? v.Number : n, NumberValue.Format(n) + (unit?.Written ?? " mm"), exact ? 9 : null) : "";
}

/// <summary>
/// One row of a table (D18): its key, each column's figure as it was written (a number with its unit, D8), and where the
/// figures come from (a standard, or the maker's own). Compared by what it holds, so a changed figure is a changed row.
/// </summary>
public sealed record TableRow
{
    public TableRow(string key, IReadOnlyDictionary<string, Literal> values, string source) =>
        (Key, Values, Source) = (key, new Dictionary<string, Literal>(values, StringComparer.Ordinal), source);

    /// <summary>What a maker chooses it by: <c>M3</c>.</summary>
    public string Key { get; init; }

    /// <summary>Each column's figure, by the column's key, as written.</summary>
    public IReadOnlyDictionary<string, Literal> Values { get; init; }

    /// <summary>Where its figures come from: "ISO 273 medium; DIN 974-1; ISO 10642", or the maker's own words.</summary>
    public string Source { get; init; }

    /// <summary>A column's figure in millimetres or degrees.</summary>
    public double Number(string column) =>
        Values.TryGetValue(column, out var l) && l.Value is NumberValue n ? n.Number : throw new KeyNotFoundException($"The row {Key} has no {column}.");

    /// <summary>This row with one figure changed.</summary>
    public TableRow With(string column, Literal value) =>
        new(Key, new Dictionary<string, Literal>(Values, StringComparer.Ordinal) { [column] = value }, Source);

    public bool Equals(TableRow? other) =>
        other is not null && Key == other.Key && Source == other.Source && Values.Count == other.Values.Count &&
        Values.All(v => other.Values.TryGetValue(v.Key, out var o) && Operations.Literals.Same(v.Value, o));

    public override int GetHashCode() => HashCode.Combine(Key, Source, Values.Count);
}

/// <summary>A table of a kind, as a document or the app holds it: its rows, in order.</summary>
public sealed record Table(TableKind Kind, ISchematiqList<TableRow> Rows)
{
    /// <summary>The row with this key, or null.</summary>
    public TableRow? Row(string key) => Rows.FirstOrDefault(r => r.Key == key);

    /// <summary>This table with a row put in: in its place, where one has the key already; else after the others.</summary>
    public Table With(TableRow row)
    {
        for (var i = 0; i < Rows.Count; i++)
        {
            if (Rows[i].Key == row.Key)
            {
                return this with { Rows = Rows.SetItem(i, row) };
            }
        }

        return this with { Rows = Rows.Push(row) };
    }

    /// <summary>This table without the row of this key.</summary>
    public Table Without(string key) => this with { Rows = Rows.Where(r => r.Key != key).ToSchematiqList() };

    public bool Equals(Table? other) => other is not null && Kind == other.Kind && Rows.SequenceEqual(other.Rows);

    public override int GetHashCode() => HashCode.Combine(Kind.Key, Rows.Count);
}

/// <summary>
/// The tables an app has to copy rows from (D18): Swarf's own, shipped as a data file with each row citing its
/// standard, and the maker's own rows, which add to them or replace them. A document never reads these: a row is copied
/// into the document when a Hole is first given its size, and the document's copy is what the Hole reads from then on,
/// so a file means the same on every machine, and a later Swarf's table changes no model already made.
/// </summary>
public sealed record TableLibrary(IReadOnlyList<Table> Shipped, IReadOnlyList<Table> Makers)
{
    /// <summary>Swarf's own tables, read from the data file it ships (<c>Tables/tables.json</c>), with no rows of a
    /// maker's.</summary>
    public static TableLibrary Swarf { get; } = new(Files.GraphFile.ShippedTables(), []);

    /// <summary>The row a maker means by this key, theirs before Swarf's; or null.</summary>
    public TableRow? Row(TableKind kind, string key) =>
        Makers.FirstOrDefault(t => t.Kind == kind)?.Row(key) ?? Shipped.FirstOrDefault(t => t.Kind == kind)?.Row(key);

    /// <summary>Whether the row of this key is the maker's own.</summary>
    public bool IsMakers(TableKind kind, string key) => Makers.FirstOrDefault(t => t.Kind == kind)?.Row(key) is not null;

    /// <summary>Every row a maker can choose from, Swarf's in their order with the maker's in their places, then the
    /// maker's new ones.</summary>
    public IReadOnlyList<TableRow> Rows(TableKind kind)
    {
        var mine = Makers.FirstOrDefault(t => t.Kind == kind)?.Rows ?? SchematiqList.Empty<TableRow>();
        var shipped = Shipped.FirstOrDefault(t => t.Kind == kind)?.Rows ?? SchematiqList.Empty<TableRow>();
        return [.. shipped.Select(r => mine.FirstOrDefault(m => m.Key == r.Key) ?? r), .. mine.Where(m => shipped.All(r => r.Key != m.Key))];
    }

    /// <summary>The same library with the maker's own rows as these.</summary>
    public TableLibrary WithMakers(IReadOnlyList<Table> makers) => this with { Makers = makers };
}
