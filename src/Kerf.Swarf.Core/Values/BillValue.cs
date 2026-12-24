using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.Core.Values;

/// <summary>
/// An assembly's parts counted by kind (C33): what a Bill of materials gives. Never part of the model: it is read, and written as CSV. Its
/// figures are in millimetres; the CSV has them in the document's unit.
/// </summary>
public sealed record BillValue(IReadOnlyList<Bills.Row> Rows) : Value
{
    public override ValueKind Kind => ValueKind.Bill;

    public override string Summary => $"bill of materials, {Rows.Count} {(Rows.Count == 1 ? "kind" : "kinds")}, {AssemblyValue.Count(Rows.Sum(r => r.Parts.Count))}";

    /// <summary>The bill as CSV, in the document's unit.</summary>
    public string Csv(NumberUnit length) => Bills.Csv(Rows, length.Key, length.Size);

    // A row holds a list, which is equal only to itself: compared by what is in it.
    public bool Equals(BillValue? other) =>
        other is not null && Rows.Count == other.Rows.Count &&
        Rows.Zip(other.Rows).All(p => p.First with { Parts = p.Second.Parts } == p.Second && p.First.Parts.SequenceEqual(p.Second.Parts));

    public override int GetHashCode() => HashCode.Combine(Rows.Count, Rows.Count > 0 ? Rows[0].Name : "");
}
