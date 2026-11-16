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

/// <summary>What a parameter is given (C7): a literal, another row's result, the row above, an inline call, a loop's
/// variable or a function's input.</summary>
public abstract record Argument;

/// <summary>A literal value: a number with its unit, a choice, a vector.</summary>
public sealed record Literal(Value Value) : Argument;

/// <summary>Another row's result, by the row's id (shown by its name, so renaming is safe).</summary>
public sealed record RowReference(RowId Row) : Argument;

/// <summary>
/// The row above, as part of the structure (C7): insert a row between, and this takes the new one. A row that must
/// keep its input names that input instead. The first row of a block takes what the block starts from: the row above
/// the block's owner, or in a loop, the previous pass's result (C8).
/// </summary>
public sealed record Above : Argument
{
    public static Above Instance { get; } = new();
}

/// <summary>An inline call, such as a selector written into an argument (C7, C14): an operation with its arguments.</summary>
public sealed record Call(string Operation, int Version, ISchematiqDictionary<string, Argument> Arguments) : Argument;

/// <summary>A for loop's variable, the pass number from 0 (C8), usable in the loop's block: by the loop row's id.</summary>
public sealed record LoopVariable(RowId Loop) : Argument;

/// <summary>One of a function's inputs (C8), usable in the function's body: by name.</summary>
public sealed record Input(string Name) : Argument;

/// <summary>A step into an object or a list (C8): a property by name, or an item by index from 0.</summary>
public abstract record PathStep;

public sealed record PropertyStep(string Name) : PathStep
{
    public override string ToString() => "." + Name;
}

public sealed record IndexStep(int Position) : PathStep
{
    public override string ToString() => $"[{Position}]";
}

/// <summary>
/// A value inside an object or list (C8): a root (a row, the row above, an input) and steps into it, written
/// <c>bracket.width</c> or <c>holes[4]</c>, nested as deep as objects nest: <c>bracket.holes[4].radius</c>.
/// </summary>
public sealed record PathReference(Argument Root, ISchematiqList<PathStep> Steps) : Argument;

/// <summary>A row's child block (C7, C8): "then", "else", "body", "condition", or a switch's case.</summary>
public sealed record Block(string Name, ISchematiqList<Row> Rows)
{
    public static Block Of(string name, params Row[] rows) => new(name, SchematiqList.Create(rows));
}

/// <summary>
/// A row (C7): an id, an optional name, an operation and its arguments by parameter name; for control flow, child
/// blocks of rows (C8); and whether it is one of the sheet's parameters, shown together for quick changes and exported
/// as the build method's parameters (C8).
/// </summary>
public sealed record Row(RowId Id, string? Name, string Operation, int Version, ISchematiqDictionary<string, Argument> Arguments)
{
    public ISchematiqList<Block> Blocks { get; init; } = SchematiqList.Empty<Block>();

    public bool IsParameter { get; init; }

    /// <summary>Added or changed by an assistant, and not yet touched by the maker (C21): marked in the sheet so the maker
    /// can see what to look over. Saved with the sheet; not part of what the row computes, nor of its C#.</summary>
    public bool ByAssistant { get; init; }

    public static Row Create(string operation, int version, params (string Name, Argument Argument)[] arguments) =>
        new(RowId.New(), null, operation, version, Args(arguments));

    public static ISchematiqDictionary<string, Argument> Args(params (string Name, Argument Argument)[] arguments) =>
        arguments.ToSchematiqDictionary(a => a.Name, a => a.Argument, StringComparer.Ordinal);

    public Row WithName(string? name) => this with { Name = name };

    public Row WithArgument(string parameter, Argument argument) => this with { Arguments = Arguments.SetItem(parameter, argument) };

    public Row WithBlocks(params Block[] blocks) => this with { Blocks = SchematiqList.Create(blocks) };

    public Block? Block(string name) => Blocks.FirstOrDefault(b => b.Name == name);

    /// <summary>This row with one block's rows replaced (the block added if it isn't there).</summary>
    public Row WithBlock(string name, ISchematiqList<Row> rows)
    {
        for (var i = 0; i < Blocks.Count; i++)
        {
            if (Blocks[i].Name == name)
            {
                return this with { Blocks = Blocks.SetItem(i, Blocks[i] with { Rows = rows }) };
            }
        }

        return this with { Blocks = Blocks.Push(new Block(name, rows)) };
    }
}

/// <summary>One of a function's inputs (C8): its name and kind, for numbers its unit, and the value it has when not given.</summary>
public sealed record FunctionInput(string Name, ValueKind Kind, Dimension? Dimension = null, Value? Default = null);

/// <summary>
/// A function (C8): a block with named inputs and one output, its body's last row. It appears in the toolbox as an
/// operation, called by its <see cref="Id"/>, and is exported as a C# method.
/// </summary>
public sealed record Function(string Id, string Name, ISchematiqList<FunctionInput> Inputs, ISchematiqList<Row> Body)
{
    /// <summary>The operation id of user functions starts with this, so they never clash with built-ins.</summary>
    public const string Prefix = "fn.";
}

/// <summary>Where a row sits: the rows it is among, its index there, the rows that hold that block, outermost first
/// (empty at the top level), and the function whose body it is in, if any.</summary>
public sealed record RowPlace(ISchematiqList<Row> Rows, int Index, IReadOnlyList<(Row Owner, string Block)> Owners)
{
    public Row Row => Rows[Index];

    public Function? Function { get; init; }
}

/// <summary>
/// The model (C7): an ordered list of rows, top to bottom, the source of truth, with rows nested in blocks (C8) and
/// the sheet's functions. Immutable: every edit makes a new sheet, which is what undo keeps (C15). Finding, replacing,
/// removing and naming rows work wherever in the tree a row is.
/// </summary>
public sealed record Sheet(ISchematiqList<Row> Rows)
{
    public static Sheet Empty { get; } = new(SchematiqList.Empty<Row>());

    public ISchematiqList<Function> Functions { get; init; } = SchematiqList.Empty<Function>();

    public static Sheet Of(params Row[] rows) => new(SchematiqList.Create(rows));

    /// <summary>A top-level row's index, or −1 (for a row in a block, or none; see <see cref="Find"/>).</summary>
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

    /// <summary>Whether a row is anywhere in the sheet's rows (not functions' bodies).</summary>
    public bool Contains(RowId id) => Find(Rows, id, []) is not null;

    /// <summary>Where a row is: in the sheet's tree, or in a function's body; or null.</summary>
    public RowPlace? Find(RowId id)
    {
        if (Find(Rows, id, []) is { } place)
        {
            return place;
        }

        foreach (var f in Functions)
        {
            if (Find(f.Body, id, []) is { } inFunction)
            {
                return inFunction with { Function = f };
            }
        }

        return null;
    }

    private static RowPlace? Find(ISchematiqList<Row> rows, RowId id, List<(Row, string)> owners)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Id == id)
            {
                return new RowPlace(rows, i, [.. owners]);
            }

            foreach (var block in rows[i].Blocks)
            {
                owners.Add((rows[i], block.Name));
                if (Find(block.Rows, id, owners) is { } found)
                {
                    return found;
                }

                owners.RemoveAt(owners.Count - 1);
            }
        }

        return null;
    }

    /// <summary>Every row in the sheet's tree, each before its blocks' rows (not functions' bodies).</summary>
    public IEnumerable<Row> AllRows() => All(Rows);

    private static IEnumerable<Row> All(IEnumerable<Row> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
            foreach (var inner in row.Blocks.SelectMany(b => All(b.Rows)))
            {
                yield return inner;
            }
        }
    }

    public Row this[RowId id] => Find(id)?.Row ?? throw new KeyNotFoundException($"No row {id}.");

    public Sheet Append(Row row) => this with { Rows = Rows.Push(row) };

    public Sheet Insert(int index, Row row) => this with { Rows = Rows.Insert(index, row) };

    /// <summary>Inserts a row just after another, in the same block.</summary>
    public Sheet InsertAfter(RowId after, Row row) =>
        Edit(after, (rows, i) => rows.Insert(i + 1, row)) ?? throw new KeyNotFoundException($"No row {after}.");

    /// <summary>Inserts a row into one of a row's blocks, at an index there.</summary>
    public Sheet InsertInto(RowId owner, string block, int index, Row row)
    {
        var o = this[owner];
        var rows = o.Block(block)?.Rows ?? SchematiqList.Empty<Row>();
        return Replace(o.WithBlock(block, rows.Insert(Math.Clamp(index, 0, rows.Count), row)));
    }

    /// <summary>Replaces a row, wherever it is, by one with the same id.</summary>
    public Sheet Replace(Row row) =>
        Edit(row.Id, (rows, i) => rows.SetItem(i, row)) ?? throw new KeyNotFoundException($"No row {row.Id}.");

    /// <summary>Removes a row, with its blocks, wherever it is.</summary>
    public Sheet Remove(RowId id) =>
        Edit(id, (rows, i) => rows.RemoveAt(i)) ?? throw new KeyNotFoundException($"No row {id}.");

    /// <summary>Moves a row up or down among the rows of its own block.</summary>
    public Sheet Move(RowId id, int by) => Edit(id, (rows, i) =>
    {
        var to = Math.Clamp(i + by, 0, rows.Count - 1);
        return to == i ? rows : rows.RemoveAt(i).Insert(to, rows[i]);
    }) ?? throw new KeyNotFoundException($"No row {id}.");

    // Applies a change to the list of rows a row is in, wherever that is (functions' bodies too), and rebuilds the
    // tree above it.
    private Sheet? Edit(RowId id, Func<ISchematiqList<Row>, int, ISchematiqList<Row>> change)
    {
        if (Edit(Rows, id, change) is { } rows)
        {
            return this with { Rows = rows };
        }

        for (var i = 0; i < Functions.Count; i++)
        {
            if (Edit(Functions[i].Body, id, change) is { } body)
            {
                return this with { Functions = Functions.SetItem(i, Functions[i] with { Body = body }) };
            }
        }

        return null;
    }

    /// <summary>Inserts a row into a function's body, at an index there.</summary>
    public Sheet InsertIntoFunction(string function, int index, Row row)
    {
        var f = Function(function) ?? throw new KeyNotFoundException($"No function {function}.");
        return WithFunction(f with { Body = f.Body.Insert(Math.Clamp(index, 0, f.Body.Count), row) });
    }

    private static ISchematiqList<Row>? Edit(ISchematiqList<Row> rows, RowId id, Func<ISchematiqList<Row>, int, ISchematiqList<Row>> change)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Id == id)
            {
                return change(rows, i);
            }
        }

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            for (var b = 0; b < row.Blocks.Count; b++)
            {
                if (Edit(row.Blocks[b].Rows, id, change) is { } changed)
                {
                    return rows.SetItem(i, row with { Blocks = row.Blocks.SetItem(b, row.Blocks[b] with { Rows = changed }) });
                }
            }
        }

        return null;
    }

    /// <summary>The row a name refers to, if any, anywhere in the tree (names are unique where visible, C7).</summary>
    public Row? Named(string name) => AllRows().FirstOrDefault(r => r.Name == name);

    /// <summary>
    /// Where a row's name lives (C7, scoped names: owner, 16 November 2026): its innermost enclosing object, or null for
    /// the sheet. Names are unique where they live, so a base and a lid can each have a row called body; a name
    /// doesn't reach out of its object unless qualified by the object's name (<c>lid.body</c>). The blocks of ifs,
    /// loops and functions share the names around them.
    /// </summary>
    public RowId? NameScope(RowId id) =>
        Find(id) is { } place ? place.Owners.LastOrDefault(o => Operations.Flow.ScopesNames(o.Owner.Operation)).Owner?.Id : null;

    /// <summary>Every row in the sheet and its functions' bodies.</summary>
    public IEnumerable<Row> EveryRow() => AllRows().Concat(Functions.SelectMany(f => All(f.Body)));

    /// <summary>The rows whose names live where a row's does (see <see cref="NameScope"/>), the row included.</summary>
    public IEnumerable<Row> NameNeighbours(RowId id)
    {
        var scope = NameScope(id);
        return EveryRow().Where(r => NameScope(r.Id) == scope);
    }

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

        var taken = NameNeighbours(id).Select(r => r.Name).Where(n => n is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var n = 1;
        while (taken.Contains($"{stem}{n}"))
        {
            n++;
        }

        return Replace(row.WithName($"{stem}{n}"));
    }

    public Function? Function(string id) => Functions.FirstOrDefault(f => f.Id == id);

    public Sheet WithFunction(Function function)
    {
        for (var i = 0; i < Functions.Count; i++)
        {
            if (Functions[i].Id == function.Id)
            {
                return this with { Functions = Functions.SetItem(i, function) };
            }
        }

        return this with { Functions = Functions.Push(function) };
    }
}
