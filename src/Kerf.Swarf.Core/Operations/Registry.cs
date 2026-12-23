namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Every operation Swarf knows (C11), by id. The built-in ones come from <see cref="BuiltIn"/>; functions defined in a
/// graph (C8, later) register here like any other.
/// </summary>
public sealed class Registry
{
    private readonly Dictionary<string, Operation> _operations = new(StringComparer.Ordinal);

    public Registry(IEnumerable<Operation> operations)
    {
        foreach (var operation in operations)
        {
            Register(operation);
        }
    }

    /// <summary>The built-in operations.</summary>
    public static Registry Default { get; } = new(BuiltIn.All);

    public IEnumerable<Operation> All => _operations.Values;

    /// <summary>
    /// Every operation a maker or an assistant is offered as a node to add: not those that are only in expressions, and not those that
    /// aren't offered yet (<see cref="Operation.NotOffered"/>). Whatever lists operations (the palette, the assistants' list, the guide)
    /// lists these.
    /// </summary>
    public IEnumerable<Operation> Offered => All.Where(o => o.Category != BuiltIn.ExpressionCategory && !o.NotOffered);

    public void Register(Operation operation)
    {
        CheckChain(operation);
        if (operation.Parameters.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != operation.Parameters.Count)
        {
            throw new ArgumentException($"{operation.Id}: parameter names must be unique.", nameof(operation));
        }

        // What its rule takes (Operation.Takes) is of its inputs, and what a node remembers of it has a name no input has.
        if (operation.Takes.FirstOrDefault(t => operation.Parameter(t) is null) is { } taken)
        {
            throw new ArgumentException($"{operation.Id}: what it takes is of an input, and it has none called {taken}.", nameof(operation));
        }

        if (operation.Parameter(Graphs.SelectorPlace.Taken) is not null)
        {
            throw new ArgumentException($"{operation.Id}: an input can't be called \"{Graphs.SelectorPlace.Taken}\", which is what a node remembers of its rule.", nameof(operation));
        }

        CheckChoices(operation);
        CheckOutput(operation);
        // A tucked option is left out of a new node, so it must mean something when it is.
        if (operation.Parameters.FirstOrDefault(p => p.Tucked && !p.HasDefault && !p.Optional) is { } bare)
        {
            throw new ArgumentException($"{operation.Id}, {bare.Name}: a tucked parameter must have a default, or be optional.", nameof(operation));
        }

        if (!_operations.TryAdd(operation.Id, operation))
        {
            throw new ArgumentException($"{operation.Id} is registered already.", nameof(operation));
        }
    }

    /// <summary>
    /// An operation's lead and base (D1 of docs/format-4.md) are what a new node is given and what a delete hands on, so
    /// a name that isn't one of its parameters is refused here, when Swarf starts: the lead and the base must be
    /// parameters, the base a shape's, and a target carried on only while it is used must be used only sometimes.
    /// </summary>
    private static void CheckChain(Operation operation)
    {
        var chain = operation.Chain ?? throw new ArgumentException($"{operation.Id}: it must say its lead and its base, or that it has none.", nameof(operation));
        foreach (var (what, name) in new[] { ("lead", chain.Lead), ("base", chain.Base), ("base when combining", chain.Combining) })
        {
            if (name is not null && operation.Parameter(name) is null)
            {
                throw new ArgumentException($"{operation.Id}: its {what}, \"{name}\", isn't one of its parameters.", nameof(operation));
            }
        }

        foreach (var name in new[] { chain.Base, chain.Combining })
        {
            if (name is null)
            {
                continue;
            }

            var parameter = operation.Parameter(name)!;
            if (!Chain.IsShape(parameter.Kind) && !Chain.IsSelection(parameter.Kind))
            {
                throw new ArgumentException($"{operation.Id}: its base, \"{name}\", must take a shape, which a result can carry on, or a selection of one.",
                    nameof(operation));
            }

            // A base that is a selection: the node gives its shape unchanged while no rule is chosen (D7), and must say what
            // it isn't doing.
            if (Chain.IsSelection(parameter.Kind) && string.IsNullOrWhiteSpace(parameter.NothingChosen))
            {
                throw new ArgumentException($"{operation.Id}: its base, \"{name}\", is a selection, so it must say what the node does while nothing is chosen.",
                    nameof(operation));
            }
        }

        if (chain.Combining is { } combining && operation.Parameter(combining)!.OnlyWhen is null)
        {
            throw new ArgumentException($"{operation.Id}: \"{combining}\" is carried on only while it's used, so it must be used only for some of a choice's options.", nameof(operation));
        }
    }

    /// <summary>
    /// A choice's keys are what files hold and code compares (D15 of docs/format-4.md), so a wrong one is refused here,
    /// when Swarf starts, rather than written into a maker's file: each is lower case and hyphenated and used once, a
    /// default is one of them, and a parameter used only for some options names options that exist.
    /// </summary>
    private static void CheckChoices(Operation operation)
    {
        foreach (var p in operation.Parameters)
        {
            if (p.Choices is { } choices)
            {
                foreach (var o in choices.Where(o => !IsKey(o.Key)))
                {
                    throw new ArgumentException($"{operation.Id}, {p.Name}: the key \"{o.Key}\" isn't lower case and hyphenated.", nameof(operation));
                }

                if (choices.Select(o => o.Key).Distinct(StringComparer.Ordinal).Count() != choices.Count ||
                    choices.Select(o => o.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != choices.Count)
                {
                    throw new ArgumentException($"{operation.Id}, {p.Name}: each choice's key and name must be its own.", nameof(operation));
                }

                // Text is read as a key first, then as a name (Parameter.OptionNamed), so a name that is another
                // option's key would never be reachable by its name.
                if (choices.FirstOrDefault(o => choices.Any(other => other != o && string.Equals(other.Key, o.Name, StringComparison.OrdinalIgnoreCase))) is { } clash)
                {
                    throw new ArgumentException($"{operation.Id}, {p.Name}: the name \"{clash.Name}\" is another option's key.", nameof(operation));
                }

                if (p.Default is Values.ChoiceValue d && p.Option(d.Choice) is null && p.Table is null)
                {
                    throw new ArgumentException($"{operation.Id}, {p.Name}: the default \"{d.Choice}\" isn't one of its keys.", nameof(operation));
                }
            }

            if (p.OnlyWhen is { } any && any.Every.Any(when => when.Without ? operation.Parameter(when.Choice) is not { Optional: true, HasDefault: false }
                : operation.Parameter(when.Choice) is not { } choice ||
                (choice.Choices is null ? choice.Kind != Values.ValueKind.Number || when.Options.Any(k => !double.TryParse(k, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
                    : when.Options.Any(k => choice.Option(k) is null))))
            {
                throw new ArgumentException($"{operation.Id}, {p.Name}: used only when {string.Join(" or ", any.Every.Select(when => when.Choice))} is an option it doesn't have.", nameof(operation));
            }

            // A choice not used decides nothing (Operation.Uses follows the chain), so the chain must end.
            void Ends(Parameter at, IReadOnlyList<string> seen)
            {
                foreach (var when in at.OnlyWhen?.Every ?? [])
                {
                    if (seen.Contains(when.Choice, StringComparer.Ordinal))
                    {
                        throw new ArgumentException($"{operation.Id}, {p.Name}: what it is used when goes round in a circle, through {when.Choice}.", nameof(operation));
                    }

                    if (operation.Parameter(when.Choice) is { } next)
                    {
                        Ends(next, [.. seen, when.Choice]);
                    }
                }
            }

            Ends(p, [p.Name]);

            // A sketch's own axes go only in an axis, of a sketch the same operation takes (D10 of docs/format-4.md); a
            // default of one stands in for a default value, never beside one.
            if (p.SketchAxesOf is { } sketch && (p.Kind != Values.ValueKind.Axis || operation.Parameter(sketch) is not { Kind: Values.ValueKind.Sketch }))
            {
                throw new ArgumentException($"{operation.Id}, {p.Name}: the sketch's own axes go only in an axis, of a sketch the operation takes.", nameof(operation));
            }

            if (p.DefaultFrame is { } frame && (p.SketchAxesOf is null || !frame.IsAxis || p.Default is not null))
            {
                throw new ArgumentException($"{operation.Id}, {p.Name}: a default that is one of the sketch's own axes needs SketchAxesOf, and no default value.", nameof(operation));
            }
        }
    }

    /// <summary>
    /// What an operation makes is stated once (D12 of docs/format-4.md): fixed, as its Output; or following one of its
    /// inputs, which must take a shape, and then its Output is Any, so that nothing reads a fixed kind that isn't so.
    /// </summary>
    private static void CheckOutput(Operation operation)
    {
        if (operation.OutputFollows is not { } follows)
        {
            return;
        }

        if (operation.Parameter(follows) is null)
        {
            throw new ArgumentException($"{operation.Id}: its output follows \"{follows}\", which isn't one of its parameters.", nameof(operation));
        }

        if (operation.Output != Values.ValueKind.Any || operation.Makes.Count == 0)
        {
            throw new ArgumentException($"{operation.Id}: its output follows \"{follows}\", so its Output must be Any and \"{follows}\" must take a shape.",
                nameof(operation));
        }
    }

    private static bool IsKey(string key) =>
        key.Length > 0 && key[0] != '-' && key[^1] != '-' && !key.Contains("--", StringComparison.Ordinal) && key.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    public Operation? Find(string id) => _operations.GetValueOrDefault(id);

    public Operation this[string id] => Find(id) ?? throw new KeyNotFoundException($"No operation {id}.");
}
