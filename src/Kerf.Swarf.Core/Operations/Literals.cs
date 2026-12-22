using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Arguments that refer to nothing outside themselves (D9 of docs/format-4.md): a literal, or an inline call (an
/// expression, a vector) of such arguments. A function input's default is one, so it can be worked out where the
/// function is, without a graph to run: for a call that leaves the input out, a preview, and the C# export.
/// </summary>
public static class Literals
{
    /// <summary>
    /// A vector written in, as a vector argument always is (D9): an inline <c>value.vector</c> of three numbers, each in
    /// <paramref name="unit"/> (millimetres unless given), which the maker can make expressions of.
    /// </summary>
    public static Call Vector(double x, double y, double z, NumberUnit? unit = null) =>
        Vector(Literal.Number(x, unit ?? NumberUnit.Millimetre), Literal.Number(y, unit ?? NumberUnit.Millimetre), Literal.Number(z, unit ?? NumberUnit.Millimetre));

    /// <summary>The operation of a vector written in.</summary>
    public const string VectorOperation = "value.vector";

    /// <summary>A vector of three arguments, each any number: <c>value.vector</c> called inline.</summary>
    public static Call Vector(Argument x, Argument y, Argument z) => new(VectorOperation, 1,Node.Args(("x", x), ("y", y), ("z", z)));

    /// <summary>A value written in as an argument, as the file holds it: a vector as an inline <c>value.vector</c> of its
    /// three numbers in millimetres (D9), a list of vectors as those, item by item, anything else as a literal. For a parameter's default given to a new node.</summary>
    public static Argument Of(Value value) => value switch
    {
        VectorValue v => Vector(v.X, v.Y, v.Z),
        ListValue { Items: { Count: > 0 } items } when items.All(i => i is VectorValue) => new ArgumentList([.. items.Select(Of)]),
        _ => new Literal(value),
    };

    /// <summary>Whether an argument is a vector written in: an inline <c>value.vector</c>.</summary>
    public static bool IsVector(Argument argument) => argument is Call { Operation: "value.vector" };

    /// <summary>
    /// Whether two arguments are the same, by value: numbers with their typed units, calls by their operation and
    /// arguments. A box compares what was typed with what is there this way, never as text, which rounds.
    /// </summary>
    public static bool Same(Argument? a, Argument? b) => (a, b) switch
    {
        (null, null) => true,
        (Call x, Call y) => x.Operation == y.Operation && x.Version == y.Version && x.Arguments.Count == y.Arguments.Count &&
                            x.Arguments.All(p => y.Arguments.TryGetValue(p.Key, out var other) && Same(p.Value, other)),
        (ArgumentList x, ArgumentList y) => x.Items.Count == y.Items.Count && x.Items.Zip(y.Items).All(p => Same(p.First, p.Second)),
        (Literal x, Literal y) => x == y, // a number with its typed unit and number (Literal.Unit, Literal.Typed)
        ({ } x, { } y) => x.Equals(y),
        _ => false,
    };

    /// <summary>Whether an argument refers to nothing outside itself: no node, input, loop's pass or path.</summary>
    public static bool RefersToNothing(Argument argument) => argument switch
    {
        Literal => true,
        Call c => c.Arguments.Values.All(RefersToNothing),
        ArgumentList l => l.Items.All(RefersToNothing),
        _ => false,
    };

    /// <summary>
    /// What an argument that refers to nothing comes to: its literal's value, or its call worked out (an error if the
    /// call fails, as it would in the graph). Null if it refers to something, or calls an operation this Swarf hasn't.
    /// </summary>
    public static Value? Value(Argument argument, Registry? registry = null)
    {
        switch (argument)
        {
            case Literal l:
                return l.Value;
            case ArgumentList list:
            {
                var items = list.Items.Select(i => Value(i, registry)).ToList();
                return items.Contains(null) ? null : items.OfType<ErrorValue>().FirstOrDefault() ?? (Value)new ListValue([.. items.Select(i => i!)]);
            }

            case Call c when (registry ?? Registry.Default).Find(c.Operation) is { } operation:
            {
                var values = new Dictionary<string, Value>(StringComparer.Ordinal);
                foreach (var p in operation.Parameters)
                {
                    var given = c.Arguments.TryGetValue(p.Name, out var a) ? Value(a, registry) : p.Default;
                    if (given is null)
                    {
                        return null;
                    }

                    if (given is ErrorValue)
                    {
                        return given;
                    }

                    if (p.Check(given) is { } problem)
                    {
                        return new ErrorValue("swarf.wrong-argument", problem);
                    }

                    values[p.Name] = given;
                }

                try
                {
                    return operation.Evaluate(new Inputs(values));
                }
                catch (Exception e) when (e is not OperationCanceledException and not OutOfMemoryException)
                {
                    // The evaluator's own catches (Evaluator.Failure): Kerf's failure with its codes, a bug in Kerf as Kerf's,
                    // Kerf's marked refusal thrown bare with its code, and only what is none of those as a failure Swarf
                    // doesn't expect, its words the detail, never the message (D17).
                    return Evaluation.Evaluator.Failure(e, operation.DisplayName);
                }
            }

            default:
                return null;
        }
    }
}
