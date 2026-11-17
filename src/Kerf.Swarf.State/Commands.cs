using System.Globalization;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// The commands (C15): pure functions from one state to the next. Each change to the sheet is one undo step. A command
/// that changes nothing returns the same state, so the store can tell. Rows can be anywhere in the tree: in blocks
/// (C8), or in a function's body.
/// </summary>
public static class Commands
{
    /// <summary>How many sheets undo keeps.</summary>
    public const int UndoDepth = 500;

    // ----- Changing the sheet

    /// <summary>A new sheet, one undo step later; the selection kept if its row survives.</summary>
    public static AppState Edit(AppState s, Sheet sheet, RowId? select = null)
    {
        if (ReferenceEquals(sheet, s.Sheet))
        {
            return s;
        }

        // A maker's edit touches the rows it changes: they lose the assistant's mark (C21). The assistant tools mark
        // the rows they change after this, in the same undo step.
        sheet = Marks.Touched(s.Sheet, sheet);

        var undo = s.History.Undo.Push(s.Sheet);
        if (undo.Count > UndoDepth)
        {
            undo = undo.RemoveAt(0);
        }

        var editing = s.Editing is { } f && sheet.Function(f) is null ? null : s.Editing;
        return s with
        {
            Sheet = sheet,
            History = new History(undo, SchematiqList.Empty<Sheet>()),
            Selected = Keep(sheet, select ?? s.Selected, editing),
            Picked = new HashSet<ElementRef>(),
            Editing = editing,
        };
    }

    /// <summary>An operation by id: a built-in, or one of the sheet's functions (C8).</summary>
    public static Operation? OperationOf(Sheet sheet, Registry registry, string id) =>
        id.StartsWith(Function.Prefix, StringComparison.Ordinal) && sheet.Function(id) is { } f ? Functions.AsOperation(f) : registry.Find(id);

    /// <summary>A new row of an operation, filled in as a maker would expect: the row above where the operation takes it,
    /// a selector of the top edges or faces where it needs some, and the parameters' defaults; and a flow row's blocks.
    /// A part it can't guess (a Boolean's tool) is left for the user, and shows as missing.</summary>
    private static Row NewRow(Operation op, ValueKind? above, bool hasAbove)
    {
        var arguments = new List<(string, Argument)>();
        foreach (var p in op.Parameters)
        {
            if (DefaultArgument(p, above, hasAbove) is { } argument)
            {
                arguments.Add((p.Name, argument));
            }
        }

        var version = op.Id.StartsWith(Function.Prefix, StringComparison.Ordinal) ? 1 : op.Version;
        var row = Row.Create(op.Id, version, [.. arguments]);
        return Flow.BlocksOf(op.Id) is { Count: > 0 } blocks ? row.WithBlocks([.. blocks.Select(b => Block.Of(b))]) : row;
    }

    /// <summary>Adds a row of an operation after the selected row, in the same block (or at the end of what is being
    /// edited), and selects it.</summary>
    public static AppState AddRow(AppState s, Registry registry, string operation)
    {
        var op = OperationOf(s.Sheet, registry, operation) ?? throw new ArgumentException($"No operation {operation}.", nameof(operation));
        if (s.SelectedRow is { } selected)
        {
            var row = NewRow(op, OperationOf(s.Sheet, registry, selected.Operation)?.Output, hasAbove: true);
            return ExpandNew(Edit(s, WithTarget(s.Sheet.InsertAfter(selected.Id, row), registry, row.Id, keepResult: false), row.Id), row);
        }

        var rows = Tree.Rows(s);
        var last = rows.Count > 0 ? OperationOf(s.Sheet, registry, rows[^1].Operation)?.Output : null;
        var added = NewRow(op, last, rows.Count > 0);
        var sheet = s.Editing is { } f ? s.Sheet.InsertIntoFunction(f, rows.Count, added) : s.Sheet.Append(added);
        return ExpandNew(Edit(s, WithTarget(sheet, registry, added.Id, keepResult: false), added.Id), added);
    }

    /// <summary>Adds a row of an operation at the end of one of a row's blocks, and selects it.</summary>
    public static AppState AddInto(AppState s, Registry registry, string operation, RowId owner, string block)
    {
        var op = OperationOf(s.Sheet, registry, operation) ?? throw new ArgumentException($"No operation {operation}.", nameof(operation));
        if (s.Sheet.Find(owner) is not { } place)
        {
            return s;
        }

        var rows = place.Row.Block(block)?.Rows ?? SchematiqList.Empty<Row>();
        var aboveId = rows.Count > 0 ? rows[^1].Id : Tree.Above(s.Sheet, owner);
        var above = aboveId is { } a ? OperationOf(s.Sheet, registry, s.Sheet[a].Operation)?.Output : null;
        var row = NewRow(op, above, aboveId is not null);
        return ExpandNew(Edit(s, WithTarget(s.Sheet.InsertInto(owner, block, rows.Count, row), registry, row.Id, keepResult: false), row.Id), row);
    }

    private static Argument? DefaultArgument(Parameter p, ValueKind? above, bool hasAbove)
    {
        switch (p.Kind)
        {
            case ValueKind.Part or ValueKind.Sketch or ValueKind.Outline or ValueKind.List or ValueKind.Object or ValueKind.Boolean when p.TakesAbove && hasAbove:
                return Above.Instance;
            case ValueKind.Edges or ValueKind.Faces when p.TakesAbove && above == p.Kind:
                return Above.Instance;
            case ValueKind.Edges or ValueKind.Faces when hasAbove:
                var steps = p.DefaultSteps is { } given ? Core.Selection.SelectorSteps.Parse(given) : Selectors.Top;
                return Selectors.Inline(Selectors.Of(p.Kind), steps, Above.Instance);
            default:
                return p.Default is { } d ? new Literal(d) : null;
        }
    }

    public static AppState DeleteRow(AppState s, RowId id)
    {
        if (s.Sheet.Find(id) is not { } place)
        {
            return s;
        }

        // The next row in the same block, or the one before, or the block's owner.
        RowId? next = place.Index + 1 < place.Rows.Count ? place.Rows[place.Index + 1].Id
            : place.Index > 0 ? place.Rows[place.Index - 1].Id
            : place.Owners.Count > 0 ? place.Owners[^1].Owner.Id : null;
        return Edit(s, s.Sheet.Remove(id), next) with { Selected = next };
    }

    /// <summary>Moves a row up (negative) or down among the rows of its block. References keep pointing at the same
    /// rows, so a move that puts a row below one it uses shows that loudly, as the evaluator's "row-below" error.</summary>
    public static AppState MoveRow(AppState s, RowId id, int by)
    {
        if (s.Sheet.Find(id) is not { } place || by == 0 || place.Index + by < 0 || place.Index + by >= place.Rows.Count)
        {
            return s;
        }

        return Edit(s, s.Sheet.Move(id, by), id);
    }

    /// <summary>Moves a row out of its block, to just after the block's owner (Alt+Left). References keep pointing at
    /// the same rows, so one that can no longer be seen shows loudly, as the evaluator's error.</summary>
    public static AppState MoveOut(AppState s, RowId id)
    {
        if (s.Sheet.Find(id) is not { Owners.Count: > 0 } place)
        {
            return s;
        }

        var owner = place.Owners[^1].Owner.Id;
        return Edit(s, s.Sheet.Remove(id).InsertAfter(owner, place.Row), id);
    }

    /// <summary>Moves a row into the block shown just above it (Alt+Right): the last block of the row before it, at its
    /// end. Nothing if the row before has no blocks.</summary>
    public static AppState MoveIn(AppState s, RowId id)
    {
        if (s.Sheet.Find(id) is not { Index: > 0 } place || place.Rows[place.Index - 1] is not { Blocks.Count: > 0 } above)
        {
            return s;
        }

        var block = above.Blocks[^1];
        return Edit(s, s.Sheet.Remove(id).InsertInto(above.Id, block.Name, block.Rows.Count, place.Row), id);
    }

    /// <summary>Why a row can't have a name, or null if it can. Names are optional, not blank, and unique where they
    /// live: in the row's object, or in the sheet (C7, scoped names).</summary>
    public static string? CheckName(Sheet sheet, RowId id, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null; // no name
        }

        var clash = sheet.NameNeighbours(id).FirstOrDefault(r => r.Id != id && string.Equals(r.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (clash is not null)
        {
            var label = Tree.Label(sheet, clash.Id);
            return $"{char.ToUpperInvariant(label[0])}{label[1..]} is already called \"{clash.Name}\".";
        }

        return name.Contains('.') || name.Contains('[') ? "A name can't have a dot or a bracket: they reach into objects and lists." : null;
    }

    public static AppState Rename(AppState s, RowId id, string? name)
    {
        if (s.Sheet.Find(id) is not { } place || CheckName(s.Sheet, id, name) is not null)
        {
            return s;
        }

        var trimmed = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        return place.Row.Name == trimmed ? s : Edit(s, s.Sheet.Replace(place.Row.WithName(trimmed)));
    }

    /// <summary>Sets one of a row's arguments (null removes it, so the parameter's default or a "missing" error shows).
    /// Given the registry, choosing to join, cut or intersect fills in a missing target as a new row would, in the same
    /// step.</summary>
    public static AppState SetArgument(AppState s, RowId id, string parameter, Argument? argument, Registry? registry = null)
    {
        if (s.Sheet.Find(id) is not { } place)
        {
            return s;
        }

        var row = place.Row;
        var current = row.Arguments.TryGetValue(parameter, out var a) ? a : null;
        if (Equals(current, argument))
        {
            return s;
        }

        var changed = argument is null
            ? row with { Arguments = row.Arguments.Remove(parameter) }
            : row.WithArgument(parameter, argument);
        var sheet = s.Sheet.Replace(changed);
        return Edit(s, registry is null ? sheet : WithTarget(sheet, registry, id, keepResult: true));
    }

    // ----- Joining, cutting or intersecting (Extrude, Extrude sketch and Revolve: owner, 16 November 2026)

    /// <summary>
    /// Gives a row that can join, cut or intersect, and has no target, the solid its faces or sketch came from: through
    /// selectors (inline or rows of their own) and sketches placed on faces. A new row (keepResult false) is then set to
    /// join, as most extrusions and revolutions are; with no such solid it stays a new solid, for the maker to choose.
    /// Never a guess: if the faces or sketch don't lead back to a solid, nothing is filled in.
    /// </summary>
    private static Sheet WithTarget(Sheet sheet, Registry registry, RowId id, bool keepResult)
    {
        var row = sheet[id];
        var parameters = OperationOf(sheet, registry, row.Operation)?.Parameters ?? [];
        // A target used only when combining (C22), or a solid that's always used, filled from the sketch (a hole row's).
        var target = parameters.FirstOrDefault(p => p.OnlyWhen is not null && p.Kind == ValueKind.Part) ?? parameters.FirstOrDefault(p => p.FilledFromSketch);
        if (target is null || row.Arguments.ContainsKey(target.Name))
        {
            return sheet;
        }

        // The faces or sketch it is made from; for a copy of a solid (mirror, pattern), the solid itself: joined to its copies.
        var from = row.Arguments.GetValueOrDefault("faces") ?? row.Arguments.GetValueOrDefault("sketch") ?? row.Arguments.GetValueOrDefault("shape");
        if (from is null || SolidBehind(sheet, registry, id, from, 0) is not { } solid || !Tree.Visible(sheet, id).Any(v => v.Row.Id == solid && !v.Owner))
        {
            return sheet;
        }

        var (named, argument) = SolidFrom(sheet, registry, solid, id);
        var changed = named[id].WithArgument(target.Name, argument);
        if (!keepResult && target.OnlyWhen is { } when)
        {
            changed = changed.WithArgument(when.Choice, new Literal(new ChoiceValue(when.Options[0])));
        }

        return named.Replace(changed);
    }

    /// <summary>
    /// For the assistant's tools, after it has set a new row's arguments (<paramref name="given"/> says which, by name):
    /// the target worked out again from the faces or sketch it gave, unless it gave a target; and joining, unless it said
    /// what to do. A target given with no result joins. A hole row's solid is worked out again the same way.
    /// </summary>
    public static AppState Retarget(AppState s, Registry registry, RowId id, Func<string, bool> given)
    {
        if (s.Sheet.Find(id) is not { } place || OperationOf(s.Sheet, registry, place.Row.Operation)?.Parameters is not { } parameters ||
            (parameters.FirstOrDefault(p => p.OnlyWhen is not null && p.Kind == ValueKind.Part) ?? parameters.FirstOrDefault(p => p.FilledFromSketch)) is not
                { } target)
        {
            return s;
        }

        var row = place.Row;
        var targetGiven = given(target.Name);
        var resultGiven = target.OnlyWhen is not { } when || given(when.Choice);
        if (!targetGiven)
        {
            row = row with { Arguments = row.Arguments.Remove(target.Name) };
        }

        if (!resultGiven && target.OnlyWhen is { } choice)
        {
            row = row with { Arguments = row.Arguments.Remove(choice.Choice) };
            if (targetGiven)
            {
                row = row.WithArgument(choice.Choice, new Literal(new ChoiceValue(choice.Options[0])));
            }
        }

        var sheet = s.Sheet.Replace(row);
        sheet = targetGiven ? sheet : WithTarget(sheet, registry, id, keepResult: resultGiven);
        return sheet.Equals(s.Sheet) ? s : Edit(s, sheet);
    }

    /// <summary>The row whose solid an argument of row <paramref name="at"/> comes from, if it comes from one.</summary>
    private static RowId? SolidBehind(Sheet sheet, Registry registry, RowId at, Argument argument, int depth)
    {
        if (depth > 20)
        {
            return null; // a chain this long isn't one a maker built on purpose
        }

        return argument switch
        {
            Call c when Selectors.OfOperation(c.Operation) is not null && c.Arguments.TryGetValue("shape", out var shape) => SolidBehind(sheet, registry, at, shape, depth + 1),
            Above => Tree.Above(sheet, at) is { } above ? SolidOf(above) : null,
            RowReference r when sheet.Find(r.Row) is not null => SolidOf(r.Row),
            _ => null,
        };

        RowId? SolidOf(RowId source)
        {
            var row = sheet[source];
            if (OperationOf(sheet, registry, row.Operation)?.Output == ValueKind.Part)
            {
                return source;
            }

            if (Selectors.OfOperation(row.Operation) is not null && row.Arguments.TryGetValue("shape", out var shape))
            {
                return SolidBehind(sheet, registry, source, shape, depth + 1);
            }

            return row.Operation == "sketch.on-face" && row.Arguments.TryGetValue("face", out var face) ? SolidBehind(sheet, registry, source, face, depth + 1) : null;
        }
    }

    /// <summary>Points an argument at another row it can see, naming that row first if it has no name (C7: a reference
    /// shows the name), in one undo step.</summary>
    public static AppState Reference(AppState s, Registry registry, RowId id, string parameter, RowId target, IReadOnlyList<PathStep>? path = null)
    {
        if (s.Sheet.Find(id) is null || s.Sheet.Find(target) is null || !Tree.Visible(s.Sheet, id).Any(v => v.Row.Id == target))
        {
            return s;
        }

        var stem = OperationOf(s.Sheet, registry, s.Sheet[target].Operation)?.NameStem ?? "row";
        var sheet = s.Sheet.EnsureNamed(target, stem);
        Argument reference = path is { Count: > 0 } ? new PathReference(new RowReference(target), path.ToSchematiqList()) : new RowReference(target);
        var row = sheet[id].WithArgument(parameter, reference);
        return Edit(s, sheet.Replace(row));
    }

    // ----- Parameters, cases and functions (C8)

    /// <summary>Marks a number row as one of the sheet's parameters, or not.</summary>
    public static AppState SetParameter(AppState s, RowId id, bool parameter) =>
        s.Sheet.Find(id) is { } place && place.Row.IsParameter != parameter ? Edit(s, s.Sheet.Replace(place.Row with { IsParameter = parameter })) : s;

    /// <summary>Adds a case to a switch, before its default; nothing if the case is there already.</summary>
    public static AppState AddCase(AppState s, RowId id, string key)
    {
        if (s.Sheet.Find(id) is not { } place || string.IsNullOrWhiteSpace(key) || place.Row.Block(Flow.CasePrefix + key.Trim()) is not null)
        {
            return s;
        }

        var row = place.Row;
        var cases = row.Blocks.Where(b => b.Name != Flow.Default).Append(Block.Of(Flow.CasePrefix + key.Trim()));
        var blocks = row.Block(Flow.Default) is { } d ? cases.Append(d) : cases;
        return Edit(s, s.Sheet.Replace(row with { Blocks = blocks.ToSchematiqList() }));
    }

    public static AppState RemoveBlock(AppState s, RowId id, string block) =>
        s.Sheet.Find(id) is { } place && place.Row.Block(block) is not null
            ? Edit(s, s.Sheet.Replace(place.Row with { Blocks = place.Row.Blocks.Where(b => b.Name != block).ToSchematiqList() }))
            : s;

    /// <summary>A new function (C8), with one input, a solid, and no rows yet; editing it starts.</summary>
    public static AppState NewFunction(AppState s, string name)
    {
        var stem = new string([.. name.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
        stem = stem.Length == 0 ? "function" : stem;
        var id = Function.Prefix + stem;
        for (var n = 2; s.Sheet.Function(id) is not null; n++)
        {
            id = Function.Prefix + stem + n.ToString(CultureInfo.InvariantCulture);
        }

        var function = new Function(id, name, SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Empty<Row>());
        return Edit(s, s.Sheet.WithFunction(function)) with { Editing = id, Selected = null };
    }

    /// <summary>Edits a function's body (or the sheet again, with null), previewed with its first call.</summary>
    public static AppState EditFunction(AppState s, string? id) =>
        s.Editing == id || (id is not null && s.Sheet.Function(id) is null)
            ? s
            : s with { Editing = id, Selected = null, Picked = new HashSet<ElementRef>(), PreviewWith = null };

    /// <summary>Previews the function being edited with a call's inputs, or with <see cref="Tree.Defaults"/>.</summary>
    public static AppState PreviewWith(AppState s, RowId? choice) => s.PreviewWith == choice ? s : s with { PreviewWith = choice };

    /// <summary>Renames a function, or changes its inputs.</summary>
    public static AppState SetFunction(AppState s, Function function) =>
        s.Sheet.Function(function.Id) is { } old && old != function ? Edit(s, s.Sheet.WithFunction(function)) : s;

    /// <summary>
    /// The sheet as it now is on disk, changed outside Swarf (by the swarf command line, say), taken in as one undo
    /// step and counted as saved. Not a maker's edit: the assistant's marks in it stay (C21).
    /// </summary>
    public static AppState Reloaded(AppState s, Sheet sheet)
    {
        var undo = s.History.Undo.Push(s.Sheet);
        if (undo.Count > UndoDepth)
        {
            undo = undo.RemoveAt(0);
        }

        var editing = s.Editing is { } f && sheet.Function(f) is null ? null : s.Editing;
        return s with
        {
            Sheet = sheet,
            Saved = sheet,
            History = new History(undo, SchematiqList.Empty<Sheet>()),
            Selected = Keep(sheet, s.Selected, editing),
            Picked = new HashSet<ElementRef>(),
            Editing = editing,
        };
    }

    /// <summary>Accepts an assistant's row as it is: its mark goes (C21).</summary>
    public static AppState Accept(AppState s, RowId id) =>
        s.Sheet.Find(id) is { Row.ByAssistant: true } ? Edit(s, Marks.Set(s.Sheet, [id], byAssistant: false)) : s;

    /// <summary>Accepts every row an assistant added or changed.</summary>
    public static AppState AcceptAll(AppState s) =>
        Marks.Marked(s.Sheet) is { Count: > 0 } marked ? Edit(s, Marks.Set(s.Sheet, marked, byAssistant: false)) : s;

    // ----- Undo and redo

    public static AppState Undo(AppState s)
    {
        if (!s.CanUndo)
        {
            return s;
        }

        var previous = s.History.Undo[^1];
        var editing = s.Editing is { } f && previous.Function(f) is null ? null : s.Editing;
        return s with
        {
            Sheet = previous,
            History = new History(s.History.Undo.RemoveAt(s.History.Undo.Count - 1), s.History.Redo.Push(s.Sheet)),
            Selected = Keep(previous, s.Selected, editing),
            Picked = new HashSet<ElementRef>(),
            Editing = editing,
        };
    }

    public static AppState Redo(AppState s)
    {
        if (!s.CanRedo)
        {
            return s;
        }

        var next = s.History.Redo[^1];
        var editing = s.Editing is { } f && next.Function(f) is null ? null : s.Editing;
        return s with
        {
            Sheet = next,
            History = new History(s.History.Undo.Push(s.Sheet), s.History.Redo.RemoveAt(s.History.Redo.Count - 1)),
            Selected = Keep(next, s.Selected, editing),
            Picked = new HashSet<ElementRef>(),
            Editing = editing,
        };
    }

    // ----- Selection

    // Selecting another row leaves sketch mode: the sketch is drawn only while its row is the one shown.
    public static AppState Select(AppState s, RowId? id) =>
        s.Selected == id || (id is { } i && s.Sheet.Find(i) is null)
            ? s
            : s with { Selected = id, Picked = new HashSet<ElementRef>(), Inspecting = null, Sketching = s.Sketching?.Row == id ? s.Sketching : null };

    /// <summary>Shows what one of the selected row's inline selectors selects (null: the row's result again).</summary>
    public static AppState Inspect(AppState s, string? parameter) => s.Inspecting == parameter ? s : s with { Inspecting = parameter, Picked = new HashSet<ElementRef>() };

    /// <summary>Selects the row a number of places away from the selected one, in reading order, the rows of expanded
    /// blocks included (the first or last if none is selected).</summary>
    public static AppState SelectBy(AppState s, int by)
    {
        var flat = Tree.Showing(s);
        if (flat.Count == 0)
        {
            return s;
        }

        var at = s.SelectedRow is { } r ? flat.ToList().FindIndex(x => x.Id == r.Id) : -1;
        var index = at >= 0 ? at + by : by > 0 ? 0 : flat.Count - 1;
        return Select(s, flat[Math.Clamp(index, 0, flat.Count - 1)].Id);
    }

    public static AppState Pick(AppState s, IReadOnlySet<ElementRef> picked) => s with { Picked = picked };

    // ----- Folding (C8): which rows' blocks the sheet shows

    /// <summary>Expands the rows that hold the selected row, so it's never hidden in a collapsed block, however it was
    /// selected (a pick, an error, the row picker, an assistant, undo). The store does this after every command.</summary>
    public static AppState Reveal(AppState s)
    {
        if (s.Selected is not { } id || s.Sheet.Find(id) is not { Owners.Count: > 0 } place ||
            place.Owners.All(o => s.Expanded.Contains(o.Owner.Id)))
        {
            return s;
        }

        var expanded = new HashSet<RowId>(s.Expanded);
        expanded.UnionWith(place.Owners.Select(o => o.Owner.Id));
        return s with { Expanded = expanded };
    }

    /// <summary>Shows or hides a row's blocks. Collapsing the row that holds the selected row selects it instead, so the
    /// selection stays in sight.</summary>
    public static AppState Expand(AppState s, RowId id, bool expanded)
    {
        if (s.Expanded.Contains(id) == expanded || s.Sheet.Find(id) is not { Row.Blocks.Count: > 0 })
        {
            return s;
        }

        var set = new HashSet<RowId>(s.Expanded);
        if (expanded)
        {
            set.Add(id);
            return s with { Expanded = set };
        }

        set.Remove(id);
        var folded = s with { Expanded = set };
        return Inside(s.Sheet, s.Selected, id) ? Select(folded, id) : folded;
    }

    public static AppState Toggle(AppState s, RowId id) => Expand(s, id, !s.Expanded.Contains(id));

    /// <summary>Every row's blocks shown, in what's being edited (the sheet, or a function).</summary>
    public static AppState ExpandAll(AppState s)
    {
        var set = new HashSet<RowId>(s.Expanded);
        set.UnionWith(Tree.Flat(s).Where(r => r.Blocks.Count > 0).Select(r => r.Id));
        return set.Count == s.Expanded.Count ? s : s with { Expanded = set };
    }

    /// <summary>Every row collapsed; a selected row inside a block gives way to the outermost row holding it.</summary>
    public static AppState CollapseAll(AppState s)
    {
        var folded = s.Expanded.Count == 0 ? s : s with { Expanded = new HashSet<RowId>() };
        return s.Selected is { } id && s.Sheet.Find(id) is { Owners.Count: > 0 } place ? Select(folded, place.Owners[0].Owner.Id) : folded;
    }

    /// <summary>The Left key in the sheet, as in a tree: collapses the selected row if it's expanded, or else selects
    /// the row holding it.</summary>
    public static AppState CollapseOrUp(AppState s)
    {
        if (s.Selected is not { } id || s.Sheet.Find(id) is not { } place)
        {
            return s;
        }

        return s.Expanded.Contains(id) && place.Row.Blocks.Count > 0 ? Expand(s, id, false)
            : place.Owners.Count > 0 ? Select(s, place.Owners[^1].Owner.Id)
            : s;
    }

    /// <summary>Whether a row is inside another's blocks, at any depth.</summary>
    private static bool Inside(Sheet sheet, RowId? row, RowId owner) =>
        row is { } r && sheet.Find(r) is { } place && place.Owners.Any(o => o.Owner.Id == owner);

    /// <summary>A row just added with blocks to fill starts expanded.</summary>
    private static AppState ExpandNew(AppState s, Row row) =>
        row.Blocks.Count > 0 && !s.Expanded.Contains(row.Id) ? s with { Expanded = new HashSet<RowId>(s.Expanded) { row.Id } } : s;

    // ----- Selectors from picks (C14)

    /// <summary>The argument for a solid, seen from a row: the row above if it is that, else a reference (naming the
    /// solid's row, C7).</summary>
    private static (Sheet Sheet, Argument Argument) SolidFrom(Sheet sheet, Registry registry, RowId source, RowId row)
    {
        if (Tree.Above(sheet, row) == source)
        {
            return (sheet, Above.Instance);
        }

        var named = sheet.EnsureNamed(source, OperationOf(sheet, registry, sheet[source].Operation)?.NameStem ?? "row");
        return (named, new RowReference(source));
    }

    /// <summary>
    /// Adds a row of an operation that works on a selection (a fillet, a chamfer, an extrusion, or a selector row
    /// itself) straight after the row whose solid the picks were made on, selecting with these steps. Inserted there,
    /// it takes that row's solid as the row above, and the rows that worked on it work on the new row's result, as
    /// inserting a step in a chain should.
    /// </summary>
    public static AppState AddForSelection(AppState s, Registry registry, string operation, SelectorOf of, SelectorSteps steps, string fingerprint, RowId source)
    {
        var op = registry.Find(operation) ?? throw new ArgumentException($"No operation {operation}.", nameof(operation));
        if (s.Sheet.Find(source) is null)
        {
            return s;
        }

        Row row;
        if (Selectors.OfOperation(operation) is not null)
        {
            row = Row.Create(op.Id, op.Version, ("shape", Above.Instance), ("steps", new Literal(new TextValue(steps.ToString()))),
                             ("fingerprint", new Literal(new TextValue(fingerprint))));
        }
        else
        {
            var arguments = new List<(string, Argument)>();
            foreach (var p in op.Parameters)
            {
                // Its own kind or one it also takes: a sweep's path is an outline or edges.
                if (p.Kind != ValueKind.Any && p.Accepts(of == SelectorOf.Edges ? ValueKind.Edges : ValueKind.Faces))
                {
                    arguments.Add((p.Name, Selectors.Inline(of, steps, Above.Instance, fingerprint)));
                }
                else if (p.Kind == ValueKind.Part && p.TakesAbove)
                {
                    arguments.Add((p.Name, Above.Instance));
                }
                else if (p.Default is { } d)
                {
                    arguments.Add((p.Name, new Literal(d)));
                }
            }

            row = Row.Create(op.Id, op.Version, [.. arguments]);
        }

        return Edit(s, WithTarget(s.Sheet.InsertAfter(source, row), registry, row.Id, keepResult: false), row.Id);
    }

    /// <summary>Uses a selection for one of a row's parameters: an inline selector of the solid the picks were made on.</summary>
    public static AppState UseSelection(AppState s, Registry registry, RowId row, string parameter, SelectorOf of, SelectorSteps steps, string fingerprint, RowId source)
    {
        if (s.Sheet.Find(row) is null || !Tree.Visible(s.Sheet, row).Any(v => v.Row.Id == source && !v.Owner))
        {
            return s; // a row can only use a solid it can see (C7)
        }

        var (sheet, shape) = SolidFrom(s.Sheet, registry, source, row);
        var changed = sheet[row].WithArgument(parameter, Selectors.Inline(of, steps, shape, fingerprint));
        return Edit(s, sheet.Replace(changed));
    }

    /// <summary>Gives a selector (a selector row's, or an inline one in a parameter) new steps and fingerprint.</summary>
    public static AppState SetSteps(AppState s, RowId row, string? parameter, SelectorSteps steps, string fingerprint)
    {
        if (s.Sheet.Find(row) is not { } place)
        {
            return s;
        }

        var r = place.Row;
        var stepsArgument = new Literal(new TextValue(steps.ToString()));
        var fingerprintArgument = new Literal(new TextValue(fingerprint));
        if (parameter is null)
        {
            return Edit(s, s.Sheet.Replace(r.WithArgument("steps", stepsArgument).WithArgument("fingerprint", fingerprintArgument)));
        }

        if (!r.Arguments.TryGetValue(parameter, out var a) || a is not Call call)
        {
            return s;
        }

        var updated = call with { Arguments = call.Arguments.SetItem("steps", stepsArgument).SetItem("fingerprint", fingerprintArgument) };
        return Equals(updated, call) ? s : Edit(s, s.Sheet.Replace(r.WithArgument(parameter, updated)));
    }

    // ----- How the model is shown (not undone)

    public static AppState View(AppState s, Func<ViewOptions, ViewOptions> change)
    {
        var view = change(s.View);
        return view == s.View ? s : s with { View = view };
    }

    /// <summary>Peels a face away, so what is behind it shows.</summary>
    public static AppState Peel(AppState s, ElementRef face) =>
        face.Kind != ElementKind.Face || s.View.Peeled.Contains(face) ? s : View(s, v => v with { Peeled = new HashSet<ElementRef>(v.Peeled) { face } });

    /// <summary>Isolates faces: peels away every other face of their solid (which has <paramref name="faceCount"/>).</summary>
    public static AppState Isolate(AppState s, IReadOnlyCollection<ElementRef> faces, int faceCount)
    {
        var kept = faces.Where(f => f.Kind == ElementKind.Face).ToList();
        if (kept.Count == 0 || kept.Select(f => f.Item).Distinct().Count() != 1)
        {
            return s;
        }

        var item = kept[0].Item;
        var peeled = Enumerable.Range(0, faceCount).Select(i => new ElementRef(item, ElementKind.Face, i)).Except(kept).ToHashSet();
        return View(s, v => v with { Peeled = peeled });
    }

    /// <summary>Shows every face again.</summary>
    public static AppState ShowAll(AppState s) => s.View.Peeled.Count == 0 ? s : View(s, v => v with { Peeled = new HashSet<ElementRef>() });

    // ----- Files

    /// <summary>A new, empty sheet. Undo doesn't reach back into another document.</summary>
    public static AppState New() => AppState.Empty;

    public static AppState Opened(Sheet sheet, string fileName) => AppState.Empty with
    {
        Sheet = sheet,
        Saved = sheet,
        FileName = fileName,
        Selected = sheet.Rows.Count > 0 ? sheet.Rows[^1].Id : null,
    };

    public static AppState Saved(AppState s, string fileName) => s with { Saved = s.Sheet, FileName = fileName };

    // ----- Results, from the store's evaluation

    /// <summary>Results for a sheet; ignored if the sheet has changed since (a newer evaluation is on its way).</summary>
    public static AppState WithResults(AppState s, Sheet sheet, IReadOnlyDictionary<RowId, Value> results, bool evaluating) =>
        ReferenceEquals(sheet, s.Sheet) ? s with { Results = results, ResultsOf = sheet, Evaluating = evaluating } : s;

    private static RowId? Keep(Sheet sheet, RowId? id, string? editing)
    {
        if (id is { } i && sheet.Find(i) is { } place && place.Function?.Id == editing)
        {
            return i;
        }

        var rows = editing is { } f && sheet.Function(f) is { } fn ? fn.Body : sheet.Rows;
        return rows.Count > 0 ? rows[^1].Id : null;
    }
}
