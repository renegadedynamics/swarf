using System.Security.Cryptography;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Sheets;

/// <summary>
/// A row's identity (C7): a short random string, never shown and never reused, so references survive renaming,
/// moving and inserting rows.
/// </summary>
public readonly record struct RowId(string Value)
{
    private const string Alphabet = "abcdefghijkmnpqrstuvwxyz23456789";

    public static RowId New()
    {
        Span<byte> bytes = stackalloc byte[10];
        RandomNumberGenerator.Fill(bytes);
        Span<char> chars = stackalloc char[10];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = Alphabet[bytes[i] % Alphabet.Length];
        }

        return new RowId(new string(chars));
    }

    public override string ToString() => Value;
}

/// <summary>What a parameter is given (C7): a literal, another row's result, the row above, or an inline call.</summary>
public abstract record Argument;

/// <summary>A literal value: a number with its unit, a choice, a vector.</summary>
public sealed record Literal(Value Value) : Argument;

/// <summary>Another row's result, by the row's id (shown by its name, so renaming is safe).</summary>
public sealed record RowReference(RowId Row) : Argument;

/// <summary>
/// The row above, as part of the structure (C7): insert a row between, and this takes the new one. A row that must
/// keep its input names that input instead.
/// </summary>
public sealed record Above : Argument
{
    public static Above Instance { get; } = new();
}

/// <summary>An inline call, such as a selector written into an argument (C7, C14): an operation with its arguments.</summary>
public sealed record Call(string Operation, int Version, ISchematiqDictionary<string, Argument> Arguments) : Argument;

/// <summary>A row (C7): an id, an optional name, an operation and its arguments by parameter name.</summary>
public sealed record Row(RowId Id, string? Name, string Operation, int Version, ISchematiqDictionary<string, Argument> Arguments)
{
    public static Row Create(string operation, int version, params (string Name, Argument Argument)[] arguments) =>
        new(RowId.New(), null, operation, version, Args(arguments));

    public static ISchematiqDictionary<string, Argument> Args(params (string Name, Argument Argument)[] arguments) =>
        arguments.ToSchematiqDictionary(a => a.Name, a => a.Argument, StringComparer.Ordinal);

    public Row WithName(string? name) => this with { Name = name };

    public Row WithArgument(string parameter, Argument argument) => this with { Arguments = Arguments.SetItem(parameter, argument) };
}

/// <summary>
/// The model (C7): an ordered list of rows, top to bottom, the source of truth. Immutable: every edit makes a new
/// sheet, which is what undo keeps (C15).
/// </summary>
public sealed record Sheet(ISchematiqList<Row> Rows)
{
    public static Sheet Empty { get; } = new(SchematiqList.Empty<Row>());

    public static Sheet Of(params Row[] rows) => new(SchematiqList.Create(rows));

    public int IndexOf(RowId id)
    {
        for (var i = 0; i < Rows.Count; i++)
        {
            if (Rows[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    public Row this[RowId id] => IndexOf(id) is var i and >= 0 ? Rows[i] : throw new KeyNotFoundException($"No row {id}.");

    public Sheet Append(Row row) => this with { Rows = Rows.Push(row) };

    public Sheet Insert(int index, Row row) => this with { Rows = Rows.Insert(index, row) };

    public Sheet Replace(Row row) => this with { Rows = Rows.SetItem(IndexOf(row.Id) is var i and >= 0 ? i : throw new KeyNotFoundException($"No row {row.Id}."), row) };

    public Sheet Remove(RowId id) => this with { Rows = Rows.RemoveAt(IndexOf(id) is var i and >= 0 ? i : throw new KeyNotFoundException($"No row {id}.")) };

    /// <summary>The row a name refers to, if any (names are unique where visible, C7).</summary>
    public Row? Named(string name) => Rows.FirstOrDefault(r => r.Name == name);

    /// <summary>
    /// Gives an unnamed row a name so another row can refer to it by name (C7): its operation's short name and the
    /// first free number, <c>box1</c>, <c>box2</c>. A row that already has a name keeps it.
    /// </summary>
    public Sheet EnsureNamed(RowId id, string stem)
    {
        var row = this[id];
        if (row.Name is not null)
        {
            return this;
        }

        var taken = Rows.Select(r => r.Name).Where(n => n is not null).ToHashSet(StringComparer.Ordinal);
        var n = 1;
        while (taken.Contains($"{stem}{n}"))
        {
            n++;
        }

        return Replace(row.WithName($"{stem}{n}"));
    }
}
