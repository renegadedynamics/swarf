using System.Globalization;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Assist;

/// <summary>
/// The assistant tools (C21, docs/assistants.md): reading a sheet, editing it through the app's own commands, checking
/// it and drawing it, all as text an assistant reads. Every edit is one command (so one undo step), marks the rows it
/// adds or changes as the assistant's, and either happens whole or not at all: a mistake in any argument changes
/// nothing and says why. Results are given loudly: every error and warning in words, naming the row.
/// </summary>
public sealed partial class AssistantTools(IWorkspace workspace)
{
    // Things worth saying about the last edit, said with its report: a row named so it could be referred to, a number
    // given no unit where one is usual.
    private readonly List<string> _notes = [];

    private Sheet Sheet => workspace.State.Sheet;
    private Registry Registry => workspace.Registry;

    // ----- Reading

    /// <summary>The whole sheet: every row with its place, name, operation and result; then the functions; then how
    /// many errors and warnings there are.</summary>
    public async Task<string> Show(CancellationToken cancellationToken = default)
    {
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var s = workspace.State;
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Sheet{(s.FileName is { } f ? $" {f}" : "")}: {Count(s.Sheet.Rows)} rows{(s.Sheet.Functions.Count switch { 0 => "", 1 => ", 1 function", var n => $", {n} functions" })}.");
        if (s.Sheet.Rows.Count == 0)
        {
            text.AppendLine("No rows yet. Add one: `operations` lists what there is.");
        }

        Rows(text, s.Sheet.Rows, 1);
        foreach (var function in s.Sheet.Functions)
        {
            text.AppendLine();
            text.AppendLine(CultureInfo.InvariantCulture, $"Function {function.Name} ({function.Id[Function.Prefix.Length..]}): inputs {Inputs(function)}");
            Rows(text, function.Body, 1);
        }

        text.AppendLine();
        text.Append(Summary());
        return text.ToString();
    }

    private void Rows(StringBuilder text, IReadOnlyList<Row> rows, int depth)
    {
        foreach (var row in rows)
        {
            text.Append(new string(' ', depth * 2)).AppendLine(Line(row));
            foreach (var block in row.Blocks)
            {
                text.Append(new string(' ', (depth + 1) * 2)).AppendLine(CultureInfo.InvariantCulture,
                    $"{block.Name}:{(block.Rows.Count == 0 ? " (empty: passes the row above through)" : "")}");
                Rows(text, block.Rows, depth + 2);
            }
        }
    }

    /// <summary>One row: its place, its name, what it does and what it gave.</summary>
    private string Line(Row row)
    {
        var flags = (row.IsParameter ? " [parameter]" : "") + (row.ByAssistant ? " [yours, not yet looked over]" : "");
        return $"{Addresses.Of(Sheet, row.Id)}{(row.Name is { } n ? $" {n}" : "")}{flags}: {RowText.Describe(Sheet, Registry, row, showAbove: true)} -> {Result(workspace.State.ResultOf(row.Id))}";
    }

    private static string Result(Value? value) => value switch
    {
        null => "(not worked out yet)",
        ErrorValue { Code: "swarf.not-run" or "swarf.not-taken" } e => e.Message,
        ErrorValue e => $"ERROR {e.Message} ({e.Code})",
        { Warnings.Count: > 0 } v => $"{v.Summary}; WARNING {string.Join(" ", v.Warnings)}",
        var v => v.Summary,
    };

    private static string Inputs(Function f) =>
        f.Inputs.Count == 0 ? "none" : string.Join(", ", f.Inputs.Select(i =>
            $"{i.Name} ({Parameter.Describe(i.Kind)}{(i.Dimension is { } d && i.Kind == ValueKind.Number ? $", {Parameter.Describe(d)}" : "")}{(i.Default is { } v ? $", default {v.Summary}" : ", no default")})"));

    private static int Count(IEnumerable<Row> rows) => rows.Sum(r => 1 + r.Blocks.Sum(b => Count(b.Rows)));

    /// <summary>The operations there are, by category, with their parameters; and the sheet's functions. Filtered by
    /// words in their names, ids or categories, if given.</summary>
    public string Operations(string? filter = null)
    {
        var words = (filter ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        static bool Matches(Operation op, string w) => op.Id.Contains(w, StringComparison.OrdinalIgnoreCase) ||
                                                       op.DisplayName.Contains(w, StringComparison.OrdinalIgnoreCase) ||
                                                       op.Category.Contains(w, StringComparison.OrdinalIgnoreCase);
        bool MatchesAll(Operation op) => words.All(w => Matches(op, w));
        var all = Registry.All.Concat(Sheet.Functions.Select(Functions.AsOperation)).ToList();
        var ops = all.Where(MatchesAll).ToList();
        if (ops.Count == 0 && words.Length > 1)
        {
            // "box fillet" is two searches: every operation matching any of the words.
            ops = [.. all.Where(op => words.Any(w => Matches(op, w)))];
        }

        if (ops.Count == 0)
        {
            return $"No operation matches \"{filter}\". Run `operations` with no words to see them all.";
        }

        var text = new StringBuilder();
        foreach (var group in ops.GroupBy(o => o.Category))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{group.Key}:");
            foreach (var op in group)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  {op.Id} ({op.DisplayName}): {op.Documentation}");
                foreach (var p in op.Parameters)
                {
                    text.AppendLine(CultureInfo.InvariantCulture, $"    {p.Name}: {ParameterLine(p)}");
                }
            }
        }

        return text.ToString();
    }

    private static string ParameterLine(Parameter p)
    {
        var kind = string.Join(" or ", p.AlsoAccepts.Prepend(p.Kind).Select(Parameter.Describe));
        if (p.Kind == ValueKind.Number && p.Dimension is { } d)
        {
            kind = Parameter.Describe(d);
        }

        var parts = new List<string> { kind };
        if (p.Choices is { Count: > 0 } choices)
        {
            parts.Add($"one of {string.Join(", ", choices)}");
        }

        if (p.OnlyWhen is { } when)
        {
            parts.Add($"only when {when.Choice} is {string.Join(", ", when.Options)}; filled in with the solid the faces or sketch came from when Swarf can tell");
        }
        else if (p.Default is { } value)
        {
            parts.Add($"default {value.Summary}");
        }
        else if (p.TakesAbove)
        {
            parts.Add("the row above unless given");
        }
        else
        {
            parts.Add("needed");
        }

        if (p.Documentation.Length > 0)
        {
            parts.Add(p.Documentation);
        }

        return string.Join("; ", parts);
    }

    /// <summary>One row in full: what it does, each parameter and what it's given, its result in detail, and the rows
    /// it can refer to.</summary>
    public async Task<string> Describe(string row, CancellationToken cancellationToken = default)
    {
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var id = Addresses.Find(Sheet, row);
        var r = Sheet[id];
        var op = Commands.OperationOf(Sheet, Registry, r.Operation);
        var text = new StringBuilder();
        text.AppendLine(Line(r));
        if (op is null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Swarf doesn't know the operation {r.Operation}.");
            return text.ToString();
        }

        text.AppendLine(CultureInfo.InvariantCulture, $"Operation {op.Id} ({op.DisplayName}): {op.Documentation}");
        foreach (var p in op.Parameters)
        {
            if (!op.Uses(p, r.Arguments))
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  {p.Name}: not used, as {p.OnlyWhen!.Choice} isn't {string.Join(", ", p.OnlyWhen.Options)}");
                continue;
            }

            var given = r.Arguments.TryGetValue(p.Name, out var a)
                ? (RowText.Argument(Sheet, Registry, a) is { Length: > 0 } t ? t : "the row above")
                : p.Default is { } d ? $"not given: its default, {d.Summary}" : p.TakesAbove ? "not given" : "MISSING";
            text.AppendLine(CultureInfo.InvariantCulture, $"  {p.Name} = {given}   ({ParameterLine(p)})");
        }

        text.Append(Detail(workspace.State.ResultOf(id)));
        var visible = Tree.Visible(Sheet, id).Where(v => !v.Owner || v.Row.Operation is Flow.For or Flow.While or Flow.Until).ToList();
        if (visible.Count > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"It can refer to: {string.Join(", ", visible.Select(v => $"@{v.Row.Name ?? Addresses.Of(Sheet, v.Row.Id)}{(v.Owner ? " (the loop's running result)" : "")}"))}.");
        }

        return text.ToString();
    }

    private static string Detail(Value? value)
    {
        var text = new StringBuilder();
        switch (value)
        {
            case PartValue p:
            {
                var b = p.Part.Bounds();
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: a solid, volume {NumberValue.Format(p.Part.Volume)} mm³, area {NumberValue.Format(p.Part.Area)} mm²,");
                text.AppendLine(CultureInfo.InvariantCulture, $"  from ({F(b.Min.X)}, {F(b.Min.Y)}, {F(b.Min.Z)}) to ({F(b.Max.X)}, {F(b.Max.Y)}, {F(b.Max.Z)}) mm, {p.Part.Faces().Count} faces, {p.Part.Edges().Count} edges.");
                break;
            }

            case SketchValue k:
            {
                var b = k.Sketch.Bounds();
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: a sketch of {k.Sketch.Faces().Count} faces, area {NumberValue.Format(k.Sketch.Area)} mm², from ({F(b.Min.X)}, {F(b.Min.Y)}, {F(b.Min.Z)}) to ({F(b.Max.X)}, {F(b.Max.Y)}, {F(b.Max.Z)}) mm.");
                break;
            }

            case OutlineValue o:
            {
                var (start, end) = (o.Segments[0].PositionAt(0), o.End);
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: an outline of {o.Segments.Count} segments, from ({F(start.X)}, {F(start.Y)}, {F(start.Z)}) to ({F(end.X)}, {F(end.Y)}, {F(end.Z)}); {(end.IsEqual(start, BuiltIn.ClosedTolerance) ? "closed" : "open (Close adds a line back)")}.");
                break;
            }

            case var v:
                text.AppendLine(CultureInfo.InvariantCulture, $"Result: {Result(v)}");
                break;
        }

        foreach (var warning in value?.Warnings ?? [])
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"WARNING {warning}");
        }

        return text.ToString();
    }

    private static string F(double x) => NumberValue.Format(Math.Round(x, 4));

    // ----- Checking

    /// <summary>Every error and warning in the sheet (and its functions' previews), naming each row; or that there are
    /// none, with the sheet's result.</summary>
    public async Task<string> Check(CancellationToken cancellationToken = default)
    {
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var text = new StringBuilder();
        foreach (var row in AllRows())
        {
            switch (workspace.State.ResultOf(row.Id))
            {
                case ErrorValue { Code: "swarf.not-run" or "swarf.not-taken" }:
                    break;
                case ErrorValue e:
                    text.AppendLine(CultureInfo.InvariantCulture, $"ERROR at {Addresses.Of(Sheet, row.Id)}{(row.Name is { } n ? $" ({n})" : "")}: {e.Message} ({e.Code})");
                    break;
                case { Warnings.Count: > 0 } v:
                    text.AppendLine(CultureInfo.InvariantCulture, $"WARNING at {Addresses.Of(Sheet, row.Id)}{(row.Name is { } m ? $" ({m})" : "")}: {string.Join(" ", v.Warnings)}");
                    break;
            }
        }

        text.Append(Summary());
        return text.ToString();
    }

    private IEnumerable<Row> AllRows() => Sheet.AllRows().Concat(Sheet.Functions.SelectMany(f => new Sheet(f.Body).AllRows()));

    private string Summary()
    {
        var results = AllRows().Select(r => workspace.State.ResultOf(r.Id)).ToList();
        var errors = results.Count(v => v is ErrorValue { Code: not ("swarf.not-run" or "swarf.not-taken") });
        var warnings = results.Count(v => v is not ErrorValue && v?.Warnings.Count > 0);
        var marked = Marks.Marked(Sheet).Count;
        var last = Sheet.Rows.Count > 0 ? Sheet.Rows[^1] : null;
        var result = last is null ? "" : $" The sheet's result ({Addresses.Of(Sheet, last.Id)}) is {Result(workspace.State.ResultOf(last.Id))}.";
        var status = errors == 0 && warnings == 0 ? "No errors or warnings." : $"{errors} error{(errors == 1 ? "" : "s")}, {warnings} warning{(warnings == 1 ? "" : "s")}.";
        return $"{status}{result}{(marked > 0 ? $" {marked} row{(marked == 1 ? " is marked as yours until the maker looks it over." : "s are marked as yours until the maker looks them over.")}" : "")}\n";
    }

    // ----- Editing

    /// <summary>
    /// Adds a row of an operation (by id, such as part.box, or name, such as Box; or a function's name): after a row,
    /// into a block (<c>6.body</c>) or a function's body (<c>hole:</c>), or at the end of the sheet. Arguments by
    /// parameter name, as text (<see cref="ArgumentText"/>); parameters not given take Swarf's usual guesses.
    /// </summary>
    public async Task<string> Add(string operation, IReadOnlyDictionary<string, string>? arguments = null, string? after = null, string? into = null,
                                  string? name = null, CancellationToken cancellationToken = default)
    {
        var op = FindOperation(operation);
        RowId? added = null;
        Edit(s =>
        {
            AppState a;
            if (into is { } block)
            {
                if (block.EndsWith(':'))
                {
                    var function = s.Sheet.Function(Function.Prefix + block.TrimEnd(':').Trim()) ??
                                   throw new AssistException($"There is no function \"{block.TrimEnd(':')}\".");
                    a = Commands.AddRow(s with { Editing = function.Id, Selected = null }, Registry, op.Id);
                }
                else
                {
                    var (owner, blockName) = Addresses.FindBlock(s.Sheet, block);
                    a = Commands.AddInto(s, Registry, op.Id, owner, blockName);
                }
            }
            else if (after is { } a1)
            {
                a = Commands.AddRow(s with { Selected = Addresses.Find(s.Sheet, a1), Editing = null }, Registry, op.Id);
            }
            else
            {
                a = Commands.AddRow(s with { Selected = null, Editing = null }, Registry, op.Id);
            }

            added = a.Selected!.Value;
            a = SetAll(a, added.Value, op, arguments);
            // The target (or a hole's solid) follows the faces or sketch the assistant gave, not the ones a new row guessed.
            a = Commands.Retarget(a, Registry, added.Value, Given);
            if (name is not null)
            {
                a = Rename(a, added.Value, name);
            }

            return a with { Editing = s.Editing, Selected = s.Selected };
        });
        return await Report("Added", added!.Value, cancellationToken).ConfigureAwait(false);

        bool Given(string parameter) => arguments?.Keys.Any(k => string.Equals(k, parameter, StringComparison.OrdinalIgnoreCase)) == true;
    }

    /// <summary>Sets some of a row's arguments, as text; <c>default</c> (or nothing) takes the parameter's default.</summary>
    public async Task<string> Set(string row, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken = default)
    {
        var id = Addresses.Find(Sheet, row);
        var op = Commands.OperationOf(Sheet, Registry, Sheet[id].Operation) ?? throw new AssistException($"Swarf doesn't know row {row}'s operation.");
        Edit(s => SetAll(s, id, op, arguments));
        return await Report("Changed", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Names a row (or clears its name, with nothing). Names are how rows refer to each other.</summary>
    public async Task<string> Name(string row, string? name, CancellationToken cancellationToken = default)
    {
        var id = Addresses.Find(Sheet, row);
        Edit(s => Rename(s, id, name));
        return await Report("Named", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes a row, with its blocks. Rows that referred to it say so, loudly.</summary>
    public async Task<string> Delete(string row, CancellationToken cancellationToken = default)
    {
        var id = Addresses.Find(Sheet, row);
        var said = Line(Sheet[id]);
        Edit(s => Commands.DeleteRow(s, id));
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        return $"Deleted {said}\n{Summary()}";
    }

    /// <summary>Moves a row: up or down in its block, in (into the block shown above it) or out (after its block's owner).</summary>
    public async Task<string> Move(string row, string how, CancellationToken cancellationToken = default)
    {
        var id = Addresses.Find(Sheet, row);
        Edit(s => how.ToLowerInvariant() switch
        {
            "up" => Commands.MoveRow(s, id, -1),
            "down" => Commands.MoveRow(s, id, 1),
            "in" => Commands.MoveIn(s, id),
            "out" => Commands.MoveOut(s, id),
            _ => throw new AssistException($"Move up, down, in or out; not \"{how}\"."),
        }, mustChange: $"Row {row} can't move {how} from where it is.");
        return await Report("Moved", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Makes a top-level number one of the sheet's parameters (or not): exported as an argument of the C#.</summary>
    public async Task<string> MakeParameter(string row, bool on, CancellationToken cancellationToken = default)
    {
        var id = Addresses.Find(Sheet, row);
        if (Sheet[id].Operation != "value.number" || Sheet.Find(id) is not { Owners.Count: 0, Function: null })
        {
            throw new AssistException("Only a number row at the top of the sheet can be a parameter.");
        }

        Edit(s => Commands.SetParameter(s, id, on));
        return await Report(on ? "Made a parameter:" : "No longer a parameter:", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Adds a case to a switch row, before its default.</summary>
    public async Task<string> AddCase(string row, string key, CancellationToken cancellationToken = default)
    {
        var id = Addresses.Find(Sheet, row);
        Edit(s => Commands.AddCase(s, id, key), mustChange: $"Row {row} isn't a switch, or already has the case \"{key}\".");
        return await Report("Added a case to", id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Makes a function with inputs written <c>name:kind=default</c> (kinds: solid, sketch, length, angle, number, offset,
    /// yes-or-no, text, list, object), such as <c>shape:solid</c> and <c>radius:length=3</c>. Its rows are added with
    /// <c>into "name:"</c>; it is called like an operation, by its name.
    /// </summary>
    public string NewFunction(string name, IEnumerable<string> inputs)
    {
        var parsed = inputs.Select(Input).ToList();
        string? id = null;
        Edit(s =>
        {
            var a = Commands.NewFunction(s, name);
            id = a.Editing!;
            var f = a.Sheet.Function(id)!;
            a = Commands.SetFunction(a, f with { Inputs = Schematiq.Collections.SchematiqList.Create(parsed.ToArray()) });
            return a with { Editing = s.Editing, Selected = s.Selected };
        });
        return $"Made the function {name} ({id![Function.Prefix.Length..]}) with inputs {Inputs(Sheet.Function(id)!)}. Add its rows with into \"{id[Function.Prefix.Length..]}:\".";
    }

    private static FunctionInput Input(string text)
    {
        var (head, def) = text.Split('=', 2) is [var h, var d] ? (h, d.Trim()) : (text, null);
        var (name, kindText) = head.Split(':', 2) is [var n, var k] ? (n.Trim(), k.Trim().ToLowerInvariant()) : (head.Trim(), "length");
        (ValueKind Kind, Dimension? Dimension) kind = kindText switch
        {
            "solid" => (ValueKind.Part, null),
            "sketch" => (ValueKind.Sketch, null),
            "length" => (ValueKind.Number, Dimension.Length),
            "angle" => (ValueKind.Number, Dimension.Angle),
            "number" => (ValueKind.Number, Dimension.None),
            "offset" or "point" => (ValueKind.Vector, null),
            "yes-or-no" or "boolean" => (ValueKind.Boolean, null),
            "text" => (ValueKind.Text, null),
            "list" => (ValueKind.List, null),
            "group" or "object" => (ValueKind.Object, null), // "object" from before groups were called groups
            _ => throw new AssistException($"\"{kindText}\" isn't a kind of input; the kinds are solid, sketch, length, angle, number, offset, yes-or-no, text, list, object."),
        };
        Value? value = null;
        if (def is not null)
        {
            var probe = new Parameter(name, name, kind.Kind) { Dimension = kind.Dimension };
            value = ArgumentText.Parse(Core.Sheets.Sheet.Empty, probe, def) is { Argument: Literal l } ? l.Value
                : throw new AssistException($"The default of {name} must be a value, such as 3 mm; not \"{def}\".");
        }

        return new FunctionInput(name, kind.Kind, kind.Dimension, value);
    }

    // Sets arguments within one command: all or nothing.
    private AppState SetAll(AppState s, RowId id, Operation op, IReadOnlyDictionary<string, string>? arguments)
    {
        foreach (var (parameter, text) in arguments ?? new Dictionary<string, string>())
        {
            var p = op.Parameters.FirstOrDefault(x => string.Equals(x.Name, parameter, StringComparison.OrdinalIgnoreCase))
                    ?? throw new AssistException($"{op.DisplayName} has no parameter \"{parameter}\"; its parameters are {string.Join(", ", op.Parameters.Select(x => x.Name))}.");
            var given = ArgumentText.Parse(s.Sheet, p, text, id);
            if (given.Argument is Literal { Value: NumberValue { Dimension: Dimension.None } n } && p.Dimension is null &&
                p.Default is NumberValue { Dimension: not Dimension.None } usual)
            {
                _notes.Add($"Note: {p.Name}={text.Trim()} is a plain number. For a length or an angle, write the unit, as {NumberValue.Format(n.Number)} {(usual.Dimension == Dimension.Length ? "mm" : "°")}.");
            }

            if (given.Target is { } target)
            {
                var unnamed = s.Sheet[target].Name is null;
                var before = s;
                s = Commands.Reference(s, Registry, id, p.Name, target, given.Path);
                if (ReferenceEquals(before, s) && !Equals(s.Sheet[id].Arguments.GetValueOrDefault(p.Name), Expected(target, given.Path)))
                {
                    throw new AssistException($"Row {Addresses.Of(s.Sheet, id)} can't refer to {text}: a row can use only rows above it, in its block or the blocks around it (C7).");
                }

                if (unnamed && s.Sheet[target].Name is { } named)
                {
                    _notes.Add($"Note: row {Addresses.Of(s.Sheet, target)} was named {named}, so {Addresses.Of(s.Sheet, id)} can refer to it.");
                }
            }
            else
            {
                s = Commands.SetArgument(s, id, p.Name, given.Argument);
            }
        }

        return s;
    }

    private static Argument Expected(RowId target, IReadOnlyList<PathStep>? path) =>
        path is { Count: > 0 } ? new PathReference(new RowReference(target), Schematiq.Collections.SchematiqList.Create(path.ToArray())) : new RowReference(target);

    private static AppState Rename(AppState s, RowId id, string? name)
    {
        if (Commands.CheckName(s.Sheet, id, name) is { } problem)
        {
            throw new AssistException(problem);
        }

        return Commands.Rename(s, id, name);
    }

    private Operation FindOperation(string text)
    {
        var t = text.Trim();
        var all = Registry.All.Concat(Sheet.Functions.Select(Functions.AsOperation)).ToList();
        var byId = all.FirstOrDefault(o => string.Equals(o.Id, t, StringComparison.OrdinalIgnoreCase) ||
                                           string.Equals(o.Id, Function.Prefix + t, StringComparison.OrdinalIgnoreCase));
        if (byId is not null)
        {
            return byId;
        }

        var byName = all.Where(o => string.Equals(o.DisplayName, t, StringComparison.OrdinalIgnoreCase)).ToList();
        return byName.Count switch
        {
            1 => byName[0],
            0 => throw new AssistException($"There is no operation \"{text}\". `operations` lists them; or give part of a name to `operations` to search."),
            _ => throw new AssistException($"\"{text}\" could be {string.Join(" or ", byName.Select(o => o.Id))}: give the id."),
        };
    }

    // One command, one undo step: the rows it changes are marked as the assistant's (C21). A mistake anywhere throws
    // before anything changes.
    private void Edit(Func<AppState, AppState> command, string? mustChange = null)
    {
        var changed = false;
        _notes.Clear();
        workspace.Apply(s =>
        {
            var a = command(s);
            changed = !ReferenceEquals(a.Sheet, s.Sheet);
            if (!changed)
            {
                return a;
            }

            // The commands inside a call each push an undo step; the call is one, back to the sheet before it.
            var undo = s.History.Undo.Push(s.Sheet);
            if (undo.Count > Commands.UndoDepth)
            {
                undo = undo.RemoveAt(0);
            }

            return a with { Sheet = Marks.ByAssistant(s.Sheet, a.Sheet), History = new History(undo, Schematiq.Collections.SchematiqList.Empty<Sheet>()) };
        });
        if (!changed && mustChange is not null)
        {
            throw new AssistException(mustChange);
        }
    }

    private async Task<string> Report(string did, RowId id, CancellationToken cancellationToken)
    {
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var notes = string.Concat(_notes.Select(n => n + "\n"));
        return $"{did} {Line(Sheet[id])}\n{notes}{Summary()}";
    }

    // ----- Seeing

    /// <summary>A PNG of a row's result (the sheet's result if none is named), from a view; a selector row's
    /// selected faces marked on the shape it selects from.</summary>
    public async Task<byte[]> Picture(string? row = null, string view = "iso", int width = 800, int height = 600, CancellationToken cancellationToken = default)
    {
        await workspace.Settle(cancellationToken).ConfigureAwait(false);
        var s = workspace.State;
        if (s.Sheet.Rows.Count == 0 && row is null)
        {
            throw new AssistException("There's nothing to draw: the sheet has no rows.");
        }

        var id = row is null ? s.Sheet.Rows[^1].Id : Addresses.Find(s.Sheet, row);
        var shown = Shown.For(s with { Selected = id, Editing = s.Sheet.Find(id)?.Function?.Id, Inspecting = null })
                    ?? throw new AssistException($"Row {Addresses.Of(s.Sheet, id)} has nothing to draw: {Result(s.ResultOf(id))}.");
        if (shown.Row != id && shown.Faces.Count == 0 && shown.Edges.Count == 0)
        {
            throw new AssistException($"Row {Addresses.Of(s.Sheet, id)} has nothing to draw: {Result(s.ResultOf(id))}.");
        }

        return Pictures.Png(shown.Shape, view, width, height, shown.Faces);
    }
}
